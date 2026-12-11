using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using Hasm.Infrastructure.Security;
using Npgsql;
using B = Hasm.Infrastructure.SystemDatabase.SystemSchema.AdminBootstrap;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserMfa;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Infrastructure.Approvals;

/// <summary>Outcome of the second-administrator bootstrap. Every refusal changes nothing and is audited (event 1353) with the same stable cause code; <see cref="EnrolmentCode"/> is set only on <see cref="Created"/> and is shown once.</summary>
public sealed record SecondAdministratorResult(SecondAdministratorBootstrapService.Status Outcome, string? Cause = null, string? EnrolmentCode = null)
{
    public bool IsOk => Outcome == SecondAdministratorBootstrapService.Status.Created;
}

/// <summary>
/// OWNER DECISION OQ-9, option A (Phase 4.1 S4a; docs/PHASE-4.1-S4-PLAN.md section 20): the strictly limited OFFLINE-ONLY bootstrap of the SECOND identity administrator, which ends the circle "an approval needs a second administrator, a second
/// administrator needs an approval" of a fresh installation. It is NOT a reusable bypass: it succeeds at most ONCE per installation (a permanent, MAC-authenticated, never-changing marker row, written in the same transaction), only while exactly ONE
/// identity administrator exists and that person is ACTIVE with a verified integrity tag and an ENROLLED second factor; the operator of the tool must PROVE that first administrator's second factor (a TOTP code through the one verifier, throttled and
/// replay-protected); the target is an existing, ACTIVE, authentic, non-administrator user, who becomes <c>EnrolmentRequired</c> with a one-time enrolment code (MFA is mandatory and the new administrator is NOT an eligible approver until the second factor is
/// enrolled, D-080 (4)); everything is audited (1352 / 1353 plus the MFA state change). Deleting, deactivating or demoting either administrator never re-opens it (the marker refuses by itself, and so does any count of administrators other than one);
/// every later administrator needs an approved request. There is no API path: the class is constructed only by the administrative tool.
/// </summary>
public sealed class SecondAdministratorBootstrapService(string connectionString, TimeProvider clock, AuditTrail audit, IdentityKeys identityKeys, MfaVerifier verifier) : IAsyncDisposable
{
    public enum Status { Created, Refused }

    private const long BootstrapLockKey = 0x4841534D_0002;                // the lock of the FIRST administrator bootstrap: the two bootstraps exclude each other
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromHours(24);

    private readonly Lazy<NpgsqlDataSource> dataSource = new(() => NpgsqlDataSource.Create(connectionString));
    public ValueTask DisposeAsync() => dataSource.IsValueCreated ? dataSource.Value.DisposeAsync() : ValueTask.CompletedTask;

    private static SecondAdministratorResult Refuse(string cause) => new(Status.Refused, cause);

    public async Task<SecondAdministratorResult> BootstrapAsync(string operatorLogin, string? operatorMfaCode, string targetLogin, string executedBy, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(executedBy) || executedBy.Length > 200) throw new ArgumentException("The executor is 1 to 200 characters.", nameof(executedBy));
        if (!LoginName.TryNormalize(operatorLogin, out var op) || !LoginName.TryNormalize(targetLogin, out var target)) return await RefuseAuditedAsync("login_invalid", executedBy, ct);
        if (op == target) return await RefuseAuditedAsync("operator_is_target", executedBy, ct);

        // 1. the operator: the first administrator, proven by the second factor, BEFORE anything is written (the verifier is the one place TOTP is checked)
        Guid operatorId;
        await using (var conn = await dataSource.Value.OpenConnectionAsync(ct))
        {
            if (await FindByLoginAsync(conn, null, op, ct) is not { } row || !row.IsValid(identityKeys) || row.State != 0 || !row.IsAdministrator || row.MfaState != (short)MfaState.Enrolled)
                return await RefuseAuditedAsync("operator_not_enrolled_administrator", executedBy, ct);
            operatorId = row.Id;
        }
        var mfa = await verifier.VerifyAsync(operatorId, operatorMfaCode, "admin-tool", ct);
        if (mfa is not MfaResult.Verified) return await RefuseAuditedAsync(mfa is MfaResult.Throttled ? "operator_mfa_throttled" : mfa is MfaResult.Unavailable ? "operator_mfa_unavailable" : "operator_mfa_invalid", executedBy, ct, operatorId);

