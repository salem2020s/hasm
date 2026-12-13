using System.Globalization;
using System.Security.Cryptography;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Npgsql;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using QL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentQuotaLimit;
using SC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScan;

namespace Hasm.Infrastructure.Attachments;

/// <summary>Result of an explicit re-scan: the scan state after it (1 pending ... 6 released, see migration 0072) and what happened.</summary>
public sealed record RescanOutcome(short State, string Result);

/// <summary>A stored quota limit row (migration 0072): a pending request, an approved version or a rejection.</summary>
public sealed record QuotaLimitView(Guid Id, int? Version, long QuotaBytes, int WarnPercent, int CriticalPercent, string Reason, Guid RequestedBy, DateTime RequestedAtUtc, short Status, Guid? DecidedBy, DateTime? DecidedAtUtc, string? DecisionReason);

/// <summary>
/// Scan workflow of existing attachments and the stored quota limits (Phase 3.12 remainder, owner security direction 2026-12-11; migration 0072 enforces the state machines, this service supplies the actor from the
/// authenticated session, the time from the server clock and the scan result from a scan it performed itself in the same transaction as the transition).
/// </summary>
public sealed partial class AttachmentService
{
    private const string ScanRefusedByDatabase = "scan_state_refused";

    private string ScannerLabel => options.Scanner.Mode.ToString().ToLowerInvariant();

