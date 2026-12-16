using System.Collections.Frozen;
using System.Globalization;
using System.Security.Cryptography;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserMfa;
using N = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using RM = Hasm.Infrastructure.SystemDatabase.SystemSchema.RestoreMarker;
using TO = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTotp;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UT = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTag;

namespace Hasm.Infrastructure.Approvals;

/// <summary>System-stream audit event codes of the emergency account (Phase 4.1 S6b: 1354..1358; persisted, never renumbered, never shared). Details carry ids, the operation code, key ids and stable causes only: never a password, secret, token or code.</summary>
public static class EmergencyAuditEvents
{
    public const short Created = 1354, Activated = 1355, Deactivated = 1356, Rotated = 1357, Refused = 1358;
}

/// <summary>
/// The FIXED permission allow-list of the emergency account (docs/PHASE-4.1.md section 8, M5): a code constant that no role assignment, configuration or request can widen. The emergency account can NEVER request or approve anything in the
/// approval framework, never grants roles, never changes its own state, never executes a restore and never enrols or recovers users (the "never" list below is pinned too). The names are the LOGICAL permission codes of the Release 1
/// candidates (system status, audit verification and anchoring, running and verifying a backup, reading user state); a test pins the exact set and fails when a permission is added. REAL REACH (corrected, review M-3): NO endpoint enforces or maps this list yet. An ACTIVE emergency account (opened only by the Q-only activation, fail-closed today) passes the ordinary sign-in and can call every authenticated-only route (change-password, MFA step-up, company list, session company); it has no company membership or role (refused in the access layer), no administrator flag, is never an approver, and its state cannot be changed through the user-state API (refused in the store). The list is a CEILING TO BE ENFORCED, not an enforced limit (docs/evidence/idn-002/REQUESTS.md R-4).
/// </summary>
public static class EmergencyAccessPolicy
{
    public static readonly IReadOnlySet<string> AllowedPermissions = new[] { "system.status.read", "audit.verify", "audit.anchor", "backup.run", "backup.verify", "users.state.read" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Capabilities the emergency account never has, whatever its permissions (pinned by a test).</summary>
    public static readonly IReadOnlyList<string> NeverAllowed = ["approval.request", "approval.approve", "role.grant", "user.state.self", "restore.execute", "mfa.enrol.other", "mfa.recover.other", "identity.administrator"];

    public static bool IsAllowed(string permission) => AllowedPermissions.Contains(permission);
}

/// <summary>Audit-text helpers of the emergency and DR consumers (own copies: the consumers never name the verifier codec, pinned by the wiring scan). Safe: at most 64 characters of [A-Za-z0-9._-], everything else replaced by '?'.</summary>
internal static class EmergencyText
{
    public static string? Safe(string? s) => SafeMax(s, 64);
    /// <summary>A nonce is base64url of up to 64 bytes (about 86 characters): kept whole, same character allow-list (no ';' or space, so no injection).</summary>
    public static string? SafeNonce(string? s) => SafeMax(s, 96);
    private static string? SafeMax(string? s, int max) => s is null ? null : new string(s.Take(max).Select(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-' ? c : '?').ToArray());
    public static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}

/// <summary>The canonical approval payloads of the emergency operations (single use: the consumer rebuilds the payload from its own arguments and the hash must equal the approved one).</summary>
public static class EmergencyApprovals
{
    public static ApprovalPayload CreatePayload(string normalizedLogin) => ApprovalPayload.Custom($"{{\"kind\":\"emergency-create\",\"login\":\"{normalizedLogin}\"}}", null);
    public static ApprovalPayload RotatePayload(Guid userId) => ApprovalPayload.Custom($"{{\"kind\":\"emergency-rotate\",\"user\":\"{userId:D}\"}}", null);
}

/// <summary>How an emergency operation is authorized: EXACTLY ONE of an Approved request of the framework (N + A) or a DR custodian-quorum token (Q, docs/PHASE-4.1.md section 5 table).</summary>
public sealed record EmergencyAuthorization(ApprovalClaim? Claim, string? DrToken)
{
    public bool IsValid => Claim is not null ? DrToken is null : DrToken is { Length: > 0 and <= 65536 } && !string.IsNullOrWhiteSpace(DrToken);
    public static EmergencyAuthorization Approval(ApprovalClaim claim) => new(claim, null);
    public static EmergencyAuthorization Token(string token) => new(null, token);
}

/// <summary>Outcome of an emergency operation. Credentials are set only on success of create, rotate and deactivate and are shown ONCE (the caller prints each to a SEPARATE channel and never stores or logs them). <see cref="AlertDelivered"/> false means the in-app alert could not be written (the audit event is committed regardless; the operator must retry the alert).</summary>
public sealed record EmergencyResult(bool IsOk, string? Cause, string? Password = null, string? TotpSecret = null, DateTimeOffset? Until = null, bool AlertDelivered = true)
{
    public static EmergencyResult Refused(string cause) => new(false, cause);
}

/// <summary>
/// THE one emergency account (Phase 4.1 S6b; docs/PHASE-4.1.md section 8; owner decision D-080 (4); flag and tag contract D-575). OFFLINE ONLY: constructed by the administrative tool, there is no API path. It creates the account (state Disabled,
/// MFA Enrolled with a KEK-protected TOTP secret, never an administrator, flag true and tagged under the identity key), activates it for a bounded window (Q only), deactivates it (revoking every session and rotating the password and the TOTP
/// secret), rotates the custody material (N + A or Q) and expires a window that ran out. Every operation is serialized by one advisory lock, re-reads the row under its lock and refuses a row whose tag does not verify. Every refusal is audited
/// with a stable cause. Credentials are generated here, returned once and never stored in plaintext, logged or audited.
/// <para>The DR verifier is NOT selectable by the caller: the only public constructor uses <c>UnavailableDrTokenVerifier</c>, which refuses every token, so <c>Activate</c> and the token form of create and rotate refuse until the owner-gated persistent S7 parts exist (docs/evidence/idn-002/REQUESTS.md).</para>
/// </summary>
public sealed class EmergencyAccountService : IAsyncDisposable
{
    public const int MinMinutes = 1, DefaultMinutes = 30, MaxMinutes = 120, MaxReasonLength = 500, PasswordLength = 32;
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789-_.!#%+=";
    private const string LockName = "hasm.emergency";

    private readonly string connectionString;
    private readonly TimeProvider clock;
    private readonly AuditTrail audit;
    private readonly IdentityKeys identityKeys;
    private readonly TotpSecretProtector protector;
    private readonly PasswordService passwords;
    private readonly ApprovalService? approvals;
    private readonly IDrTokenVerifier verifier;
    private readonly Lazy<NpgsqlDataSource> dataSource;

    /// <summary>The ONLY public constructor: the verifier is not selectable, so nothing in configuration or composition can enable the Q path before S7 is approved.</summary>
    public EmergencyAccountService(string connectionString, TimeProvider clock, AuditTrail audit, IdentityKeys identityKeys, TotpSecretProtector protector, PasswordService passwords, ApprovalService? approvals)
        : this(connectionString, clock, audit, identityKeys, protector, passwords, approvals, new UnavailableDrTokenVerifier()) { }

    internal IDrTokenVerifier VerifierInUse => verifier;

    /// <summary>For tests of the second layer only.</summary>
    internal EmergencyAccountService(string connectionString, TimeProvider clock, AuditTrail audit, IdentityKeys identityKeys, TotpSecretProtector protector, PasswordService passwords, ApprovalService? approvals, IDrTokenVerifier verifier)
    {
        this.connectionString = connectionString; this.clock = clock; this.audit = audit; this.identityKeys = identityKeys; this.protector = protector; this.passwords = passwords; this.approvals = approvals; this.verifier = verifier;
        dataSource = new(() => NpgsqlDataSource.Create(connectionString));
    }

    public ValueTask DisposeAsync() => dataSource.IsValueCreated ? dataSource.Value.DisposeAsync() : ValueTask.CompletedTask;

    private DateTimeOffset Now() => AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow()));

