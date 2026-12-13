using System.Security.Cryptography;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval;
using E = Hasm.Infrastructure.SystemDatabase.SystemSchema.RestoreMarker;

namespace Hasm.Infrastructure.Approvals;

/// <summary>
/// THE independent-approval service (Phase 4.1 S4, docs/PHASE-4.1.md section 7, docs/PHASE-4.1-S4-PLAN.md): request, approve, reject, cancel, expire, single-use claim and restore-epoch recording over <c>admin_approval_request</c>. Every rule
/// lives here; no endpoint or command changes a covered operation without it (pinned by <c>PrivilegeRoutingTests</c>). Every row is authenticated by a MAC under the audit key named in the row (<see cref="AuditKeyHandle.ApprovalMac"/>, over EVERY
/// column but the tag), the payload hash is recomputed on every use, and every decision re-reads the row under <c>FOR UPDATE</c>, so concurrent decisions and executions serialize and a decided request can never be decided again.
/// Fail closed throughout: an unavailable key, a row that does not verify, an unknown operation or an operation with no consumer refuses with a stable code and never acts.
/// </summary>
public sealed class ApprovalService(Func<string> connectionStringFactory, TimeProvider clock, AuditTrail audit, AuditKeyRing keys, IdentityKeys identityKeys, TimeSpan? mfaFreshness = null) : IAsyncDisposable
{
    public const string MacDomain = "hasm.approval.v1";
    public const int MaxEvidenceLength = 2000;

    public ApprovalService(string connectionString, TimeProvider clock, AuditTrail audit, AuditKeyRing keys, IdentityKeys identityKeys, TimeSpan? mfaFreshness = null)
        : this(() => connectionString, clock, audit, keys, identityKeys, mfaFreshness) { }

    /// <summary>
    /// The API's instance (audit 5.2 SA-01, D-574): the runtime (least-privilege) connection, built lazily, and the audit key ring of <paramref name="audit"/> itself (resolved on first use, so an unconfigured audit
    /// trail fails closed exactly where every audited mutation does). The API only CLAIMS requests (the four privilege-granting access routes and the MFA-policy downgrade); filing and approving stay with the
    /// administrative tool until an approval endpoint exists.
    /// </summary>
    public static ApprovalService ForRuntime(Func<string> connectionStringFactory, TimeProvider clock, AuditTrail audit, IdentityKeys identityKeys) =>
        new(connectionStringFactory, clock, audit, new TrailKeyRing(audit), identityKeys);

    /// <summary>The key ring of an <see cref="AuditTrail"/>, resolved per call (the trail validates its configuration lazily).</summary>
    private sealed class TrailKeyRing(AuditTrail audit) : AuditKeyRing
    {
        public override AuditKeyHandle GetActive() => audit.Services.Keys.GetActive();
        public override AuditKeyHandle? Find(string keyId) => audit.Services.Keys.Find(keyId);
    }

    private readonly Lazy<NpgsqlDataSource> dataSource = new(() => NpgsqlDataSource.Create(connectionStringFactory()));
    private readonly TimeSpan freshness = mfaFreshness ?? TimeSpan.FromMinutes(15);

    public ValueTask DisposeAsync() => dataSource.IsValueCreated ? dataSource.Value.DisposeAsync() : ValueTask.CompletedTask;

    // ------------------------------------------------------------------ the row and its authentication

    private sealed record Row(
        Guid Id, short Operation, string? TargetRef, string Payload, byte[] PayloadHash, Guid RequestedBy, DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt, DateTimeOffset NotBefore,
        short Status, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, string? Evidence, byte[]? EnrolmentCodeHash, Guid? ClosedBy, DateTimeOffset? ClosedAt, DateTimeOffset? ExecutedAt, string? ExecutedBy,
        long RestoreEpoch, Guid RestoreEpochId, int Revision, string MacKeyId, byte[] Mac)
    {
        public const string Columns =
            $"{A.Id}, {A.Operation}, {A.TargetRef}, {A.Payload}, {A.PayloadHash}, {A.RequestedBy}, {A.RequestedAtUtc}, {A.ExpiresAtUtc}, {A.NotBeforeUtc}, {A.Status}, {A.ApprovedBy}, {A.ApprovedAtUtc}, {A.Evidence}, {A.EnrolmentCodeHash}, " +
            $"{A.ClosedBy}, {A.ClosedAtUtc}, {A.ExecutedAtUtc}, {A.ExecutedBy}, {A.RestoreEpoch}, {A.RestoreEpochId}, {A.Revision}, {A.MacKeyId}, {A.Mac}";

        public static Row Read(NpgsqlDataReader r) => new(
            r.GetGuid(0), r.GetInt16(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetString(3), (byte[])r.GetValue(4), r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6), r.GetFieldValue<DateTimeOffset>(7), r.GetFieldValue<DateTimeOffset>(8),
            r.GetInt16(9), r.IsDBNull(10) ? null : r.GetGuid(10), r.IsDBNull(11) ? null : r.GetFieldValue<DateTimeOffset>(11), r.IsDBNull(12) ? null : r.GetString(12), r.IsDBNull(13) ? null : (byte[])r.GetValue(13),
            r.IsDBNull(14) ? null : r.GetGuid(14), r.IsDBNull(15) ? null : r.GetFieldValue<DateTimeOffset>(15), r.IsDBNull(16) ? null : r.GetFieldValue<DateTimeOffset>(16), r.IsDBNull(17) ? null : r.GetString(17),
            r.GetInt64(18), r.GetGuid(19), r.GetInt32(20), r.GetString(21), (byte[])r.GetValue(22));

        public ApprovalOperation Op => (ApprovalOperation)Operation;
        public ApprovalStatus State => (ApprovalStatus)Status;
    }

