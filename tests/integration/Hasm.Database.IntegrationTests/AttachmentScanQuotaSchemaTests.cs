using System.Text;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.CompanyConfiguration;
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

    private int uploads;
    /// <summary>Every upload has its own bytes (and digest): a confirmed infected digest refuses identical re-uploads, which these tests would otherwise hit.</summary>
    private async Task<Guid> Upload() => Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "a.pdf", "application/pdf", [.. Pdf, .. Encoding.ASCII.GetBytes((++uploads).ToString())], false)).Id;

    /// <summary>An approved version inserted DIRECTLY (PostgreSQL accepts this only to LOWER the quota).</summary>
    private Task Limit(int version, long bytes = 1000, int warn = 80, int crit = 95, string reason = "needed") =>
        Sql($"INSERT INTO {QL.Table} ({QL.Id}, {QL.Version}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}, {QL.DecidedBy}, {QL.DecidedAtUtc}, {QL.DecisionReason}) VALUES ('{Guid.NewGuid()}', {version}, {bytes}, {warn}, {crit}, '{reason}', '{userA}', now(), 2, '{userA}', now(), 'lowered')");

    private async Task<Guid> Pending(long bytes = 1000, int warn = 80, int crit = 95, string reason = "needed", Guid? by = null)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {QL.Table} ({QL.Id}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}) VALUES ('{id}', {bytes}, {warn}, {crit}, '{reason}', '{by ?? userA}', now(), 1)");
        return id;
    }

    private Task Decide(Guid id, int status, Guid by, int? version, string reason = "agreed", string extra = "") =>
        Sql($"UPDATE {QL.Table} SET {QL.Status} = {status}, {QL.Version} = {(version is null ? "NULL" : version.ToString())}, {QL.DecidedBy} = '{by}', {QL.DecidedAtUtc} = now(), {QL.DecisionReason} = '{reason}'{extra} WHERE {QL.Id} = '{id}'");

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

    private Task Move(Guid id, string set, long fromRevision, Guid? actor = null) =>
        Sql($"UPDATE {SC.Table} SET {set}, {SC.Revision} = {fromRevision + 1}, {SC.UpdatedBy} = '{actor ?? userB}', {SC.UpdatedAtUtc} = now() WHERE {SC.AttachmentId} = '{id}'");

    private Task ToCleanState(Guid id, long rev) => Move(id, $"{SC.State} = 2, {SC.QuarantineState} = NULL, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now()", rev);
    private Task ToInfected(Guid id, long rev) => Move(id, $"{SC.State} = 3, {SC.QuarantineState} = 3, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Signature} = 'Eicar-Test', {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL, {SC.ReleasedBy} = NULL, {SC.ReleasedAtUtc} = NULL, {SC.ApprovalReason} = NULL", rev);
    private Task ToUnavailable(Guid id, long rev) => Move(id, $"{SC.State} = 4, {SC.QuarantineState} = 4, {SC.ScannedAtUtc} = now()", rev);
    /// <summary>A release request of an UNAVAILABLE file: it carries a fresh SUCCESSFUL re-scan (scanner name, newer time, no signature).</summary>
    private Task RequestRelease(Guid id, long rev, Guid by, string reason = "false positive") => Move(id, $"{SC.State} = 5, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{by}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = '{reason}'", rev, by);
    private Task Release(Guid id, long rev, Guid by) => Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{by}', {SC.ReleasedAtUtc} = now(), {SC.ApprovalReason} = 'checked the re-scan'", rev, by);

    // ---------------------------------------------------------------------------------------------------------------- stored limits

    [PostgresFact]
    public async Task Quota_increases_need_a_request_and_an_independent_approval_and_every_row_stays_append_only()
    {
        await Prepare();
        await Refused(Limit(1, 5000), "directly only to lower");                         // the first stored version is never inserted directly
        var p1 = await Pending(5000);
        await Refused(Decide(p1, 2, userA, 1), "requester");                              // the requester cannot approve
        await Refused(Decide(p1, 2, userB, 2), "next version");                           // versions are contiguous
        await Refused(Decide(p1, 2, userB, 1, extra: $", {QL.QuotaBytes} = 999999"), "exactly as requested");   // the decision cannot change the request
        await Decide(p1, 2, userB, 1);                                                    // approved by a different person
        var p2 = await Pending(9000);                                                     // an increase is again a request
        await Refused(Limit(2, 9000), "directly only to lower");                         // never directly
        await Decide(p2, 2, userB, 2);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {QL.Table} WHERE {QL.Status} = 2"));
        await Refused(Decide(p2, 2, userB, 3), "never changes again");                    // a decided row is final
        await Refused(Sql($"UPDATE {QL.Table} SET {QL.Reason} = 'x' WHERE {QL.Id} = '{p1}'"), "never changes again");
        await Refused(Sql($"DELETE FROM {QL.Table}"), "append-only");
        await Refused(Sql($"TRUNCATE {QL.Table}"), "append-only");
        await Limit(3, 500);                                                              // a cut below the latest approved version is a direct approved version
        await Refused(Limit(4, 600), "directly only to lower");                          // 600 is an increase over 500
        await Refused(Limit(4, 400, 90, 96), "directly only to lower");                  // a cut may not RAISE the alert thresholds (L7-4)
        await Limit(4, 400, 70, 90);                                                      // lower thresholds are fine
        await Refused(Decide(await Pending(8000), 2, userB, 5, extra: $", {QL.WarnPercent} = 50"), "exactly as requested");   // the approver cannot change the requested thresholds (L7-3)
        await Refused(Decide(await Pending(8000), 2, userB, 5, extra: $", {QL.CriticalPercent} = 99"), "exactly as requested");
        await RefusedAny(Sql($"INSERT INTO {QL.Table} ({QL.Id}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}) VALUES ('{Guid.NewGuid()}', 100, 80, 95, 'x', '{userA}', now() + interval '1 day', 1)"));   // L7-6: no far-future request
        var late = await Pending(8000);
        await Refused(Sql($"UPDATE {QL.Table} SET {QL.Status} = 3, {QL.DecidedBy} = '{userB}', {QL.DecidedAtUtc} = now() + interval '1 day', {QL.DecisionReason} = 'x' WHERE {QL.Id} = '{late}'"), "decision time");
        await Refused(Sql($"UPDATE {QL.Table} SET {QL.Status} = 3, {QL.DecidedBy} = '{userB}', {QL.DecidedAtUtc} = now() - interval '1 day', {QL.DecisionReason} = 'x' WHERE {QL.Id} = '{late}'"), "decision time");   // not before the request
        await Decide(late, 3, userB, null, "not needed");
        var p3 = await Pending(7000);
        await Decide(p3, 3, userA, null, "not needed");                                   // a rejection keeps the row, never a version
        await Refused(Decide(p3, 2, userB, 5), "never changes again");
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {QL.Table} WHERE {QL.Status} = 3 AND {QL.Version} IS NULL"));
        // shape and validation (the CHECKs): a pending row has no version or decision, an approved one has both and a written reason, values are valid, times finite
        await RefusedAny(Sql($"INSERT INTO {QL.Table} ({QL.Id}, {QL.Version}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}) VALUES ('{Guid.NewGuid()}', 9, 100, 80, 95, 'x', '{userA}', now(), 1)"));
        await RefusedAny(Pending(0));                                                     // quota must be positive
        await RefusedAny(Pending(100, 95, 95));                                           // critical must exceed warn
        await RefusedAny(Pending(100, 0, 95));
        await RefusedAny(Pending(100, 80, 101));
        await RefusedAny(Pending(reason: "   "));                                         // a reason is required
        var p4 = await Pending(8000);
        await RefusedAny(Decide(p4, 2, userB, 5, reason: " "));                           // an approval needs its own written reason
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {QL.Table} WHERE {QL.Status} = 1"));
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
        // H1: a LATER, strictly newer scan that finds a signature moves a clean file to infected (it must not stay served); an older or equal scan time is refused
        await RefusedAny(Move(a, $"{SC.State} = 3, {SC.QuarantineState} = 3, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now()", 2));   // no signature
        await RefusedAny(Move(a, $"{SC.State} = 4, {SC.QuarantineState} = 4, {SC.ScannedAtUtc} = now()", 2));                                // clean never goes back to unavailable or pending
        // M-1: an infection report is recordable whatever its scan time (here OLDER than the clean result): recording an infection is the fail-closed direction
        await Move(a, $"{SC.State} = 3, {SC.QuarantineState} = 3, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now() - interval '1 day', {SC.Signature} = 'Eicar-Test'", 2);
        Assert.True(await Blocked(a));
        await Refused(ToCleanState(a, 3), "never changes again");                        // infected is final
        await Refused(Move(a, $"{SC.ReleaseReason} = 'x'", 3), "never changes again");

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
        await RefusedAny(RequestRelease(id, 2, userA, "\t\n"));                          // L-1: a tab or newline is not a written reason
        await RefusedAny(RequestRelease(id, 2, userA, "\u00A0 \u00A0"));                  // nor a no-break space
        await RequestRelease(id, 2, userA);                                              // revision 3: successful re-scan + request by A
        Assert.Equal((short)5, await State(id));
        Assert.True(await Blocked(id));                                                  // a requested release still blocks
        await RefusedAny(Release(id, 3, userA));                                         // the requester can never approve
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ReleaseReason} = 'other reason'", 3), "exactly the recorded request");
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{userB}'", 3), "exactly the recorded request");
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ScannedAtUtc} = now()", 3), "exactly the recorded request");   // the approver cannot swap the re-scan result
        // L1, L2, L3: the named people are the acting users, the scanner cannot change, the approver gives his own reason, scan times are finite
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ApprovalReason} = 'ok'", 3, userA), "acting user");               // approver named is not the actor
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ApprovalReason} = 'ok', {SC.ScannerName} = 'other'", 3), "exactly the recorded request");   // scanner name immutable
        await RefusedAny(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now()", 3));                                                                 // an approval needs its own reason
        await Refused(Move(id, $"{SC.State} = 4, {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL, {SC.ScannerName} = 'swapped'", 3), "rejecting");   // rejection cannot swap the scanner either
        await Move(id, $"{SC.State} = 4, {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL", 3);   // rejected (revision 4): back to quarantine, scan result kept
        Assert.Equal((short)4, await State(id));
        Assert.True(await Blocked(id));
        await Refused(Move(id, $"{SC.State} = 5, {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'again'", 4), "newer");   // a new request needs a NEWER successful re-scan
        await RequestRelease(id, 4, userA, "second try");                                // revision 5 (fresh re-scan)
        await Release(id, 5, userB);                                                     // revision 6, a different user
        Assert.Equal((short)6, await State(id));
        Assert.False(await Blocked(id));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SC.Table} WHERE {SC.ReleasedBy} IS DISTINCT FROM {SC.ReleaseRequestedBy}"));

        // M2: the history keeps every step, including the REJECTED request (who, why, when), which the current row no longer carries; nothing is ever deleted
        Assert.Equal(6L, await Sql<long>($"SELECT count(*) FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}'"));
        Assert.Equal($"{userA}|false positive|5|4", await Sql<string>($"SELECT {EV.ReleaseRequestedBy}::text || '|' || {EV.ReleaseReason} || '|' || {EV.FromState}::text || '|' || {EV.ToState}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 4"));   // rejection 5 -> 4
        Assert.Equal($"{userA}|{userB}", await Sql<string>($"SELECT {EV.ReleaseRequestedBy}::text || '|' || {EV.ReleasedBy}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 6"));
        Assert.Equal($"{userB}", await Sql<string>($"SELECT {EV.ActorId}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 4"));
        Assert.Equal("checked the re-scan", await Sql<string>($"SELECT {EV.ApprovalReason} FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 6"));

        // H1: a released file that a LATER scan finds infected is blocked again and final; the release columns are cleared, the release event stays
        await ToInfected(id, 6);
        Assert.Equal((short)3, await State(id));
        Assert.True(await Blocked(id));
        Assert.Equal((short)3, await Sql<short>($"SELECT {SC.State} FROM {SC.Table} WHERE {SC.AttachmentId} = '{id}' AND {SC.ReleasedBy} IS NULL AND {SC.ApprovalReason} IS NULL"));
        Assert.Equal(7L, await Sql<long>($"SELECT count(*) FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}'"));
        Assert.Equal($"{userB}", await Sql<string>($"SELECT {EV.ReleasedBy}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{id}' AND {EV.Revision} = 6"));
        await Refused(Release(id, 7, userB), "never changes again");
        await Refused(RequestRelease(id, 7, userA), "never changes again");

        // L4: an infinite scan time would wedge the file (no later result could be newer): refused
        var w = await Upload(); await Enrol(w, 4);
        await RefusedAny(Move(w, $"{SC.State} = 4, {SC.QuarantineState} = 4, {SC.ScannedAtUtc} = 'infinity'", 2));
        await RefusedAny(Move(w, $"{SC.State} = 5, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{userB}', {SC.ReleaseRequestedAtUtc} = 'infinity', {SC.ReleaseReason} = 'x'", 2));
        // L1: a request names the acting user
        await Refused(Move(w, $"{SC.State} = 5, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x'", 2), "acting user");
    }

    [PostgresFact]
    public async Task A_clean_result_cannot_lie_far_in_the_future_and_a_later_infection_is_recordable_even_after_a_slightly_future_clean_time_and_audit_times_are_finite()
    {
        await Prepare();
        var far = await Upload(); await Insert(far, 1);
        await Refused(Move(far, $"{SC.State} = 2, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now() + interval '1 day'", 1), "future");              // M-1: a far-future clean time (clock fault) is refused
        await Refused(Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.ScannerName}, {SC.ScannedAtUtc}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES ('{await Upload()}', 2, 'clamd', now() + interval '1 day', '{userA}', now(), '{userA}', now())"), "future");
        // a clean time inside the allowed skew is accepted, and a LATER infection report (older time) must still be recordable and block the file
        await Move(far, $"{SC.State} = 2, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now() + interval '4 minutes'", 1);
        Assert.False(await Blocked(far));
        await Move(far, $"{SC.State} = 3, {SC.QuarantineState} = 3, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Signature} = 'Eicar-Test'", 2);
        Assert.True(await Blocked(far));
        // L-1: whitespace-only text (tab, newline, no-break space) is neither a quota reason nor a scanner name
        await RefusedAny(Sql($"INSERT INTO {QL.Table} ({QL.Id}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}) VALUES ('{Guid.NewGuid()}', 1000, 80, 95, E'\\t\\u00A0\\n', '{userA}', now(), 1)"));
        var w = await Upload(); await Insert(w, 1);
        await RefusedAny(Move(w, $"{SC.State} = 2, {SC.ScannerName} = E'\\t', {SC.ScannedAtUtc} = now()", 1));
        // L-2: audit times must be finite
        await RefusedAny(Sql($"INSERT INTO {QL.Table} ({QL.Id}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}) VALUES ('{Guid.NewGuid()}', 1000, 80, 95, 'ok', '{userA}', 'infinity', 1)"));
        await RefusedAny(Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES ('{await Upload()}', 1, '{userA}', 'infinity', '{userA}', now())"));
        await RefusedAny(Sql($"UPDATE {SC.Table} SET {SC.State} = 2, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Revision} = 2, {SC.UpdatedBy} = '{userB}', {SC.UpdatedAtUtc} = '-infinity' WHERE {SC.AttachmentId} = '{w}'"));
    }

    [PostgresFact]
    public async Task A_repeated_clean_result_is_recorded_in_the_history_and_changes_nothing_else()
    {
        await Prepare();
        var a = await Upload(); await Enrol(a, 2);                                       // revision 2: events pending, clean
        await Move(a, $"{SC.State} = 2, {SC.ScannerName} = 'clamd2', {SC.ScannedAtUtc} = now()", 2);   // revision 3: the same file scanned clean AGAIN
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {EV.Table} WHERE {EV.AttachmentId} = '{a}'"));
        Assert.Equal("2|2|clamd2", await Sql<string>($"SELECT {EV.FromState}::text || '|' || {EV.ToState}::text || '|' || {EV.ScannerName} FROM {EV.Table} WHERE {EV.AttachmentId} = '{a}' AND {EV.Revision} = 3"));
        await Refused(Move(a, $"{SC.State} = 2, {SC.ScannerName} = 'clamd3', {SC.ScannedAtUtc} = now() - interval '1 day'", 3), "newer");                  // an older result is not a repeat
        await Refused(Move(a, $"{SC.State} = 2, {SC.ScannerName} = 'clamd3', {SC.ScannedAtUtc} = now(), {SC.ReleaseReason} = 'x'", 3), "only the scanner");   // nothing but scanner and time may change
        // a repeated result of a released file likewise
        var b = await Upload(); await Enrol(b, 4); await RequestRelease(b, 2, userA); await Release(b, 3, userB);   // revision 4, released
        await Move(b, $"{SC.State} = 6, {SC.ScannerName} = 'clamd2', {SC.ScannedAtUtc} = now()", 4);
        Assert.Equal((short)6, await State(b));
        Assert.False(await Blocked(b));
        Assert.Equal(5L, await Sql<long>($"SELECT count(*) FROM {EV.Table} WHERE {EV.AttachmentId} = '{b}' AND {EV.Revision} >= 1 AND {EV.Revision} <= 5"));
        await Refused(Move(b, $"{SC.State} = 6, {SC.ScannerName} = 'clamd3', {SC.ScannedAtUtc} = now(), {SC.ReleasedBy} = '{userA}'", 5), "only the scanner");
    }

    [PostgresFact]
    public async Task An_infection_found_while_a_release_is_requested_ends_final_infected_and_the_release_can_never_be_approved()
    {
        await Prepare();
        var w = await Upload(); await Enrol(w, 4);
        await RequestRelease(w, 2, userA);                                               // revision 3: successful re-scan + request by A
        Assert.Equal((short)5, await State(w));
        await ToInfected(w, 3);                                                          // revision 4: a later scan finds a signature while the request is pending (5 -> 3, any time)
        Assert.Equal((short)3, await State(w));
        Assert.True(await Blocked(w));
        await Refused(Release(w, 4, userB), "never changes again");                      // the second person can no longer approve anything
        await Refused(RequestRelease(w, 4, userA), "never changes again");
        // the history keeps the request AND the infection verdict
        Assert.Equal($"5|3|{userA}", await Sql<string>($"SELECT {EV.FromState}::text || '|' || {EV.ToState}::text || '|' || {EV.ReleaseRequestedBy}::text FROM {EV.Table} WHERE {EV.AttachmentId} = '{w}' AND {EV.Revision} = 4"));
        Assert.Equal("Eicar-Test", await Sql<string>($"SELECT {EV.Signature} FROM {EV.Table} WHERE {EV.AttachmentId} = '{w}' AND {EV.Revision} = 4"));
        // a rejection back to unavailable still cannot swap the scan result
        var x = await Upload(); await Enrol(x, 4); await RequestRelease(x, 2, userA);
        await Refused(Move(x, $"{SC.State} = 4, {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL, {SC.ScannerName} = 'other'", 3), "rejecting");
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
        await Sql($"ALTER TABLE {QL.Table} DISABLE TRIGGER USER");
        await Limit(1);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Limit(1));
        Assert.Equal("23505", ex.SqlState);
    }

    // ---------------------------------------------------------------------------------------------------------------- download gate of the service

    [PostgresFact]
    public async Task A_quarantined_attachment_is_never_served_and_an_unenrolled_one_uploaded_with_scanning_off_is_served_only_as_not_scanned()
    {
        await Prepare();
        var plain = await Upload();                                                      // never enrolled, uploaded with scanning off (owner decision option A): served, explicitly NOT scanned, nothing written
        var served = Ok(await Attachments.OpenAsync(Admin.Id, Company.Id, plain, false));
        Assert.True(served.Unscanned);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SC.Table} WHERE {SC.AttachmentId} = '{plain}'"));   // no scan row: never labelled clean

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
        await ToInfected(clean, 2);                                                                                      // H1: a later scan finds it infected: served no more
        Assert.Equal("attachment_quarantined", (await Attachments.OpenAsync(Admin.Id, Company.Id, clean, false)).Code);
        await ToInfected(req, 4);
        Assert.Equal("attachment_quarantined", (await Attachments.OpenAsync(Admin.Id, Company.Id, req, false)).Code);   // also a RELEASED file that a later scan finds infected
    }

    [PostgresFact]
    public async Task A_confirmed_infected_digest_refuses_identical_uploads_even_with_the_scanner_off()
    {
        await Prepare();
        var id = await Upload();
        byte[] bytes = [.. Pdf, .. Encoding.ASCII.GetBytes("1")];                                                          // the exact content of the first upload
        Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "again.pdf", "application/pdf", bytes, false));   // not infected yet: stored
        await Enrol(id, 3);
        var before = await Sql<long>($"SELECT count(*) FROM {AT.Table}");
        Fails(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "third.pdf", "application/pdf", bytes, false), ConfigStatus.Conflict, "malware_detected");
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {AT.Table}"));
        var again = await Sql<Guid>($"SELECT {AT.Id} FROM {AT.Table} WHERE {AT.FileName} = 'again.pdf'");
        Assert.Equal("attachment_quarantined", (await Attachments.OpenAsync(Admin.Id, Company.Id, again, false)).Code);   // the identical, unscanned copy is not served with scanning off either
        Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "other.pdf", "application/pdf", [.. Pdf, .. Encoding.ASCII.GetBytes("different")], false));   // other content is unaffected
    }

    [PostgresFact]
    public async Task Re_enrolment_after_a_restore_blocks_every_attachment_without_scan_evidence_and_keeps_existing_states()
    {
        await Prepare();
        var plain = await Upload(); var clean = await Upload(); var infected = await Upload();
        await Enrol(clean, 2); await Enrol(infected, 3);
        Assert.True(Ok(await Attachments.OpenAsync(Admin.Id, Company.Id, plain, false)).Unscanned);                      // before: uploaded with scanning off and unenrolled, served as NOT scanned (option A)
        Assert.Equal(1, await Attachments.ReenrolAfterRestoreAsync(Admin.Id, Company.Id, CancellationToken.None));
        Assert.Equal("attachment_quarantined", (await Attachments.OpenAsync(Admin.Id, Company.Id, plain, false)).Code);   // pending until re-scanned
        Assert.True((await Attachments.OpenAsync(Admin.Id, Company.Id, clean, false)).IsOk);                            // existing states are kept
        Assert.Equal((short)3, await State(infected));
        Assert.Equal(0, await Attachments.ReenrolAfterRestoreAsync(Admin.Id, Company.Id, CancellationToken.None));       // idempotent
    }
}
