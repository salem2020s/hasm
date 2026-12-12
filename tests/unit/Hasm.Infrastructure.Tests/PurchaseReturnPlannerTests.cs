using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S8 pure return planning (plan row S8, D-203, D-256 CQ-10, D-336): engine issue cost must equal the original cost, statutory policy confirmed, original required, returnable quantity, coherent series, tax only over invoiced units.</summary>
public class PurchaseReturnPlannerTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), Inv = Guid.NewGuid(), TaxId = Guid.NewGuid(), TaxAcc = Guid.NewGuid(), NrId = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new() { [TaxId] = new(TaxRecoverability.FullyRecoverable, TaxAcc), [NrId] = new(TaxRecoverability.NonRecoverable, null) };

    /// <summary>Uninvoiced original by default; <c>inv</c> sets the invoiced quantity (amount and tax then follow the S6 series, passed explicitly).</summary>
    private static PurchaseReturnOriginal O(decimal qty = 3m, decimal val = 100000m, decimal tax = 0m, Guid? taxId = null, decimal inv = 0m, decimal invAmt = 0m, decimal invTax = 0m,
        decimal ruq = 0m, decimal rua = 0m, decimal rut = 0m, decimal riq = 0m, decimal ria = 0m, decimal rit = 0m) =>
        new(Guid.NewGuid(), 1, Sup, "USD", null, qty, val, tax, taxId, true, false, inv, invAmt, invTax, ruq, rua, rut, riq, ria, rit, Inv);
    private static PurchaseReturnInput R(decimal qty, decimal engine, decimal? credit = null, bool open = true, bool policy = true, int minor = 2) =>
        new(Sup, "USD", null, "USD", minor, open, qty, engine, policy, credit);
    private static PurchaseReturnPlanResult P(PurchaseReturnOriginal? o, PurchaseReturnInput r) => PurchaseReturnPlanner.Plan(o, r, Taxes, Grni, CtlV);

    [Fact]
    public void Three_uninvoiced_returns_add_up_to_the_original_cost_with_the_residual_on_the_last()
    {
        decimal rua = 0m, ruq = 0m;
        var costs = new List<decimal>();
        for (var i = 0; i < 3; i++)
        {
            var exp = ReceiptValuationDerivation.Derive(100000m, 3m, 1m, ruq, rua, 2).Amount;
            var res = P(O(ruq: ruq, rua: rua), R(1m, exp));
            Assert.True(res.Accepted);
            Assert.Equal(i == 2, res.Plan!.IsFinalReturn);
            costs.Add(res.Plan.Cost); rua += res.Plan.Cost; ruq += 1m;
        }
        Assert.Equal([33333.33m, 33333.33m, 33333.34m], costs);
    }

    [Fact]
    public void Uninvoiced_return_debits_grni_credits_inventory_balances_and_needs_no_credit()
    {
        var res = P(O(), R(1m, 33333.33m));
        var j = res.Plan!.Journal;
        Assert.False(res.Plan.InvoicedState);
        Assert.Equal(33333.33m, j.Single(x => x.AccountId == Grni).Debit);
        Assert.Equal(33333.33m, j.Single(x => x.AccountId == Inv).Credit);
        Assert.Equal(j.Sum(x => x.Debit), j.Sum(x => x.Credit));
        Assert.Equal(PurchaseReturnRefusal.CreditNotApplicable, P(O(), R(1m, 33333.33m, credit: 33333.33m)).RefusalCode);
    }

    [Fact]
    public void Invoiced_return_debits_the_supplier_account_and_reverses_input_tax_proportionally()
    {
        var res = P(O(qty: 4m, val: 100m, tax: 15m, taxId: TaxId, inv: 4m, invAmt: 100m, invTax: 15m), R(1m, 25m, credit: 28.75m));
        var j = res.Plan!.Journal;
        Assert.True(res.Plan.InvoicedState);
        Assert.Equal(28.75m, j.Single(x => x.AccountId == Ctl).Debit);
        Assert.Equal(25m, j.Single(x => x.AccountId == Inv).Credit);
        Assert.Equal(3.75m, j.Single(x => x.AccountId == TaxAcc).Credit);
        Assert.Equal(j.Sum(x => x.Debit), j.Sum(x => x.Credit));
    }

    [Fact]
    public void H2_probe_JOD_return_2_uninvoiced_invoice_8_return_8_credits_92_and_reverses_exactly_12_tax()
    {
        // receive 10 (100.000, tax 15.000); return 2 uninvoiced
        var step1 = P(O(qty: 10m, val: 100m, tax: 15m, taxId: TaxId), R(2m, 20m, minor: 3));
        Assert.True(step1.Accepted);
        Assert.Equal(3m, step1.Plan!.UninvoicedTaxShare);
        // invoice 8 through the matcher on the same combined series: net 80.000, tax 12.000
        var facts = new ReceiptLineFacts(Guid.NewGuid(), 1, Sup, "JOD", null, 10m, 100m, 15m, TaxId, 0m, 0m, 0m, 2m, 20m, 3m);
        var inv = SupplierInvoiceMatcher.Match(new(Sup, "JOD", null, 3, [new(facts.ReceiptDocumentId, 1, 8m, 80m, 12m)]), [facts], Taxes, Grni, CtlV, "JOD");
        Assert.True(inv.Accepted);
        // return all 8 invoiced units: tax series over invoiced units only
        var o = O(qty: 10m, val: 100m, tax: 15m, taxId: TaxId, inv: 8m, invAmt: 80m, invTax: 12m, ruq: 2m, rua: 20m, rut: 3m);
        var ok = PurchaseReturnPlanner.Plan(o, R(8m, 80m, credit: 92m, minor: 3) with { CurrencyCode = "USD" }, Taxes, Grni, CtlV);
        Assert.True(ok.Accepted);
        Assert.Equal(12m, ok.Plan!.Tax);
        Assert.Equal(12m, ok.Plan.Journal.Single(x => x.AccountId == TaxAcc).Credit);
        Assert.Equal(PurchaseReturnRefusal.CreditDiffersFromCost, P(o, R(8m, 80m, credit: 95m, minor: 3)).RefusalCode);
    }

    [Theory]
    [InlineData("33333.32")]
    [InlineData("33333.34")]
    [InlineData("0")]
    public void M2_a_supplier_credit_that_differs_from_cost_plus_tax_is_refused_including_cost_without_tax(string credit)
    {
        var o = O(qty: 3m, val: 100000m, tax: 15000m, taxId: TaxId, inv: 3m, invAmt: 100000m, invTax: 15000m);
        Assert.Equal(PurchaseReturnRefusal.CreditDiffersFromCost, P(o, R(1m, 33333.33m, credit: decimal.Parse(credit))).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CreditDiffersFromCost, P(o, R(1m, 33333.33m, credit: 33333.33m)).RefusalCode); // cost without the 5000.00 tax
        Assert.True(P(o, R(1m, 33333.33m, credit: 38333.33m)).Accepted);
    }

    [Fact]
    public void H1_the_stock_out_is_refused_unless_the_engine_issue_cost_equals_the_original_cost()
    {
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, P(O(), R(1m, 33333.34m)).RefusalCode);   // engine would issue at another cost
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, P(O(), R(1m, 0m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.StatutoryPolicyUnconfirmed, P(O(), R(1m, 33333.33m, policy: false)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, P(O() with { CostEntryReadable = false }, R(1m, 33333.33m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, P(O() with { CostEntryReversed = true }, R(1m, 33333.33m)).RefusalCode);
    }

    [Fact]
    public void Refusal_matrix()
    {
        Assert.Equal(PurchaseReturnRefusal.OriginalRequired, P(null, R(1m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.NonPositiveQuantity, P(O(), R(0m, 0m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.PeriodNotOpen, P(O(), R(1m, 33333.33m, open: false)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, P(O(ruq: 3m, rua: 100000m), R(1m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, P(O(), R(3.5m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.PartyDiffers, P(O(), R(1m, 1m) with { SupplierId = Guid.NewGuid() }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.FxDifferenceNotSupported, P(O(), R(1m, 1m) with { CurrencyCode = "EUR" }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.InvalidExchangeRate, P(O() with { CurrencyCode = "EUR" }, R(1m, 1m) with { CurrencyCode = "EUR" }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.FxDifferenceNotSupported, P(O() with { CurrencyCode = "EUR", ExchangeRate = 1.1m }, R(1m, 1m) with { CurrencyCode = "EUR", ExchangeRate = 1.2m }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.SpansInvoicedAndUninvoiced, P(O(inv: 2m, invAmt: 66666.67m), R(2m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.OriginalInconsistent, P(O(inv: 4m, invAmt: 1m), R(1m, 1m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.TaxRecoverabilityNotSupported, P(O(qty: 1m, val: 10m, tax: 1m, taxId: NrId, inv: 1m, invAmt: 10m, invTax: 1m), R(1m, 10m, credit: 11m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.TaxRecoverabilityUndeclared, P(O(qty: 1m, val: 10m, tax: 1m, inv: 1m, invAmt: 10m, invTax: 1m), R(1m, 10m, credit: 11m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.MappingMissing, PurchaseReturnPlanner.Plan(O(), R(1m, 33333.33m), Taxes, null, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.SupplierControlAccountMissing, PurchaseReturnPlanner.Plan(O(qty: 1m, val: 10m, inv: 1m, invAmt: 10m), R(1m, 10m, credit: 10m), Taxes, Grni, null).RefusalCode);
        Assert.True(PurchaseReturnPlanner.Plan(O(), R(1m, 33333.33m), Taxes, Grni, null).Accepted); // an uninvoiced return needs no supplier account
    }

    [Fact]
    public void Returnable_quantity_after_a_partial_return_is_enforced()
    {
        Assert.True(P(O(ruq: 2m, rua: 66666.66m), R(1m, 33333.34m)).Accepted);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, P(O(ruq: 2m, rua: 66666.66m), R(2m, 1m)).RefusalCode);
    }

    [Fact]
    public void A_control_account_validated_for_another_supplier_is_refused_even_for_an_invoiced_return()
    {
        var other = new ValidatedSupplierLiabilityAccount(Ctl, Guid.NewGuid(), Guid.NewGuid());
        var res = PurchaseReturnPlanner.Plan(O(inv: 3m, invAmt: 100000m), R(1m, 33333.33m, 33333.33m), Taxes, Grni, other);
        Assert.Equal(PurchaseReturnRefusal.SupplierControlAccountPartyMismatch, res.RefusalCode);
    }
}
