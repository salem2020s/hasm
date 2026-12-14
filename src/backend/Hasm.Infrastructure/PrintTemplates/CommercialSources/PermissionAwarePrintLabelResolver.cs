using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.PrintTemplates.Sources;

namespace Hasm.Infrastructure.PrintTemplates.CommercialSources;

/// <summary>
/// LW-M14 M-D (decided default for assumption N-326-10, fail closed): prints the ENTITY ID only unless the CALLER holds the matching master-data view permission with scope for that entity
/// (account, party, item, unit: company scope; warehouse: warehouse scope; branch: branch scope). The document's own view permission and the print permission never reveal names.
/// One read per referenced id of the single document being printed (no listing, no search). A missing, inactive, not permitted or failing lookup prints the id and never fails the print.
/// </summary>
public sealed class PermissionAwarePrintLabelResolver(AccessService access, ChartOfAccountsManagementService accounts, PartyManagementService parties, InventoryManagementService items,
    CompanyInventoryService inventory, WarehouseManagementService warehouses, BranchManagementService branches) : IPrintLabelResolver
{
    private static string Pick(bool arabic, string? ar, string? en) => arabic ? (string.IsNullOrWhiteSpace(ar) ? en : ar) ?? "" : (string.IsNullOrWhiteSpace(en) ? ar : en) ?? "";

    private static string? Join(string code, string name) => string.IsNullOrWhiteSpace(name) ? code : code + " - " + name;

    public async Task<string> LabelAsync(Guid companyId, Guid userId, PrintEntityKind kind, Guid id, bool arabic, CancellationToken ct)
    {
        var fallback = id.ToString("D");
        if (id == Guid.Empty || userId == Guid.Empty) return fallback;
        try
        {
            string? label = kind switch
            {
                PrintEntityKind.Account => await AccountAsync(companyId, userId, id, arabic, ct),
                PrintEntityKind.Party => await PartyAsync(companyId, userId, id, ct),
                PrintEntityKind.Item => await ItemAsync(companyId, userId, id, arabic, ct),
                PrintEntityKind.Warehouse => await WarehouseAsync(companyId, userId, id, arabic, ct),
                PrintEntityKind.Branch => await BranchAsync(companyId, userId, id, arabic, ct),
                PrintEntityKind.Unit => await UnitAsync(companyId, userId, id, arabic, ct),
                _ => null,
            };
            return string.IsNullOrWhiteSpace(label) ? fallback : label;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return fallback; }
    }

    private async Task<string?> AccountAsync(Guid c, Guid u, Guid id, bool ar, CancellationToken ct)
    {
        var r = await accounts.GetAsync(u, c, id, ct);
        return r.IsOk && r.Value is { IsActive: true } v ? Join(v.Code, Pick(ar, v.NameAr, v.NameEn)) : null;
    }

    private async Task<string?> PartyAsync(Guid c, Guid u, Guid id, CancellationToken ct)
    {
        var r = await parties.GetAsync(u, c, id, ct);
        return r.IsOk && r.Value is { IsActive: true } v ? Join(v.Code, v.DisplayName) : null;
    }

    private async Task<string?> ItemAsync(Guid c, Guid u, Guid id, bool ar, CancellationToken ct)
    {
        var r = await items.GetItemAsync(u, c, id, ct);
        return r.IsOk && r.Value is { IsActive: true } v ? Join(v.Code, Pick(ar, v.NameAr, v.NameEn)) : null;
    }

    private async Task<string?> WarehouseAsync(Guid c, Guid u, Guid id, bool ar, CancellationToken ct)
    {
        var r = await warehouses.GetAsync(u, c, id, ct);
        return r.IsOk && r.Value is { IsActive: true } v ? Join(v.Data.Code, Pick(ar, v.Data.NameAr, v.Data.NameEn)) : null;
    }

    private async Task<string?> BranchAsync(Guid c, Guid u, Guid id, bool ar, CancellationToken ct)
    {
        var r = await branches.GetAsync(u, c, id, ct);
        return r.IsOk && r.Value is { IsActive: true } v ? Join(v.Data.Code, Pick(ar, v.Data.NameAr, v.Data.NameEn)) : null;
    }

    private async Task<string?> UnitAsync(Guid c, Guid u, Guid id, bool ar, CancellationToken ct)
    {
        if (!await access.IsAllowedAsync(u, c, PermissionCatalog.Codes.UnitsView, ScopeTarget.Company, ct)) return null;
        var v = await inventory.GetUnitAsync(c, id, ct);
        return v is { IsActive: true } ? Join(v.Code, Pick(ar, v.NameAr, v.NameEn)) : null;
    }
}
