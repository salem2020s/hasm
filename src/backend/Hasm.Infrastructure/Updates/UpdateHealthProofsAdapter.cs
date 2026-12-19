using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>Runs the NEW tool and returns its exit code (seam: tests never start a process).</summary>
public interface IUpdateToolRunner { Task<int> RunAsync(UpdateRunContext context, IReadOnlyList<string> arguments, CancellationToken ct); }

public sealed class UpdateToolRunner(Func<UpdateRunContext, string>? toolPath = null, TimeSpan? timeout = null) : IUpdateToolRunner
{
    public Task<int> RunAsync(UpdateRunContext context, IReadOnlyList<string> arguments, CancellationToken ct) =>
        UpdateToolMigrator.RunToolForExitCodeAsync((toolPath ?? UpdateToolMigrator.ToolPathOf)(context), arguments, timeout ?? TimeSpan.FromMinutes(30), ct);
}

/// <summary>The audit key ids stored in the databases of the targets (D-138), behind a seam so the key-id proof is testable without PostgreSQL.</summary>
public interface IUpdateStoredKeyIds { Task<IReadOnlyList<string>?> ReadAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct); }

/// <summary>Production reader: the distinct audit key ids of the system audit table and of every company database (existing <c>CompanyBackupService.ReadAuditKeyIdsAsync</c>); null when anything cannot be read.</summary>
public sealed class StoredAuditKeyIdsReader(HasmDatabaseOptions options, CompanyRegistry registry) : IUpdateStoredKeyIds
{
    public async Task<IReadOnlyList<string>?> ReadAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        try
        {
            var ids = new SortedSet<string>(StringComparer.Ordinal);
            await using (var sys = new NpgsqlConnection(options.BuildSystemConnectionString(admin: true)))
            {
                await sys.OpenAsync(ct);
                foreach (var k in await CompanyBackupService.ReadAuditKeyIdsAsync(sys, ct, SystemSchema.AuditEvent.Table, SystemSchema.AuditEvent.KeyId)) ids.Add(k);
            }
            foreach (var t in targets.Where(t => t.Kind == UpdateTargetKind.Company))
            {
                var company = t.CompanyId is { } id ? await registry.GetAsync(id, ct) : null;
                if (company is null) return null;
                await using var db = new NpgsqlConnection(options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
                await db.OpenAsync(ct);
                foreach (var k in await CompanyBackupService.ReadAuditKeyIdsAsync(db, ct)) ids.Add(k);
            }
            return [.. ids];
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { return null; }
    }
}

/// <summary>
/// CLOUD-OPS-1 C09 (REQUEST-005): the proofs of the full health check (D-175 step 8). NO proof is skipped and none reports success without evidence:
/// <list type="bullet">
/// <item>Catalog privileges (CLOUD-OPS-1 C09): the NEW tool's read-only <c>update-health --catalog &lt;system|company-id&gt;</c> per target (<see cref="UpdateCatalogProof"/>: the NEW build's least-privilege catalog, no violation and every required privilege held); only exit 0 passes (1 = privileges differ from the catalog, anything else unavailable). A table added by the update without a grant therefore FAILS the check until the privilege part of the grant commands has a no-LOGIN mode (<c>runtime_grants_after_migration</c>, owner-gated): fail closed, never a skipped proof.</item>
/// <item>Audit heads: the NEW tool's <c>audit-verify</c> for the system stream and, per company, the company and business streams; only exit 0 (verified against the anchored head) passes (exit 6 failed, 7 incomplete, anything else unavailable).</item>
/// <item>Key ids: every audit key id stored in the databases is found by the new installation's key ring (<c>AuditKeyRing.Find</c>); an unreadable store or a missing key fails.</item>
/// <item>New binary: the NEW tool's read-only <c>update-health</c> mode; only exit 0 passes.</item>
/// </list>
/// </summary>
public sealed class UpdateHealthProofsAdapter(IUpdateToolRunner tool, IUpdateStoredKeyIds storedKeyIds, Func<string, bool> keyIsKnown) : IUpdateHealthProofs
{
    public const string CatalogUnavailable = "health_catalog_unavailable", CatalogFailed = "health_catalog_failed", AuditFailed = "health_audit_failed", AuditIncomplete = "health_audit_incomplete", AuditUnavailable = "health_audit_unavailable",
        KeysUnreadable = "health_key_ids_unreadable", KeyUnknown = "health_key_unknown", BinaryUnhealthy = "health_new_binary_failed";
    public const string HealthCommand = "update-health";

    public async Task<UpdateHealthProof> CatalogPrivilegesAsync(UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        foreach (var t in targets)
        {
            var tag = t.Kind == UpdateTargetKind.System ? UpdateDbTarget.SystemTag : t.CompanyId?.ToString("D");
            if (tag is null) return new UpdateHealthProof(CatalogUnavailable);                              // an unverifiable target is never skipped
            int rc;
            try { rc = await tool.RunAsync(context, UpdateCatalogProof.ArgumentsFor(tag), ct); }
            catch (UpdateApplyException) { return new UpdateHealthProof(CatalogUnavailable); }
            if (rc == 0) continue;
            return new UpdateHealthProof(rc == 1 ? CatalogFailed : CatalogUnavailable);
        }
        return UpdateHealthProof.Pass;
    }

    internal static IEnumerable<string> StreamsOf(IReadOnlyList<UpdateDbTarget> targets)
    {
        yield return "system";
        foreach (var t in targets.Where(t => t.Kind == UpdateTargetKind.Company && t.CompanyId is not null))
        {
            yield return t.CompanyId!.Value.ToString("D");
            yield return "business:" + t.CompanyId!.Value.ToString("D");
        }
    }

    public Task<UpdateHealthProof> KeyIdsAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct) => KeyIdsCoreAsync(targets, ct);

    public async Task<UpdateHealthProof> NewBinaryHealthAsync(UpdateRunContext context, CancellationToken ct)
    {
        var rc = await tool.RunAsync(context, [HealthCommand], ct);
        return rc == 0 ? UpdateHealthProof.Pass : new UpdateHealthProof(BinaryUnhealthy);
    }

    public async Task<UpdateHealthProof> AuditHeadsAsync(UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        if (targets.Any(t => t.Kind == UpdateTargetKind.Company && t.CompanyId is null)) return new UpdateHealthProof(AuditUnavailable);      // L1: an unverifiable target is never skipped
        foreach (var stream in StreamsOf(targets))
        {
            int rc;
            try { rc = await tool.RunAsync(context, ["audit-verify", stream], ct); }
            catch (UpdateApplyException) { return new UpdateHealthProof(AuditUnavailable); }
            if (rc == 0) continue;
            return new UpdateHealthProof(rc switch { 6 => AuditFailed, 7 => AuditIncomplete, _ => AuditUnavailable });
        }
        return UpdateHealthProof.Pass;
    }

    private async Task<UpdateHealthProof> KeyIdsCoreAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        var ids = await storedKeyIds.ReadAsync(targets, ct);
        if (ids is null) return new UpdateHealthProof(KeysUnreadable);
        return ids.All(keyIsKnown) ? UpdateHealthProof.Pass : new UpdateHealthProof(KeyUnknown);
    }
}
