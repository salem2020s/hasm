using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Lookup;

/// <summary>The caller's effective permissions, re-read on every call (the production adapter is <see cref="AccessEntityLookupPermissions"/>; tests use a fake).</summary>
public interface IEntityLookupPermissions
{
    Task<EffectivePermissions> GetAsync(Guid userId, Guid companyId, CancellationToken ct);
}

public sealed class AccessEntityLookupPermissions(AccessService access) : IEntityLookupPermissions
{
    public Task<EffectivePermissions> GetAsync(Guid userId, Guid companyId, CancellationToken ct) => access.GetEffectivePermissionsAsync(userId, companyId, ct);
}

/// <summary>
/// N-4: authorized, bounded, paged entity lookup for the shared report kit (<c>EntityLookup.search(entity, text)</c>) and authorized display labels for row DTOs. INERT until the endpoint class is mapped (see the report).
/// Rules (each is covered by a test and a mutation proof, <c>docs/review-records/n4-entity-lookup-report-2026-12-15.md</c>):
/// <list type="bullet">
/// <item>Every kind REUSES the existing read permission of its resource and the scope of that resource (company-wide, or the branches or warehouses the caller holds); no new permission code exists.</item>
/// <item>Visibility is decided by the permissions of the call, inside the query (rows the caller may not see are never returned, counted or labelled): a hidden row is exactly an unknown row.</item>
/// <item>Unknown kind, unsupported kind, unknown or forbidden scope and a caller without the permission ALL answer the same <c>Forbidden/lookup_unavailable</c>, before any input is judged (no existence oracle, no input-dependent difference).</item>
/// <item>Bounded: at most <see cref="MaxLimit"/> rows per page (default <see cref="DefaultLimit"/>, never "all"), a search text of at most <see cref="ListPaging.MaxSearchLength"/> characters, at most <see cref="ListPaging.MaxIds"/> ids per label request.</item>
/// <item>Deterministic order (sort key, id) and an opaque keyset cursor bound to kind, text, scope and language; a cursor of another request is invalid, and a forged one can only move inside rows the caller may see.</item>
/// </list>
/// </summary>
public sealed class EntityLookupService(IEntityLookupPermissions permissions, IEntityLookupStore store)
{
    public const int DefaultLimit = 25;
    public const int MaxLimit = 50;
    public const string Unavailable = "lookup_unavailable";

