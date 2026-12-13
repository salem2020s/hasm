using System.Security.Cryptography;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>The approval payload of <c>update.apply</c> (D-232, owner Q2): bound to the exact package (SHA-256 of the file) and platform, so an approval for one package cannot run another. Canonical JSON, fixed property order.</summary>
public static class UpdateApprovalPayload
{
    public const string Kind = "update-apply";

    public static string PackageSha256(string packagePath)
    {
        using var fs = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(fs));
    }

    public static ApprovalPayload For(string packageSha256, string platform)
    {
        if (packageSha256.Length != 64 || !packageSha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')) throw new ArgumentException("A package digest is 64 lowercase hex characters.", nameof(packageSha256));
        if (platform.Length is 0 or > 32 || !platform.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) throw new ArgumentException("A platform is a short identifier.", nameof(platform));
        return ApprovalPayload.Custom($"{{\"kind\":\"{Kind}\",\"package\":\"{packageSha256}\",\"platform\":\"{platform}\"}}", "update:" + packageSha256[..16]);
    }
}

/// <summary>
/// The D-232 gate: the request is consumed (single use, Approved to Executed) in its own system-database transaction together with its audit event, bound to the package payload hash; the executing operator is the MFA-proven named administrator and
/// may be neither the approver. Nothing here runs unless the caller already proved the operator (<see cref="OperatorMfaProof"/>). Returns the stable refusal code of the framework (<c>approval_not_found</c>, <c>not_approved</c>, <c>payload_mismatch</c>, <c>expired</c>,
/// <c>already_executed</c>, <c>executor_is_approver</c>, ...) or null when consumed.
/// </summary>
public sealed class ApprovalServiceUpdateGate(ApprovalService approvals, AuditTrail trail, string systemConnectionString, ApprovalActor operatorActor, Guid requestId) : IUpdateApprovalGate
{
    public async Task<string?> ClaimAsync(UpdateApprovalContext context, CancellationToken ct)
    {
        ApprovalPayload payload;
        try { payload = UpdateApprovalPayload.For(context.PackageSha256, context.Platform); }
        catch (ArgumentException) { return UpdateDbCodes.InvalidPayload; }
        await using var conn = new NpgsqlConnection(systemConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var claim = new ApprovalClaim(approvals, requestId, ApprovalClaim.AdminToolExecutor()) { ExecutorUserId = operatorActor.UserId };
        var result = await approvals.ClaimAsync(conn, tx, claim, ApprovalOperation.UpdateApply, payload, ct);
        if (!result.IsOk) return result.Code ?? "approval_refused";
        await trail.CommitAsync(tx, result.Value!, ct);       // the consumption and its audit event commit together
        return null;
    }
}

/// <summary>The gate of a command run without a valid operator proof or request id: it always refuses (fail closed) and never touches the database.</summary>
public sealed class RefusingUpdateApprovalGate(string code) : IUpdateApprovalGate
{
    public Task<string?> ClaimAsync(UpdateApprovalContext context, CancellationToken ct) => Task.FromResult<string?>(code);
}