    // ------------------------------------------------------------------ create

    /// <summary>Creates the one emergency account: refused when any row already carries the flag (the partial unique index is the database-level twin) or the login is taken. Authorization: an Approved <c>emergency.create</c> request bound to the login, or a DR token.</summary>
    public async Task<EmergencyResult> CreateAsync(string login, EmergencyAuthorization auth, string executedBy, CancellationToken ct = default)
    {
        CheckExecutor(executedBy);
        if (!LoginName.TryNormalize(login, out var normalized)) return await RefuseAsync("emergency.create", "login_invalid", executedBy, null, ct);
        if (!auth.IsValid) return await RefuseAsync("emergency.create", "authorization_invalid", executedBy, null, ct);

        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await LockAsync(conn, tx, ct);
        var now = Now();
        string? cause = null;
        if (await ScalarAsync<bool>(conn, tx, $"SELECT EXISTS (SELECT 1 FROM {U.Table} WHERE {EF.IsEmergency})", ct)) cause = "emergency_exists";   // ANY row with the flag refuses, authentic or not (fail closed)
        else if (await ScalarAsync<bool>(conn, tx, $"SELECT EXISTS (SELECT 1 FROM {U.Table} WHERE {U.Login} = @l)", ct, ("l", normalized))) cause = "login_taken";
        if (cause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.create", cause, executedBy, null, ct); }

        var receipts = new List<AuditReceipt>();
        var (authCause, how, signers) = await AuthorizeAsync(auth, ApprovalOperation.EmergencyCreate, "emergency.create", EmergencyApprovals.CreatePayload(normalized), null, conn, tx, receipts, ct);
        if (authCause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.create", authCause, executedBy, null, ct); }

        var id = Guid.NewGuid();
        var (password, secret) = NewCredentials();
        var hash = passwords.Hash(password);
        var row = UserRow.ForNewEmergencyUser(identityKeys, id, normalized, hash);
        await using (var ins = new NpgsqlCommand(
            $"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc},{M.State},{M.StateChangedAtUtc},{EF.IsEmergency},{UT.KeyId},{UT.Tag}) " +
            "VALUES (@id,@l,'Emergency account',@h,@s,false,@n,@n,@n,@m,@n,true,@k,@g)", conn, tx))
        {
            ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("l", normalized); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("s", row.State);
            ins.Parameters.AddWithValue("n", now); ins.Parameters.AddWithValue("m", row.MfaState); ins.Parameters.AddWithValue("k", row.KeyId!); ins.Parameters.AddWithValue("g", row.Tag!);
            try { await ins.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)          // a racing user creation with the same login, or a racing flagged row: an audited refusal, never an unhandled error (review L-5)
            {
                await tx.RollbackAsync(ct);
                return await RefuseAsync("emergency.create", "login_taken", executedBy, null, ct);
            }
        }
        await IdentityAnchors.WriteAsync(conn, tx, identityKeys, IdentityAnchors.KindUser, id, 0, ct);
        await InsertActiveSecretAsync(conn, tx, id, secret, now, ct);
        var epoch = await EpochAsync(conn, tx, ct);
        receipts.Add(await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(EmergencyAuditEvents.Created, null, id, null,
            OfflineOperator.Append($"operation: emergency.create; authorization: {how}; signers: {signers}; epoch: {epoch}; executor: {executedBy}", null)), ct));
        await audit.CommitAsync(tx, receipts, ct);
        var delivered = await AlertAsync(receipts[^1], SecurityNoticeCatalog.EmergencyCreated, id, ct);
        return new EmergencyResult(true, null, password, SecretText(secret), null, delivered);
    }

    // ------------------------------------------------------------------ activate

    /// <summary>
    /// Opens a bounded window (1 to 120 minutes, no extension): the account becomes Active. Authorization is a DR token ONLY (Q): the emergency account exists for when administrators are unavailable. Refused unless the account is authentic, Disabled,
    /// enrolled and its custody material was sealed in the CURRENT restore epoch (after any system restore it stays unusable until <see cref="RotateAsync"/>). The window end is recorded in the audit event; <see cref="ExpireDueAsync"/> closes it.
    /// </summary>
    public async Task<EmergencyResult> ActivateAsync(int minutes, string reason, EmergencyAuthorization auth, string executedBy, CancellationToken ct = default)
    {
        CheckExecutor(executedBy);
        if (minutes is < MinMinutes or > MaxMinutes) return await RefuseAsync("emergency.activate", "minutes_invalid", executedBy, null, ct);
        var safeReason = SafeReason(reason);
        if (safeReason is null) return await RefuseAsync("emergency.activate", "reason_invalid", executedBy, null, ct);
        if (!auth.IsValid || auth.Claim is not null) return await RefuseAsync("emergency.activate", "dr_token_required", executedBy, null, ct);

        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await LockAsync(conn, tx, ct);
        var now = Now();
        var (row, cause) = await LoadAuthenticAsync(conn, tx, ct);
        if (cause is null && row!.State != (short)UserState.Disabled) cause = row.State == (short)UserState.Active ? "already_active" : "not_disabled";
        else if (cause is null && row!.MfaState != (short)MfaState.Enrolled) cause = "mfa_not_enrolled";
        else if (cause is null && await CustodyEpochAsync(conn, tx, row!.Id, ct) != await EpochAsync(conn, tx, ct)) cause = "rotation_required";
        if (cause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.activate", cause, executedBy, row?.Id, ct); }

        var receipts = new List<AuditReceipt>();
        var (authCause, how, signers) = await AuthorizeAsync(auth, null, "emergency.activate", null, row!.Id, conn, tx, receipts, ct);
        if (authCause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.activate", authCause, executedBy, row.Id, ct); }

        var until = now.AddMinutes(minutes);
        var changed = await UserRow.ChangeAsync(conn, tx, identityKeys, row.Id, async () =>
        {
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {U.State} = 0, {U.StateChangedAtUtc} = @n WHERE {U.Id} = @u AND {U.State} = 1 AND {EF.IsEmergency}", conn, tx);
            up.Parameters.AddWithValue("n", now); up.Parameters.AddWithValue("u", row.Id);
            return await up.ExecuteNonQueryAsync(ct) == 1;
        }, bump: true, requireValid: true, ct);
        if (!changed) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.activate", "emergency_changed", executedBy, row.Id, ct); }
        receipts.Add(await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(EmergencyAuditEvents.Activated, null, row.Id, null,
            OfflineOperator.Append($"operation: emergency.activate; authorization: {how}; signers: {signers}; minutes: {minutes}; until: {EmergencyText.Time(until)}; reason: {safeReason}; executor: {executedBy}", null)), ct));
        await audit.CommitAsync(tx, receipts, ct);
        var delivered = await AlertAsync(receipts[^1], SecurityNoticeCatalog.EmergencyActivated, row.Id, ct);
        return new EmergencyResult(true, null, Until: until, AlertDelivered: delivered);
    }

    // ------------------------------------------------------------------ deactivate / expire

    /// <summary>
    /// Ends a window (the operator on the host; it only removes access): the account returns to Disabled, EVERY session is revoked, and the password and TOTP secret are rotated (a used credential is never reusable); the NEW custody material is
    /// returned once for sealing. Refused when the account is not Active.
    /// </summary>
    public Task<EmergencyResult> DeactivateAsync(string executedBy, CancellationToken ct = default) => DeactivateCoreAsync(executedBy, "operator", ct);

    /// <summary>Deactivates the account when its latest activation window (read from the audit stream) has ended and no later deactivation exists. Returns null when nothing is due. The new custody material is returned once.</summary>
    public async Task<EmergencyResult?> ExpireDueAsync(string executedBy, CancellationToken ct = default)
    {
        CheckExecutor(executedBy);
        await using (var conn = await dataSource.Value.OpenConnectionAsync(ct))
        {
            var id = await ScalarAsync<Guid?>(conn, null, $"SELECT {U.Id} FROM {U.Table} WHERE {EF.IsEmergency} AND {U.State} = 0", ct);
            if (id is null) return null;
            var until = await LatestActivationUntilAsync(conn, null, id.Value, ct);
            if (until is { } u && u > Now()) return null;                          // the window is still open
            // no readable activation event, or a window that ended: an Active emergency account without a running window is closed (fail closed)
        }
        var closed = await DeactivateCoreAsync(executedBy, "expired", ct, onlyIfWindowEnded: true);
        return closed.Cause == WindowOpen ? null : closed;                         // a window (re)opened between the unlocked read above and the lock: nothing is closed and nothing is audited (review L-6 of T-IDN-002)
    }

    /// <summary>Internal cause of <see cref="ExpireDueAsync"/>: under the lock the activation window turned out to be still open (not audited, not a refusal).</summary>
    private const string WindowOpen = "window_open";

    private async Task<EmergencyResult> DeactivateCoreAsync(string executedBy, string why, CancellationToken ct, bool onlyIfWindowEnded = false)
    {
        CheckExecutor(executedBy);
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await LockAsync(conn, tx, ct);
        var now = Now();
        var (row, cause) = await LoadAuthenticAsync(conn, tx, ct, requireAuthentic: false, allowAdministrator: true);   // the access-REMOVING path still disables a tampered row (review L-2)
        if (cause is null && row!.State != (short)UserState.Active) cause = "not_active";
        if (cause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.deactivate", cause, executedBy, row?.Id, ct); }
        if (onlyIfWindowEnded && await LatestActivationUntilAsync(conn, tx, row!.Id, ct) is { } openUntil && openUntil > now) { await tx.RollbackAsync(ct); return EmergencyResult.Refused(WindowOpen); }   // re-read UNDER the lock (L-6)

        var valid = row!.IsValid(identityKeys);
        var (password, secret) = NewCredentials();
        var hash = passwords.Hash(password);
        var changed = await UserRow.ChangeAsync(conn, tx, identityKeys, row.Id, async () =>
        {
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {U.State} = 1, {U.StateChangedAtUtc} = @n, {U.PasswordHash} = @h, {U.PasswordChangedAtUtc} = @n WHERE {U.Id} = @u AND {U.State} = 0 AND {EF.IsEmergency}", conn, tx);
            up.Parameters.AddWithValue("n", now); up.Parameters.AddWithValue("h", hash); up.Parameters.AddWithValue("u", row.Id);
            return await up.ExecuteNonQueryAsync(ct) == 1;
        }, bump: true, requireValid: false, ct);                                    // a row that does not verify is still DISABLED (a security-reducing writer), but never re-blessed by ChangeAsync
        if (!changed) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.deactivate", "emergency_changed", executedBy, row.Id, ct); }
        var revoked = await IdentityStore.RevokeUserSessionsAsync(conn, tx, identityKeys, row.Id, SessionRevocation.Administrative, null, now, ct, bumpRevision: false);   // reason EmergencyEnded needs a migration (REQUESTS.md R-2); Administrative is the closest existing one
        await RotateSecretAsync(conn, tx, row.Id, secret, now, ct);
        var epoch = await EpochAsync(conn, tx, ct);
        var receipt = await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(EmergencyAuditEvents.Deactivated, null, row.Id, null,
            OfflineOperator.Append($"operation: emergency.deactivate; cause: {why}; sessions_revoked: {revoked}; credentials: rotated; epoch: {epoch}; authentic: {(valid ? "yes" : "no")}; executor: {executedBy}", null)), ct);
        await audit.CommitAsync(tx, receipt, ct);
        var delivered = await AlertAsync(receipt, SecurityNoticeCatalog.EmergencyDeactivated, row.Id, ct);
        return new EmergencyResult(true, null, valid ? password : null, valid ? SecretText(secret) : null, null, delivered);
    }

    // ------------------------------------------------------------------ rotate

    /// <summary>Re-seals the custody material (after use, or after a system restore): new password and TOTP secret, the account stays Disabled. Authorization: an Approved <c>emergency.rotate</c> request bound to the account, or a DR token. Refused while the account is Active.</summary>
    public async Task<EmergencyResult> RotateAsync(EmergencyAuthorization auth, string executedBy, CancellationToken ct = default)
    {
        CheckExecutor(executedBy);
        if (!auth.IsValid) return await RefuseAsync("emergency.rotate", "authorization_invalid", executedBy, null, ct);
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await LockAsync(conn, tx, ct);
        var now = Now();
        var (row, cause) = await LoadAuthenticAsync(conn, tx, ct);
        if (cause is null && row!.State != (short)UserState.Disabled) cause = "not_disabled";
        else if (cause is null && row!.MfaState != (short)MfaState.Enrolled) cause = "mfa_not_enrolled";
        if (cause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.rotate", cause, executedBy, row?.Id, ct); }

        var receipts = new List<AuditReceipt>();
        var (authCause, how, signers) = await AuthorizeAsync(auth, ApprovalOperation.EmergencyRotate, "emergency.rotate", EmergencyApprovals.RotatePayload(row!.Id), row.Id, conn, tx, receipts, ct);
        if (authCause is not null) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.rotate", authCause, executedBy, row.Id, ct); }

        var (password, secret) = NewCredentials();
        var hash = passwords.Hash(password);
        var changed = await UserRow.ChangeAsync(conn, tx, identityKeys, row.Id, async () =>
        {
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {U.PasswordHash} = @h, {U.PasswordChangedAtUtc} = @n WHERE {U.Id} = @u AND {U.State} = 1 AND {EF.IsEmergency}", conn, tx);
            up.Parameters.AddWithValue("n", now); up.Parameters.AddWithValue("h", hash); up.Parameters.AddWithValue("u", row.Id);
            return await up.ExecuteNonQueryAsync(ct) == 1;
        }, bump: true, requireValid: true, ct);
        if (!changed) { await tx.RollbackAsync(ct); return await RefuseAsync("emergency.rotate", "emergency_changed", executedBy, row.Id, ct); }
        await IdentityStore.RevokeUserSessionsAsync(conn, tx, identityKeys, row.Id, SessionRevocation.Administrative, null, now, ct, bumpRevision: false);
        await RotateSecretAsync(conn, tx, row.Id, secret, now, ct);
        var epoch = await EpochAsync(conn, tx, ct);
        receipts.Add(await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(EmergencyAuditEvents.Rotated, null, row.Id, null,
            OfflineOperator.Append($"operation: emergency.rotate; authorization: {how}; signers: {signers}; credentials: rotated; epoch: {epoch}; executor: {executedBy}", null)), ct));
        await audit.CommitAsync(tx, receipts, ct);
        var delivered = await AlertAsync(receipts[^1], SecurityNoticeCatalog.EmergencyRotated, row.Id, ct);
        return new EmergencyResult(true, null, password, SecretText(secret), null, delivered);
    }

    // ------------------------------------------------------------------ internals

    /// <summary>Authorizes inside the caller's transaction. The approval claim comes FIRST (its contract: before any audit event of the transaction). A DR token is verified by the verifier (which consumes its nonce). Returns (cause, how, signer ids).</summary>
    private async Task<(string? Cause, string How, string Signers)> AuthorizeAsync(EmergencyAuthorization auth, ApprovalOperation? operation, string op, ApprovalPayload? payload, Guid? target,
        NpgsqlConnection conn, NpgsqlTransaction tx, List<AuditReceipt> receipts, CancellationToken ct)
    {
        if (auth.Claim is { } claim)
        {
            if (approvals is null || operation is null || payload is null) return ("approval_unavailable", "approval", "");
            var claimed = await approvals.ClaimAsync(conn, tx, claim, operation.Value, payload, ct);
            if (!claimed.IsOk) return (claimed.Code ?? "approval_refused", "approval", "");
            receipts.Add(claimed.Value!);
            return (null, "approval", "");
        }
        var verdict = await verifier.VerifyAsync(auth.DrToken!, new DrTokenExpectation(op, target, null), ct);
        return verdict.Accepted ? (null, "dr-token", string.Join(",", verdict.SignerKeyIds.Select(EmergencyText.Safe)) + "; nonce: " + EmergencyText.SafeNonce(verdict.Nonce)) : (verdict.Code, "dr-token", "");
    }

    private async Task<(UserRow? Row, string? Cause)> LoadAuthenticAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct, bool requireAuthentic = true, bool allowAdministrator = false)
    {
        UserRow? row = null;
        await using (var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {U.Table} u WHERE u.{EF.IsEmergency} FOR NO KEY UPDATE", conn, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct)) if (await r.ReadAsync(ct)) row = UserRow.Read(r);
        if (row is null) return (null, "no_emergency_account");
        if (requireAuthentic && row.TrustedEmergency(identityKeys) != true) return (row, "emergency_row_not_authentic");
        if (row.IsAdministrator && !allowAdministrator) return (row, "emergency_is_administrator");        // never allowed (D-575 follow-up L3): defence in depth, refused by creation as well
        return (row, null);
    }

    private static (string Password, byte[] Secret) NewCredentials() => (new string(RandomNumberGenerator.GetItems<char>(Alphabet.AsSpan(), PasswordLength)), RandomNumberGenerator.GetBytes(20));

    private static string SecretText(byte[] secret) => Totp.ToBase32(secret);

    private async Task InsertActiveSecretAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, byte[] secret, DateTimeOffset now, CancellationToken ct)
    {
        var secretId = Guid.NewGuid();
        var stored = protector.Protect(userId, secretId, secret);
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {TO.Table} ({TO.SecretId}, {TO.UserId}, {TO.Cipher}, {TO.Nonce}, {TO.Tag}, {TO.KekId}, {TO.State}, {TO.CreatedAtUtc}, {TO.ConfirmedAtUtc}) VALUES (@id, @u, @c, @n, @t, @k, 1, @at, @at)", conn, tx);
        ins.Parameters.AddWithValue("id", secretId); ins.Parameters.AddWithValue("u", userId); ins.Parameters.AddWithValue("c", stored.Cipher); ins.Parameters.AddWithValue("n", stored.Nonce);
        ins.Parameters.AddWithValue("t", stored.Tag); ins.Parameters.AddWithValue("k", stored.KekId); ins.Parameters.AddWithValue("at", now);
        await ins.ExecuteNonQueryAsync(ct);
    }

    private async Task RotateSecretAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, byte[] secret, DateTimeOffset now, CancellationToken ct)
    {
        await using (var revoke = new NpgsqlCommand($"UPDATE {TO.Table} SET {TO.State} = 2 WHERE {TO.UserId} = @u AND {TO.State} IN (0, 1)", conn, tx))
        {
            revoke.Parameters.AddWithValue("u", userId);
            await revoke.ExecuteNonQueryAsync(ct);
        }
        await InsertActiveSecretAsync(conn, tx, userId, secret, now, ct);
    }

