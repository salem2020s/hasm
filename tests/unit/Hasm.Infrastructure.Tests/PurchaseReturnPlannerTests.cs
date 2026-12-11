using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S8 pure return planning (D-203, O3-A): original required, returnable quantity, proportional cost with final residual, credit must equal cost, both journals balance, refusal matrix.</summary>
public class PurchaseReturnPlannerTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), Inv = Guid.NewGuid(), TaxId = Guid.NewGuid(), TaxAcc = Guid.NewGuid(), NrId = Guid.NewGuid();
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new() { [TaxId] = new(TaxRecoverability.FullyRecoverable, TaxAcc), [NrId] = new(TaxRecoverability.NonRecoverable, null) };

    private static PurchaseReturnOriginal O(decimal qty = 3m, decimal cost = 100000m, decimal tax = 0m, Guid? taxId = null, decimal invoiced = 0m, decimal rq = 0m, decimal rc = 0m, decimal rt = 0m) =>
        new(Guid.NewGuid(), 1, Sup, "USD", null, qty, cost, tax, taxId, true, false, invoiced, rq, rc, rt, Inv);
    private static PurchaseReturnInput R(decimal qty, decimal credit, bool open = true) => new(Sup, "USD", null, 2, open, qty, credit);
    private static PurchaseReturnPlanResult P(PurchaseReturnOriginal? o, PurchaseReturnInput r) => PurchaseReturnPlanner.Plan(o, r, Taxes, Grni, Ctl);

    [Fact]
    public void Three_returns_add_up_to_the_original_cost_exactly_with_the_residual_on_the_last()
    {
        decimal rc = 0m, rq = 0m;
        var costs = new List<decimal>();
        for (var i = 0; i < 3; i++)
        {
            var d = ReceiptValuationDerivation.Derive(100000m, 3m, 1m, rq, rc, 2);
            var res = P(O(rq: rq, rc: rc), R(1m, d.Amount));
            Assert.True(res.Accepted);
            Assert.Equal(i == 2, res.Plan!.IsFinalReturn);
            costs.Add(res.Plan.Cost); rc += res.Plan.Cost; rq += 1m;
        }
        Assert.Equal([33333.33m, 33333.33m, 33333.34m], costs);
        Assert.Equal(100000m, costs.Sum());
    }

    [Fact]
    public void Uninvoiced_return_debits_grni_and_credits_inventory_and_balances()
    {
        var res = P(O(), R(1m, 33333.33m));
        var j = res.Plan!.Journal;
        Assert.False(res.Plan.InvoicedState);
        Assert.Equal(33333.33m, j.Single(x => x.AccountId == Grni).Debit);
        Assert.Equal(33333.33m, j.Single(x => x.AccountId == Inv).Credit);
        Assert.Equal(j.Sum(x => x.Debit), j.Sum(x => x.Credit));
    }

    [Fact]
    public void Invoiced_return_debits_the_supplier_account_and_reverses_input_tax_proportionally()
    {
        var res = P(O(qty: 4m, cost: 100m, tax: 15m, taxId: TaxId, invoiced: 4m), R(1m, 25m + 3.75m));
        var j = res.Plan!.Journal;
        Assert.True(res.Plan.InvoicedState);
        Assert.Equal(28.75m, j.Single(x => x.AccountId == Ctl).Debit);
        Assert.Equal(25m, j.Single(x => x.AccountId == Inv).Credit);
        Assert.Equal(3.75m, j.Single(x => x.AccountId == TaxAcc).Credit);
        Assert.Equal(j.Sum(x => x.Debit), j.Sum(x => x.Credit));
    }

    [Theory]
    [InlineData("33333.32")]
    [InlineData("33333.34")]
    [InlineData("0")]
    public void A_supplier_credit_that_differs_from_the_carrying_cost_is_refused(string credit) =>
        Assert.Equal(PurchaseReturnRefusal.CreditDiffersFromCost, P(O(), R(1m, decimal.Parse(credit))).RefusalCode);

    [Fact]
    public void Refusal_matrix()
    {
        Assert.Equal(PurchaseReturnRefusal.OriginalRequired, P(null, R(1m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.NonPositiveQuantity, P(O(), R(0m, 0m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.PeriodNotOpen, P(O(), R(1m, 33333.33m, false)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, P(O() with { CostEntryReadable = false }, R(1m, 33333.33m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, P(O() with { CostEntryReversed = true }, R(1m, 33333.33m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, P(O(rq: 3m, rc: 100000m), R(1m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, P(O(), R(3.5m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.FxDifferenceNotSupported, P(O(), R(1m, 1m) with { CurrencyCode = "EUR" }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.FxDifferenceNotSupported, P(O(), R(1m, 1m) with { ExchangeRate = 1.1m }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.SpansInvoicedAndUninvoiced, P(O(invoiced: 2m), R(2m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.TaxRecoverabilityNotSupported, P(O(qty: 1m, cost: 10m, tax: 1m, taxId: NrId, invoiced: 1m), R(1m, 11m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.TaxRecoverabilityUndeclared, P(O(qty: 1m, cost: 10m, tax: 1m, invoiced: 1m), R(1m, 11m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.MappingMissing, PurchaseReturnPlanner.Plan(O(), R(1m, 33333.33m), Taxes, null, Ctl).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.SupplierControlAccountMissing, PurchaseReturnPlanner.Plan(O(), R(1m, 33333.33m), Taxes, Grni, null).RefusalCode);
    }

    [Fact]
    public void Returnable_quantity_after_a_partial_return_is_enforced()
    {
        Assert.True(P(O(rq: 2m, rc: 66666.66m), R(1m, 33333.34m)).Accepted);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, P(O(rq: 2m, rc: 66666.66m), R(2m, 1m)).RefusalCode);
    }
}