        // 2. one transaction: the locks, every precondition re-read under them, the promotion, the marker and the audit events
        await using var c = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockAsync(c, tx, "SELECT pg_advisory_xact_lock(@k)", BootstrapLockKey, null, ct);
        await LockAsync(c, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@s, 4))", null, "hasm.identity.administrators", ct);
        var now = AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow()));

        string? cause = null;
        if (await ScalarAsync<bool>(c, tx, $"SELECT EXISTS (SELECT 1 FROM {B.Table})", ct)) cause = "marker_consumed";                       // existence alone refuses, whatever the mac says (fail closed); the row is NOT MAC-verified on read on purpose: a row that exists refuses, so verification could only ever change a refusal into a refusal
        else if (await ScalarAsync<bool>(c, tx, $"SELECT EXISTS (SELECT 1 FROM {Ev.Table} WHERE {Ev.EventType} = {ApprovalAuditEvents.SecondAdministratorBootstrapped})", ct)) cause = "bootstrap_event_exists";   // defence in depth: the append-only audit stream remembers a bootstrap even if the marker row were removed
        else
        {
            var admins = new List<UserRow>();
            await using (var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {U.Table} u WHERE u.{U.IsIdentityAdministrator}", c, tx))
            await using (var r = await cmd.ExecuteReaderAsync(ct)) while (await r.ReadAsync(ct)) admins.Add(UserRow.Read(r));
            if (admins.Count != 1 || admins[0].Id != operatorId) cause = "not_exactly_one_administrator";                                    // two, none, or a different one: never a bypass
            else if (admins[0].TrustedEmergency(identityKeys) != false || admins[0].State != 0 || admins[0].MfaState != (short)MfaState.Enrolled) cause = "operator_not_enrolled_administrator";
        }
        UserRow? t = cause is null ? await FindByLoginAsync(c, tx, target, ct) : null;
        if (cause is null && t?.TrustedEmergency(identityKeys) is not false) cause = "target_not_found";                             // missing, not verifying, or the emergency account (never made an administrator: M5, D-575), all neutral
        else if (cause is null && t!.State != 0) cause = "target_not_active";
        else if (cause is null && t!.IsAdministrator) cause = "target_already_administrator";
        else if (cause is null && t!.MfaState != (short)MfaState.None) cause = "target_mfa_state_not_none";                                 // an enrolled user keeps their factor; the bootstrap never touches an existing second factor
        if (cause is not null)
        {
            await tx.RollbackAsync(ct);
            return await RefuseAuditedAsync(cause, executedBy, ct, operatorId, t?.Id ?? (await FindByLoginAsync(c, null, target, ct))?.Id);
        }

        var targetId = t!.Id;
        var code = Totp.ToBase32(System.Security.Cryptography.RandomNumberGenerator.GetBytes(10));
        var changed = await UserRow.ChangeAsync(c, tx, identityKeys, targetId, async () =>
        {
            await using var up = new NpgsqlCommand(
                $"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true, {M.State} = @s, {M.StateChangedAtUtc} = @n, {M.EnrolmentCodeHash} = @h, {M.EnrolmentCodeExpiresAtUtc} = @e, {M.EnrolmentCodeConsumedAtUtc} = NULL " +
                $"WHERE {U.Id} = @u AND NOT {U.IsIdentityAdministrator} AND {U.State} = 0 AND {M.State} = 0", c, tx);
            up.Parameters.AddWithValue("s", (short)MfaState.EnrolmentRequired); up.Parameters.AddWithValue("n", now);
            up.Parameters.AddWithValue("h", MfaStore.EnrolmentCodeHash(code)); up.Parameters.AddWithValue("e", now.Add(CodeLifetime)); up.Parameters.AddWithValue("u", targetId);
            return await up.ExecuteNonQueryAsync(ct) == 1;
        }, bump: true, requireValid: true, ct);
        if (!changed) { await tx.RollbackAsync(ct); return await RefuseAuditedAsync("target_changed", executedBy, ct, operatorId, targetId); }

        var key = audit.Services.Keys.GetActive();
        await using (var mk = new NpgsqlCommand(
            $"INSERT INTO {B.Table} ({B.Slot}, {B.UserId}, {B.OperatorId}, {B.ConsumedAtUtc}, {B.ConsumedBy}, {B.MacKeyId}, {B.Mac}) VALUES (1, @u, @o, @t, @b, @k, @m)", c, tx))
        {
            mk.Parameters.AddWithValue("u", targetId); mk.Parameters.AddWithValue("o", operatorId); mk.Parameters.AddWithValue("t", now); mk.Parameters.AddWithValue("b", executedBy);
            mk.Parameters.AddWithValue("k", key.Id); mk.Parameters.AddWithValue("m", AdminBootstrapMarker.Compute(key, targetId, operatorId, now, executedBy));
            await mk.ExecuteNonQueryAsync(ct);
        }
        var receipts = new List<AuditReceipt>
        {
            await audit.AppendAsync(c, tx, AuditStream.System, now, new AuditEventData(MfaAuditEvents.StateChanged, operatorId, targetId, null, "mfa state None -> EnrolmentRequired (Requirement); one-time enrolment code issued"), ct),
            await audit.AppendAsync(c, tx, AuditStream.System, now, new AuditEventData(ApprovalAuditEvents.SecondAdministratorBootstrapped, operatorId, targetId, null,
                Security.OfflineOperator.Append($"operation: admin.bootstrap.second; operator: {operatorId:D}; target: {targetId:D}; executor: {executedBy}", null)), ct),
        };
        await audit.CommitAsync(tx, receipts, ct);
        return new SecondAdministratorResult(Status.Created, null, code);
    }

    /// <summary>A refusal is audited in its own transaction (nothing else is written): the stable cause, the executor, never a code or a password.</summary>
    private async Task<SecondAdministratorResult> RefuseAuditedAsync(string cause, string executedBy, CancellationToken ct, Guid? operatorId = null, Guid? targetId = null)
    {
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var now = AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow()));
        var receipt = await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(ApprovalAuditEvents.SecondAdministratorRefused, operatorId, targetId, null,
            Security.OfflineOperator.Append($"operation: admin.bootstrap.second; cause: {cause}; executor: {executedBy}", null)), ct);
        await audit.CommitAsync(tx, receipt, ct);
        return Refuse(cause);
    }

    private static async Task LockAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, long? key, string? text, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        if (key is { } k) cmd.Parameters.AddWithValue("k", k); else cmd.Parameters.AddWithValue("s", text!);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        return (T)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task<UserRow?> FindByLoginAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string normalizedLogin, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {U.Table} u WHERE u.{U.Login} = @l", conn, tx);
        cmd.Parameters.AddWithValue("l", normalizedLogin);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? UserRow.Read(r) : null;
    }
}
