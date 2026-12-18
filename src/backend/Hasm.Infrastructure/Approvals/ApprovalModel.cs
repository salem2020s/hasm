using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Approvals;

/// <summary>
/// The closed enumeration of operations the independent-approval framework covers (Phase 4.1 S4, docs/PHASE-4.1.md section 7, docs/PHASE-4.1-S4-PLAN.md section 5). Persisted values: NEVER renumbered, never reused; the database CHECK
/// allows 1..8. <see cref="RoleGrantSensitive"/> (S4a) and <see cref="UpdateApply"/> (Phase 4.4 CT-1) have a consumer: claiming any other operation is refused <c>operation_not_wired</c> until its slice registers one.
/// </summary>
public enum ApprovalOperation : short
{
    MfaRecovery = 1, RoleGrantSensitive = 2, EncryptionKeyRetire = 3, RestoreExecute = 4, EmergencyCreate = 5, EmergencyRotate = 6, DrKeysChange = 7, UpdateApply = 8,
}

/// <summary>Persisted values; the database state machine allows Pending to {Approved, Rejected, Cancelled, Expired} and Approved to {Executed, Cancelled, Expired}.</summary>
public enum ApprovalStatus : short { Pending = 0, Approved = 1, Rejected = 2, Cancelled = 3, Executed = 4, Expired = 5 }

/// <summary>System-stream audit event codes of the approval framework (allocated for Phase 4.1 S4: 1341..1349; persisted, never renumbered, never shared). Details carry ids, the operation code and the cause only: never a payload, key, tag or code.</summary>
public static class ApprovalAuditEvents
{
    public const short Requested = 1341, Approved = 1342, Rejected = 1343, Cancelled = 1344, Expired = 1345, Executed = 1346, IntegrityRefused = 1347, RestoreEpochRecorded = 1348, FirstGrantRefused = 1349,
        /// <summary>D-536 (OQ-8): the permanent marker of a company's genuine initial provisioning was written with the first Company Administrator grant / an attempt was refused because the marker or an administrator history exists.</summary>
        InitialBootstrapConsumed = 1350, InitialBootstrapRefused = 1351,
        /// <summary>OQ-9 option A: the permanent one-time marker of the second identity administrator was written / an attempt was refused (cause in the detail; never a code or secret).</summary>
        SecondAdministratorBootstrapped = 1352, SecondAdministratorRefused = 1353;
}

/// <summary>Per-operation rules that are not accounting policy: the operation code, whether the target is a user (the approver may not be the target), whether the approver must enter evidence, the cooling-off between approval and execution and the lifetime. Configurable defaults, see plan OQ-3.</summary>
public sealed record ApprovalOperationPolicy(string Code, bool TargetIsUser, bool EvidenceRequired, TimeSpan CoolingOff, TimeSpan Lifetime, bool Wired)
{
    public static ApprovalOperationPolicy For(ApprovalOperation operation) => operation switch
    {
        ApprovalOperation.RoleGrantSensitive => new("role.grant.sensitive", true, false, TimeSpan.Zero, TimeSpan.FromHours(72), true),
        ApprovalOperation.MfaRecovery => new("mfa.recovery", true, true, TimeSpan.FromHours(4), TimeSpan.FromHours(72), false),
        ApprovalOperation.EncryptionKeyRetire => new("encryption.key.retire", false, false, TimeSpan.Zero, TimeSpan.FromHours(72), false),
        ApprovalOperation.RestoreExecute => new("restore.execute", false, false, TimeSpan.Zero, TimeSpan.FromHours(72), false),
        ApprovalOperation.EmergencyCreate => new("emergency.create", false, false, TimeSpan.Zero, TimeSpan.FromHours(72), true),
        ApprovalOperation.EmergencyRotate => new("emergency.rotate", false, false, TimeSpan.Zero, TimeSpan.FromHours(72), true),
        ApprovalOperation.DrKeysChange => new("dr.keys.change", false, false, TimeSpan.Zero, TimeSpan.FromHours(72), false),
        ApprovalOperation.UpdateApply => new("update.apply", false, false, TimeSpan.Zero, TimeSpan.FromHours(72), true),   // Phase 4.4 CT-1 (D-232): consumed by ApprovalServiceUpdateGate at the start of update-apply
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };
}

