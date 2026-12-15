using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw22;

/// <summary>
/// LW-V3 T-PUR-002 (return caps): residual behaviour of the return-lineage resolver that the original V-43 tests do not pin: pools reduced by EARLIER returns, exact-boundary quantities,
/// a non-positive invoice line number, a refused return carrying no plan, and lineage that never lets one pool absorb what only the other can take. Pure; no schema, no posting.
/// </summary>
public sealed class V3PurchaseReturnLineageResidualTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), Inv = Guid.NewGuid(), InvDoc = Guid.NewGuid(), Doc = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new();

    /// <summary>10 received; <c>inv</c> invoiced; <c>retUn</c>/<c>retInv</c> already returned from the uninvoiced/invoiced pool.</summary>
    private static PurchaseReturnOriginal O(decimal inv, decimal retUn = 0m, decimal retInv = 0m) =>
        new(Doc, 1, Sup, "USD", null, 10m, 1000m, 0m, null, true, false, inv, inv * 100m, 0m, retUn, retUn * 100m, 0m, retInv, retInv * 100m, 0m, Inv);
    private static PurchaseReturnInput R(decimal qty, decimal cost) => new(Sup, "USD", null, "USD", 2, true, qty, cost, true, null);

    [Fact]
    public void Earlier_uninvoiced_returns_shrink_the_uninvoiced_pool_and_an_exhausted_pool_removes_the_ambiguity()
    {
        // 4 invoiced, 6 uninvoiced of which 6 were already returned: only the invoiced pool is open, so a lineage-less return must still name the invoice line.
        Assert.Equal(ReturnLineageRefusal.IncompleteInvoicedLineage, PurchaseReturnLineageResolver.Resolve(O(4m, retUn: 6m), 1m, null).RefusalCode);
        // 5 of the 6 uninvoiced already returned: both pools open (1 and 4) => ambiguous.
        Assert.Equal(ReturnLineageRefusal.Ambiguous, PurchaseReturnLineageResolver.Resolve(O(4m, retUn: 5m), 1m, null).RefusalCode);
    }

    [Fact]
    public void Earlier_invoiced_returns_shrink_the_invoiced_pool_and_an_exhausted_invoiced_pool_leaves_only_the_uninvoiced_pool()
    {
        // all 4 invoiced units already returned: the uninvoiced pool (6) is the only pool; no lineage needed.
        var r = PurchaseReturnLineageResolver.Resolve(O(4m, retInv: 4m), 2m, null);
        Assert.Equal(false, r.Invoiced);
        // an explicit invoiced target on the exhausted pool cannot take even one unit
        Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, PurchaseReturnLineageResolver.Resolve(O(4m, retInv: 4m), 1m, new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1)).RefusalCode);
    }

    [Fact]
    public void A_pool_takes_exactly_its_remaining_quantity_and_not_one_unit_more_without_splitting()
    {
        var o = O(4m, retUn: 2m, retInv: 1m);   // uninvoiced pool: 10-4-2 = 4, invoiced pool: 4-1 = 3
        Assert.True(PurchaseReturnLineageResolver.Resolve(o, 4m, new(Doc, 1, ReturnTarget.Uninvoiced, null, null)).Invoiced == false);
        Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, PurchaseReturnLineageResolver.Resolve(o, 4.01m, new(Doc, 1, ReturnTarget.Uninvoiced, null, null)).RefusalCode);
        Assert.True(PurchaseReturnLineageResolver.Resolve(o, 3m, new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1)).Invoiced == true);
        // 5 would fit the two pools together (4 + 3) but must be refused, never split across pools
        Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, PurchaseReturnLineageResolver.Resolve(o, 5m, new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1)).RefusalCode);
        Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, PurchaseReturnLineageResolver.Resolve(o, 5m, new(Doc, 1, ReturnTarget.Uninvoiced, null, null)).RefusalCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void An_invoice_line_number_below_one_is_an_incomplete_invoiced_lineage(int lineNo)
    {
        Assert.Equal(ReturnLineageRefusal.IncompleteInvoicedLineage, PurchaseReturnLineageResolver.Resolve(O(4m), 1m, new(Doc, 1, ReturnTarget.Invoiced, InvDoc, lineNo)).RefusalCode);
        Assert.Equal(ReturnLineageRefusal.IncompleteInvoicedLineage, PurchaseReturnLineageResolver.Resolve(O(4m), 1m, new(Doc, 1, ReturnTarget.Invoiced, null, 1)).RefusalCode);
    }

    [Fact]
    public void The_original_line_number_is_part_of_the_lineage_match()
    {
        Assert.Equal(ReturnLineageRefusal.DoesNotMatchOriginal, PurchaseReturnLineageResolver.Resolve(O(4m), 1m, new(Doc, 2, ReturnTarget.Uninvoiced, null, null)).RefusalCode);
    }

    [Fact]
    public void An_invoice_reference_on_an_uninvoiced_target_is_refused_whichever_half_is_present()
    {
        Assert.Equal(ReturnLineageRefusal.UninvoicedWithInvoiceReference, PurchaseReturnLineageResolver.Resolve(O(4m), 1m, new(Doc, 1, ReturnTarget.Uninvoiced, InvDoc, null)).RefusalCode);
        Assert.Equal(ReturnLineageRefusal.UninvoicedWithInvoiceReference, PurchaseReturnLineageResolver.Resolve(O(4m), 1m, new(Doc, 1, ReturnTarget.Uninvoiced, null, 3)).RefusalCode);
    }

    [Fact]
    public void A_refused_lineage_plan_carries_a_code_and_no_plan_and_a_non_positive_quantity_is_refused_first()
    {
        var refused = PurchaseReturnLineageResolver.PlanWithLineage(O(4m), R(1m, 100m), null, Taxes, Grni, CtlV);
        Assert.False(refused.Accepted);
        Assert.Null(refused.Plan);
        Assert.Equal(ReturnLineageRefusal.Ambiguous, refused.RefusalCode);
        // quantity check precedes lineage resolution, so an ambiguous AND zero-quantity return reports the quantity
        Assert.Equal(PurchaseReturnRefusal.NonPositiveQuantity, PurchaseReturnLineageResolver.PlanWithLineage(O(4m), R(0m, 0m), null, Taxes, Grni, CtlV).RefusalCode);
    }

    [Fact]
    public void The_same_facts_and_lineage_produce_the_same_decision_every_time()
    {
        var o = O(4m, retUn: 1m);
        var lineage = new ReturnLineage(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1);
        Assert.Equal(PurchaseReturnLineageResolver.Resolve(o, 2m, lineage), PurchaseReturnLineageResolver.Resolve(o, 2m, lineage));
    }
}
