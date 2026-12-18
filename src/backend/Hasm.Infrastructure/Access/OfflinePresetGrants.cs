using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;
using Npgsql;
using B = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Access;

/// <summary>
/// Preview 18 (D-677 L-1; operational preset matrix 2026-12-18, rule "assignment scope"): which preset roles the generic offline commands
/// <c>grant-preset</c>/<c>revoke-preset</c> may assign, and at which scope kind. A preset is assignable ONLY at the one scope kind all of its permissions
/// share (Branch, Warehouse or Company): a company-wide assignment of a Branch or Warehouse preset would cover every branch or warehouse, so it is refused.
/// Excluded for good: Company Administrator, Access Manager and Access Auditor (their own controlled paths) and every preset that already has a dedicated
/// grant command (<c>ApprovalRouting.GrantedPreset</c>) or a dedicated service method (commercial and retention approvers, document closer). A preset whose
/// permissions mix scope kinds, or name a code the catalogue does not know, is not assignable (fail closed). Nothing here grants anything by itself.
/// </summary>
public static class OfflinePresetGrants
{
    private static readonly HashSet<Guid> Excluded =
    [
        PresetRoles.CompanyAdministratorId, PresetRoles.AccessManagerId, PresetRoles.AccessAuditorId,
        PresetRoles.FiscalApproverId, PresetRoles.JournalApproverId, PresetRoles.ImportApproverId, PresetRoles.CommercialApproverId, PresetRoles.RetentionApproverId,
        PresetRoles.CashAccountManagerId, PresetRoles.CashAccountSensitiveViewerId, PresetRoles.CommercialDocumentCloserId,
    ];

    /// <summary>The preset with this key, when it is assignable here, and the one scope kind it is assigned at.</summary>
    public static bool TryResolve(string? key, out Guid roleId, out ScopeKind scope)
    {
        roleId = Guid.Empty; scope = ScopeKind.Company;
        if (string.IsNullOrWhiteSpace(key)) return false;
        foreach (var (id, def) in PresetRoles.Definitions)
            if (string.Equals(def.Key, key, StringComparison.Ordinal)) return IsAssignable(id, out scope) && (roleId = id) != Guid.Empty;
        return false;
    }

    public static bool IsAssignable(Guid roleId, out ScopeKind scope)
    {
        scope = ScopeKind.Company;
        if (Excluded.Contains(roleId) || !PresetRoles.Definitions.TryGetValue(roleId, out var def) || def.Permissions.Count == 0) return false;
        ScopeKind? kind = null;
        foreach (var code in def.Permissions)
        {
            var p = PermissionCatalog.Default.All.FirstOrDefault(x => x.Code == code);
            if (p is null) return false;
            if (kind is { } k && k != p.Resource.Scope) return false;
            kind = p.Resource.Scope;
        }
        if (kind is not (ScopeKind.Company or ScopeKind.Branch or ScopeKind.Warehouse)) return false;
        scope = kind.Value;
        return true;
    }

    /// <summary>Every assignable preset key with its scope kind (usage text and tests).</summary>
    public static IReadOnlyList<(string Key, ScopeKind Scope)> All() =>
        [.. PresetRoles.Definitions.Where(d => IsAssignable(d.Key, out _)).Select(d => { IsAssignable(d.Key, out var s); return (d.Value.Key, s); }).OrderBy(x => x.Item1, StringComparer.Ordinal)];
}

/// <summary>
/// The scope validator of the OFFLINE administrative tool: confirms a branch or warehouse against the real rows of the company database through the
/// privileged migration account (the tool has no runtime credential store). Same contract as <see cref="CompanyConfiguration.CompanyBranchScopeValidator"/>:
/// unknown id, another company's id, a company that is not Ready or any error is "not verifiable" (the caller fails closed). Cost centers are not supported here.
/// </summary>
public sealed class AdminCompanyScopeValidator(HasmDatabaseOptions options) : IScopeTargetValidator
{
    public async Task<bool> ExistsAsync(Guid companyId, ScopeKind kind, Guid id, CancellationToken ct) => (await GetStateAsync(companyId, kind, id, ct)) is not null;

    public async Task<ScopeTargetState?> GetStateAsync(Guid companyId, ScopeKind kind, Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty) return null;
        var sql = kind switch
        {
            ScopeKind.Branch => $"SELECT {B.IsActive}, {B.ActivationEpoch} FROM {B.Table} WHERE {B.Id} = @id",
            ScopeKind.Warehouse => $"SELECT {W.IsActive}, {W.ActivationEpoch} FROM {W.Table} WHERE {W.Id} = @id",
            _ => null,
        };
        if (sql is null) return null;
        var company = await new CompanyRegistry(options.BuildSystemConnectionString(admin: true)).GetAsync(companyId, ct);
        if (company is null || company.State != ProvisioningState.Ready) return null;
        await using var conn = new NpgsqlConnection(options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new ScopeTargetState(r.GetBoolean(0), r.GetInt64(1)) : null;
    }
}
