using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>M-PUR-04 LOCAL EVIDENCE (fake source; the SQL adapter is blocked, N-1).</summary>
public class MasterGrniReadServiceTests
{
    private static readonly Guid Co = Guid.NewGuid(), S1 = Guid.NewGuid(), S2 = Guid.NewGuid();
    private sealed class Src(GrniReadFacts f) : IGrniReadSource { public int Reads; public Task<GrniReadFacts> ReadAsync(Guid c, CancellationToken ct = default) { Reads++; return Task.FromResult(f); } }
    private static GrniReceiptLine L(Guid sup, decimal val, string cur = "USD") => new(Guid.NewGuid(), 1, sup, cur, 10m, val, 0m, 0m);
    private sealed class Authority(bool yes) : IGrniAllSuppliersAuthority { public Task<bool> MayReadAllSuppliersAsync(Guid a, Guid c, CancellationToken ct = default) => Task.FromResult(yes); }
    private static readonly GrniReadScope All = GrniReadScope.AllSuppliersAsync(new Authority(true), Guid.NewGuid(), Co).GetAwaiter().GetResult();

    [Fact]
    public async Task Absent_empty_and_unauthorized_all_supplier_scopes_read_nothing_and_a_caller_cannot_assert_unrestricted_access()
    {
        var src = new Src(new([L(S1, 100m)], 100m, 0));
        var svc = new MasterGrniReadService(src, "USD");
        Assert.Equal(ConfigStatus.Forbidden, (await svc.OpenItemsAsync(Co, null!, null, 0, 10)).Status);                       // absent scope
        Assert.Equal(ConfigStatus.Forbidden, (await svc.OpenItemsAsync(Co, GrniReadScope.None, null, 0, 10)).Status);          // explicit none
        var denied = await GrniReadScope.AllSuppliersAsync(new Authority(false), Guid.NewGuid(), Co);
        Assert.Equal(ConfigStatus.Forbidden, (await svc.OpenItemsAsync(Co, denied, null, 0, 10)).Status);                      // authority refuses
        var anon = await GrniReadScope.AllSuppliersAsync(new Authority(true), Guid.Empty, Co);
        Assert.Equal(ConfigStatus.Forbidden, (await svc.OpenItemsAsync(Co, anon, null, 0, 10)).Status);                        // no actor
        Assert.Equal(0, src.Reads);
        var none = (await svc.OpenItemsAsync(Co, GrniReadScope.Only([]), null, 0, 10)).Value!;                                  // permitted, empty set: nothing visible
        Assert.Equal(0, none.Page.Total);
        Assert.Equal(1, (await svc.OpenItemsAsync(Co, All, null, 0, 10)).Value!.Page.Total);
    }

    [Fact]
    public async Task Open_sum_reconciles_to_the_supplied_ledger_balance()
    {
        var src = new Src(new([L(S1, 100m), L(S2, 50m)], 150m, 0));
        var r = (await new MasterGrniReadService(src, "USD").OpenItemsAsync(Co, All, null, 0, 10)).Value!;
        Assert.True(r.Close!.Clear); Assert.Equal(2, r.Page.Total); Assert.Equal(1, src.Reads);
    }

    [Fact]
    public async Task Broken_identity_and_pending_entries_are_reported_together()
    {
        var src = new Src(new([L(S1, 100m)], 90m, 2));
        var c = (await new MasterGrniReadService(src, "USD").OpenItemsAsync(Co, All, null, 0, 10)).Value!.Close!;
        Assert.False(c.Clear); Assert.Contains(GrniCloseCodes.IdentityBroken, c.Codes); Assert.Contains(GrniCloseCodes.PurchaseAccountingPending, c.Codes);
    }

    [Fact]
    public async Task Scope_is_applied_before_totals_and_paging_and_hidden_supplier_looks_empty()
    {
        var src = new Src(new([L(S1, 100m), L(S2, 50m)], 150m, 0));
        var svc = new MasterGrniReadService(src, "USD");
        var scoped = GrniReadScope.Only([S1]);
        var r =(await svc.OpenItemsAsync(Co, scoped, null, 0, 1)).Value!;
        Assert.Equal(1, r.Page.Total); Assert.Equal(100m, Assert.Single(r.Page.SupplierTotals).OpenValue);
        Assert.Null(r.Close); Assert.False(r.CloseDisclosed);   // the company-wide verdict is not part of a supplier-scoped answer
        var hidden = (await svc.OpenItemsAsync(Co, scoped, S2, 0, 10)).Value!;
        Assert.Equal(0, hidden.Page.Total); Assert.Empty(hidden.Page.Items); Assert.Empty(hidden.Page.SupplierTotals);
    }

    [Fact]
    public async Task A_supplier_scoped_caller_receives_no_part_of_the_company_wide_close_verdict()
    {
        var src = new Src(new([L(S1, 100m), L(S2, 50m)], 140m, 3));   // broken identity and pending entries exist company-wide
        var svc = new MasterGrniReadService(src, "USD");
        foreach (var scope in new[] { GrniReadScope.Only([S1]), GrniReadScope.Only([S1, S2]), GrniReadScope.Only([]) })
        {
            var r = (await svc.OpenItemsAsync(Co, scope, null, 0, 10)).Value!;
            Assert.Null(r.Close); Assert.False(r.CloseDisclosed);   // no Clear/Holds verdict, no codes (identity_broken / purchase_accounting_pending), no amounts, no counts, no zero placeholders
        }
        var full = (await svc.OpenItemsAsync(Co, All, null, 0, 10)).Value!;   // an independently authorized company-wide caller keeps the full verdict
        Assert.True(full.CloseDisclosed); var c = full.Close!;
        Assert.False(c.Clear); Assert.Contains(GrniCloseCodes.IdentityBroken, c.Codes); Assert.Contains(GrniCloseCodes.PurchaseAccountingPending, c.Codes);
        Assert.Equal((140m, 150m, 3), (c.Reconciliation.LedgerBalance, c.Reconciliation.RegisterOpenValue, c.PendingEntries));
    }

    [Fact]
    public async Task Forbidden_invalid_paging_and_inconsistency_are_refused_or_reported()
    {
        var src = new Src(new([L(S1, 100m, "EUR")], 0m, 0));
        var svc = new MasterGrniReadService(src, "USD");
        Assert.Equal(ConfigStatus.Forbidden, (await svc.OpenItemsAsync(Co, GrniReadScope.None, null, 0, 10)).Status);
        Assert.Equal(0, src.Reads);
        Assert.Equal(ConfigStatus.Invalid, (await svc.OpenItemsAsync(Co, All, null, 0, 0)).Status);
        Assert.Equal(ConfigStatus.Invalid, (await svc.OpenItemsAsync(Co, All, null, -1, 10)).Status);
        var r = (await svc.OpenItemsAsync(Co, All, null, 0, 10)).Value!;
        Assert.False(r.Close!.Clear); Assert.False(r.Close.Reconciliation.Holds);   // foreign-currency line: reported, never converted
    }
}
