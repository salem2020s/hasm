using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Owner decision E-1 (D-601), V-43: a return takes its pool from explicit lineage; no universal order; ambiguity is refused; the legacy planner entry is unchanged.</summary>
public class PurchaseReturnLineageTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), Inv = Guid.NewGuid(), InvDoc = Guid.NewGuid(), TaxAcc = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new();
    private static readonly Guid Doc = Guid.NewGuid();

    /// <summary>10 received at 1000.00; <c>inv</c> invoiced (amount follows the proportional share), the rest uninvoiced.</summary>
    private static PurchaseReturnOriginal O(decimal inv, decimal invAmt) => new(Doc, 1, Sup, "USD", null, 10m, 1000m, 0m, null, true, false, inv, invAmt, 0m, 0m, 0m, 0m, 0m, 0m, 0m, Inv);
    private static PurchaseReturnInput R(decimal qty, decimal cost, decimal? credit = null) => new(Sup, "USD", null, "USD", 2, true, qty, cost, true, credit);

    [Fact] public void Both_pools_open_and_no_lineage_is_ambiguous() => Assert.Equal(ReturnLineageRefusal.Ambiguous, PurchaseReturnLineageResolver.Resolve(O(4m, 400m), 1m, null).RefusalCode);
    [Fact] public void Only_uninvoiced_open_needs_no_lineage() => Assert.False(PurchaseReturnLineageResolver.Resolve(O(0m, 0m), 2m, null).Invoiced);
    [Fact] public void Invoiced_return_without_the_invoice_line_is_refused_even_when_only_invoiced_quantity_is_open() =>
        Assert.Equal(ReturnLineageRefusal.IncompleteInvoicedLineage, PurchaseReturnLineageResolver.Resolve(O(10m, 1000m), 2m, null).RefusalCode);

    [Fact]
    public void Receipt_line_cleared_by_two_invoices_needs_the_invoice_line_named()
    {
        // 6 units cleared by invoice A, 4 by invoice B: the original line shows 10 invoiced; without a named invoice line the credit note target is unsubstantiated
        var o = O(10m, 1000m);
        Assert.Equal(ReturnLineageRefusal.IncompleteInvoicedLineage, PurchaseReturnLineageResolver.Resolve(o, 1m, null).RefusalCode);
        Assert.True(PurchaseReturnLineageResolver.Resolve(o, 1m, new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1)).Invoiced);
        Assert.True(PurchaseReturnLineageResolver.Resolve(o, 1m, new(Doc, 1, ReturnTarget.Invoiced, Guid.NewGuid(), 2)).Invoiced);
    }

    [Fact]
    public void Explicit_invoiced_target_wins_even_when_uninvoiced_quantity_exists()
    {
        var o = O(4m, 400m);
        var r = PurchaseReturnLineageResolver.PlanWithLineage(o, R(1m, 100m, 100m), new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1), Taxes, Grni, CtlV);
        Assert.True(r.Accepted); Assert.True(r.Plan!.InvoicedState);
        // the legacy entry would have picked the uninvoiced pool for the same facts: that built-in order is exactly what E-1 forbids as a universal rule
        Assert.False(PurchaseReturnPlanner.Plan(o, R(1m, 100m), Taxes, Grni, CtlV).Plan!.InvoicedState);
    }

    [Fact]
    public void Explicit_uninvoiced_target_is_planned_against_grni()
    {
        var r = PurchaseReturnLineageResolver.PlanWithLineage(O(4m, 400m), R(1m, 100m), new(Doc, 1, ReturnTarget.Uninvoiced, null, null), Taxes, Grni, CtlV);
        Assert.True(r.Accepted); Assert.False(r.Plan!.InvoicedState);
        Assert.Contains(r.Plan.Journal, j => j.AccountId == Grni && j.Debit == 100m);
    }

    [Fact] public void Ambiguous_return_is_refused_by_the_lineage_entry() => Assert.Equal(ReturnLineageRefusal.Ambiguous, PurchaseReturnLineageResolver.PlanWithLineage(O(4m, 400m), R(1m, 100m), null, Taxes, Grni, CtlV).RefusalCode);
    [Fact] public void Target_that_cannot_take_the_whole_quantity_is_refused_not_split() => Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, PurchaseReturnLineageResolver.Resolve(O(4m, 400m), 5m, new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1)).RefusalCode);
    [Fact] public void Lineage_of_another_line_is_refused() => Assert.Equal(ReturnLineageRefusal.DoesNotMatchOriginal, PurchaseReturnLineageResolver.Resolve(O(4m, 400m), 1m, new(Guid.NewGuid(), 1, ReturnTarget.Uninvoiced, null, null)).RefusalCode);
    [Fact] public void Invoiced_lineage_must_name_the_invoice_line() => Assert.Equal(ReturnLineageRefusal.IncompleteInvoicedLineage, PurchaseReturnLineageResolver.Resolve(O(4m, 400m), 1m, new(Doc, 1, ReturnTarget.Invoiced, null, null)).RefusalCode);
    [Fact] public void Uninvoiced_lineage_must_not_name_an_invoice() => Assert.Equal(ReturnLineageRefusal.UninvoicedWithInvoiceReference, PurchaseReturnLineageResolver.Resolve(O(4m, 400m), 1m, new(Doc, 1, ReturnTarget.Uninvoiced, InvDoc, 1)).RefusalCode);
    [Fact] public void Missing_original_is_refused() => Assert.Equal(PurchaseReturnRefusal.OriginalRequired, PurchaseReturnLineageResolver.PlanWithLineage(null, R(1m, 1m), null, Taxes, Grni, CtlV).RefusalCode);

    [Fact]
    public void Forced_pool_never_changes_the_legacy_default()
    {
        var o = O(0m, 0m);
        Assert.Equal(PurchaseReturnPlanner.Plan(o, R(2m, 200m), Taxes, Grni, CtlV).Plan!.Cost, PurchaseReturnPlanner.Plan(o, R(2m, 200m), Taxes, Grni, CtlV, forcedInvoiced: false).Plan!.Cost);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, PurchaseReturnPlanner.Plan(o, R(2m, 200m), Taxes, Grni, CtlV, forcedInvoiced: true).RefusalCode);
    }
}
