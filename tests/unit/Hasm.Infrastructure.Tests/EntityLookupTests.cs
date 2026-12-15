using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Lookup;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// N-4 entity lookup: authorization, scope, bounds, ordering, cursor and labels, with a fake store that applies the restriction the way the SQL does (the SQL itself is the PostgreSQL patch of the N-4 report).
/// Every authorization rule has a mutation proof recorded in docs/review-records/n4-entity-lookup-report-2026-12-15.md.
/// </summary>
public class EntityLookupTests
{
    private static readonly Guid Co = Guid.Parse("c0000000-0000-0000-0000-000000000001"), User = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid BrA = Guid.Parse("b0000000-0000-0000-0000-00000000000a"), BrB = Guid.Parse("b0000000-0000-0000-0000-00000000000b"), WhA = Guid.Parse("e0000000-0000-0000-0000-00000000000a"), WhB = Guid.Parse("e0000000-0000-0000-0000-00000000000b");
    private static readonly Guid OtherCo = Guid.Parse("c0000000-0000-0000-0000-000000000002");

    private sealed class FakePerms(EffectivePermissions eff) : IEntityLookupPermissions
    {
        public int Reads;
        public Task<EffectivePermissions> GetAsync(Guid userId, Guid companyId, CancellationToken ct) { Reads++; return Task.FromResult(eff); }
    }

    /// <summary>Rows with the facts the SQL restricts on: the branch (or warehouse id for warehouses is its own id), the bank account kind and the document type.</summary>
    private sealed record FRow(EntityLookupKind Kind, Guid Id, string Sort, string? Code, string? NameAr, string? NameEn, string? Detail, Guid? Branch = null, bool Bank = true, string? DocType = null);

    private sealed class FakeStore(IEnumerable<FRow> rows, params Guid[] branches) : IEntityLookupStore
    {
        public readonly List<LookupQuery> Queries = [];
        public bool ReturnUnrequested;
        public int ExistenceChecks;
        public Task<bool> BranchExistsAsync(Guid companyId, Guid branchId, CancellationToken ct) { ExistenceChecks++; return Task.FromResult(branches.Contains(branchId)); }

        public Task<IReadOnlyList<LookupRow>> QueryAsync(Guid companyId, LookupQuery q, CancellationToken ct)
        {
            Queries.Add(q);
            var r = q.Restriction;
            IEnumerable<FRow> x = rows.Where(w => w.Kind == q.Kind);
            // the restrictions exactly as the SQL applies them
            x = q.Kind switch
            {
                EntityLookupKind.Branch => x.Where(w => (r.Primary is null || r.Primary.Contains(w.Id)) && (r.ScopeBranch is null || w.Id == r.ScopeBranch)),
                EntityLookupKind.Warehouse => x.Where(w => (r.Primary is null || r.Primary.Contains(w.Id)) && (r.ScopeBranch is null || w.Branch == r.ScopeBranch)),
                EntityLookupKind.BankAccount or EntityLookupKind.BankSession => x.Where(w => w.Bank && (r.Primary is null || (w.Branch is { } b && r.Primary.Contains(b))) && (r.ScopeBranch is null || w.Branch == r.ScopeBranch)),
                EntityLookupKind.Document => x.Where(w => (r.Primary is null || (w.Branch is { } b && r.Primary.Contains(b))) && (r.ScopeBranch is null || w.Branch == r.ScopeBranch)
                    && (w.DocType is not ("purchase_invoice") || r.Purchase is null || (w.Branch is { } pb && r.Purchase.Contains(pb)))
                    && (w.DocType is not ("sales_invoice") || r.Sales is null || (w.Branch is { } sb && r.Sales.Contains(sb)))),
                _ => x,
            };
            if (!string.IsNullOrEmpty(q.Text)) x = x.Where(w => new[] { w.Code, w.NameAr, w.NameEn }.Any(s => s is not null && s.Contains(q.Text, StringComparison.OrdinalIgnoreCase)));
            if (q.Ids is not null) x = x.Where(w => q.Ids.Contains(w.Id));
            var desc = EntityLookupKinds.Descending(q.Kind);
            var ordered = (desc ? x.OrderByDescending(w => w.Sort, StringComparer.Ordinal).ThenByDescending(w => w.Id) : x.OrderBy(w => w.Sort, StringComparer.Ordinal).ThenBy(w => w.Id)).ToList();
            if (q.After is { } a)
                ordered = ordered.Where(w => { var c = string.CompareOrdinal(w.Sort, a.SortKey); if (c == 0) c = w.Id.CompareTo(a.Id); return desc ? c < 0 : c > 0; }).ToList();
            var take = ordered.Take(q.Limit).Select(w => new LookupRow(w.Id, w.Sort, w.Code, w.NameAr, w.NameEn, w.Detail)).ToList();
            if (ReturnUnrequested) take.Add(new LookupRow(Guid.NewGuid(), "zzz", "LEAK", "LEAK", "LEAK", null));
            return Task.FromResult<IReadOnlyList<LookupRow>>(take);
        }
    }

