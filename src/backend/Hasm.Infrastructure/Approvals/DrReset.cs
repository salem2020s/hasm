using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserMfa;
using N = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using TO = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTotp;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Infrastructure.Approvals;

/// <summary>System-stream audit event codes of the disaster-recovery procedure (Phase 4.1 S7b: 1359..1360; persisted, never renumbered). Details carry ids, key ids and stable causes only.</summary>
public static class DrAuditEvents
{
    public const short ResetExecuted = 1359, ResetRefused = 1360;
}

public sealed record DrResetResult(bool IsOk, string Code, string? EnrolmentCode = null, bool AlertDelivered = true)
{
    public static DrResetResult Refused(string code) => new(false, code);
}

/// <summary>
/// The DR reset of ONE user's second factor (Phase 4.1 S7b; docs/PHASE-4.1.md section 9; owner decision D-080 (5)): for when no second administrator is available. Authorized ONLY by a DR custodian-quorum token (operation <c>mfa.dr.reset</c>, bound to
/// the installation and to the one target user, threshold 2 of 3, ECDSA P-256, owner decision P9) verified by <see cref="IDrTokenVerifier"/>. It performs the same safe transition as normal recovery: the target (Enrolled or RecoveryRequired) becomes
/// <c>EnrolmentRequired</c> with a one-time enrolment code, every authenticator secret is revoked, every session is revoked; it NEVER yields a session and NEVER disables MFA (the target still passes the password and enrols a new authenticator).
/// Every attempt is audited with the signer key ids, the cause and the operator OS account (never the token or the code); a failed alert never blocks the audit write.
/// <para>FAIL CLOSED: the verifier is not selectable by the caller. The only public constructor uses <c>UnavailableDrTokenVerifier</c>, which refuses every token until the owner-gated persistent S7 parts (installation id, key registry, nonce store; REQUESTS.md R-1) are authorized, built and the real verifier is wired through the single reviewed composition point. The target is re-read and re-verified under the row lock; the emergency account, an unverifiable row, a non-active user or a user with nothing to reset is refused.</para>
/// </summary>
public sealed class DrResetService : IAsyncDisposable
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromHours(24);
    private const string LockName = "hasm.dr.reset";

    private readonly string connectionString;
    private readonly TimeProvider clock;
    private readonly AuditTrail audit;
    private readonly IdentityKeys identityKeys;
    private readonly IDrTokenVerifier verifier;
    private readonly Lazy<NpgsqlDataSource> dataSource;

    /// <summary>The ONLY public constructor: the verifier is not selectable, so nothing in configuration or composition can enable the path before S7 is approved.</summary>
    public DrResetService(string connectionString, TimeProvider clock, AuditTrail audit, IdentityKeys identityKeys) : this(connectionString, clock, audit, identityKeys, new UnavailableDrTokenVerifier()) { }

    internal IDrTokenVerifier VerifierInUse => verifier;

    /// <summary>For tests of the second layer only.</summary>
    internal DrResetService(string connectionString, TimeProvider clock, AuditTrail audit, IdentityKeys identityKeys, IDrTokenVerifier verifier)
    {
        this.connectionString = connectionString; this.clock = clock; this.audit = audit; this.identityKeys = identityKeys; this.verifier = verifier;
        dataSource = new(() => NpgsqlDataSource.Create(connectionString));
    }

    public ValueTask DisposeAsync() => dataSource.IsValueCreated ? dataSource.Value.DisposeAsync() : ValueTask.CompletedTask;

    private DateTimeOffset Now() => AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow()));

    public async Task<DrResetResult> ResetAsync(string targetLogin, string token, string executedBy, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(executedBy) || executedBy.Length > 200) throw new ArgumentException("The executor is 1 to 200 characters.", nameof(executedBy));
        if (!LoginName.TryNormalize(targetLogin, out var login)) return await RefuseAsync("login_invalid", executedBy, null, ct);
        if (string.IsNullOrWhiteSpace(token) || token.Length > 65536) return await RefuseAsync("invalid_token", executedBy, null, ct);

        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var lck = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 4))", conn, tx)) { lck.Parameters.AddWithValue("k", LockName); await lck.ExecuteNonQueryAsync(ct); }
        var now = Now();

        UserRow? row = null;
        await using (var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {U.Table} u WHERE u.{U.Login} = @l FOR NO KEY UPDATE", conn, tx))
        {
            cmd.Parameters.AddWithValue("l", login);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) row = UserRow.Read(r);
        }
        string? cause = null;
        if (row is null || !row.IsValid(identityKeys)) cause = "target_not_found";                                         // missing or unverifiable: neutral, never revealing which
        else if (row.TrustedEmergency(identityKeys) != false) cause = "target_is_emergency";                              // the emergency account is re-sealed by emergency.rotate, never reset here
        else if (row.State != (short)UserState.Active) cause = "target_not_active";
        else if (row.MfaState is not ((short)MfaState.Enrolled or (short)MfaState.RecoveryRequired)) cause = "target_mfa_not_resettable";
        if (cause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync(cause, executedBy, row?.Id, ct); }
        var target = row!;

        // the quorum token: bound to the operation and this ONE target; the verifier consumes the nonce only after every other check passed
        var verdict = await verifier.VerifyAsync(token, new DrTokenExpectation("mfa.dr.reset", target.Id, null), ct);
        if (!verdict.Accepted) { await tx.RollbackAsync(ct); return await RefuseAsync(verdict.Code, executedBy, target.Id, ct); }

        var from = (MfaState)target.MfaState;
        if (!MfaStateGraph.IsAllowed(from, MfaState.EnrolmentRequired, MfaStateCause.DrReset)) { await tx.RollbackAsync(ct); return await RefuseAsync("state_transition_refused", executedBy, target.Id, ct); }
        var code = Totp.ToBase32(System.Security.Cryptography.RandomNumberGenerator.GetBytes(10));
        var changed = await UserRow.ChangeAsync(conn, tx, identityKeys, target.Id, async () =>
        {
            await using var up = new NpgsqlCommand(
                $"UPDATE {U.Table} SET {M.State} = @s, {M.StateChangedAtUtc} = @n, {M.EnrolmentCodeHash} = @h, {M.EnrolmentCodeExpiresAtUtc} = @e, {M.EnrolmentCodeConsumedAtUtc} = NULL " +
                $"WHERE {U.Id} = @u AND {U.State} = 0 AND {M.State} = @from AND NOT {EF.IsEmergency}", conn, tx);
            up.Parameters.AddWithValue("s", (short)MfaState.EnrolmentRequired); up.Parameters.AddWithValue("n", now); up.Parameters.AddWithValue("h", MfaStore.EnrolmentCodeHash(code));
            up.Parameters.AddWithValue("e", now.Add(CodeLifetime)); up.Parameters.AddWithValue("u", target.Id); up.Parameters.AddWithValue("from", (short)from);
            return await up.ExecuteNonQueryAsync(ct) == 1;
        }, bump: true, requireValid: true, ct);
        if (!changed) { await tx.RollbackAsync(ct); return await RefuseAsync("target_changed", executedBy, target.Id, ct); }
        int secrets;
        await using (var revoke = new NpgsqlCommand($"UPDATE {TO.Table} SET {TO.State} = 2 WHERE {TO.UserId} = @u AND {TO.State} IN (0, 1)", conn, tx))
        {
            revoke.Parameters.AddWithValue("u", target.Id);
            secrets = await revoke.ExecuteNonQueryAsync(ct);
        }
        var sessions = await IdentityStore.RevokeUserSessionsAsync(conn, tx, identityKeys, target.Id, SessionRevocation.Administrative, null, now, ct, bumpRevision: false);   // reason MfaRecovery needs a migration (REQUESTS.md R-2)

        var signers = string.Join(",", verdict.SignerKeyIds.Select(EmergencyText.Safe));
        var receipts = new List<AuditReceipt>
        {
            await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(MfaAuditEvents.StateChanged, null, target.Id, null, $"mfa state {from} -> EnrolmentRequired (DrReset)"), ct),
            await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(MfaAuditEvents.StateChanged, null, target.Id, null, "one-time enrolment code issued"), ct),
            await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(DrAuditEvents.ResetExecuted, null, target.Id, null,
                OfflineOperator.Append($"operation: mfa.dr.reset; signers: {signers}; nonce: {EmergencyText.SafeNonce(verdict.Nonce)}; secrets_revoked: {secrets}; sessions_revoked: {sessions}; executor: {executedBy}", null)), ct),
        };
        await audit.CommitAsync(tx, receipts, ct);
        var delivered = await AlertAsync(receipts[^1], target.Id, ct);
        return new DrResetResult(true, "dr_reset_done", code, delivered);
    }

    private async Task<DrResetResult> RefuseAsync(string code, string executedBy, Guid? target, CancellationToken ct)
    {
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var receipt = await audit.AppendAsync(conn, tx, AuditStream.System, Now(), new AuditEventData(DrAuditEvents.ResetRefused, null, target, null,
            OfflineOperator.Append($"operation: mfa.dr.reset; cause: {EmergencyText.Safe(code)}; executor: {executedBy}", null)), ct);
        await audit.CommitAsync(tx, receipt, ct);
        return DrResetResult.Refused(code);
    }

    /// <summary>The administrator-audience alert (SecurityNoticeCatalog.DisasterRecoveryUsed), written after the audit commit in its own transaction; a failure never blocks or undoes the audit event.</summary>
    private async Task<bool> AlertAsync(AuditReceipt receipt, Guid subject, CancellationToken ct)
    {
        try
        {
            await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            Guid? eventId;
            await using (var find = new NpgsqlCommand($"SELECT {Ev.EventId} FROM {Ev.Table} WHERE {Ev.StreamKey} = @s AND {Ev.Seq} = @q", conn, tx))
            {
                find.Parameters.AddWithValue("s", receipt.StreamKey); find.Parameters.AddWithValue("q", receipt.Seq);
                eventId = await find.ExecuteScalarAsync(ct) as Guid?;
            }
            if (eventId is null) return false;
            await using var ins = new NpgsqlCommand(
                $"INSERT INTO {N.Table} ({N.Id}, {N.CreatedAtUtc}, {N.AudienceUserId}, {N.AudienceAdmins}, {N.SubjectUserId}, {N.Code}, {N.AuditEventId}) VALUES (@id, @n, NULL, true, @su, @c, @e)", conn, tx);
            ins.Parameters.AddWithValue("id", Guid.NewGuid()); ins.Parameters.AddWithValue("n", Now()); ins.Parameters.AddWithValue("su", subject);
            ins.Parameters.AddWithValue("c", SecurityNoticeCatalog.DisasterRecoveryUsed); ins.Parameters.AddWithValue("e", eventId.Value);
            await ins.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { return false; }
    }
}
