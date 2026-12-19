using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Security;
using Npgsql;

namespace Hasm.Infrastructure.Approvals;

/// <summary>What a DR custodian-quorum token must prove for ONE operation on ONE target (docs/PHASE-4.1.md section 9). The verifier of Phase 4.1 slice S7 will fill this in; S4 only fixes the seam.</summary>
public sealed record DrTokenExpectation(string Operation, Guid? TargetUserId, Guid? CompanyId);

public sealed record DrTokenVerdict(bool Accepted, string Code, IReadOnlyList<string> SignerKeyIds, string? Nonce = null)
{
    public static DrTokenVerdict Refused(string code) => new(false, code, []);
}

/// <summary>The DR-token verifier seam (S7 implements it: threshold of distinct registered keys, window, installation id, restore epoch, never-used nonce).</summary>
public interface IDrTokenVerifier
{
    Task<DrTokenVerdict> VerifyAsync(string token, DrTokenExpectation expectation, CancellationToken ct);
}

/// <summary>The only verifier that exists before S7: it refuses EVERY token, whatever it contains. There is no configuration key, environment variable, option or constructor switch that makes it accept (a test pins that).</summary>
public sealed class UnavailableDrTokenVerifier : IDrTokenVerifier
{
    public Task<DrTokenVerdict> VerifyAsync(string token, DrTokenExpectation expectation, CancellationToken ct) => Task.FromResult(DrTokenVerdict.Refused("dr_verifier_unavailable"));
}

/// <summary>
/// The first-grant path of H2 (LEAD D-105, plan section 8): when independent approval is impossible because no eligible approver exists, a privileged first grant is made through the administrative tool with a DR custodian-quorum token. Phase 4.1
/// S4 ships it FAIL CLOSED: the grant is never made. Two independent layers refuse: (1) the verifier of this slice refuses every token; (2) even a verifier that accepted would reach <see cref="GrantAfterVerificationAsync"/>, which does not exist before S7
/// and refuses. "No eligible approver" is computed SERVER-SIDE under a lock at the time of the call and is never a caller flag. Every refusal is audited with the operator identity. Phase 4.1 is not complete until S7.
/// </summary>
public sealed class FirstGrantService
{
    private readonly ApprovalService approvals;
    private readonly IDrTokenVerifier verifier;
    private readonly AuditTrail audit;
    private readonly string connectionString;
    private readonly TimeProvider clock;

    /// <summary>The ONLY public constructor: the verifier is not selectable by the caller, so nothing in configuration or composition can enable the path before S7.</summary>
    public FirstGrantService(string connectionString, TimeProvider clock, AuditTrail audit, ApprovalService approvals) : this(connectionString, clock, audit, approvals, new UnavailableDrTokenVerifier()) { }

    /// <summary>The verifier actually held (tests pin its exact type).</summary>
    internal IDrTokenVerifier VerifierInUse => verifier;

    /// <summary>For tests of the second layer only (a verifier that accepts must STILL not produce a grant).</summary>
    internal FirstGrantService(string connectionString, TimeProvider clock, AuditTrail audit, ApprovalService approvals, IDrTokenVerifier verifier)
    {
        this.connectionString = connectionString; this.clock = clock; this.audit = audit; this.approvals = approvals; this.verifier = verifier;
    }

    public sealed record Outcome(bool Granted, string Code);

    public async Task<Outcome> GrantAsync(string token, Guid companyId, Guid targetUserId, string operatorIdentity, CancellationToken ct = default)
    {
        var code = await DecideAsync(token, companyId, targetUserId, ct);
        await AuditRefusalAsync(code, companyId, targetUserId, operatorIdentity, ct);
        return new Outcome(false, code);
    }

    private async Task<string> DecideAsync(string token, Guid companyId, Guid targetUserId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 65536) return "invalid_token";
        // (1) no eligible approver exists: computed here, under the approval lock, from the database (D-105)
        await using (var conn = new NpgsqlConnection(connectionString))
        {
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            await using (var lck = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 4))", conn, tx)) { lck.Parameters.AddWithValue("k", "hasm.approval.first-grant"); await lck.ExecuteNonQueryAsync(ct); }
            if (await approvals.AnyEligibleApproverAsync(conn, tx, [targetUserId], ct)) return "eligible_approver_exists";
        }
        // (2) the quorum token
        var verdict = await verifier.VerifyAsync(token, new DrTokenExpectation("role.grant.first", targetUserId, companyId), ct);
        if (!verdict.Accepted) return verdict.Code;
        return await GrantAfterVerificationAsync();
    }

    /// <summary>The effect of a verified quorum token. NOT IMPLEMENTED before S7: refuses, so a verifier that is replaced by mistake still cannot cause a grant.</summary>
    private static Task<string> GrantAfterVerificationAsync() => Task.FromResult("first_grant_not_available");

    private async Task AuditRefusalAsync(string code, Guid companyId, Guid targetUserId, string operatorIdentity, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var op = OfflineOperator.Sanitize(operatorIdentity);
        var receipt = await audit.AppendAsync(conn, tx, AuditStream.System, clock.GetUtcNow(),
            new AuditEventData(ApprovalAuditEvents.FirstGrantRefused, null, targetUserId, null, $"operation: role.grant.first; company: {companyId:D}; cause: {code}; operator: {op}"), ct);
        await audit.CommitAsync(tx, receipt, ct);
    }
}
