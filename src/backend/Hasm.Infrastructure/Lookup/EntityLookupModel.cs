using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Lookup;

/// <summary>
/// N-4 entity lookup: the entity kinds a report or workbench filter may choose (wire names are the camelCase names the shared report kit uses, <c>FilterDef.entity</c>).
/// <see cref="RecurringTemplate"/> is registered but NOT supported: no template table exists (schema 0073 has the run ledger only), so it always answers like an unknown kind (documented gap).
/// </summary>
public enum EntityLookupKind { BankAccount, BankSession, Party, Branch, Warehouse, Item, ItemGroup, Account, CostCenter, FiscalYear, Document, RecurringTemplate }

public static class EntityLookupKinds
{
    private static readonly Dictionary<string, EntityLookupKind> ByName = new(StringComparer.Ordinal)
    {
        ["bankAccount"] = EntityLookupKind.BankAccount, ["bankSession"] = EntityLookupKind.BankSession, ["party"] = EntityLookupKind.Party, ["branch"] = EntityLookupKind.Branch,
        ["warehouse"] = EntityLookupKind.Warehouse, ["item"] = EntityLookupKind.Item, ["itemGroup"] = EntityLookupKind.ItemGroup, ["account"] = EntityLookupKind.Account,
        ["costCenter"] = EntityLookupKind.CostCenter, ["fiscalYear"] = EntityLookupKind.FiscalYear, ["document"] = EntityLookupKind.Document, ["recurringTemplate"] = EntityLookupKind.RecurringTemplate,
    };

    /// <summary>Exact (case-sensitive) wire name; an unknown name is not a kind.</summary>
    public static bool TryParse(string? name, out EntityLookupKind kind)
    {
        kind = default;
        return name is not null && ByName.TryGetValue(name, out kind);
    }

    public static string NameOf(EntityLookupKind kind) => ByName.First(p => p.Value == kind).Key;

    /// <summary>Kinds that have a source table and a reused read permission today.</summary>
    public static bool IsSupported(EntityLookupKind kind) => kind != EntityLookupKind.RecurringTemplate;

    /// <summary>The kinds whose rows are ordered newest first (a date key); all others ascend by code. Shared by the SQL store and the in-memory fake so both order identically.</summary>
    public static bool Descending(EntityLookupKind kind) => kind is EntityLookupKind.FiscalYear or EntityLookupKind.BankSession or EntityLookupKind.Document;
}

/// <summary>One lookup request as the transport hands it over (every field is untrusted text).</summary>
public sealed record EntityLookupRequest(string? Kind, string? Text, int? Limit, string? Cursor, string? Scope, string? Lang);

/// <summary>An authorized option: the id travels on the wire, the server-computed label is the only thing shown.</summary>
public sealed record EntityLookupOption(Guid Id, string Label);

/// <summary><paramref name="Scope"/> is the canonical lookup scope the answer was computed for (the client compares it to its own <c>lookupScope</c>); <paramref name="NextCursor"/> is opaque and null on the last page.</summary>
public sealed record EntityLookupPage(IReadOnlyList<EntityLookupOption> Items, string? NextCursor, string Scope);

/// <summary>The caller's visibility (for bank accounts and bank sessions <c>Primary</c> is the branches of the cash account view), resolved from the effective permissions on every call. null lists mean "no restriction" (company-wide); an empty list never reaches a store (the service denies first).</summary>
public sealed record LookupRestriction(IReadOnlyList<Guid>? Primary, IReadOnlyList<Guid>? Purchase, IReadOnlyList<Guid>? Sales, Guid? ScopeBranch);

public sealed record LookupPosition(string SortKey, Guid Id);

public sealed record LookupQuery(EntityLookupKind Kind, string? Text, int Limit, LookupPosition? After, IReadOnlyList<Guid>? Ids, LookupRestriction Restriction);

/// <summary>A raw row: the label is composed by the service (<see cref="EntityLookupLabels"/>), never by the store or the client.</summary>
public sealed record LookupRow(Guid Id, string SortKey, string? Code, string? NameAr, string? NameEn, string? Detail);

public interface IEntityLookupStore
{
    /// <summary>Rows matching the query in the deterministic order (sort key, id; descending for <see cref="EntityLookupKinds.Descending"/>), at most <see cref="LookupQuery.Limit"/>.</summary>
    Task<IReadOnlyList<LookupRow>> QueryAsync(Guid companyId, LookupQuery query, CancellationToken ct);

    Task<bool> BranchExistsAsync(Guid companyId, Guid branchId, CancellationToken ct);
}

public static class EntityLookupLabels
{
    /// <summary>"CODE - name [detail]". The name follows <paramref name="lang"/> (ar or en) and falls back to the other language; a row with nothing to show gets the empty-safe text "-".</summary>
    public static string Compose(LookupRow row, string lang)
    {
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var name = lang == "ar" ? Clean(row.NameAr) ?? Clean(row.NameEn) : Clean(row.NameEn) ?? Clean(row.NameAr);
        var parts = new[] { Clean(row.Code), name, Clean(row.Detail) }.Where(p => p is not null).Distinct(StringComparer.Ordinal);
        var label = string.Join(" - ", parts);
        return label.Length == 0 ? "-" : label;
    }
}