    private static ConfigResult<T> Hidden<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, Unavailable);

    // ------------------------------------------------------------------------------------------------------------- scope

    /// <summary>The canonical text of a lookup scope: <c>c:&lt;company N&gt;</c> or <c>c:&lt;company N&gt;/b:&lt;branch N&gt;</c>. The client sends it back as <c>lookupScope</c> and compares the answer's echo.</summary>
    public static string FormatScope(Guid companyId, Guid? branchId) => branchId is { } b ? $"c:{companyId:N}/b:{b:N}" : $"c:{companyId:N}";

    /// <summary>Strict parse (no whitespace, canonical N-format ids, nothing else); null or empty means the company scope. Returns false on any other shape.</summary>
    public static bool TryParseScope(string? scope, out Guid companyId, out Guid? branchId)
    {
        companyId = default; branchId = null;
        if (string.IsNullOrEmpty(scope)) return true;
        var parts = scope.Split('/');
        if (parts.Length is < 1 or > 2 || !parts[0].StartsWith("c:", StringComparison.Ordinal) || !TryN(parts[0][2..], out companyId)) return false;
        if (parts.Length == 2)
        {
            if (!parts[1].StartsWith("b:", StringComparison.Ordinal) || !TryN(parts[1][2..], out var b)) return false;
            branchId = b;
        }
        return true;
    }

    private static bool TryN(string s, out Guid id) { id = default; return s.Length == 32 && Guid.TryParseExact(s, "N", out id) && id != Guid.Empty; }

    /// <summary>Null when the scope is not the caller's: another company, a malformed text, a branch the caller holds no grant on (or that does not exist). The caller answers <see cref="Unavailable"/> for null.</summary>
    private async Task<(Guid? Branch, string Canonical)?> ValidateScopeAsync(Guid companyId, EffectivePermissions eff, string? scope, bool branchAware, CancellationToken ct)
    {
        if (!TryParseScope(scope, out var scopeCompany, out var branch)) return null;
        var echo = branch;
        if (!string.IsNullOrEmpty(scope) && scopeCompany != companyId) return null;
        // L-1: a company-scoped kind has no branch dimension: the branch part is ignored (shape-checked only), with no grant or existence lookup, so it cannot be used to probe branch ids
        if (!branchAware) branch = null;
        if (branch is { } b)
        {
            var holds = eff.Grants.Any(g => g.Scope == ScopeKind.Company) || eff.Grants.Any(g => g.Scope == ScopeKind.Branch && g.ScopeId == b);
            if (!holds || !await store.BranchExistsAsync(companyId, b, ct)) return null;
        }
        return (branch, FormatScope(companyId, branch ?? echo));
    }

    // ------------------------------------------------------------------------------------------------------------- permission and scope rules per kind

    /// <summary>The kinds a branch scope narrows (and for which the branch must be held and exist).</summary>
    internal static bool BranchAware(EntityLookupKind kind) => kind is EntityLookupKind.Branch or EntityLookupKind.Warehouse or EntityLookupKind.BankAccount or EntityLookupKind.BankSession or EntityLookupKind.Document;

    private static IReadOnlyList<Guid>? HeldAt(EffectivePermissions eff, string code, ScopeKind kind) =>
        eff.Has(code, ScopeTarget.Company) ? null : [.. eff.Grants.Where(g => g.Scope == kind && g.ScopeId is not null && g.Permissions.Contains(code)).Select(g => g.ScopeId!.Value).Distinct()];

    /// <summary>A company-scoped resource: only a company-wide grant of the existing view code counts (a narrower grant never widens it).</summary>
    private static LookupRestriction? CompanyWide(EffectivePermissions eff, string code, Guid? scopeBranch) =>
        eff.Has(code, ScopeTarget.Company) ? new LookupRestriction(null, null, null, scopeBranch) : null;

    /// <summary>The visibility of a kind for this caller, or null (denied). Reuses the existing read permission and scope granularity of the resource.</summary>
    internal static LookupRestriction? Resolve(EntityLookupKind kind, EffectivePermissions eff, Guid? scopeBranch)
    {
        switch (kind)
        {
            case EntityLookupKind.Branch:
                { var p = HeldAt(eff, PermissionCatalog.Codes.BranchesView, ScopeKind.Branch); return p is { Count: 0 } ? null : new LookupRestriction(p, null, null, scopeBranch); }
            case EntityLookupKind.Warehouse:
                { var p = HeldAt(eff, PermissionCatalog.Codes.WarehousesView, ScopeKind.Warehouse); return p is { Count: 0 } ? null : new LookupRestriction(p, null, null, scopeBranch); }
            case EntityLookupKind.Party: return CompanyWide(eff, PermissionCatalog.Codes.PartiesView, null);
            case EntityLookupKind.Item: return CompanyWide(eff, PermissionCatalog.Codes.ItemsView, null);
            case EntityLookupKind.ItemGroup: return CompanyWide(eff, PermissionCatalog.Codes.ItemGroupsView, null);
            case EntityLookupKind.Account: return CompanyWide(eff, PermissionCatalog.Codes.AccountsView, null);
            case EntityLookupKind.CostCenter: return CompanyWide(eff, PermissionCatalog.Codes.CostCentersView, null);
            case EntityLookupKind.FiscalYear: return CompanyWide(eff, PermissionCatalog.Codes.FiscalYearsView, null);
            case EntityLookupKind.BankSession:
            case EntityLookupKind.BankAccount:
                {
                    // M-1 (Opus review, lead decision, fail closed): the names of a bank account are readable today only through the per-branch cash account view; no report or session body carries them, so the lookup
                    // reuses exactly that rule and NEVER widens it (no company-wide reconciliation shortcut). A bank session additionally needs the company-wide reconciliation view (its own read rule) and is listed
                    // only when its bank account's branch is one the caller may view cash accounts on; a session whose account is not visible is not returned and gets no label (hidden equals unknown).
                    var branches = HeldAt(eff, PermissionCatalog.Codes.CashAccountsView, ScopeKind.Branch);
                    if (branches is { Count: 0 }) return null;
                    if (kind == EntityLookupKind.BankSession && !eff.Has(PermissionCatalog.Codes.ReconciliationView, ScopeTarget.Company)) return null;
                    return new LookupRestriction(branches, null, null, scopeBranch);
                }
            case EntityLookupKind.Document:
                {
                    // the same rule as the document list: commercial view per branch AND, per family, the purchasing or sales view per branch (a family the caller may not view contributes nothing)
                    var commercial = HeldAt(eff, PermissionCatalog.Codes.CommercialView, ScopeKind.Branch);
                    if (commercial is { Count: 0 }) return null;
                    return new LookupRestriction(commercial, HeldAt(eff, PermissionCatalog.Codes.PurchasingView, ScopeKind.Branch), HeldAt(eff, PermissionCatalog.Codes.SalesView, ScopeKind.Branch), scopeBranch);
                }
            default: return null;   // RecurringTemplate: no table, no permission to reuse (gap), never answers
        }
    }

    // ------------------------------------------------------------------------------------------------------------- search

    public async Task<ConfigResult<EntityLookupPage>> SearchAsync(Guid userId, Guid companyId, EntityLookupRequest request, CancellationToken ct = default)
    {
        if (!EntityLookupKinds.TryParse(request.Kind, out var kind) || !EntityLookupKinds.IsSupported(kind)) return Hidden<EntityLookupPage>();
        var eff = await permissions.GetAsync(userId, companyId, ct);
        if (await ValidateScopeAsync(companyId, eff, request.Scope, BranchAware(kind), ct) is not { } scope) return Hidden<EntityLookupPage>();
        if (Resolve(kind, eff, scope.Branch) is not { } restriction) return Hidden<EntityLookupPage>();

        // input is judged only AFTER the caller is known to be allowed to ask
        var errors = new List<FieldError>();
        if (!ListPaging.TryCleanSearch(request.Text, out var text)) errors.Add(new("q", "invalid"));
        if (!TryLang(request.Lang, out var lang)) errors.Add(new("lang", "invalid"));
        LookupPosition? after = null;
        var binding = Binding(kind, text, scope.Canonical, lang);
        if (!string.IsNullOrEmpty(request.Cursor) && !TryDecodeCursor(request.Cursor, binding, out after)) errors.Add(new("cursor", "invalid"));
        if (errors.Count > 0) return ConfigResult<EntityLookupPage>.Invalid(errors);

        var limit = Math.Clamp(request.Limit ?? DefaultLimit, 1, MaxLimit);
        var rows = await store.QueryAsync(companyId, new LookupQuery(kind, text, limit + 1, after, null, restriction), ct);
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? EncodeCursor(page[^1], binding) : null;
        return ConfigResult<EntityLookupPage>.Ok(new EntityLookupPage([.. page.Select(r => new EntityLookupOption(r.Id, EntityLookupLabels.Compose(r, lang)))], next, scope.Canonical));
    }

    // ------------------------------------------------------------------------------------------------------------- labels for row DTOs

    /// <summary>
    /// The display labels of the given ids that the caller may see, computed under the same rules as <see cref="SearchAsync"/>. An id the caller may not see, or that does not exist, is simply ABSENT (hidden equals unknown);
    /// the row DTO then shows no label for it. A kind the caller may not read at all answers <see cref="Unavailable"/>.
    /// </summary>
    public async Task<ConfigResult<IReadOnlyDictionary<Guid, string>>> LabelsAsync(Guid userId, Guid companyId, string? kindName, IReadOnlyCollection<Guid>? ids, string? lang, string? scope = null, CancellationToken ct = default)
    {
        if (!EntityLookupKinds.TryParse(kindName, out var kind) || !EntityLookupKinds.IsSupported(kind)) return Hidden<IReadOnlyDictionary<Guid, string>>();
        var eff = await permissions.GetAsync(userId, companyId, ct);
        if (await ValidateScopeAsync(companyId, eff, scope, BranchAware(kind), ct) is not { } sc) return Hidden<IReadOnlyDictionary<Guid, string>>();
        if (Resolve(kind, eff, sc.Branch) is not { } restriction) return Hidden<IReadOnlyDictionary<Guid, string>>();
        if (!TryLang(lang, out var l)) return ConfigResult<IReadOnlyDictionary<Guid, string>>.Invalid([new("lang", "invalid")]);
        var distinct = (ids ?? []).Where(i => i != Guid.Empty).Distinct().ToList();
        if (distinct.Count > ListPaging.MaxIds) return ConfigResult<IReadOnlyDictionary<Guid, string>>.Invalid([new("ids", "too_many")]);
        if (distinct.Count == 0) return ConfigResult<IReadOnlyDictionary<Guid, string>>.Ok(new Dictionary<Guid, string>());
        var rows = await store.QueryAsync(companyId, new LookupQuery(kind, null, distinct.Count, null, distinct, restriction), ct);
        // defence in depth: only ids that were asked for can come back, whatever the store returns
        var wanted = distinct.ToHashSet();
        return ConfigResult<IReadOnlyDictionary<Guid, string>>.Ok(rows.Where(r => wanted.Contains(r.Id)).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => EntityLookupLabels.Compose(g.First(), l)));
    }

    // ------------------------------------------------------------------------------------------------------------- helpers

    private static bool TryLang(string? lang, out string value)
    {
        value = "en";
        if (string.IsNullOrEmpty(lang)) return true;
        if (lang is not ("en" or "ar")) return false;
        value = lang;
        return true;
    }

    private static string Binding(EntityLookupKind kind, string? text, string scope, string lang) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{(int)kind}|{text}|{scope}|{lang}")))[..16];

    private sealed record CursorBody(string K, Guid I, string H);

    private static string EncodeCursor(LookupRow last, string binding) =>
        Base64Url(JsonSerializer.SerializeToUtf8Bytes(new CursorBody(last.SortKey, last.Id, binding)));

    private static bool TryDecodeCursor(string cursor, string binding, out LookupPosition? position)
    {
        position = null;
        if (cursor.Length > 512) return false;
        try
        {
            var body = JsonSerializer.Deserialize<CursorBody>(FromBase64Url(cursor));
            if (body is null || body.K is null || body.I == Guid.Empty || !string.Equals(body.H, binding, StringComparison.Ordinal) || body.K.Length > 256) return false;
            position = new LookupPosition(body.K, body.I);
            return true;
        }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException) { return false; }
    }

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        t = t.PadRight(t.Length + (4 - t.Length % 4) % 4, '=');
        return Convert.FromBase64String(t);
    }
}
