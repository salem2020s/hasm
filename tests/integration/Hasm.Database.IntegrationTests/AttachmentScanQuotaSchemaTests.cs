using System.Text;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Npgsql;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using QL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentQuotaLimit;
using SC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScan;
using EV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScanEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.12 remainder (company migration, NOT AUTHORIZED, branch only) against real PostgreSQL on the disposable cluster: the stored quota limit versions (append-only), the per-attachment scan state machine
/// (fail closed, clean and released final, an infected file is never made clean, the two-person quarantine release) and the download gate of the attachment service (a quarantined attachment is never served).
/// The migration is INERT: no production code writes either table; these tests write the rows directly to prove what PostgreSQL itself enforces.
/// </summary>
public class AttachmentScanQuotaSchemaTests : InventoryTestBase
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 scan");
    private string dir = null!;
    private AttachmentService Attachments = null!;
    private Guid party;
    private readonly Guid userA = Guid.NewGuid(), userB = Guid.NewGuid();

    private async Task Prepare()
    {
        await PrepareInventory();
        dir = Path.Combine(Path.GetTempPath(), "hasm-scan-" + Guid.NewGuid().ToString("N"));
        var options = new AttachmentOptions { StorageDirectory = dir, MaxFileBytes = 1024 * 1024 };
        var transactions = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Attachments = new AttachmentService(Resolver, transactions, new AttachmentFileStore(options, new EncryptionOptions { AllowInsecureFilePermissions = true }), new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), options, Clock);
        party = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{party}', 'SC', 'p', true, 1, 1, '{Admin.Id}', now(), now())");
    }

    public override async Task DisposeAsync()
    {
        if (dir is not null && Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch (IOException) { }
        await base.DisposeAsync();
    }

    private static async Task Refused(Task t, string fragment)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => t);
        Assert.Contains(fragment, ex.MessageText + " " + ex.ConstraintName, StringComparison.OrdinalIgnoreCase);
    }
    private static async Task RefusedAny(Task t) => await Assert.ThrowsAsync<PostgresException>(() => t);

    private async Task<Guid> Upload() => Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "a.pdf", "application/pdf", Pdf, false)).Id;

    private Task Limit(int version, long bytes = 1000, int warn = 80, int crit = 95, string reason = "needed") =>
        Sql($"INSERT INTO {QL.Table} ({QL.Id}, {QL.Version}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}) VALUES ('{Guid.NewGuid()}', {version}, {bytes}, {warn}, {crit}, '{reason}', '{userA}', now())");

    private Task Insert(Guid id, short state) =>
        Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.ScannerName}, {SC.ScannedAtUtc}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES ('{id}', {state}, {(state == 2 ? "'clamd'" : "NULL")}, {(state == 2 ? "now()" : "NULL")}, '{userA}', now(), '{userA}', now())");

    /// <summary>Enrols as pending, then moves to the wanted state by a real transition (an infected or unavailable row can never be inserted).</summary>
    private async Task Enrol(Guid id, short state, bool scanned = false, string? signature = null)
    {
        await Insert(id, 1);
        if (state == 3) await ToInfected(id, 1);
        else if (state == 4) await ToUnavailable(id, 1);
        else if (state == 2) await ToCleanState(id, 1);
    }

    private Task<short> State(Guid id) => Sql<short>($"SELECT {SC.State} FROM {SC.Table} WHERE {SC.AttachmentId} = '{id}'");
    private Task<bool> Blocked(Guid id) => Sql<bool>($"SELECT {SC.FnIsBlocked}('{id}')");

    private Task Move(Guid id, string set, long fromRevision) =>
        Sql($"UPDATE {SC.Table} SET {set}, {SC.Revision} = {fromRevision + 1}, {SC.UpdatedBy} = '{userB}', {SC.UpdatedAtUtc} = now() WHERE {SC.AttachmentId} = '{id}'");

    private Task ToCleanState(Guid id, long rev) => Move(id, $"{SC.State} = 2, {SC.QuarantineState} = NULL, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now()", rev);
    private Task ToInfected(Guid id, long rev) => Move(id, $"{SC.State} = 3, {SC.QuarantineState} = 3, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Signature} = 'Eicar-Test'", rev);
    private Task ToUnavailable(Guid id, long rev) => Move(id, $"{SC.State} = 4, {SC.QuarantineState} = 4, {SC.ScannedAtUtc} = now()", rev);
    /// <summary>A release request of an UNAVAILABLE file: it carries a fresh SUCCESSFUL re-scan (scanner name, newer time, no signature).</summary>
    private Task RequestRelease(Guid id, long rev, Guid by, string reason = "false positive") => Move(id, $"{SC.State} = 5, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{by}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = '{reason}'", rev);
    private Task Release(Guid id, long rev, Guid by) => Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{by}', {SC.ReleasedAtUtc} = now()", rev);

    // ---------------------------------------------------------------------------------------------------------------- stored limits

    [PostgresFact]
    public async Task Quota_limit_versions_are_append_only_contiguous_and_validated()
    {
        await Prepare();
        await Refused(Limit(2), "next version");                                       // a gap is refused
        await Limit(1, 5000);
        await Refused(Limit(1), "next version");                                       // a duplicate is refused
        await Limit(2, 9000);                                                           // a raise is a NEW version; the old one stays
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {QL.Table}"));
        await Refused(Sql($"UPDATE {QL.Table} SET {QL.QuotaBytes} = 1 WHERE {QL.Version} = 2"), "append-only");
        await Refused(Sql($"DELETE FROM {QL.Table}"), "append-only");
        await Refused(Sql($"TRUNCATE {QL.Table}"), "append-only");
        await RefusedAny(Limit(3, 0));                                                  // quota must be positive
        await RefusedAny(Limit(3, 100, 95, 95));                                        // critical must exceed warn
        await RefusedAny(Limit(3, 100, 0, 95));
        await RefusedAny(Limit(3, 100, 80, 101));
        await RefusedAny(Limit(3, reason: "   "));                                       // a reason is required
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {QL.Table}"));
    }

    // ---------------------------------------------------------------------------------------------------------------- scan state machine

    [PostgresFact]
    public async Task Scan_rows_start_only_as_pending_or_clean_never_infected_unavailable_or_released_and_bad_values_are_refused()
    {
        await Prepare();
        var id = await Upload();
        Task Raw(Guid a, int state, string? q = null, string? scanner = null, string? scanned = null, string? sig = null) =>
            Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.QuarantineState}, {SC.ScannerName}, {SC.ScannedAtUtc}, {SC.Signature}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES ('{a}', {state}, {q ?? "NULL"}, {(scanner is null ? "NULL" : "'" + scanner + "'")}, {scanned ?? "NULL"}, {(sig is null ? "NULL" : "'" + sig + "'")}, '{userA}', now(), '{userA}', now())");
        await Refused(Raw(id, 3, "3", "clamd", "now()", "Eicar-Test"), "pending or clean");        // infected is reached only by a transition (D-412: no quarantined-at-upload attachment rows)
        await Refused(Raw(id, 4, "4", null, "now()"), "pending or clean");                           // unavailable likewise
        await Refused(Raw(id, 6, "3", "clamd", "now()", "Eicar-Test"), "pending or clean");          // released directly
        await RefusedAny(Raw(id, 2));                                                                  // clean without a scan time and scanner
        await RefusedAny(Raw(Guid.NewGuid(), 1));                                                      // no such attachment
        await Insert(id, 1);
        Assert.Equal((short)1, await State(id));
        await RefusedAny(Insert(id, 1));                                                               // one row per attachment
        await Refused(Sql($"DELETE FROM {SC.Table}"), "never removed");
        await RefusedAny(Sql($"TRUNCATE {SC.Table}"));   // refused (a table referenced by the history cannot be truncated)
        // the guard's own TRUNCATE trigger must exist on both tables (the foreign key alone would hide its removal): tgtype bit 32 = TRUNCATE
        foreach (var table in new[] { SC.Table, EV.Table, QL.Table })
            Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE tgrelid = '{table}'::regclass AND NOT tgisinternal AND (tgtype & 32) = 32"));
    }

    [PostgresFact]
    public async Task Scan_identity_creation_data_and_the_revision_fence_are_enforced_and_history_is_append_only()
    {
        await Prepare();
        var a = await Upload(); var other = await Upload();
        await Insert(a, 1);
        await Refused(Sql($"UPDATE {SC.Table} SET {SC.AttachmentId} = '{other}', {SC.Revision} = 2 WHERE {SC.AttachmentId} = '{a}'"), "immutable");              // a row can never be re-pointed to another attachment
        await Refused(Sql($"UPDATE {SC.Table} SET {SC.CreatedBy} = '{userB}', {SC.Revision} = 2 WHERE {SC.AttachmentId} = '{a}'"), "immutable");
        await Refused(Sql($"UPDATE {SC.Table} SET {SC.CreatedAtUtc} = now() - interval '1 day', {SC.Revision} = 2 WHERE {SC.AttachmentId} = '{a}'"), "immutable");
        await Refused(Sql($"UPDATE {SC.Table} SET {SC.State} = 2, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Revision} = 3 WHERE {SC.AttachmentId} = '{a}'"), "revision must advance");   // skipping a revision
        await Refused(Sql($"UPDATE {SC.Table} SET {SC.State} = 2, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now() WHERE {SC.AttachmentId} = '{a}'"), "revision must advance");                          // not advancing
        Assert.Equal((short)1, await State(a));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {EV.Table} WHERE {EV.AttachmentId} = '{a}'"));                                                                                                // refused changes wrote no event
        await Refused(Sql($"UPDATE {EV.Table} SET {EV.ToState} = 2"), "append-only");
        await Refused(Sql($"DELETE FROM {EV.Table}"), "append-only");
        await Refused(Sql($"TRUNCATE {EV.Table}"), "append-only");
    }

    [PostgresFact]
    public async Task Scan_transitions_fail_closed_clean_infected_and_released_are_final_and_an_infected_file_is_never_released()
    {
        await Prepare();
        var a = await Upload(); await Enrol(a, 1);
        Assert.True(await Blocked(a));                                                  // pending is blocked
        await Refused(RequestRelease(a, 1, userA), "not allowed");                       // pending cannot be released
        await RefusedAny(Move(a, $"{SC.State} = 2", 1));                                 // a clean state without scanner and scan time is refused
        await ToCleanState(a, 1);
        Assert.False(await Blocked(a));
        await Refused(ToInfected(a, 2), "never changes again");                          // clean is final (no later result changes it)
        await Refused(Move(a, $"{SC.ReleaseReason} = 'x'", 2), "never changes again");

        // owner security direction: a CONFIRMED INFECTED file is NEVER released into normal use: no request, no approval, no clean result, no re-scan state
        var b = await Upload(); await Enrol(b, 3);                                       // revision 2
        Assert.True(await Blocked(b));
        await Refused(ToCleanState(b, 2), "never changes again");
        await Refused(ToUnavailable(b, 2), "never changes again");
        await Refused(Move(b, $"{SC.State} = 1, {SC.QuarantineState} = NULL, {SC.ScannerName} = NULL, {SC.ScannedAtUtc} = NULL, {SC.Signature} = NULL", 2), "never changes again");
        await Refused(RequestRelease(b, 2, userA), "never changes again");               // not even a release REQUEST
        await Refused(Release(b, 2, userB), "never changes again");
        await Refused(Move(b, $"{SC.State} = 5, {SC.QuarantineState} = 3, {SC.Signature} = 'Eicar-Test', {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x'", 2), "never changes again");
        Assert.Equal((short)3, await State(b));
        Assert.True(await Blocked(b));

        // a state-5 or state-6 row can only describe an UNAVAILABLE origin with a successful re-scan: the CHECK itself refuses an infected origin even when the guard trigger is disabled
        await Sql($"ALTER TABLE {SC.Table} DISABLE TRIGGER USER");
        await RefusedAny(Sql($"UPDATE {SC.Table} SET {SC.State} = 5, {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x' WHERE {SC.AttachmentId} = '{b}'"));
        await RefusedAny(Sql($"UPDATE {SC.Table} SET {SC.State} = 6, {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x', {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now() WHERE {SC.AttachmentId} = '{b}'"));
        await Sql($"ALTER TABLE {SC.Table} ENABLE TRIGGER USER");

        var c = await Upload(); await Enrol(c, 4);                                       // scanner unavailable (revision 2): blocked, never "scanned"
        Assert.True(await Blocked(c));
        await Refused(Move(c, $"{SC.State} = 1, {SC.QuarantineState} = NULL, {SC.ScannedAtUtc} = NULL", 2), "not allowed");   // no way back to pending
        await Refused(ToCleanState(c, 2), "not allowed");                                // an unavailable file is NEVER made clean directly (needs the maker-checker release)
        await ToUnavailable(c, 2);                                                       // a re-scan that is unavailable again is recorded (revision 3), newer
        await Refused(Move(c, $"{SC.State} = 4, {SC.QuarantineState} = 4, {SC.ScannedAtUtc} = now() - interval '1 day'", 3), "newer");   // a re-scan cannot be older than the recorded result
        await Refused(Move(c, $"{SC.State} = 5, {SC.ScannerName} = 'clamd', {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x'", 3), "newer");   // a request without a NEWER successful re-scan
        await RefusedAny(Move(c, $"{SC.State} = 5, {SC.ScannedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x'", 3));   // a request without a scanner name
        await RefusedAny(Move(c, $"{SC.State} = 5, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Signature} = 'Eicar-Test', {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x'", 3));   // a re-scan that FOUND something is not a successful re-scan
        Assert.True(await Blocked(c));
        await ToInfected(c, 3);                                                          // a re-scan that finds a signature ends as infected (final)
        await Refused(RequestRelease(c, 4, userA), "never changes again");
        Assert.True(await Blocked(c));
    }

    [PostgresFact]
    public async Task Quarantine_release_of_an_unavailable_file_needs_a_successful_rescan_and_an_independent_approver_and_every_step_stays_in_the_history()
    {
        await Prepare();
        var id = await Upload(); await Enrol(id, 4);                                     // revision 2 (events: pending, unavailable)
        await RefusedAny(RequestRelease(id, 2, userA, "  "));                           // a written reason is required
        await RequestRelease(id, 2, userA);                                              // revision 3: successful re-scan + request by A
        Assert.Equal((short)5, await State(id));
        Assert.True(await Blocked(id));                                                  // a requested release still blocks
        await RefusedAny(Release(id, 3, userA));                                         // the requester can never approve
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ReleaseReason} = 'other reason'", 3), "exactly the recorded request");
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{userB}'", 3), "exactly the recorded request");
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ScannedAtUtc} = now()", 3), "exactly the recorded request");   // the approver cannot swap the re-scan result
        await Move(id, $"{SC.State} = 4, {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL", 3);   // rejected (revision 4): back to quarantine, scan result kept
        Assert.Equal((short)4, await State(id));
        Assert.True(await Blocked(id));
        await Refused(Move(id, $"{SC.State} = 5, {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'again'", 4), "newer");   // a new request needs a NEWER successful re-scan
        await RequestRelease(id, 4, userA, "second try");                                // revision 5 (fresh re-scan)
        await Release(id, 5, userB);                                                     // revision 6, a different user
        Assert.Equal((short)6, await State(id));
        Assert.False(await Blocked(id));
        await Refused(Move(id, $"{SC.State} = 3, {SC.QuarantineState} = 3", 6), "never changes again");   // released is final
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SC.Table} WHERE {SC.ReleasedBy} IS DISTINCT FROM {SC.ReleaseRequestedBy}"));

        // M2: the history keeps every step, including the REJECTED request (who, why, when), which the current row no longer carries; nothing is ever deleted
        Assert.Equal(6L, await Sql<long>($"SELECT count(*) FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}'"));
        Assert.Equal($"{userA}|false positive|5|4", await Sql<string>($"SELECT {EV.ReleaseRequestedBy}::text || '|' || {EV.ReleaseReason} || '|' || {EV.FromState}::text || '|' || {EV.ToState}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 4"));   // rejection 5 -> 4
        Assert.Equal($"{userA}|{userB}", await Sql<string>($"SELECT {EV.ReleaseRequestedBy}::text || '|' || {EV.ReleasedBy}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 6"));
        Assert.Equal($"{userB}", await Sql<string>($"SELECT {EV.ActorId}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 4"));
    }

    [PostgresFact]
    public async Task A_forged_or_pre_inserted_scan_event_is_refused_and_never_wedges_the_real_transition()
    {
        await Prepare();
        var id = await Upload();
        await Insert(id, 1);                                                             // revision 1, event 1 written by the trigger
        Task Forge(int revision, int toState, string? scanner = "'clamd'", string? scanned = "now()") =>
            Sql($"INSERT INTO {EV.Table} ({EV.AttachmentId}, {EV.Revision}, {EV.FromState}, {EV.ToState}, {EV.ScannerName}, {EV.ScannedAtUtc}, {EV.ActorId}, {EV.AtUtc}) VALUES ('{id}', {revision}, 1, {toState}, {scanner ?? "NULL"}, {scanned ?? "NULL"}, '{userB}', now())");
        await Refused(Forge(2, 2), "current scan row");                                  // pre-inserted at the NEXT revision: refused (it would otherwise wedge the real transition with a duplicate key)
        await RefusedAny(Forge(1, 2));                                                   // a forged 'clean' for the current revision (duplicate key and not the row)
        Assert.Equal((short)1, await State(id));
        await ToCleanState(id, 1);                                                       // the real transition still works
        Assert.Equal((short)2, await State(id));
        await Refused(Forge(2, 3), "current scan row");                                  // an event that differs from the current row (state) is refused
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}'"));
    }

    [PostgresFact]
    public async Task The_quota_version_unique_index_holds_even_when_the_guard_trigger_is_disabled()
    {
        await Prepare();
        await Limit(1);
        await Sql($"ALTER TABLE {QL.Table} DISABLE TRIGGER USER");
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Limit(1));
        Assert.Equal("23505", ex.SqlState);
    }

    // ---------------------------------------------------------------------------------------------------------------- download gate of the service

    [PostgresFact]
    public async Task A_quarantined_attachment_is_never_served_and_an_unenrolled_one_is_served_as_before()
    {
        await Prepare();
        var plain = await Upload();                                                      // never enrolled: not claimed scanned, served as today
        Assert.True((await Attachments.OpenAsync(Admin.Id, Company.Id, plain, false)).IsOk);

        foreach (var (state, name) in new (short, string)[] { (1, "pending"), (3, "infected"), (4, "unavailable") })
        {
            var id = await Upload();
            await Enrol(id, state);
            var r = await Attachments.OpenAsync(Admin.Id, Company.Id, id, true);
            Assert.False(r.IsOk, name);
            Assert.Equal("attachment_quarantined", r.Code);
        }

        var req = await Upload(); await Enrol(req, 4); await RequestRelease(req, 2, userA);
        Assert.Equal("attachment_quarantined", (await Attachments.OpenAsync(Admin.Id, Company.Id, req, true)).Code);   // a requested release still blocks
        await Release(req, 3, userB);
        Assert.True((await Attachments.OpenAsync(Admin.Id, Company.Id, req, false)).IsOk);                            // only after the second person approves a successfully re-scanned file

        var clean = await Upload(); await Enrol(clean, 2);
        Assert.True((await Attachments.OpenAsync(Admin.Id, Company.Id, clean, false)).IsOk);
    }
}