    private static GrantedRole Grant(ScopeKind scope, Guid? id, params string[] codes) => new(Guid.NewGuid(), Guid.NewGuid(), scope, id, new HashSet<string>(codes));
    private static EffectivePermissions Eff(params GrantedRole[] g) => new(PermissionCatalog.Default, g);
    private static EffectivePermissions Company(params string[] codes) => Eff(Grant(ScopeKind.Company, null, codes));
    private static EntityLookupService Svc(EffectivePermissions e, FakeStore s, out FakePerms perms) { perms = new FakePerms(e); return new EntityLookupService(perms, s); }
    private static EntityLookupService Svc(EffectivePermissions e, FakeStore s) => Svc(e, s, out _);
    private static EntityLookupRequest Req(string kind, string? text = null, int? limit = null, string? cursor = null, string? scope = null, string? lang = null) => new(kind, text, limit, cursor, scope, lang);
    private static Guid G(int n) => new($"00000000-0000-0000-0000-{n:D12}");
    private static FRow Row(EntityLookupKind k, int n, string? code = null, Guid? branch = null, bool bank = true, string? docType = null, string? sort = null) =>
        new(k, G(n), sort ?? (code ?? $"{n:D4}"), code ?? $"C{n:D4}", $"ar{n}", $"en{n}", null, branch, bank, docType);

    // ------------------------------------------------------------------------------------------------- permission reuse per kind

    public static IEnumerable<object[]> KindCodes() => new[]
    {
        ("party", PermissionCatalog.Codes.PartiesView), ("item", PermissionCatalog.Codes.ItemsView), ("itemGroup", PermissionCatalog.Codes.ItemGroupsView), ("account", PermissionCatalog.Codes.AccountsView),
        ("costCenter", PermissionCatalog.Codes.CostCentersView), ("fiscalYear", PermissionCatalog.Codes.FiscalYearsView),
    }.Select(t => new object[] { t.Item1, t.Item2 });

    private static EntityLookupKind KindOf(string name) { Assert.True(EntityLookupKinds.TryParse(name, out var k)); return k; }

    [Theory]
    [MemberData(nameof(KindCodes))]
    public async Task Company_scoped_kinds_need_exactly_the_existing_company_wide_view_permission(string kind, string code)
    {
        var k = KindOf(kind);
        var store = new FakeStore([Row(k, 1)]);
        var ok = await Svc(Company(code), store).SearchAsync(User, Co, Req(kind));
        Assert.True(ok.IsOk); Assert.Single(ok.Value!.Items);
        // no grant, the sibling permission of another resource, and a branch-scoped grant of the same code are all the same refusal
        var none = await Svc(Eff(), store).SearchAsync(User, Co, Req(kind));
        var other = await Svc(Company(PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.StockBalanceView), store).SearchAsync(User, Co, Req(kind));
        var narrow = await Svc(Eff(Grant(ScopeKind.Branch, BrA, code)), store).SearchAsync(User, Co, Req(kind));
        foreach (var r in new[] { none, other, narrow }) { Assert.Equal(ConfigStatus.Forbidden, r.Status); Assert.Equal(EntityLookupService.Unavailable, r.Code); Assert.Null(r.Value); }
    }