    private static async Task<long> EpochAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {RM.Epoch} FROM {RM.Table} ORDER BY {RM.Epoch} DESC LIMIT 1", conn, tx);
        return await cmd.ExecuteScalarAsync(ct) is long e ? e : 0;
    }

    /// <summary>The restore epoch recorded by the latest custody event (created or rotated) of the account; -1 when none is readable (fail closed: never equal to a real epoch).</summary>
    private static async Task<long> CustodyEpochAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, CancellationToken ct)
    {
        var detail = await LatestDetailAsync(conn, tx, userId, [EmergencyAuditEvents.Created, EmergencyAuditEvents.Rotated], ct);   // custody = a create or an APPROVED rotation only: a deactivation (operator only) never re-seals after a restore (review L-1)
        return detail is not null && TryField(detail, "epoch", out var e) && long.TryParse(e, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1;
    }

    private static async Task<DateTimeOffset?> LatestActivationUntilAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid userId, CancellationToken ct)
    {
        var detail = await LatestDetailAsync(conn, tx, userId, [EmergencyAuditEvents.Activated], ct);
        return detail is not null && TryField(detail, "until", out var u) && DateTimeOffset.TryParseExact(u, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : null;
    }

    private static async Task<string?> LatestDetailAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid userId, short[] types, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {Ev.Detail} FROM {Ev.Table} WHERE {Ev.StreamKey} = @s AND {Ev.TargetUserId} = @u AND {Ev.EventType} = ANY(@t) ORDER BY {Ev.Seq} DESC LIMIT 1", conn, tx);
        cmd.Parameters.AddWithValue("s", AuditStream.System.Key); cmd.Parameters.AddWithValue("u", userId); cmd.Parameters.AddWithValue("t", types);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>Reads <c>name: value;</c> out of an audit detail written by this class.</summary>
    internal static bool TryField(string detail, string name, out string value)
    {
        value = "";
        var key = name + ": ";
        var i = detail.IndexOf(key, StringComparison.Ordinal);
        if (i < 0 || (i > 0 && detail[i - 1] != ' ')) return false;
        var end = detail.IndexOf(';', i + key.Length);
        value = (end < 0 ? detail[(i + key.Length)..] : detail[(i + key.Length)..end]).Trim();
        return value.Length > 0;
    }

    private static string? SafeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > MaxReasonLength) return null;
        var t = new string(reason.Trim().Select(c => char.IsControl(c) || c == ';' ? ' ' : c).ToArray());
        return t.Length == 0 ? null : t;
    }

    private static void CheckExecutor(string executedBy) { if (string.IsNullOrWhiteSpace(executedBy) || executedBy.Length > 200) throw new ArgumentException("The executor is 1 to 200 characters.", nameof(executedBy)); }

    private static async Task LockAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 4))", conn, tx);
        cmd.Parameters.AddWithValue("k", LockName);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection conn, NpgsqlTransaction? tx, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        foreach (var (n, v) in parameters) cmd.Parameters.AddWithValue(n, v);
        var o = await cmd.ExecuteScalarAsync(ct);
        return o is null or DBNull ? default! : (T)o;
    }

    /// <summary>A refusal is audited in its own transaction (nothing else is written): the operation, the stable cause and the executor; never a credential, token or code.</summary>
    private async Task<EmergencyResult> RefuseAsync(string op, string cause, string executedBy, Guid? target, CancellationToken ct)
    {
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var receipt = await audit.AppendAsync(conn, tx, AuditStream.System, Now(), new AuditEventData(EmergencyAuditEvents.Refused, null, target, null,
            OfflineOperator.Append($"operation: {op}; cause: {EmergencyText.Safe(cause)}; executor: {executedBy}", null)), ct);
        await audit.CommitAsync(tx, receipt, ct);
        return EmergencyResult.Refused(cause);
    }

    /// <summary>The in-app alert for administrators, written AFTER the audit commit in its own transaction: a failed delivery never blocks or rolls back the audit event; it returns false so the tool surfaces it (the audit event id is the pointer).</summary>
    private async Task<bool> AlertAsync(AuditReceipt receipt, short code, Guid subject, CancellationToken ct)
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
            ins.Parameters.AddWithValue("id", Guid.NewGuid()); ins.Parameters.AddWithValue("n", Now()); ins.Parameters.AddWithValue("su", subject); ins.Parameters.AddWithValue("c", code); ins.Parameters.AddWithValue("e", eventId.Value);
            await ins.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { return false; }
    }
}