    private async Task<short?> ScanStateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {SC.State} FROM {SC.Table} WHERE {SC.AttachmentId} = @id", conn);
        q.Parameters.AddWithValue("id", id);
        return await q.ExecuteScalarAsync(ct) is short s ? s : null;
    }

    /// <summary>The bytes of an attachment, decrypted and verified against the stored digest; null with a stable code when they cannot be read safely.</summary>
    private async Task<(byte[]? Plain, string? Code)> ReadVerifiedAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        (AttachmentView View, string StorageName, string? KeyId) row;
        await using (var conn = await resolver.OpenAsync(companyId, ct))
            row = (await Load(conn, null, $"{AT.Id} = @id", c => c.Parameters.AddWithValue("id", id), false, ct)).SingleOrDefault();
        if (row.View is null || row.View.IsRemoved) return (null, "attachment_not_found");
        byte[]? raw;
        try { raw = store.Read(companyId, row.StorageName); }
        catch (IOException) { return (null, "file_unavailable"); }
        if (raw is null) return (null, "file_missing");
        byte[] plain;
        try { plain = row.View.IsSensitive ? encryptor.Decrypt(raw, Context(companyId, id)) : raw; }
        catch (EncryptionUnavailableException ex) { return (null, ex.Code); }
        catch (CryptographicException) { return (null, "decryption_failed"); }
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(plain)), row.View.Sha256, StringComparison.Ordinal)) return (null, "hash_mismatch");
        return (plain, null);
    }

    private async Task<ScanResult> RunScannerAsync(byte[] plain, CancellationToken ct) =>
        scanner is null ? new ScanResult(ScanVerdict.Unavailable, "scanner_not_configured") : await scanner.ScanAsync(plain, ct);

    private static string? Signature(ScanResult r) => r.Verdict == ScanVerdict.Infected ? AttachmentGuardParsing.SafeSignature(r.Detail) : null;

    private async Task<int> ExecAsync(CompanyAuditedWork work, string sql, Action<NpgsqlParameterCollection> bind, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, work.Connection, work.Transaction);
        bind(cmd.Parameters);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>The decision of the download gate: a refusal, or permission to serve; <see cref="Unscanned"/> marks a file served WITHOUT a scan (option A), which must still have no scan row at the hand-out.</summary>
    private sealed record DownloadGate(ConfigResult<AttachmentContent>? Refusal, bool Unscanned)
    {
        public static readonly DownloadGate Scanned = new(null, false);
        public static DownloadGate Refuse(string code) => new(ConfigResult<AttachmentContent>.Fail(ConfigStatus.Conflict, code), false);
    }

    /// <summary>
    /// Download gate for rows WITHOUT positive scan evidence.
    /// <para>Scanning ENABLED (owner decision Q3): an attachment that has no scan row, or a pending one, is scanned NOW and is served only after a successful (clean) result, which is recorded. An infected result is recorded (final)
    /// and the file is refused; an unavailable scanner refuses the download (<c>scan_unavailable</c>) and changes nothing.</para>
    /// <para>Scanning switched OFF (owner decision option A of 2026-12-13, customer-managed protection model, <c>docs/ATTACHMENT-SCANNING-CUSTOMER-MODEL.md</c>): an attachment WITHOUT any scan row is served, explicitly as NOT
    /// scanned (nothing is written, nothing is labelled clean), only when it was stored under the scan policy (its upload audit event records <c>scan=off</c> or <c>scan=clean</c>) and its content digest is not confirmed infected.
    /// A LEGACY attachment (stored before the scan policy existed: its upload audit event has no <c>scan=</c> field, or there is none) stays refused (owner decision A-1 Q3=B), and every scan row that is not clean or released
    /// (pending, infected, unavailable, release requested) stays refused (<c>attachment_quarantined</c>) whatever the mode.</para>
    /// </summary>
    private async Task<DownloadGate> DownloadGateAsync(Guid actor, Guid companyId, AttachmentView view, byte[] plain, CancellationToken ct)
    {
        var id = view.Id;
        // review L-3: content whose exact digest is confirmed infected in this company (a scan row in state 3 of any attachment with the same sha256) is refused in EVERY mode and state, before any scan: a copy
        // that was never scanned, scanned clean earlier or released is the same bytes. Nothing is written for the copy.
        if (await IsKnownInfectedAsync(companyId, view.Sha256, ct)) return DownloadGate.Refuse("attachment_quarantined");
        var state = await ScanStateAsync(companyId, id, ct);
        if (state is 2 or 6) return DownloadGate.Scanned;
        if (!options.Scanner.Enabled)
        {
            // option A: never a scan row (a pending, infected, unavailable or release-requested row is final here) and stored under the scan policy
            if (state is null && await StoredUnderScanPolicyAsync(companyId, id, ct)) return new DownloadGate(null, true);
            return DownloadGate.Refuse("attachment_quarantined");
        }
        if (state is not (null or 1)) return DownloadGate.Refuse("attachment_quarantined");
        var result = await RunScannerAsync(plain, ct);
        if (result.Verdict == ScanVerdict.Unavailable) return DownloadGate.Refuse("scan_unavailable");
        var now = Now;
        await transactions.ExecuteAsync(companyId, async work =>
        {
            if (result.Verdict == ScanVerdict.Clean)
            {
                var n = await ExecAsync(work, $"UPDATE {SC.Table} SET {SC.State} = 2, {SC.ScannerName} = @n, {SC.ScannedAtUtc} = @t, {SC.Revision} = {SC.Revision} + 1, {SC.UpdatedBy} = @u, {SC.UpdatedAtUtc} = @t WHERE {SC.AttachmentId} = @id AND {SC.State} = 1",
                    p => { p.AddWithValue("n", ScannerLabel); p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct);
                if (n == 0)
                    await ExecAsync(work, $"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.ScannerName}, {SC.ScannedAtUtc}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES (@id, 2, @n, @t, @u, @t, @u, @t) ON CONFLICT ({SC.AttachmentId}) DO NOTHING",
                        p => { p.AddWithValue("n", ScannerLabel); p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct);
            }
            else
            {
                await ExecAsync(work, $"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES (@id, 1, @u, @t, @u, @t) ON CONFLICT ({SC.AttachmentId}) DO NOTHING",
                    p => { p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct);
                await ExecAsync(work, InfectedUpdateSql, p => BindInfected(p, id, actor, now, result), ct);
            }
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.ScanRecorded, ActorUserId: actor, SubjectId: id, Detail: $"attachment scanned before download result={(result.Verdict == ScanVerdict.Clean ? "clean" : "infected")} scanner={ScannerLabel}"), ct);
            return true;
        }, ct);
        return result.Verdict == ScanVerdict.Clean ? DownloadGate.Scanned : DownloadGate.Refuse("attachment_quarantined");
    }

    /// <summary>
    /// The detail of the upload audit event (1600). It ENDS with <c>scan=&lt;tag&gt;</c>: <c>off</c> (scanning switched off) or <c>clean</c> (scanned clean at upload); a refused upload never creates a row. The download gate of
    /// option A depends on this suffix (<see cref="ScanPolicyDetailSuffixes"/>); an upload event of the code before the scan policy (legacy) has no <c>scan=</c> field. Persisted text: never reorder or rename.
    /// </summary>
    internal static string UploadAuditDetail(string kind, Guid record, int size, string digest, bool sensitive, string scanTag) =>
        $"attachment uploaded kind={kind} record={record:N} size={size} sha256={digest} sensitive={sensitive} scan={scanTag}";

    /// <summary>The upload audit suffixes that mark an attachment stored under the scan policy (matched by <see cref="IsStoredUnderScanPolicy"/>).</summary>
    internal static readonly string[] ScanPolicyDetailSuffixes = [" scan=off", " scan=clean"];

    /// <summary>The matching rule of the download gate: true when an upload audit detail records the scan policy (<c>off</c> or <c>clean</c>); false for a legacy detail or any other text.</summary>
    internal static bool IsStoredUnderScanPolicy(string? uploadDetail) =>
        uploadDetail is not null && uploadDetail.StartsWith("attachment uploaded ", StringComparison.Ordinal) && ScanPolicyDetailSuffixes.Any(x => uploadDetail.EndsWith(x, StringComparison.Ordinal));

    /// <summary>The process-wide memo of <see cref="StoredUnderScanPolicyAsync"/> (positive AND negative answers, review M-1 of the option-A review).</summary>
    internal static readonly ScanPolicyEvidenceMemo ScanPolicyMemo = new(50_000);

    /// <summary>
    /// True when the attachment was stored under the scan policy: its ONE upload audit event (1600, written only by <c>UploadAsync</c>, in the SAME transaction as the attachment row, for a newly generated id, into the
    /// append-only company audit stream) ends with <c>scan=off</c> or <c>scan=clean</c>. The gate reads the event text only; it does NOT verify the audit chain or its MAC at read time, so the evidence is exactly as
    /// trustworthy as the company database (the same trust domain as the scan table). The answer is immutable for an existing attachment (its upload event never changes and a legacy row can never gain one, because 1600
    /// is written only together with a NEW row), so positive and negative answers are both memoised per company and attachment (bounded). Limit: the audit table has no index on the subject (adding one needs a migration,
    /// V-58), so every lookup that is not memoised reads the company's whole audit stream.
    /// </summary>
    private async Task<bool> StoredUnderScanPolicyAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        if (ScanPolicyMemo.TryGet(companyId, id, out var known)) return known;
        var au = CompanySchema.BusinessAudit.Table;
        await using var conn = await resolver.OpenAsync(companyId, ct);
        // the details are read and matched in C# (the same rule the unit tests check); an attachment has exactly ONE upload event, anything else (none, several) is not evidence
        await using var q = new NpgsqlCommand($"SELECT {CompanySchema.BusinessAudit.Detail} FROM {au} WHERE {CompanySchema.BusinessAudit.EventType} = {AttachmentAuditEvents.Uploaded} AND {CompanySchema.BusinessAudit.SubjectId} = @id LIMIT 2", conn);
        q.Parameters.AddWithValue("id", id);
        var details = new List<string?>();
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) details.Add(r.IsDBNull(0) ? null : r.GetString(0));
        var found = details.Count == 1 && IsStoredUnderScanPolicy(details[0]);
        ScanPolicyMemo.Set(companyId, id, found);
        return found;
    }

    private string InfectedUpdateSql =>
        $"UPDATE {SC.Table} SET {SC.State} = 3, {SC.QuarantineState} = 3, {SC.ScannerName} = @n, {SC.ScannedAtUtc} = @t, {SC.Signature} = @sig, {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL, " +
        $"{SC.ReleasedBy} = NULL, {SC.ReleasedAtUtc} = NULL, {SC.ApprovalReason} = NULL, {SC.Revision} = {SC.Revision} + 1, {SC.UpdatedBy} = @u, {SC.UpdatedAtUtc} = @t WHERE {SC.AttachmentId} = @id AND {SC.State} <> 3";

    private void BindInfected(NpgsqlParameterCollection p, Guid id, Guid actor, DateTime now, ScanResult result)
    {
        p.AddWithValue("n", ScannerLabel); p.AddWithValue("t", now); p.AddWithValue("sig", Signature(result) ?? "unnamed"); p.AddWithValue("u", actor); p.AddWithValue("id", id);
    }

    /// <summary>
    /// Explicit re-scan of ONE attachment by an administrator. Every result is recorded by the append-only scan history of the database (repeated clean results too). A clean result of an UNAVAILABLE file is recorded together with a
    /// release REQUEST by the acting user (the approval must come from a different person, <see cref="ApproveReleaseAsync"/>); an infected result is final; an unavailable scanner changes nothing but a file already in the unavailable
    /// state (the repeated unavailable result is recorded).
    /// </summary>
    public async Task<ConfigResult<RescanOutcome>> RescanAsync(Guid actor, Guid companyId, Guid id, CancellationToken ct = default)
    {
        if (!options.Scanner.Enabled) return ConfigResult<RescanOutcome>.Fail(ConfigStatus.Conflict, "scanner_not_enabled");
        var (plain, code) = await ReadVerifiedAsync(companyId, id, ct);
        if (plain is null) return ConfigResult<RescanOutcome>.Fail(code == "attachment_not_found" ? ConfigStatus.NotFound : ConfigStatus.Conflict, code!);
        var result = await RunScannerAsync(plain, ct);
        var outcome = await transactions.ExecuteAsync(companyId, async work =>
        {
            short? state; DateTime? scannedAt;
            await using (var q = new NpgsqlCommand($"SELECT {SC.State}, {SC.ScannedAtUtc} FROM {SC.Table} WHERE {SC.AttachmentId} = @id FOR UPDATE", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("id", id);
                await using var r = await q.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct)) { state = r.GetInt16(0); scannedAt = r.IsDBNull(1) ? null : r.GetFieldValue<DateTime>(1); } else { state = null; scannedAt = null; }
            }
            var verdict = result.Verdict.ToString().ToLowerInvariant();
            if (state is 3 || (state is 5 && result.Verdict != ScanVerdict.Infected))
            {   // nothing changes (a final infected file, or a pending release request and a result that is not an infection); the verdict is still audited
                await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.ScanRecorded, ActorUserId: actor, SubjectId: id, Detail: $"attachment re-scan not recorded state={state} result={verdict}"), ct);
                return state is 3 ? new RescanOutcome(3, "already_infected") : new RescanOutcome(5, "release_request_pending");
            }
            if (state is null && result.Verdict == ScanVerdict.Unavailable)
            {   // an unavailable scanner never enrols a served legacy file as pending (nothing is claimed, nothing is blocked)
                await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.ScanRecorded, ActorUserId: actor, SubjectId: id, Detail: $"attachment re-scan unavailable, no scan row created result={verdict}"), ct);
                return new RescanOutcome(0, verdict);
            }
            var now = Now; if (scannedAt is { } old && now <= old) now = old.AddTicks(10);   // a later result is strictly newer than the recorded one
            var label = verdict;
            if (state is null)   // an infected or clean verdict enrols the row first (pending), then the transition below records the result
                await ExecAsync(work, $"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES (@id, 1, @u, @t, @u, @t)", p => { p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct);
            var from = state ?? 1;
            short to;
            if (result.Verdict == ScanVerdict.Infected)
            {
                await ExecAsync(work, InfectedUpdateSql, p => BindInfected(p, id, actor, now, result), ct); to = 3;
            }
            else if (result.Verdict == ScanVerdict.Clean)
            {
                if (from == 4)
                {   // a successful re-scan of an unavailable file: recorded WITH the release request of the acting user; the approval is another person's
                    await ExecAsync(work, $"UPDATE {SC.Table} SET {SC.State} = 5, {SC.ScannerName} = @n, {SC.ScannedAtUtc} = @t, {SC.ReleaseRequestedBy} = @u, {SC.ReleaseRequestedAtUtc} = @t, {SC.ReleaseReason} = 'successful re-scan', {SC.Revision} = {SC.Revision} + 1, {SC.UpdatedBy} = @u, {SC.UpdatedAtUtc} = @t WHERE {SC.AttachmentId} = @id AND {SC.State} = 4",
                        p => { p.AddWithValue("n", ScannerLabel); p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct); to = 5;
                }
                else
                {   // pending, clean or released: the clean result is recorded (1 -> 2, 2 -> 2, 6 -> 6)
                    await ExecAsync(work, $"UPDATE {SC.Table} SET {SC.State} = {(from == 6 ? 6 : 2)}, {SC.ScannerName} = @n, {SC.ScannedAtUtc} = @t, {SC.Revision} = {SC.Revision} + 1, {SC.UpdatedBy} = @u, {SC.UpdatedAtUtc} = @t WHERE {SC.AttachmentId} = @id",
                        p => { p.AddWithValue("n", ScannerLabel); p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct); to = (short)(from == 6 ? 6 : 2);
                }
            }
            else
            {   // unavailable: only an already unavailable file records the repeated result; a pending or clean file is left as it is (nothing is claimed)
                if (from == 4)
                {
                    await ExecAsync(work, $"UPDATE {SC.Table} SET {SC.ScannedAtUtc} = @t, {SC.Revision} = {SC.Revision} + 1, {SC.UpdatedBy} = @u, {SC.UpdatedAtUtc} = @t WHERE {SC.AttachmentId} = @id AND {SC.State} = 4",
                        p => { p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct);
                }
                else if (from == 1 && state is not null)
                {
                    // an existing pending row stays pending; the failed attempt is only audited below
                }
                to = (short)from;
            }
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.ScanRecorded, ActorUserId: actor, SubjectId: id, Detail: $"attachment re-scanned from={from} to={to} result={label} scanner={ScannerLabel}"), ct);
            return new RescanOutcome(to, label);
        }, ct);
        return ConfigResult<RescanOutcome>.Ok(outcome);
    }

    /// <summary>Approval of a release request (state 5 to 6) by the acting user, who must differ from the requester (PostgreSQL refuses otherwise), with the approver's own written reason.</summary>
    public async Task<ConfigResult<RescanOutcome>> ApproveReleaseAsync(Guid actor, Guid companyId, Guid id, string? reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) return ConfigResult<RescanOutcome>.Invalid([new FieldError("reason", "required")]);
        return await DecideReleaseAsync(actor, companyId, id, approve: true, reason!.Trim(), ct);
    }

    /// <summary>Rejection of a release request (state 5 back to 4); the scan result is kept and a new request needs a newer successful re-scan.</summary>
    public Task<ConfigResult<RescanOutcome>> RejectReleaseAsync(Guid actor, Guid companyId, Guid id, CancellationToken ct = default) => DecideReleaseAsync(actor, companyId, id, approve: false, null, ct);

    private async Task<ConfigResult<RescanOutcome>> DecideReleaseAsync(Guid actor, Guid companyId, Guid id, bool approve, string? reason, CancellationToken ct)
    {
        try
        {
            var n = await transactions.ExecuteAsync(companyId, async work =>
            {
                var now = Now;
                var sql = approve
                    ? $"UPDATE {SC.Table} SET {SC.State} = 6, {SC.ReleasedBy} = @u, {SC.ReleasedAtUtc} = @t, {SC.ApprovalReason} = @why, {SC.Revision} = {SC.Revision} + 1, {SC.UpdatedBy} = @u, {SC.UpdatedAtUtc} = @t WHERE {SC.AttachmentId} = @id AND {SC.State} = 5"
                    : $"UPDATE {SC.Table} SET {SC.State} = 4, {SC.ReleaseRequestedBy} = NULL, {SC.ReleaseRequestedAtUtc} = NULL, {SC.ReleaseReason} = NULL, {SC.Revision} = {SC.Revision} + 1, {SC.UpdatedBy} = @u, {SC.UpdatedAtUtc} = @t WHERE {SC.AttachmentId} = @id AND {SC.State} = 5";
                var rows = await ExecAsync(work, sql, p => { p.AddWithValue("u", actor); p.AddWithValue("t", now); p.AddWithValue("id", id); if (approve) p.AddWithValue("why", reason!); }, ct);
                await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.ScanRecorded, ActorUserId: actor, SubjectId: id, Detail: rows == 0 ? "attachment release decision found no release request" : approve ? "attachment release approved" : "attachment release request rejected"), ct);
                return rows;
            }, ct);
            return n == 0 ? ConfigResult<RescanOutcome>.Fail(ConfigStatus.Conflict, "no_release_request") : ConfigResult<RescanOutcome>.Ok(new RescanOutcome((short)(approve ? 6 : 4), approve ? "released" : "rejected"));
        }
        catch (PostgresException ex) when (ex.SqlState is "P0001" or "23514")
        {
            return ConfigResult<RescanOutcome>.Fail(ConfigStatus.Conflict, ScanRefusedByDatabase);   // for example the approver is the requester
        }
    }

    // ------------------------------------------------------------------------------------------------------------ stored quota limits (owner decision Q1)

    private async Task QuotaAuditAsync(Guid actor, Guid companyId, string detail, CancellationToken ct) =>
        await transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.QuotaLimitChanged, ActorUserId: actor, Detail: detail), ct); return true; }, ct);

    /// <summary>Records a refused attempt (for example no permission) in the business audit trail.</summary>
    internal Task AuditQuotaRefusalAsync(Guid actor, Guid companyId, string what, string code, CancellationToken ct) => QuotaAuditAsync(actor, companyId, $"quota limit {what} refused code={code}", ct);

    /// <summary>A pending request to set the stored quota (an INCREASE or the first stored version). It takes effect only after a DIFFERENT person approves it.</summary>
    public async Task<ConfigResult<QuotaLimitView>> RequestQuotaAsync(Guid actor, Guid companyId, long bytes, int warnPercent, int criticalPercent, string? reason, CancellationToken ct = default)
    {
        var errors = new List<FieldError>();
        if (bytes <= 0) errors.Add(new FieldError("quotaBytes", "positive_required"));
        if (warnPercent is < 1 or > 99) errors.Add(new FieldError("warnPercent", "out_of_range"));
        if (criticalPercent is < 2 or > 100 || criticalPercent <= warnPercent) errors.Add(new FieldError("criticalPercent", "out_of_range"));
        if (string.IsNullOrWhiteSpace(reason)) errors.Add(new FieldError("reason", "required"));
        if (errors.Count > 0) return ConfigResult<QuotaLimitView>.Invalid(errors);
        var id = Guid.NewGuid(); var now = Now;
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                await ExecAsync(work, $"INSERT INTO {QL.Table} ({QL.Id}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}) VALUES (@id, @b, @w, @c, @r, @u, @t, 1)",
                    p => { p.AddWithValue("id", id); p.AddWithValue("b", bytes); p.AddWithValue("w", (short)warnPercent); p.AddWithValue("c", (short)criticalPercent); p.AddWithValue("r", reason!.Trim()); p.AddWithValue("u", actor); p.AddWithValue("t", now); }, ct);
                await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.QuotaLimitChanged, ActorUserId: actor, SubjectId: id, Detail: $"quota limit requested bytes={bytes} warn={warnPercent} critical={criticalPercent}"), ct);
                return true;
            }, ct);
        }
        catch (PostgresException ex) when (ex.SqlState is "P0001" or "23514") { return ConfigResult<QuotaLimitView>.Fail(ConfigStatus.Conflict, "quota_request_refused"); }
        return ConfigResult<QuotaLimitView>.Ok(new QuotaLimitView(id, null, bytes, warnPercent, criticalPercent, reason!.Trim(), actor, now, 1, null, null, null));
    }

    /// <summary>Approves or rejects a pending request. The approver must differ from the requester (PostgreSQL refuses otherwise) and gives a written reason; an approval assigns the next version, which becomes the stored limit in force.</summary>
    public async Task<ConfigResult<QuotaLimitView>> DecideQuotaAsync(Guid actor, Guid companyId, Guid requestId, bool approve, string? reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) return ConfigResult<QuotaLimitView>.Invalid([new FieldError("reason", "required")]);
        var now = Now;
        try
        {
            var found = await transactions.ExecuteAsync(companyId, async work =>
            {
                var rows = await ExecAsync(work, approve
                    ? $"UPDATE {QL.Table} SET {QL.Status} = 2, {QL.Version} = (SELECT coalesce(max(v.{QL.Version}), 0) + 1 FROM {QL.Table} v), {QL.DecidedBy} = @u, {QL.DecidedAtUtc} = @t, {QL.DecisionReason} = @r WHERE {QL.Id} = @id AND {QL.Status} = 1"
                    : $"UPDATE {QL.Table} SET {QL.Status} = 3, {QL.DecidedBy} = @u, {QL.DecidedAtUtc} = @t, {QL.DecisionReason} = @r WHERE {QL.Id} = @id AND {QL.Status} = 1",
                    p => { p.AddWithValue("u", actor); p.AddWithValue("t", now); p.AddWithValue("r", reason!.Trim()); p.AddWithValue("id", requestId); }, ct);
                await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.QuotaLimitChanged, ActorUserId: actor, SubjectId: requestId, Detail: rows == 0 ? "quota limit decision found no pending request" : approve ? "quota limit approved" : "quota limit rejected"), ct);
                return rows > 0;
            }, ct);
            if (!found) return ConfigResult<QuotaLimitView>.Fail(ConfigStatus.NotFound, "quota_request_not_found");
        }
        catch (PostgresException ex) when (ex.SqlState is "P0001" or "23514" or "23505") { return ConfigResult<QuotaLimitView>.Fail(ConfigStatus.Conflict, "quota_decision_refused"); }
        return ConfigResult<QuotaLimitView>.Ok((await QuotaRowAsync(companyId, requestId, ct))!);
    }

    /// <summary>Lowers the quota directly as a new approved version (a cut needs no second person; only a LOWER value is accepted by PostgreSQL, and it can never go below nothing).</summary>
    public async Task<ConfigResult<QuotaLimitView>> LowerQuotaAsync(Guid actor, Guid companyId, long bytes, int warnPercent, int criticalPercent, string? reason, CancellationToken ct = default)
    {
        if (bytes <= 0 || warnPercent is < 1 or > 99 || criticalPercent is < 2 or > 100 || criticalPercent <= warnPercent || string.IsNullOrWhiteSpace(reason))
            return ConfigResult<QuotaLimitView>.Invalid([new FieldError("quota", "invalid")]);
        var id = Guid.NewGuid(); var now = Now;
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                await ExecAsync(work, $"INSERT INTO {QL.Table} ({QL.Id}, {QL.Version}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}, {QL.DecidedBy}, {QL.DecidedAtUtc}, {QL.DecisionReason}) " +
                    $"VALUES (@id, (SELECT coalesce(max(v.{QL.Version}), 0) + 1 FROM {QL.Table} v), @b, @w, @c, @r, @u, @t, 2, @u, @t, @r)",
                    p => { p.AddWithValue("id", id); p.AddWithValue("b", bytes); p.AddWithValue("w", (short)warnPercent); p.AddWithValue("c", (short)criticalPercent); p.AddWithValue("r", reason!.Trim()); p.AddWithValue("u", actor); p.AddWithValue("t", now); }, ct);
                await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.QuotaLimitChanged, ActorUserId: actor, SubjectId: id, Detail: $"quota limit lowered bytes={bytes}"), ct);
                return true;
            }, ct);
        }
        catch (PostgresException ex) when (ex.SqlState is "P0001" or "23514" or "23505") { return ConfigResult<QuotaLimitView>.Fail(ConfigStatus.Conflict, "quota_lower_refused"); }
        return ConfigResult<QuotaLimitView>.Ok((await QuotaRowAsync(companyId, id, ct))!);
    }

    internal async Task<QuotaLimitView?> QuotaRowAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {QL.Version}, {QL.QuotaBytes}, {QL.WarnPercent}, {QL.CriticalPercent}, {QL.Reason}, {QL.SetBy}, {QL.SetAtUtc}, {QL.Status}, {QL.DecidedBy}, {QL.DecidedAtUtc}, {QL.DecisionReason} FROM {QL.Table} WHERE {QL.Id} = @id", conn);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new QuotaLimitView(id, r.IsDBNull(0) ? null : r.GetInt32(0), r.GetInt64(1), r.GetInt16(2), r.GetInt16(3), r.GetString(4), r.GetGuid(5), r.GetFieldValue<DateTime>(6), r.GetInt16(7),
            r.IsDBNull(8) ? null : r.GetGuid(8), r.IsDBNull(9) ? null : r.GetFieldValue<DateTime>(9), r.IsDBNull(10) ? null : r.GetString(10)) : null;
    }
}

internal static class AttachmentGuardParsing
{
    public static string? SafeSignature(string? raw) => raw is null ? null : ClamdScanner.Signature(raw);
}

/// <summary>
/// A bounded, thread-safe memo of the scan-policy evidence per (company, attachment): keyed by BOTH ids, so an answer never crosses companies. When full it is emptied (answers are re-read, never guessed).
/// Only immutable facts are stored; the scan state and the known-infected digest are read on every request and never memoised.
/// </summary>
internal sealed class ScanPolicyEvidenceMemo(int capacity)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(Guid Company, Guid Attachment), bool> entries = new();
    public int Capacity { get; } = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
    public int Count => entries.Count;
    public bool TryGet(Guid companyId, Guid attachmentId, out bool storedUnderPolicy) => entries.TryGetValue((companyId, attachmentId), out storedUnderPolicy);
    public void Set(Guid companyId, Guid attachmentId, bool storedUnderPolicy)
    {
        if (entries.Count >= Capacity) entries.Clear();
        entries[(companyId, attachmentId)] = storedUnderPolicy;
    }
}