    [Fact]
    public async Task Branch_lookup_lists_only_the_branches_the_caller_holds()
    {
        var store = new FakeStore([new FRow(EntityLookupKind.Branch, BrA, "A", "A", "a", "a", null), new FRow(EntityLookupKind.Branch, BrB, "B", "B", "b", "b", null)]);
        var scoped = await Svc(Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.BranchesView)), store).SearchAsync(User, Co, Req("branch"));
        Assert.Equal([BrA], scoped.Value!.Items.Select(i => i.Id));
        var all = await Svc(Company(PermissionCatalog.Codes.BranchesView), store).SearchAsync(User, Co, Req("branch"));
        Assert.Equal(2, all.Value!.Items.Count);
        // a warehouse grant of the branch permission is not a branch grant
        var wrong = await Svc(Eff(Grant(ScopeKind.Warehouse, WhA, PermissionCatalog.Codes.BranchesView)), store).SearchAsync(User, Co, Req("branch"));
        Assert.Equal(ConfigStatus.Forbidden, wrong.Status);
    }

    [Fact]
    public async Task Warehouse_lookup_lists_only_the_warehouses_the_caller_holds()
    {
        var store = new FakeStore([new FRow(EntityLookupKind.Warehouse, WhA, "A", "A", "a", "a", null, BrA), new FRow(EntityLookupKind.Warehouse, WhB, "B", "B", "b", "b", null, BrB)]);
        var scoped = await Svc(Eff(Grant(ScopeKind.Warehouse, WhB, PermissionCatalog.Codes.WarehousesView)), store).SearchAsync(User, Co, Req("warehouse"));
        Assert.Equal([WhB], scoped.Value!.Items.Select(i => i.Id));
        Assert.Equal(ConfigStatus.Forbidden, (await Svc(Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.WarehousesView)), store).SearchAsync(User, Co, Req("warehouse"))).Status);
    }

    [Fact]
    public async Task Bank_accounts_follow_only_the_cash_account_view_per_branch_and_never_widen_through_reconciliation()
    {
        var rows = new[] { Row(EntityLookupKind.BankAccount, 1, branch: BrA), Row(EntityLookupKind.BankAccount, 2, branch: BrB), Row(EntityLookupKind.BankAccount, 3, branch: BrA, bank: false) };   // 3 is a cashbox
        var store = new FakeStore(rows);
        var perBranch = await Svc(Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.CashAccountsView)), store).SearchAsync(User, Co, Req("bankAccount"));
        Assert.Equal([G(1)], perBranch.Value!.Items.Select(i => i.Id));
        var all = await Svc(Company(PermissionCatalog.Codes.CashAccountsView), store).SearchAsync(User, Co, Req("bankAccount"));
        Assert.Equal([G(1), G(2)], all.Value!.Items.Select(i => i.Id));
        // M-1: the company-wide reconciliation view (alone or on top of a narrower cash view) adds nothing
        Assert.Equal(ConfigStatus.Forbidden, (await Svc(Company(PermissionCatalog.Codes.ReconciliationView), store).SearchAsync(User, Co, Req("bankAccount"))).Status);
        var both = await Svc(Eff(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.ReconciliationView), Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.CashAccountsView)), store).SearchAsync(User, Co, Req("bankAccount"));
        Assert.Equal([G(1)], both.Value!.Items.Select(i => i.Id));
        Assert.Equal(ConfigStatus.Forbidden, (await Svc(Company(PermissionCatalog.Codes.CashAccountsCreate), store).SearchAsync(User, Co, Req("bankAccount"))).Status);
        Assert.Empty((await Svc(Company(PermissionCatalog.Codes.CashAccountsView), store).LabelsAsync(User, Co, "bankAccount", [G(3)], null)).Value!);   // a cashbox is never labelled
    }

    [Fact]
    public async Task Bank_sessions_need_the_reconciliation_view_and_only_list_sessions_of_accounts_the_caller_may_view()
    {
        var rows = new[] { Row(EntityLookupKind.BankSession, 1, branch: BrA), Row(EntityLookupKind.BankSession, 2, branch: BrB) };
        var store = new FakeStore(rows);
        var recon = Grant(ScopeKind.Company, null, PermissionCatalog.Codes.ReconciliationView);
        var r = await Svc(Eff(recon, Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.CashAccountsView)), store).SearchAsync(User, Co, Req("bankSession"));
        Assert.Equal([G(1)], r.Value!.Items.Select(i => i.Id));
        Assert.Equal([G(1)], (await Svc(Eff(recon, Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.CashAccountsView)), store).LabelsAsync(User, Co, "bankSession", [G(1), G(2)], null)).Value!.Keys);   // hidden session gets no name
        // either permission alone is refused; a branch-scoped reconciliation grant is not the company-wide one
        Assert.Equal(ConfigStatus.Forbidden, (await Svc(Eff(recon), store).SearchAsync(User, Co, Req("bankSession"))).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Svc(Company(PermissionCatalog.Codes.CashAccountsView), store).SearchAsync(User, Co, Req("bankSession"))).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Svc(Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.ReconciliationView, PermissionCatalog.Codes.CashAccountsView)), store).SearchAsync(User, Co, Req("bankSession"))).Status);
    }

    [Fact]
    public async Task A_branch_part_of_the_scope_is_ignored_without_any_lookup_for_company_scoped_kinds()
    {
        var store = new FakeStore([Row(EntityLookupKind.Item, 1)]);   // no branch exists in the store
        var svc = Svc(Company(PermissionCatalog.Codes.ItemsView), store);
        var unknownBranch = $"c:{Co:N}/b:{Guid.NewGuid():N}";
        var r = await svc.SearchAsync(User, Co, Req("item", scope: unknownBranch));
        Assert.True(r.IsOk); Assert.Single(r.Value!.Items); Assert.Equal(unknownBranch, r.Value.Scope);
        Assert.Null(store.Queries[0].Restriction.ScopeBranch);
        Assert.Equal(0, store.ExistenceChecks);   // no existence oracle: an existing and a non-existing branch id answer identically
        Assert.True((await svc.LabelsAsync(User, Co, "item", [G(1)], null, unknownBranch)).IsOk);
        Assert.Equal(0, store.ExistenceChecks);
    }

    [Fact]
    public async Task Documents_need_the_commercial_view_per_branch_and_the_family_view_per_branch()
    {
        var rows = new[]
        {
            Row(EntityLookupKind.Document, 1, branch: BrA, docType: "purchase_invoice"), Row(EntityLookupKind.Document, 2, branch: BrA, docType: "sales_invoice"), Row(EntityLookupKind.Document, 3, branch: BrA, docType: "other"),
            Row(EntityLookupKind.Document, 4, branch: BrB, docType: "other"), Row(EntityLookupKind.Document, 5, branch: BrB, docType: "purchase_invoice"),
        };
        var store = new FakeStore(rows);
        // commercial on A, purchasing on A and B, sales nowhere: A purchase and A other are visible; A sales and everything of B (no commercial view) are not
        var eff = Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.PurchasingView), Grant(ScopeKind.Branch, BrB, PermissionCatalog.Codes.PurchasingView));
        var r = await Svc(eff, store).SearchAsync(User, Co, Req("document", limit: 50));
        Assert.Equal([G(1), G(3)], r.Value!.Items.Select(i => i.Id).OrderBy(i => i));
        // no commercial view anywhere: refused even with the family views
        Assert.Equal(ConfigStatus.Forbidden, (await Svc(Company(PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.SalesView), store).SearchAsync(User, Co, Req("document"))).Status);
        // company-wide commercial view without any family view: only the types that belong to neither family
        var neither = await Svc(Company(PermissionCatalog.Codes.CommercialView), store).SearchAsync(User, Co, Req("document", limit: 50));
        Assert.Equal([G(3), G(4)], neither.Value!.Items.Select(i => i.Id).OrderBy(i => i));
    }

    [Fact]
    public async Task Recurring_templates_have_no_source_and_answer_like_an_unknown_kind()
    {
        var store = new FakeStore([]);
        var svc = Svc(Company(PermissionCatalog.Codes.ReconciliationView, "company.recurring.view"), store);
        var a = await svc.SearchAsync(User, Co, Req("recurringTemplate"));
        var unknown = await svc.SearchAsync(User, Co, Req("nonsense"));
        var wrongCase = await svc.SearchAsync(User, Co, Req("Party"));
        var nul = await svc.SearchAsync(User, Co, new EntityLookupRequest(null, null, null, null, null, null));
        foreach (var r in new[] { a, unknown, wrongCase, nul }) { Assert.Equal(ConfigStatus.Forbidden, r.Status); Assert.Equal(EntityLookupService.Unavailable, r.Code); }
        Assert.Empty(store.Queries);
        Assert.Equal(ConfigStatus.Forbidden, (await svc.LabelsAsync(User, Co, "recurringTemplate", [G(1)], null)).Status);
    }

    [Fact]
    public async Task Refusal_never_depends_on_the_input_and_is_identical_for_every_cause()
    {
        var store = new FakeStore([Row(EntityLookupKind.Party, 1)]);
        var denied = Svc(Eff(), store);
        var tooLong = new string('x', 500);
        var results = new[]
        {
            await denied.SearchAsync(User, Co, Req("party")),
            await denied.SearchAsync(User, Co, Req("party", tooLong, 99999, "!!notacursor", "garbage", "xx")),
            await Svc(Company(PermissionCatalog.Codes.PartiesView), store).SearchAsync(User, Co, Req("party", scope: $"c:{OtherCo:N}")),
            await Svc(Company(PermissionCatalog.Codes.PartiesView), store).SearchAsync(User, Co, Req("party", tooLong, scope: "nonsense")),
        };
        Assert.All(results, r => { Assert.Equal(ConfigStatus.Forbidden, r.Status); Assert.Equal(EntityLookupService.Unavailable, r.Code); Assert.Null(r.Fields); });
        Assert.Empty(store.Queries);
    }

    // ------------------------------------------------------------------------------------------------- scope

    [Fact]
    public async Task Scope_text_round_trips_and_only_the_strict_form_parses()
    {
        Assert.Equal($"c:{Co:N}/b:{BrA:N}", EntityLookupService.FormatScope(Co, BrA));
        Assert.True(EntityLookupService.TryParseScope($"c:{Co:N}/b:{BrA:N}", out var c, out var b)); Assert.Equal(Co, c); Assert.Equal(BrA, b);
        Assert.True(EntityLookupService.TryParseScope(null, out _, out var none)); Assert.Null(none);
        foreach (var bad in new[] { "c:", $"c:{Co}", $"c:{Co:N}/", $"c:{Co:N}/b:", $"c:{Co:N}/x:{BrA:N}", $" c:{Co:N}", $"c:{Co:N}/b:{BrA:N}/b:{BrB:N}", $"b:{BrA:N}", $"c:{Guid.Empty:N}", $"C:{Co:N}", $"c:{Co:N}/b:{Guid.Empty:N}" })
            Assert.False(EntityLookupService.TryParseScope(bad, out _, out _), bad);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Scope_must_be_the_callers_company_and_a_branch_the_caller_holds_and_that_exists()
    {
        var store = new FakeStore([Row(EntityLookupKind.BankAccount, 1, branch: BrA), Row(EntityLookupKind.BankAccount, 2, branch: BrB)], BrA, BrB);
        var eff = Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.CashAccountsView), Grant(ScopeKind.Branch, BrB, PermissionCatalog.Codes.CashAccountsView));
        var svc = Svc(eff, store);
        var ok = await svc.SearchAsync(User, Co, Req("bankAccount", scope: $"c:{Co:N}/b:{BrB:N}"));
        Assert.Equal([G(2)], ok.Value!.Items.Select(i => i.Id));
        Assert.Equal($"c:{Co:N}/b:{BrB:N}", ok.Value.Scope);
        Assert.Equal($"c:{Co:N}", (await svc.SearchAsync(User, Co, Req("bankAccount"))).Value!.Scope);
        // another company, a branch with no grant of the caller, a branch that does not exist: the same refusal
        var onlyA = Svc(Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.CashAccountsView)), store);
        foreach (var r in new[] { await svc.SearchAsync(User, Co, Req("bankAccount", scope: $"c:{OtherCo:N}")), await onlyA.SearchAsync(User, Co, Req("bankAccount", scope: $"c:{Co:N}/b:{BrB:N}")),
                                  await Svc(Company(PermissionCatalog.Codes.CashAccountsView), store).SearchAsync(User, Co, Req("bankAccount", scope: $"c:{Co:N}/b:{Guid.NewGuid():N}")) })
        { Assert.Equal(ConfigStatus.Forbidden, r.Status); Assert.Equal(EntityLookupService.Unavailable, r.Code); }
        // a caller who holds only a warehouse grant has no branch to scope to
        var wh = Svc(Eff(Grant(ScopeKind.Warehouse, WhA, PermissionCatalog.Codes.WarehousesView)), store);
        Assert.Equal(ConfigStatus.Forbidden, (await wh.SearchAsync(User, Co, Req("warehouse", scope: $"c:{Co:N}/b:{BrA:N}"))).Status);
    }

    [Fact]
    public async Task Branch_scope_narrows_branch_aware_kinds_and_labels_never_widen_it()
    {
        var store = new FakeStore([new FRow(EntityLookupKind.Warehouse, WhA, "A", "A", "a", "a", null, BrA), new FRow(EntityLookupKind.Warehouse, WhB, "B", "B", "b", "b", null, BrB)], BrA, BrB);
        var svc = Svc(Company(PermissionCatalog.Codes.WarehousesView), store);
        Assert.Equal([WhA], (await svc.SearchAsync(User, Co, Req("warehouse", scope: $"c:{Co:N}/b:{BrA:N}"))).Value!.Items.Select(i => i.Id));
        var labels = await svc.LabelsAsync(User, Co, "warehouse", [WhA, WhB], null, $"c:{Co:N}/b:{BrA:N}");
        Assert.Equal([WhA], labels.Value!.Keys);
    }

    // ------------------------------------------------------------------------------------------------- bounds, order, cursor

    [Fact]
    public async Task Page_size_is_bounded_and_defaulted_on_the_server()
    {
        var store = new FakeStore(Enumerable.Range(1, 200).Select(n => Row(EntityLookupKind.Party, n)));
        var svc = Svc(Company(PermissionCatalog.Codes.PartiesView), store);
        Assert.Equal(EntityLookupService.DefaultLimit, (await svc.SearchAsync(User, Co, Req("party"))).Value!.Items.Count);
        Assert.Equal(EntityLookupService.MaxLimit, (await svc.SearchAsync(User, Co, Req("party", limit: 100000))).Value!.Items.Count);
        Assert.Equal(1, (await svc.SearchAsync(User, Co, Req("party", limit: 0))).Value!.Items.Count);
        Assert.Equal(1, (await svc.SearchAsync(User, Co, Req("party", limit: -7))).Value!.Items.Count);
        Assert.All(store.Queries, q => Assert.True(q.Limit <= EntityLookupService.MaxLimit + 1));
    }

    [Fact]
    public async Task Cursor_chain_visits_every_visible_row_once_in_deterministic_order()
    {
        var store = new FakeStore(Enumerable.Range(1, 130).Select(n => Row(EntityLookupKind.Item, n, code: $"K{n % 7}")));   // repeated sort keys: the id breaks ties
        var svc = Svc(Company(PermissionCatalog.Codes.ItemsView), store);
        var seen = new List<Guid>(); string? cursor = null; var pages = 0;
        do { var r = await svc.SearchAsync(User, Co, Req("item", limit: 30, cursor: cursor)); seen.AddRange(r.Value!.Items.Select(i => i.Id)); cursor = r.Value.NextCursor; pages++; } while (cursor is not null && pages < 20);
        Assert.Equal(5, pages);
        Assert.Equal(130, seen.Count); Assert.Equal(130, seen.Distinct().Count());
        var again = new List<Guid>(); cursor = null;
        do { var r = await svc.SearchAsync(User, Co, Req("item", limit: 30, cursor: cursor)); again.AddRange(r.Value!.Items.Select(i => i.Id)); cursor = r.Value.NextCursor; } while (cursor is not null);
        Assert.Equal(seen, again);
        // the last page has no cursor; an exact multiple does not invent an empty page
        var exact = Svc(Company(PermissionCatalog.Codes.ItemsView), new FakeStore(Enumerable.Range(1, 30).Select(n => Row(EntityLookupKind.Item, n))));
        Assert.Null((await exact.SearchAsync(User, Co, Req("item", limit: 30))).Value!.NextCursor);
    }

    [Fact]
    public async Task Date_ordered_kinds_come_newest_first_and_page_consistently()
    {
        var rows = Enumerable.Range(1, 6).Select(n => new FRow(EntityLookupKind.FiscalYear, G(n), $"20{20 + n}-01-01", $"FY{n}", null, null, null)).ToList();
        var svc = Svc(Company(PermissionCatalog.Codes.FiscalYearsView), new FakeStore(rows));
        var p1 = await svc.SearchAsync(User, Co, Req("fiscalYear", limit: 4));
        var p2 = await svc.SearchAsync(User, Co, Req("fiscalYear", limit: 4, cursor: p1.Value!.NextCursor));
        Assert.Equal([G(6), G(5), G(4), G(3), G(2), G(1)], p1.Value.Items.Concat(p2.Value!.Items).Select(i => i.Id));
    }

    [Fact]
    public async Task A_cursor_belongs_to_one_request_and_a_forged_one_is_invalid()
    {
        var store = new FakeStore(Enumerable.Range(1, 80).Select(n => Row(EntityLookupKind.Item, n)), BrA);
        var svc = Svc(Company(PermissionCatalog.Codes.ItemsView), store);
        var cursor = (await svc.SearchAsync(User, Co, Req("item", limit: 10))).Value!.NextCursor;
        Assert.NotNull(cursor);
        foreach (var other in new[] { Req("item", "en1", 10, cursor), Req("item", null, 10, cursor, $"c:{Co:N}/b:{BrA:N}"), Req("item", null, 10, cursor, null, "ar"), Req("itemGroup", null, 10, cursor) })
        {
            var r = await svc.SearchAsync(User, Co, other);
            Assert.True(r.Status is ConfigStatus.Invalid or ConfigStatus.Forbidden, other.Kind);
            if (r.Status == ConfigStatus.Invalid) Assert.Contains(r.Fields!, f => f.Field == "cursor");
        }
        foreach (var bad in new[] { "!", "AAAA", new string('A', 600), Convert.ToBase64String("{\"K\":null,\"I\":\"00000000-0000-0000-0000-000000000000\",\"H\":\"x\"}"u8.ToArray()) })
        {
            var r = await svc.SearchAsync(User, Co, Req("item", cursor: bad));
            Assert.Equal(ConfigStatus.Invalid, r.Status); Assert.Contains(r.Fields!, f => f.Field == "cursor");
        }
    }

    [Fact]
    public async Task Search_text_is_capped_clean_and_applied_after_authorization()
    {
        var store = new FakeStore([Row(EntityLookupKind.Party, 1, code: "ACME"), Row(EntityLookupKind.Party, 2, code: "OTHER")]);
        var svc = Svc(Company(PermissionCatalog.Codes.PartiesView), store);
        Assert.Equal([G(1)], (await svc.SearchAsync(User, Co, Req("party", "  acme "))).Value!.Items.Select(i => i.Id));
        Assert.Equal(2, (await svc.SearchAsync(User, Co, Req("party", "   "))).Value!.Items.Count);
        foreach (var bad in new[] { new string('x', ListPaging.MaxSearchLength + 1), "a\u0000b", "a\nb" })
            Assert.Contains((await svc.SearchAsync(User, Co, Req("party", bad))).Fields!, f => f.Field == "q");
        Assert.Contains((await svc.SearchAsync(User, Co, Req("party", lang: "fr"))).Fields!, f => f.Field == "lang");
        Assert.True((await svc.SearchAsync(User, Co, Req("party", new string('x', ListPaging.MaxSearchLength)))).IsOk);   // the cap itself is allowed
    }

    [Fact]
    public async Task Permissions_are_read_on_every_call_and_never_cached()
    {
        var store = new FakeStore([Row(EntityLookupKind.Party, 1)]);
        var svc = Svc(Company(PermissionCatalog.Codes.PartiesView), store, out var perms);
        await svc.SearchAsync(User, Co, Req("party")); await svc.SearchAsync(User, Co, Req("party")); await svc.LabelsAsync(User, Co, "party", [G(1)], null);
        Assert.Equal(3, perms.Reads);
    }

    // ------------------------------------------------------------------------------------------------- labels

    [Fact]
    public async Task Labels_return_only_authorized_ids_and_a_hidden_id_equals_an_unknown_id()
    {
        var store = new FakeStore([new FRow(EntityLookupKind.Branch, BrA, "A", "A", "فرع", "Branch A", null), new FRow(EntityLookupKind.Branch, BrB, "B", "B", "فرع ب", "Branch B", null)]);
        var svc = Svc(Eff(Grant(ScopeKind.Branch, BrA, PermissionCatalog.Codes.BranchesView)), store);
        var unknown = Guid.NewGuid();
        var r = await svc.LabelsAsync(User, Co, "branch", [BrA, BrB, unknown, BrA, Guid.Empty], "en");
        Assert.Equal("A - Branch A", Assert.Single(r.Value!).Value);
        Assert.Equal([BrA], r.Value.Keys);
        Assert.Equal("A - فرع", (await svc.LabelsAsync(User, Co, "branch", [BrA], "ar")).Value![BrA]);
        // the id list handed to the store is the distinct, non-empty list
        Assert.Equal([BrA, BrB, unknown], store.Queries[0].Ids);
        // refused kind, too many ids, bad language, empty list
        Assert.Equal(ConfigStatus.Forbidden, (await svc.LabelsAsync(User, Co, "party", [G(1)], null)).Status);
        Assert.Contains((await svc.LabelsAsync(User, Co, "branch", Enumerable.Range(1, ListPaging.MaxIds + 1).Select(G).ToList(), null)).Fields!, f => f.Field == "ids");
        Assert.Contains((await svc.LabelsAsync(User, Co, "branch", [BrA], "zz")).Fields!, f => f.Field == "lang");
        Assert.Empty((await svc.LabelsAsync(User, Co, "branch", [], null)).Value!);
        Assert.Empty((await svc.LabelsAsync(User, Co, "branch", null, null)).Value!);
        Assert.Equal(2, store.Queries.Count);   // only the two authorized label calls reached the store; the refused, invalid and empty calls did not
    }

    [Fact]
    public async Task Labels_ignore_rows_the_store_returns_that_were_not_asked_for()
    {
        var store = new FakeStore([Row(EntityLookupKind.Party, 1)]) { ReturnUnrequested = true };
        var r = await Svc(Company(PermissionCatalog.Codes.PartiesView), store).LabelsAsync(User, Co, "party", [G(1)], null);
        Assert.Equal([G(1)], r.Value!.Keys);
    }

    [Fact]
    public void Label_is_code_name_detail_in_the_requested_language_with_a_fallback()
    {
        var row = new LookupRow(G(1), "k", "C1", "اسم", "Name", "2026-01-01");
        Assert.Equal("C1 - Name - 2026-01-01", EntityLookupLabels.Compose(row, "en"));
        Assert.Equal("C1 - اسم - 2026-01-01", EntityLookupLabels.Compose(row, "ar"));
        Assert.Equal("C1 - Name", EntityLookupLabels.Compose(row with { NameAr = " ", Detail = null }, "ar"));
        Assert.Equal("C1", EntityLookupLabels.Compose(row with { NameAr = "C1", NameEn = null, Detail = null }, "ar"));   // never "C1 - C1"
        Assert.Equal("-", EntityLookupLabels.Compose(new LookupRow(G(1), "k", null, null, null, null), "en"));
    }

    [Fact]
    public void Kind_names_are_the_exact_wire_names_and_every_kind_is_registered()
    {
        foreach (var k in Enum.GetValues<EntityLookupKind>()) { Assert.True(EntityLookupKinds.TryParse(EntityLookupKinds.NameOf(k), out var back)); Assert.Equal(k, back); }
        Assert.False(EntityLookupKinds.TryParse("PARTY", out _));
        Assert.False(EntityLookupKinds.TryParse(" party", out _));
        Assert.Equal(12, Enum.GetValues<EntityLookupKind>().Length);
        Assert.Equal(["bankAccount", "bankSession", "party", "branch", "warehouse", "item", "itemGroup", "account", "costCenter", "fiscalYear", "document", "recurringTemplate"], Enum.GetValues<EntityLookupKind>().Select(EntityLookupKinds.NameOf));
    }

    [Fact]
    public void No_new_permission_code_is_needed_every_reused_code_exists_in_the_catalog()
    {
        foreach (var code in new[] { PermissionCatalog.Codes.BranchesView, PermissionCatalog.Codes.WarehousesView, PermissionCatalog.Codes.PartiesView, PermissionCatalog.Codes.ItemsView, PermissionCatalog.Codes.ItemGroupsView, PermissionCatalog.Codes.AccountsView,
                                      PermissionCatalog.Codes.CostCentersView, PermissionCatalog.Codes.FiscalYearsView, PermissionCatalog.Codes.ReconciliationView, PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.CommercialView,
                                      PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.SalesView })
            Assert.True(PermissionCatalog.Default.TryGet(code, out _), code);
    }
}