/// <summary>The parameters a request is bound to: canonical JSON (UTF-8, fixed property order, no whitespace, lowercase hyphenated ids), its SHA-256 and the target reference. A consumer rebuilds this from ITS OWN arguments and the hash must equal the stored one.</summary>
public sealed record ApprovalPayload(string Json, byte[] Hash, string? TargetRef)
{
    public const int MaxBytes = 4000;

    private static ApprovalPayload Of(string json, string? target) => new(json, SHA256.HashData(Encoding.UTF8.GetBytes(json)), target);

    /// <summary>The grant of a privileged role to a user in a company (operation <see cref="ApprovalOperation.RoleGrantSensitive"/>).</summary>
    public static ApprovalPayload RoleGrant(Guid companyId, Guid roleId, Guid userId) =>
        Of($"{{\"company\":\"{companyId:D}\",\"kind\":\"role-grant\",\"role\":\"{roleId:D}\",\"user\":\"{userId:D}\"}}", userId.ToString("D"));

    /// <summary>Preview 18: the grant of a privileged preset to a user at ONE branch or warehouse (offline <c>grant-preset</c>); the scope is part of the bound parameters, so an approval for one branch can never be used for another or company-wide.</summary>
    public static ApprovalPayload ScopedRoleGrant(Guid companyId, Guid roleId, Guid userId, Hasm.Infrastructure.Access.ScopeKind scope, Guid scopeId) =>
        scope is Hasm.Infrastructure.Access.ScopeKind.Branch or Hasm.Infrastructure.Access.ScopeKind.Warehouse && scopeId != Guid.Empty
            ? Of($"{{\"company\":\"{companyId:D}\",\"kind\":\"role-grant-scoped\",\"role\":\"{roleId:D}\",\"scope\":\"{(scope == Hasm.Infrastructure.Access.ScopeKind.Branch ? "branch" : "warehouse")}\",\"scope-id\":\"{scopeId:D}\",\"user\":\"{userId:D}\"}}", userId.ToString("D"))
            : throw new ArgumentException("A scoped role grant names a branch or a warehouse.", nameof(scope));

    /// <summary>Re-activation of an identity administrator (it restores central privilege, so it is a role grant, plan section 7).</summary>
    public static ApprovalPayload AdministratorReactivation(Guid userId) =>
        Of($"{{\"kind\":\"administrator-reactivation\",\"state\":\"active\",\"user\":\"{userId:D}\"}}", userId.ToString("D"));

    /// <summary>A payload of a later slice's operation (S5 and after): the caller supplies already canonical JSON; it must be valid UTF-8 text within the size limit and contain no secret by contract.</summary>
    public static ApprovalPayload Custom(string canonicalJson, string? targetRef)
    {
        if (string.IsNullOrWhiteSpace(canonicalJson) || Encoding.UTF8.GetByteCount(canonicalJson) > MaxBytes) throw new ArgumentException("A payload must be 1 to 4000 bytes.", nameof(canonicalJson));
        if (targetRef is { Length: > 200 }) throw new ArgumentException("The target reference is at most 200 characters.", nameof(targetRef));
        return Of(canonicalJson, targetRef);
    }
}

/// <summary>The acting person as the SESSION knows them: the user id, when their second factor was last verified in this session and whether it is the emergency account (never a requester or approver, M5). Never built from a request body.</summary>
public sealed record ApprovalActor(Guid UserId, DateTimeOffset? MfaVerifiedAtUtc, bool IsEmergency = false);