    /// <summary>The canonical bytes the MAC covers: every column but the tag itself, typed and length-prefixed (<see cref="MacInput"/>), the key id included.</summary>
    private static byte[] MacBytes(Row r) => new MacInput(MacDomain)
        .Add(r.Id).Add((long)r.Operation).Add(r.TargetRef).Add(r.PayloadHash).Add(r.RequestedBy).Add(r.RequestedAt).Add(r.ExpiresAt).Add(r.NotBefore).Add(r.RestoreEpoch).Add(r.RestoreEpochId)
        .Add((long)r.Status).Add(r.ApprovedBy).Add(r.ApprovedAt).Add(r.Evidence).Add(r.EnrolmentCodeHash).Add(r.ClosedBy).Add(r.ClosedAt).Add(r.ExecutedAt).Add(r.ExecutedBy).Add((long)r.Revision).Add(r.MacKeyId).ToBytes();

    /// <summary>The same row under <paramref name="key"/>: the key id is set first (it is part of what the tag covers), then the tag computed. Times are truncated to the microsecond PostgreSQL stores.</summary>
    private static Row Sign(Row r, AuditKeyHandle key)
    {
        var x = r with { MacKeyId = key.Id, Mac = [] };
        return x with { Mac = key.ApprovalMac(MacBytes(x)) };
    }

