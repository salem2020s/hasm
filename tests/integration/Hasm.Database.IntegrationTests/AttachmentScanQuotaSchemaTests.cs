using System.Text;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Npgsql;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using QL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentQuotaLimit;
using SC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScan;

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

    private Task Enrol(Guid id, short state, bool scanned = false, string? signature = null)
    {
        var quarantine = state is 3 or 4 ? state.ToString() : "NULL";
        var at = state == 1 ? "NULL" : "now()";
        var scanner = state is 2 or 3 ? "'clamd'" : "NULL";
        var sig = signature is null ? "NULL" : $"'{signature}'";
        return Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.QuarantineState}, {SC.ScannerName}, {SC.ScannedAtUtc}, {SC.Signature}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedAtUtc}) VALUES ('{id}', {state}, {quarantine}, {scanner}, {at}, {sig}, '{userA}', now(), now())");
    }

    private Task<short> State(Guid id) => Sql<short>($"SELECT {SC.State} FROM {SC.Table} WHERE {SC.AttachmentId} = '{id}'");
    private Task<bool> Blocked(Guid id) => Sql<bool>($"SELECT {SC.FnIsBlocked}('{id}')");

    private Task Move(Guid id, string set, long fromRevision) =>
        Sql($"UPDATE {SC.Table} SET {set}, {SC.Revision} = {fromRevision + 1}, {SC.UpdatedAtUtc} = now() WHERE {SC.AttachmentId} = '{id}'");

    private Task ToCleanState(Guid id, long rev) => Move(id, $"{SC.State} = 2, {SC.QuarantineState} = NULL, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now()", rev);
    private Task ToInfected(Guid id, long rev) => Move(id, $"{SC.State} = 3, {SC.QuarantineState} = 3, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Signature} = 'Eicar-Test'", rev);
    private Task ToUnavailable(Guid id, long rev) => Move(id, $"{SC.State} = 4, {SC.QuarantineState} = 4, {SC.ScannedAtUtc} = now()", rev);
    private Task RequestRelease(Guid id, long rev, Guid by, string reason = "false positive") => Move(id, $"{SC.State} = 5, {SC.ReleaseRequestedBy} = '{by}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = '{reason}'", rev);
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
    public async Task Scan_rows_start_only_as_pending_clean_infected_or_unavailable_and_unscanned_values_are_refused()
    {
        await Prepare();
        var id = await Upload();
        await RefusedAny(Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.QuarantineState}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedAtUtc}) VALUES ('{id}', 6, 3, '{userA}', now(), now())"));   // released directly
        await RefusedAny(Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedAtUtc}) VALUES ('{id}', 2, '{userA}', now(), now())"));                  // clean without a scan time and scanner
        await RefusedAny(Sql($"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedAtUtc}) VALUES ('{Guid.NewGuid()}', 1, '{userA}', now(), now())"));      // no such attachment
        await RefusedAny(Enrol(id, 3));                                                                                                                                                                  // infected without a signature
        await Enrol(id, 1);
        Assert.Equal((short)1, await State(id));
        await RefusedAny(Enrol(id, 1));                                                                                                                                                                  // one row per attachment
        await Refused(Sql($"DELETE FROM {SC.Table}"), "never removed");
        await Refused(Sql($"TRUNCATE {SC.Table}"), "never removed");
    }

    [PostgresFact]
    public async Task Scan_transitions_fail_closed_clean_and_released_are_final_and_an_infected_file_is_never_made_clean()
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

        var b = await Upload(); await Enrol(b, 3, signature: "Eicar-Test");
        Assert.True(await Blocked(b));
        await Refused(ToCleanState(b, 1), "not allowed");                                // infected -> clean is refused
        await Refused(ToUnavailable(b, 1), "not allowed");
        await Refused(Release(b, 1, userB), "not allowed");                              // infected -> released directly is refused
        await Refused(Move(b, $"{SC.State} = 5, {SC.ReleaseRequestedBy} = '{userA}', {SC.ReleaseRequestedAtUtc} = now(), {SC.ReleaseReason} = 'x', {SC.Signature} = NULL", 1), "keeps the recorded scan result");
        Assert.Equal((short)3, await State(b));
        Assert.True(await Blocked(b));

        var c = await Upload(); await Enrol(c, 4);                                       // scanner unavailable: quarantined, blocked, never "scanned"
        Assert.True(await Blocked(c));
        await Move(c, $"{SC.State} = 1, {SC.QuarantineState} = NULL, {SC.ScannedAtUtc} = NULL", 1);   // re-scan
        Assert.True(await Blocked(c));
        await ToUnavailable(c, 2);
        await ToCleanState(c, 3);                                                        // a later clean result releases an UNAVAILABLE (not infected) quarantine
        Assert.False(await Blocked(c));
    }

    [PostgresFact]
    public async Task Quarantine_release_is_a_two_person_workflow_bound_to_the_recorded_request_and_a_rejected_request_returns_to_quarantine()
    {
        await Prepare();
        var id = await Upload(); await Enrol(id, 3, signature: "Eicar-Test");
        await RefusedAny(RequestRelease(id, 1, userA, "  "));                           // a written reason is required
        await RequestRelease(id, 1, userA);
        Assert.Equal((short)5, await State(id));
        Assert.True(await Blocked(id));                                                  // a requested release still blocks
        await RefusedAny(Release(id, 2, userA));                                         // the requester can never release
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ReleaseReason} = 'other reason'", 2), "exactly the recorded request");
        await Refused(Move(id, $"{SC.State} = 6, {SC.ReleasedBy} = '{userB}', {SC.ReleasedAtUtc} = now(), {SC.ReleaseRequestedBy} = '{userB}'", 2), "exactly the recorded request");
        await Move(id, $"{SC.State} = 3, {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL", 2);   // rejected: back to quarantine
        Assert.True(await Blocked(id));
        await RequestRelease(id, 3, userA);
        await Release(id, 4, userB);                                                     // a different user
        Assert.Equal((short)6, await State(id));
        Assert.False(await Blocked(id));
        await Refused(Move(id, $"{SC.State} = 3, {SC.QuarantineState} = 3", 5), "never changes again");   // released is final
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SC.Table} WHERE {SC.ReleasedBy} IS DISTINCT FROM {SC.ReleaseRequestedBy}"));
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
            await Enrol(id, state, signature: state == 3 ? "Eicar-Test" : null);
            var r = await Attachments.OpenAsync(Admin.Id, Company.Id, id, true);
            Assert.False(r.IsOk, name);
            Assert.Equal("attachment_quarantined", r.Code);
        }

        var req = await Upload(); await Enrol(req, 3, signature: "Eicar-Test"); await RequestRelease(req, 1, userA);
        Assert.Equal("attachment_quarantined", (await Attachments.OpenAsync(Admin.Id, Company.Id, req, true)).Code);   // a requested release still blocks
        await Release(req, 2, userB);
        Assert.True((await Attachments.OpenAsync(Admin.Id, Company.Id, req, false)).IsOk);                            // only after the second person releases

        var clean = await Upload(); await Enrol(clean, 1); await ToCleanState(clean, 1);
        Assert.True((await Attachments.OpenAsync(Admin.Id, Company.Id, clean, false)).IsOk);
    }
}