/// <summary>A request as stored, with the integrity verdict of this read. <see cref="IntegrityOk"/> false means the MAC, the payload hash or the key failed: such a row is never acted on.</summary>
public sealed record ApprovalRequestView(
    Guid Id, ApprovalOperation Operation, string? TargetRef, string Payload, byte[] PayloadHash, Guid RequestedBy, DateTimeOffset RequestedAtUtc, DateTimeOffset ExpiresAtUtc, DateTimeOffset NotBeforeUtc,
    ApprovalStatus Status, Guid? ApprovedBy, DateTimeOffset? ApprovedAtUtc, string? Evidence, byte[]? EnrolmentCodeHash, Guid? ClosedBy, DateTimeOffset? ClosedAtUtc, DateTimeOffset? ExecutedAtUtc, string? ExecutedBy,
    long RestoreEpoch, Guid RestoreEpochId, int Revision, string MacKeyId, bool IntegrityOk);

/// <summary>Outcome of an approval operation: a stable machine-readable <see cref="Code"/> on refusal (never a message), the value on success.</summary>
public sealed record ApprovalResult<T>(bool IsOk, string? Code, T? Value)
{
    public static ApprovalResult<T> Ok(T value) => new(true, null, value);
    public static ApprovalResult<T> Fail(string code) => new(false, code, default);
}

/// <summary>
/// The caller's side of single use: the id of an Approved request and who executes it (a user id, or <c>admin-tool:&lt;os-user&gt;@&lt;host&gt;</c>). The consumer builds one and passes it into the transaction that performs the operation
/// (<see cref="AccessService"/> offline grants, the state change of an administrator); the claim happens in THAT transaction, so the operation and the consumption commit or roll back together.
/// </summary>
public sealed record ApprovalClaim(ApprovalService Service, Guid RequestId, string ExecutedBy)
{
    /// <summary>The stable refusal code of the last claim attempt (set by the consumer when <see cref="ApprovalService.ClaimAsync"/> refused); null when none.</summary>
    public string? RefusalCode { get; set; }

    /// <summary>The user who executes the operation when it is a signed-in user (the API, audit 5.2 SA-01): the claim refuses <c>executor_is_approver</c> and <c>executor_is_target</c>. Null for the administrative tool, whose executor is an OS account.</summary>
    public Guid? ExecutorUserId { get; init; }

    /// <summary>Set by a SUCCESSFUL claim: who approved and who requested the consumed request (the consumer may apply further independence rules in the same transaction, e.g. the approver must not hold the role being widened).</summary>
    public Guid? ApprovedBy { get; set; }
    public Guid? RequestedBy { get; set; }

    /// <summary>The executor text of an administrative-tool run: <c>admin-tool:&lt;os-user&gt;@&lt;host&gt;</c> (D-099), bounded and reduced to a safe character set.</summary>
    public static string AdminToolExecutor()
    {
        var host = Security.OfflineOperator.Sanitize(Environment.MachineName);
        var user = Security.OfflineOperator.Sanitize(Environment.UserName);
        var text = $"admin-tool:{user}@{host}";
        return text.Length <= 200 ? text : text[..200];
    }
}

/// <summary>The authentication code of the permanent bootstrap marker of a company (D-536): the same audit-key domain as the approval rows, over every column but the tag, with its own label.</summary>
public static class CompanyBootstrapMarker
{
    public const string MacDomain = "hasm.company-bootstrap.v1";

    public static byte[] Compute(Hasm.Infrastructure.Audit.AuditKeyHandle key, Guid companyId, Guid userId, DateTimeOffset consumedAtUtc, string consumedBy) =>
        key.ApprovalMac(new Security.MacInput(MacDomain).Add(companyId).Add(userId).Add(consumedAtUtc).Add(consumedBy).Add(key.Id).ToBytes());
}

/// <summary>The authentication code of the permanent one-time marker of the second identity administrator bootstrap (OQ-9 option A): the audit-key domain of the other markers, over every column but the tag, with its own label.</summary>
public static class AdminBootstrapMarker
{
    public const string MacDomain = "hasm.admin-bootstrap.v1";

    public static byte[] Compute(Hasm.Infrastructure.Audit.AuditKeyHandle key, Guid userId, Guid operatorId, DateTimeOffset consumedAtUtc, string consumedBy) =>
        key.ApprovalMac(new Security.MacInput(MacDomain).Add(1L).Add(userId).Add(operatorId).Add(consumedAtUtc).Add(consumedBy).Add(key.Id).ToBytes());
}