    /// <summary>Null when the row is authentic; otherwise the stable code. The payload hash is recomputed from the stored payload, the MAC is checked under the key the row names (a retired key that is no longer available fails closed).</summary>
    private string? Verify(Row r)
    {
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(r.Payload)), r.PayloadHash)) return "approval_payload_hash_mismatch";
        if (keys.Find(r.MacKeyId) is not { } key) return "approval_key_unavailable";
        return key.VerifyApprovalMac(MacBytes(r), r.Mac) ? null : "approval_integrity_failed";
    }

    private ApprovalRequestView ToView(Row r) => new(r.Id, r.Op, r.TargetRef, r.Payload, r.PayloadHash, r.RequestedBy, r.RequestedAt, r.ExpiresAt, r.NotBefore, r.State, r.ApprovedBy, r.ApprovedAt, r.Evidence, r.EnrolmentCodeHash,
        r.ClosedBy, r.ClosedAt, r.ExecutedAt, r.ExecutedBy, r.RestoreEpoch, r.RestoreEpochId, r.Revision, r.MacKeyId, Verify(r) is null);

    private static DateTimeOffset Micro(DateTimeOffset t) => MacInput.Truncate(t);

    /// <summary>The hash of a payload is always recomputed from its text: a caller-supplied <see cref="ApprovalPayload.Hash"/> is never trusted, on filing or on claiming.</summary>
    private static byte[] HashOf(ApprovalPayload payload) => SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload.Json));

    // ------------------------------------------------------------------ storage primitives

    private static async Task<Row?> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid id, bool forUpdate, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {Row.Columns} FROM {A.Table} WHERE {A.Id} = @id" + (forUpdate ? " FOR UPDATE" : ""), conn, tx);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Row.Read(r) : null;
    }

    /// <summary>The latest restore epoch (counter and random id); (0, empty) on an installation that has never recorded a restore.</summary>
    private static async Task<(long Epoch, Guid EpochId)> CurrentEpochAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {E.Epoch}, {E.EpochId} FROM {E.Table} ORDER BY {E.Epoch} DESC LIMIT 1", conn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt64(0), r.GetGuid(1)) : (0, Guid.Empty);
    }

    /// <summary>Writes the new state of a row (<paramref name="after"/> already has its new revision and MAC) under the compare-and-swap of the old revision; false when nothing matched.</summary>
    private static async Task<bool> UpdateAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Row before, Row after, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            $"UPDATE {A.Table} SET {A.Status} = @s, {A.NotBeforeUtc} = @nb, {A.ApprovedBy} = @ab, {A.ApprovedAtUtc} = @aa, {A.Evidence} = @ev, {A.EnrolmentCodeHash} = @eh, {A.ClosedBy} = @cb, {A.ClosedAtUtc} = @ca, " +
            $"{A.ExecutedAtUtc} = @xa, {A.ExecutedBy} = @xb, {A.Revision} = @rev, {A.MacKeyId} = @k, {A.Mac} = @m WHERE {A.Id} = @id AND {A.Revision} = @old AND {A.Status} = @olds", conn, tx);
        cmd.Parameters.AddWithValue("s", after.Status); cmd.Parameters.AddWithValue("nb", after.NotBefore);
        cmd.Parameters.AddWithValue("ab", (object?)after.ApprovedBy ?? DBNull.Value); cmd.Parameters.AddWithValue("aa", (object?)after.ApprovedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("ev", (object?)after.Evidence ?? DBNull.Value);
        cmd.Parameters.Add(new NpgsqlParameter("eh", NpgsqlTypes.NpgsqlDbType.Bytea) { Value = (object?)after.EnrolmentCodeHash ?? DBNull.Value });
        cmd.Parameters.AddWithValue("cb", (object?)after.ClosedBy ?? DBNull.Value); cmd.Parameters.AddWithValue("ca", (object?)after.ClosedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("xa", (object?)after.ExecutedAt ?? DBNull.Value); cmd.Parameters.AddWithValue("xb", (object?)after.ExecutedBy ?? DBNull.Value);
        cmd.Parameters.AddWithValue("rev", after.Revision); cmd.Parameters.AddWithValue("k", after.MacKeyId); cmd.Parameters.AddWithValue("m", after.Mac);
        cmd.Parameters.AddWithValue("id", before.Id); cmd.Parameters.AddWithValue("old", before.Revision); cmd.Parameters.AddWithValue("olds", before.Status);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    /// <summary>
    /// The single-use transition Approved to Executed, writing ONLY the columns that transition changes (status, execution time and executor, revision, key id, tag) under the compare-and-swap of the old revision and status.
    /// The API runtime account holds UPDATE on exactly these columns (<c>SystemRuntimePrivileges</c>), so it can never write a decision column (approver, approval time, evidence, closure); the database state machine
    /// additionally refuses every other transition. False when nothing matched.
    /// </summary>
    internal static readonly string[] ExecuteColumns = [A.Status, A.ExecutedAtUtc, A.ExecutedBy, A.Revision, A.MacKeyId, A.Mac];

    private static async Task<bool> MarkExecutedAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Row before, Row after, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            $"UPDATE {A.Table} SET {A.Status} = @s, {A.ExecutedAtUtc} = @xa, {A.ExecutedBy} = @xb, {A.Revision} = @rev, {A.MacKeyId} = @k, {A.Mac} = @m " +
            $"WHERE {A.Id} = @id AND {A.Revision} = @old AND {A.Status} = @olds", conn, tx);
        cmd.Parameters.AddWithValue("s", after.Status);
        cmd.Parameters.AddWithValue("xa", (object?)after.ExecutedAt ?? DBNull.Value); cmd.Parameters.AddWithValue("xb", (object?)after.ExecutedBy ?? DBNull.Value);
        cmd.Parameters.AddWithValue("rev", after.Revision); cmd.Parameters.AddWithValue("k", after.MacKeyId); cmd.Parameters.AddWithValue("m", after.Mac);
        cmd.Parameters.AddWithValue("id", before.Id); cmd.Parameters.AddWithValue("old", before.Revision); cmd.Parameters.AddWithValue("olds", before.Status);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private Task<AuditReceipt> AppendAsync(NpgsqlConnection conn, NpgsqlTransaction tx, short code, DateTimeOffset now, Guid? actor, Row? row, string detail, CancellationToken ct) =>
        audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(code, actor, row is not null && Guid.TryParse(row.TargetRef, out var target) ? target : null, row?.Id, detail), ct);

    private static string Detail(Row r, string? extra = null) => $"operation: {ApprovalOperationPolicy.For(r.Op).Code}; request: {r.Id:D}; revision: {r.Revision}" + (extra is null ? "" : "; " + extra);

    // ------------------------------------------------------------------ who may act

    /// <summary>
    /// The ONE eligibility rule of the framework (plan section 5, fail closed): not the emergency account; an ACTIVE user whose integrity tag verifies, who is an identity administrator and whose MFA state is Enrolled; and a second-factor proof of
    /// this session within the freshness window. A user whose MFA state is None does NOT pass (D-080 (1): central administrators are mandatory-MFA); stricter than <see cref="MfaFreshness"/> on purpose. Null when eligible.
    /// </summary>
    private async Task<string?> CheckActorAsync(NpgsqlConnection conn, NpgsqlTransaction tx, ApprovalActor actor, DateTimeOffset now, CancellationToken ct)
    {
        if (actor.IsEmergency) return "emergency_account_refused";
        if (await EligibleAsync(conn, tx, actor.UserId, ct) is false) return "approver_not_eligible";
        return MfaFreshness.RequireFresh(MfaState.Enrolled, actor.MfaVerifiedAtUtc is { } proof ? Micro(proof) : null, now, freshness) == MfaRequirementOutcome.Satisfied ? null : "mfa_not_fresh";   // both at the microsecond PostgreSQL stores: a proof taken in the same instant is never "from the future"
    }

    private async Task<bool> EligibleAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, CancellationToken ct) =>
        await UserRow.LoadAsync(conn, tx, userId, forUpdate: false, ct) is { } u && u.TrustedEmergency(identityKeys) == false && u.State == 0 && u.IsAdministrator && u.MfaState == (short)MfaState.Enrolled;   // the emergency account is excluded SERVER-SIDE from the verified row (M5, D-575), not only by the session's flag

    /// <summary>True when at least one user who could approve exists (eligible by the rule above, apart from the per-session proof, which only a live session has), excluding <paramref name="exclude"/>. SERVER-SIDE under the caller's transaction; never a flag from the caller (D-105).</summary>
    internal async Task<bool> AnyEligibleApproverAsync(NpgsqlConnection conn, NpgsqlTransaction tx, IReadOnlyCollection<Guid> exclude, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {SystemDatabase.SystemSchema.User.Table} u WHERE u.{SystemDatabase.SystemSchema.User.IsIdentityAdministrator} AND u.{SystemDatabase.SystemSchema.User.State} = 0", conn, tx);
        var rows = new List<UserRow>();
        await using (var r = await cmd.ExecuteReaderAsync(ct)) while (await r.ReadAsync(ct)) rows.Add(UserRow.Read(r));
        return rows.Any(u => !exclude.Contains(u.Id) && u.TrustedEmergency(identityKeys) == false && u.MfaState == (short)MfaState.Enrolled);   // never the emergency account (D-105, D-575)
    }

    private static string? ValidEvidence(string? evidence, bool required, out string? clean)
    {
        clean = string.IsNullOrWhiteSpace(evidence) ? null : evidence.Trim();
        if (clean is null) return required ? "evidence_required" : null;
        if (clean.Length > MaxEvidenceLength || clean.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return "invalid_evidence";
        return null;
    }

    // ------------------------------------------------------------------ request

    /// <summary>Files a request. The requester must be eligible (plan section 5). The new row is signed under the ACTIVE audit key and carries the current restore epoch.</summary>
    public async Task<ApprovalResult<ApprovalRequestView>> RequestAsync(ApprovalActor requester, ApprovalOperation operation, ApprovalPayload payload, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(operation)) return ApprovalResult<ApprovalRequestView>.Fail("unknown_operation");
        var policy = ApprovalOperationPolicy.For(operation);
        if (System.Text.Encoding.UTF8.GetByteCount(payload.Json) > ApprovalPayload.MaxBytes) return ApprovalResult<ApprovalRequestView>.Fail("invalid_payload");
        var now = Micro(clock.GetUtcNow());
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (await CheckActorAsync(conn, tx, requester, now, ct) is { } refused) return ApprovalResult<ApprovalRequestView>.Fail(refused);
        var key = keys.GetActive();
        var (epoch, epochId) = await CurrentEpochAsync(conn, tx, ct);
        var row = Sign(new Row(Guid.NewGuid(), (short)operation, payload.TargetRef, payload.Json, HashOf(payload), requester.UserId, now, now + policy.Lifetime, now, (short)ApprovalStatus.Pending,
            null, null, null, null, null, null, null, null, epoch, epochId, 0, key.Id, []), key);
        await using (var ins = new NpgsqlCommand(
            $"INSERT INTO {A.Table} ({Row.Columns}) VALUES (@id, @op, @tr, @pl, @ph, @rb, @ra, @ex, @nb, @st, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, @re, @ri, @rev, @k, @m)", conn, tx))
        {
            ins.Parameters.AddWithValue("id", row.Id); ins.Parameters.AddWithValue("op", row.Operation); ins.Parameters.AddWithValue("tr", (object?)row.TargetRef ?? DBNull.Value);
            ins.Parameters.AddWithValue("pl", row.Payload); ins.Parameters.AddWithValue("ph", row.PayloadHash); ins.Parameters.AddWithValue("rb", row.RequestedBy);
            ins.Parameters.AddWithValue("ra", row.RequestedAt); ins.Parameters.AddWithValue("ex", row.ExpiresAt); ins.Parameters.AddWithValue("nb", row.NotBefore); ins.Parameters.AddWithValue("st", row.Status);
            ins.Parameters.AddWithValue("re", row.RestoreEpoch); ins.Parameters.AddWithValue("ri", row.RestoreEpochId); ins.Parameters.AddWithValue("rev", row.Revision);
            ins.Parameters.AddWithValue("k", row.MacKeyId); ins.Parameters.AddWithValue("m", row.Mac);
            await ins.ExecuteNonQueryAsync(ct);
        }
        var receipt = await AppendAsync(conn, tx, ApprovalAuditEvents.Requested, now, requester.UserId, row, Detail(row), ct);
        await audit.CommitAsync(tx, receipt, ct);
        return ApprovalResult<ApprovalRequestView>.Ok(ToView(row));
    }

    // ------------------------------------------------------------------ read

    /// <summary>One request with the integrity verdict of this read (<see cref="ApprovalRequestView.IntegrityOk"/>).</summary>
    public async Task<ApprovalRequestView?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        return await LoadAsync(conn, tx, id, forUpdate: false, ct) is { } row ? ToView(row) : null;
    }

    /// <summary>The audit-key ids that Pending or Approved rows still depend on: a key file must not be retired while any is listed (terminal rows are history and need no key to be refused).</summary>
    public async Task<IReadOnlyList<string>> KeyIdsInUseAsync(CancellationToken ct = default)
    {
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand($"SELECT DISTINCT {A.MacKeyId} FROM {A.Table} WHERE {A.Status} IN (0, 1) ORDER BY 1", conn);
        var list = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(r.GetString(0));
        return list;
    }

    // ------------------------------------------------------------------ decisions

    private enum Decision { Approve, Reject, Cancel }

    public Task<ApprovalResult<ApprovalRequestView>> ApproveAsync(ApprovalActor approver, Guid id, string? evidence, CancellationToken ct = default) => DecideAsync(Decision.Approve, approver, id, evidence, ct);

    /// <summary>Audit 5.2 review L-2 (defence in depth): approves only when the stored payload hash, read under the row lock, equals the hash the approver confirmed; otherwise <c>confirmed_hash_mismatch</c> and nothing changes.</summary>
    public Task<ApprovalResult<ApprovalRequestView>> ApproveConfirmedAsync(ApprovalActor approver, Guid id, string? evidence, byte[] confirmedPayloadHash, CancellationToken ct = default) => DecideAsync(Decision.Approve, approver, id, evidence, ct, confirmedPayloadHash);
    public Task<ApprovalResult<ApprovalRequestView>> RejectAsync(ApprovalActor approver, Guid id, CancellationToken ct = default) => DecideAsync(Decision.Reject, approver, id, null, ct);
    /// <summary>The requester, or any eligible administrator, cancels a Pending or Approved request (plan section 5).</summary>
    public Task<ApprovalResult<ApprovalRequestView>> CancelAsync(ApprovalActor actor, Guid id, CancellationToken ct = default) => DecideAsync(Decision.Cancel, actor, id, null, ct);

    private async Task<ApprovalResult<ApprovalRequestView>> DecideAsync(Decision decision, ApprovalActor actor, Guid id, string? evidence, CancellationToken ct, byte[]? confirmedPayloadHash = null)
    {
        var now = Micro(clock.GetUtcNow());
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (await LoadAsync(conn, tx, id, forUpdate: true, ct) is not { } row) return ApprovalResult<ApprovalRequestView>.Fail("approval_not_found");

        if (Verify(row) is { } broken)
        {
            var receipt = await AppendAsync(conn, tx, ApprovalAuditEvents.IntegrityRefused, now, actor.UserId, row, Detail(row, "cause: " + broken), ct);
            await audit.CommitAsync(tx, receipt, ct);
            return ApprovalResult<ApprovalRequestView>.Fail(broken);
        }
        if (row.State is not (ApprovalStatus.Pending or ApprovalStatus.Approved)) return ApprovalResult<ApprovalRequestView>.Fail("not_open");   // a decided or closed request is never decided again
        if (now >= row.ExpiresAt) return await CloseAsync(conn, tx, row, ApprovalStatus.Expired, null, now, ApprovalAuditEvents.Expired, "cause: expired", "expired", ct);

        var keyNow = keys.GetActive();
        if (await CheckActorAsync(conn, tx, actor, now, ct) is { } refused) return ApprovalResult<ApprovalRequestView>.Fail(refused);

        switch (decision)
        {
            case Decision.Approve:
            {
                if (row.State != ApprovalStatus.Pending) return ApprovalResult<ApprovalRequestView>.Fail("not_pending");
                if (confirmedPayloadHash is not null && !CryptographicOperations.FixedTimeEquals(confirmedPayloadHash, row.PayloadHash)) return ApprovalResult<ApprovalRequestView>.Fail("confirmed_hash_mismatch");
                var policy = ApprovalOperationPolicy.For(row.Op);
                if (actor.UserId == row.RequestedBy) return ApprovalResult<ApprovalRequestView>.Fail("self_approval");
                if (policy.TargetIsUser && Guid.TryParse(row.TargetRef, out var target) && target == actor.UserId) return ApprovalResult<ApprovalRequestView>.Fail("approver_is_target");
                var (epoch, epochId) = await CurrentEpochAsync(conn, tx, ct);
                if (epoch != row.RestoreEpoch || epochId != row.RestoreEpochId)
                    return await CloseAsync(conn, tx, row, ApprovalStatus.Expired, null, now, ApprovalAuditEvents.Expired, "cause: restore epoch", "epoch_mismatch", ct);
                if (ValidEvidence(evidence, policy.EvidenceRequired, out var clean) is { } badEvidence) return ApprovalResult<ApprovalRequestView>.Fail(badEvidence);
                var notBefore = now + policy.CoolingOff;
                if (notBefore >= row.ExpiresAt) return ApprovalResult<ApprovalRequestView>.Fail("cooling_off_exceeds_expiry");
                var after = Sign(row with { Status = (short)ApprovalStatus.Approved, ApprovedBy = actor.UserId, ApprovedAt = now, Evidence = clean, NotBefore = notBefore, Revision = row.Revision + 1 }, keyNow);
                if (!await UpdateAsync(conn, tx, row, after, ct)) return ApprovalResult<ApprovalRequestView>.Fail("conflict");
                var rc = await AppendAsync(conn, tx, ApprovalAuditEvents.Approved, now, actor.UserId, after, Detail(after, "evidence: " + (clean is null ? "none" : "recorded")), ct);
                await audit.CommitAsync(tx, rc, ct);
                return ApprovalResult<ApprovalRequestView>.Ok(ToView(after));
            }
            case Decision.Reject:
            {
                if (row.State != ApprovalStatus.Pending) return ApprovalResult<ApprovalRequestView>.Fail("not_pending");
                if (actor.UserId == row.RequestedBy) return ApprovalResult<ApprovalRequestView>.Fail("self_approval");   // a requester withdraws by cancelling
                return await CloseAsync(conn, tx, row, ApprovalStatus.Rejected, actor.UserId, now, ApprovalAuditEvents.Rejected, "cause: rejected", null, ct);
            }
            default:
                return await CloseAsync(conn, tx, row, ApprovalStatus.Cancelled, actor.UserId, now, ApprovalAuditEvents.Cancelled, "cause: cancelled", null, ct);
        }
    }

    /// <summary>Moves a row to a closed state (Rejected, Cancelled, Expired) in the caller's transaction, audits it, commits. <paramref name="failCode"/> non-null turns the outcome into a refusal that still persists the closure (an expired request is closed when first noticed).</summary>
    private async Task<ApprovalResult<ApprovalRequestView>> CloseAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Row row, ApprovalStatus to, Guid? closedBy, DateTimeOffset now, short auditCode, string cause, string? failCode, CancellationToken ct)
    {
        var after = Sign(row with { Status = (short)to, ClosedBy = closedBy, ClosedAt = now, Revision = row.Revision + 1 }, keys.GetActive());
        if (!await UpdateAsync(conn, tx, row, after, ct)) return ApprovalResult<ApprovalRequestView>.Fail("conflict");
        var receipt = await AppendAsync(conn, tx, auditCode, now, closedBy, after, Detail(after, cause), ct);
        await audit.CommitAsync(tx, receipt, ct);
        return failCode is null ? ApprovalResult<ApprovalRequestView>.Ok(ToView(after)) : ApprovalResult<ApprovalRequestView>.Fail(failCode);
    }

    // ------------------------------------------------------------------ single use

    /// <summary>
    /// Consumes an Approved request INSIDE the caller's transaction (so the operation, the consumption and the audit event commit or roll back together; a failed operation leaves the request Approved and retryable until it expires). Under a row
    /// lock it re-verifies everything: MAC and payload hash, operation, wired consumer, status, restore epoch, cooling-off and expiry, that the caller's own rebuilt payload equals the approved one, and that the approver is still eligible. On
    /// success it returns the audit receipt of the Executed event, which the caller MUST commit with its own (<c>AuditTrail.CommitAsync</c>). CALLER CONTRACT: call this BEFORE writing any audit event of the same transaction (an integrity refusal is
    /// audited on a separate connection and would otherwise wait for the stream lock the caller holds).
    /// </summary>
    public async Task<ApprovalResult<AuditReceipt>> ClaimAsync(NpgsqlConnection conn, NpgsqlTransaction tx, ApprovalClaim claim, ApprovalOperation operation, ApprovalPayload expected, CancellationToken ct = default)
    {
        var now = Micro(clock.GetUtcNow());
        if (!Enum.IsDefined(operation)) return ApprovalResult<AuditReceipt>.Fail("unknown_operation");
        if (string.IsNullOrWhiteSpace(claim.ExecutedBy) || claim.ExecutedBy.Length > 200) return ApprovalResult<AuditReceipt>.Fail("invalid_executor");
        if (await LoadAsync(conn, tx, claim.RequestId, forUpdate: true, ct) is not { } row) return ApprovalResult<AuditReceipt>.Fail("approval_not_found");

        if (Verify(row) is { } broken)
        {
            await AuditRefusalSeparatelyAsync(row, broken, now, ct);
            return ApprovalResult<AuditReceipt>.Fail(broken);
        }
        if (row.Op != operation) return ApprovalResult<AuditReceipt>.Fail("operation_mismatch");
        if (!ApprovalOperationPolicy.For(operation).Wired) return ApprovalResult<AuditReceipt>.Fail("operation_not_wired");
        if (row.State == ApprovalStatus.Executed) return ApprovalResult<AuditReceipt>.Fail("already_executed");
        if (row.State != ApprovalStatus.Approved) return ApprovalResult<AuditReceipt>.Fail("not_approved");
        var (epoch, epochId) = await CurrentEpochAsync(conn, tx, ct);
        if (epoch != row.RestoreEpoch || epochId != row.RestoreEpochId) return ApprovalResult<AuditReceipt>.Fail("epoch_mismatch");
        if (now >= row.ExpiresAt) return ApprovalResult<AuditReceipt>.Fail("expired");
        if (now < row.NotBefore) return ApprovalResult<AuditReceipt>.Fail("cooling_off");
        if (!CryptographicOperations.FixedTimeEquals(row.PayloadHash, HashOf(expected)) || row.TargetRef != expected.TargetRef) return ApprovalResult<AuditReceipt>.Fail("payload_mismatch");
        if (row.ApprovedBy is not { } approver || !await EligibleAsync(conn, tx, approver, ct)) return ApprovalResult<AuditReceipt>.Fail("approver_no_longer_eligible");

        // audit 5.2 SA-01 (D-574): independence of the person who EXECUTES. When the consumer names the executing user, that user may be neither the approver (nobody approves their own change) nor the target of the change.
        if (claim.ExecutorUserId is { } executor)
        {
            if (executor == approver) return ApprovalResult<AuditReceipt>.Fail("executor_is_approver");
            if (Guid.TryParse(row.TargetRef, out var targetUser) && targetUser == executor) return ApprovalResult<AuditReceipt>.Fail("executor_is_target");
        }

        // 5.2 follow-up L-2: the REQUESTER is re-checked at claim like the approver (a requester who was disabled, lost the identity-administrator flag, lost MFA or is the emergency account since filing no longer has an executable request). Fail closed.
        if (!await EligibleAsync(conn, tx, row.RequestedBy, ct)) return ApprovalResult<AuditReceipt>.Fail("requester_no_longer_eligible");

        var after = Sign(row with { Status = (short)ApprovalStatus.Executed, ExecutedAt = now, ExecutedBy = claim.ExecutedBy, Revision = row.Revision + 1 }, keys.GetActive());
        if (!await MarkExecutedAsync(conn, tx, row, after, ct)) return ApprovalResult<AuditReceipt>.Fail("conflict");
        var receipt = await AppendAsync(conn, tx, ApprovalAuditEvents.Executed, now, null, after, Detail(after, "executor: " + claim.ExecutedBy), ct);
        claim.ApprovedBy = approver;
        claim.RequestedBy = row.RequestedBy;
        return ApprovalResult<AuditReceipt>.Ok(receipt);
    }

    private async Task AuditRefusalSeparatelyAsync(Row row, string cause, DateTimeOffset now, CancellationToken ct)
    {
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var receipt = await AppendAsync(conn, tx, ApprovalAuditEvents.IntegrityRefused, now, null, row, Detail(row, "cause: " + cause), ct);
        await audit.CommitAsync(tx, receipt, ct);
    }

    // ------------------------------------------------------------------ expiry and restore epoch

    /// <summary>Closes every Pending or Approved request whose lifetime has ended (lazy expiry also happens on every decision and claim). Returns the number closed.</summary>
    public async Task<int> ExpireStaleAsync(CancellationToken ct = default)
    {
        var now = Micro(clock.GetUtcNow());
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var rows = await OpenRowsAsync(conn, tx, $"{A.ExpiresAtUtc} <= @n", now, ct);
        var receipts = new List<AuditReceipt>();
        foreach (var row in rows)
        {
            if (Verify(row) is { } broken) { receipts.Add(await AppendAsync(conn, tx, ApprovalAuditEvents.IntegrityRefused, now, null, row, Detail(row, "cause: " + broken), ct)); continue; }
            var after = Sign(row with { Status = (short)ApprovalStatus.Expired, ClosedAt = now, Revision = row.Revision + 1 }, keys.GetActive());
            if (!await UpdateAsync(conn, tx, row, after, ct)) continue;
            receipts.Add(await AppendAsync(conn, tx, ApprovalAuditEvents.Expired, now, null, after, Detail(after, "cause: expired"), ct));
        }
        await audit.CommitAsync(tx, receipts, ct);
        return receipts.Count;
    }

    private static async Task<List<Row>> OpenRowsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string extraWhere, DateTimeOffset now, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {Row.Columns} FROM {A.Table} WHERE {A.Status} IN (0, 1) AND {extraWhere} ORDER BY {A.RequestedAtUtc}, {A.Id} FOR UPDATE", conn, tx);
        cmd.Parameters.AddWithValue("n", now);
        var list = new List<Row>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(Row.Read(r));
        return list;
    }

    public sealed record RestoreRecordResult(long Epoch, Guid EpochId, int Expired);

    /// <summary>
    /// Records a system restore (called by the restore procedure AFTER the data is restored; the administrative tool's account, which alone may write the epoch table): appends epoch max+1 with a fresh random id, and expires every Pending and Approved
    /// request (audited). Invalidation does not depend on this sweep: a request executes only while its stored (epoch, id) equals the latest epoch, so even an un-swept or re-inserted older row can never run. Rows that do not verify are NOT re-signed
    /// (that would bless a forgery): they stay as they are, unusable, and are audited as integrity refusals.
    /// </summary>
    public async Task<RestoreRecordResult> RecordRestoreEpochAsync(Guid? installationId, string recordedBy, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(recordedBy) || recordedBy.Length > 200) throw new ArgumentException("The recorder is 1 to 200 characters.", nameof(recordedBy));
        var now = Micro(clock.GetUtcNow());
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var lck = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 4))", conn, tx)) { lck.Parameters.AddWithValue("k", "hasm.approval.epoch"); await lck.ExecuteNonQueryAsync(ct); }
        var (latest, _) = await CurrentEpochAsync(conn, tx, ct);
        var epoch = latest + 1;
        var epochId = Guid.NewGuid();
        await using (var ins = new NpgsqlCommand($"INSERT INTO {E.Table} ({E.Epoch}, {E.EpochId}, {E.InstallationId}, {E.RestoredAtUtc}, {E.RecordedBy}) VALUES (@e, @i, @n, @t, @r)", conn, tx))
        {
            ins.Parameters.AddWithValue("e", epoch); ins.Parameters.AddWithValue("i", epochId);
            ins.Parameters.Add(new NpgsqlParameter("n", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)installationId ?? DBNull.Value });
            ins.Parameters.AddWithValue("t", now); ins.Parameters.AddWithValue("r", recordedBy);
            await ins.ExecuteNonQueryAsync(ct);
        }
        var receipts = new List<AuditReceipt>();
        var expired = 0;
        foreach (var row in await OpenRowsAsync(conn, tx, "true", now, ct))
        {
            if (Verify(row) is { } broken) { receipts.Add(await AppendAsync(conn, tx, ApprovalAuditEvents.IntegrityRefused, now, null, row, Detail(row, "cause: " + broken), ct)); continue; }
            var after = Sign(row with { Status = (short)ApprovalStatus.Expired, ClosedAt = now, Revision = row.Revision + 1 }, keys.GetActive());
            if (!await UpdateAsync(conn, tx, row, after, ct)) continue;
            expired++;
            receipts.Add(await AppendAsync(conn, tx, ApprovalAuditEvents.Expired, now, null, after, Detail(after, $"cause: restore epoch {epoch}"), ct));
        }
        receipts.Add(await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(ApprovalAuditEvents.RestoreEpochRecorded, null, null, epochId, $"epoch: {epoch}; expired: {expired}; recorder: {OfflineOperator.Sanitize(recordedBy)}"), ct));
        await audit.CommitAsync(tx, receipts, ct);
        return new RestoreRecordResult(epoch, epochId, expired);
    }
}
