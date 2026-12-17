namespace Hasm.Infrastructure.Updates;

/// <summary>One database-side proof: <see cref="Code"/> is null when it holds, otherwise a stable refusal code (never a name, path or secret). A reader that cannot read returns a code, never a pass.</summary>
public sealed record UpdateHealthProof(string? Code)
{
    public static UpdateHealthProof Pass { get; } = new((string?)null);
    public bool Ok => Code is null;
}

/// <summary>
/// The proofs of the full D-175 step 8 health check that need readers outside <c>Updates/</c> (audit verification, key-id readers, the new tool's health mode). The adapters are Cloud-wired (REQUEST-005); a port that is missing from the
/// composition makes the check FAIL (never skip). Each proof runs after the schema gate and the catalog privilege proof, in the order below.
/// </summary>
public interface IUpdateHealthProofs
{
    /// <summary>Catalog privilege proof: after the migration the runtime roles hold exactly the grants the new schema defines (no table without grant, no extra privilege). The NOLOGIN state of the roles is NOT read by this proof (the update's own role snapshot comparison covers it).</summary>
    Task<UpdateHealthProof> CatalogPrivilegesAsync(UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct);
    /// <summary>Audit-verify heads: every audit stream of every target verifies and its head equals the anchored head.</summary>
    Task<UpdateHealthProof> AuditHeadsAsync(UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct);
    /// <summary>Key ids: the key ids recorded in the databases are all known to the new installation's key inventory (D-138).</summary>
    Task<UpdateHealthProof> KeyIdsAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct);
    /// <summary>The new binary's own health mode (a process of the NEW tool; exit code and stable code only).</summary>
    Task<UpdateHealthProof> NewBinaryHealthAsync(UpdateRunContext context, CancellationToken ct);
}

/// <summary>A health check that can name WHY it failed; the health step then journals that stable code instead of the generic <c>health_check_failed</c>.</summary>
public interface IUpdateHealthFailureCode { string? FailureCode { get; } }

/// <summary>
/// LB-1 (e): the full health check. The schema gate is the existing <see cref="UpdateDatabaseHealthCheck"/> (applied migration names equal the manifest's for every target); then the four proofs. The FIRST failure stops the check, is kept in
/// <see cref="FailureCode"/> and fails the update (a failure before the point of no return rolls back). An exception in a reader is a failure too (<c>health_proof_unavailable</c>); cancellation propagates.
/// </summary>
public sealed class UpdateFullHealthCheck(IUpdateDatabaseOps ops, IUpdateHealthProofs proofs) : IUpdateHealthCheck, IUpdateHealthFailureCode
{
    public const string SchemaGateCode = "health_schema_gate", UnavailableCode = "health_proof_unavailable", ProofMissingCode = "health_proof_missing";
    public string? FailureCode { get; private set; }

    public async Task<bool> CheckAsync(UpdateRunContext context, CancellationToken ct)
    {
        FailureCode = null;
        ArgumentNullException.ThrowIfNull(context);
        if (!await new UpdateDatabaseHealthCheck(ops).CheckAsync(context, ct)) return Fail(SchemaGateCode);
        var targets = await ops.ListTargetsAsync(ct);
        var steps = new (string Name, Func<Task<UpdateHealthProof>> Run)[]
        {
            ("catalog_privileges", () => proofs.CatalogPrivilegesAsync(context, targets, ct)),
            ("audit_heads", () => proofs.AuditHeadsAsync(context, targets, ct)),
            ("key_ids", () => proofs.KeyIdsAsync(targets, ct)),
            ("new_binary", () => proofs.NewBinaryHealthAsync(context, ct)),
        };
        foreach (var (_, run) in steps)
        {
            UpdateHealthProof? p;
            try { p = await run(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { return Fail(UnavailableCode); }
            if (p is null) return Fail(ProofMissingCode);
            if (!p.Ok) return Fail(string.IsNullOrWhiteSpace(p.Code) ? ProofMissingCode : p.Code!);
        }
        return true;
    }

    private bool Fail(string code) { FailureCode = code; return false; }
}
