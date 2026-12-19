using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;
using Xunit;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>
/// Completion of the purchase return planning (S8, E-1/D-601, D-203, D-256 CQ-10, D-336): whole return SERIES driven through the lineage entry point until the original is exhausted. The result is a PLAN only (a journal proposal as data; nothing is posted, no
/// stock-out is created). Seeded random series prove the exact-sum property (the returns add up to the original value and tax, the residual on the final return), balance, no over-return, and that a plan never mutates the original.
/// </summary>
public sealed class PurchaseReturnPlannerCompletionTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), Inv = Guid.NewGuid(), TaxId = Guid.NewGuid(), TaxAcc = Guid.NewGuid(), Doc = Guid.NewGuid(), InvDoc = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new() { [TaxId] = new(TaxRecoverability.FullyRecoverable, TaxAcc) };

    private static PurchaseReturnOriginal Original(decimal qty, decimal val, decimal tax, decimal inv, decimal invAmt, decimal invTax, decimal ruq = 0m, decimal rua = 0m, decimal rut = 0m, decimal riq = 0m, decimal ria = 0m, decimal rit = 0m) =>
        new(Doc, 1, Sup, "USD", null, qty, val, tax, tax > 0m ? TaxId : null, true, false, inv, invAmt, invTax, ruq, rua, rut, riq, ria, rit, Inv);

    [Fact]
    public void An_uninvoiced_series_returns_the_exact_original_value_balanced_and_flags_only_the_last_as_final()
    {
        var rnd = new Random(21);
        for (var iter = 0; iter < 150; iter++)
        {
            var qty = rnd.Next(1, 9);
            var val = rnd.Next(1, 99_999_999) / 100m;
            decimal ruq = 0m, rua = 0m, sumCost = 0m, remaining = qty;
            while (remaining > 0)
            {
                var take = rnd.Next(1, (int)remaining + 1);
                var o = Original(qty, val, 0m, 0m, 0m, 0m, ruq, rua);
                var expected = ReceiptValuationDerivation.Derive(val, qty, take, ruq, rua, 2).Amount;
                var res = PurchaseReturnLineageResolver.PlanWithLineage(o, new(Sup, "USD", null, "USD", 2, true, take, expected, true, null), new(Doc, 1, ReturnTarget.Uninvoiced, null, null), Taxes, Grni, CtlV);
                Assert.True(res.Accepted, res.RefusalCode);
                Assert.Equal(res.Plan!.Journal.Sum(l => l.Debit), res.Plan.Journal.Sum(l => l.Credit));
                Assert.False(res.Plan.InvoicedState);
                Assert.Equal(take == remaining, res.Plan.IsFinalReturn);
                sumCost += res.Plan.Cost; ruq += take; rua += res.Plan.Cost; remaining -= take;
            }
            Assert.Equal(val, sumCost);
            var over = PurchaseReturnLineageResolver.PlanWithLineage(Original(qty, val, 0m, 0m, 0m, 0m, ruq, rua), new(Sup, "USD", null, "USD", 2, true, 1m, 0m, true, null), null, Taxes, Grni, CtlV);
            Assert.False(over.Accepted);
        }
    }

    [Fact]
    public void An_invoiced_series_returns_the_exact_invoiced_amount_and_tax_with_credit_equal_to_cost_plus_tax()
    {
        var rnd = new Random(22);
        for (var iter = 0; iter < 150; iter++)
        {
            var qty = rnd.Next(1, 9);
            var amt = rnd.Next(100, 99_999_999) / 100m;
            var tax = Math.Round(amt * 0.15m, 2, MidpointRounding.AwayFromZero);
            decimal riq = 0m, ria = 0m, rit = 0m, sumCost = 0m, sumTax = 0m, remaining = qty;
            while (remaining > 0)
            {
                var take = rnd.Next(1, (int)remaining + 1);
                var o = Original(qty, amt, tax, qty, amt, tax, 0m, 0m, 0m, riq, ria, rit);
                var cost = ReceiptValuationDerivation.Derive(amt, qty, take, riq, ria, 2).Amount;
                var t = tax > 0m ? ReceiptValuationDerivation.Derive(tax, qty, take, riq, rit, 2).Amount : 0m;
                var res = PurchaseReturnLineageResolver.PlanWithLineage(o, new(Sup, "USD", null, "USD", 2, true, take, cost, true, cost + t), new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1), Taxes, Grni, CtlV);
                Assert.True(res.Accepted, res.RefusalCode);
                var p = res.Plan!;
                Assert.True(p.InvoicedState);
                Assert.Equal(p.Journal.Sum(l => l.Debit), p.Journal.Sum(l => l.Credit));
                Assert.Equal(cost + t, p.Journal.Single(l => l.AccountId == Ctl).Debit);
                sumCost += p.Cost; sumTax += p.Tax; riq += take; ria += p.Cost; rit += p.Tax; remaining -= take;
            }
            Assert.Equal(amt, sumCost);
            Assert.Equal(tax, sumTax);
        }
    }

    [Fact]
    public void Both_pools_open_and_no_lineage_is_refused_and_a_named_pool_never_borrows_from_the_other()
    {
        var o = Original(10m, 1000m, 0m, 4m, 400m, 0m);
        var r = new PurchaseReturnInput(Sup, "USD", null, "USD", 2, true, 2m, 200m, true, null);
        Assert.Equal(ReturnLineageRefusal.Ambiguous, PurchaseReturnLineageResolver.PlanWithLineage(o, r, null, Taxes, Grni, CtlV).RefusalCode);
        var big = r with { Quantity = 7m };   // uninvoiced pool holds 6, invoiced 4: 7 fits neither pool alone
        Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, PurchaseReturnLineageResolver.PlanWithLineage(o, big, new(Doc, 1, ReturnTarget.Uninvoiced, null, null), Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, PurchaseReturnLineageResolver.PlanWithLineage(o, big, new(Doc, 1, ReturnTarget.Invoiced, InvDoc, 1), Taxes, Grni, CtlV).RefusalCode);
    }

    [Fact]
    public void Planning_is_pure_the_original_and_the_input_are_unchanged_and_the_same_facts_give_the_same_plan()
    {
        var o = Original(3m, 100000m, 0m, 0m, 0m, 0m);
        var snapshot = o with { };
        var r = new PurchaseReturnInput(Sup, "USD", null, "USD", 2, true, 1m, 33333.33m, true, null);
        var a = PurchaseReturnPlanner.Plan(o, r, Taxes, Grni, CtlV);
        var b = PurchaseReturnPlanner.Plan(o, r, Taxes, Grni, CtlV);
        Assert.Equal(snapshot, o);
        Assert.Equal(a.Plan!.Cost, b.Plan!.Cost);
        Assert.Equal(a.Plan.Journal, b.Plan.Journal);
    }

    [Fact]
    public void A_refusal_carries_a_code_and_no_plan_for_every_gate_in_order()
    {
        var o = Original(3m, 100m, 0m, 0m, 0m, 0m);
        var r = new PurchaseReturnInput(Sup, "USD", null, "USD", 2, true, 1m, 33.33m, true, null);
        Assert.Equal(PurchaseReturnRefusal.OriginalRequired, PurchaseReturnPlanner.Plan(null, r, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.NonPositiveQuantity, PurchaseReturnPlanner.Plan(o, r with { Quantity = 0m }, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.PeriodNotOpen, PurchaseReturnPlanner.Plan(o, r with { PeriodOpen = false }, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.PartyDiffers, PurchaseReturnPlanner.Plan(o, r with { SupplierId = Guid.NewGuid() }, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.StatutoryPolicyUnconfirmed, PurchaseReturnPlanner.Plan(o, r with { StatutoryPolicyConfirmed = false }, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, PurchaseReturnPlanner.Plan(o, r with { EngineIssueCost = 33.34m }, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, PurchaseReturnPlanner.Plan(o with { CostEntryReversed = true }, r, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.MappingMissing, PurchaseReturnPlanner.Plan(o, r, Taxes, null, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.FxDifferenceNotSupported, PurchaseReturnPlanner.Plan(o, r with { CurrencyCode = "EUR" }, Taxes, Grni, CtlV).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.QuantityExceedsReturnable, PurchaseReturnPlanner.Plan(o, r with { Quantity = 4m }, Taxes, Grni, CtlV).RefusalCode);
        Assert.Null(PurchaseReturnPlanner.Plan(null, r, Taxes, Grni, CtlV).Plan);
    }

    [Fact]
    public void A_non_recoverable_or_undeclared_tax_on_an_invoiced_return_is_refused_never_assumed_recoverable()
    {
        var nr = Guid.NewGuid();
        var taxes = new Dictionary<Guid, TaxDeclaration> { [nr] = new(TaxRecoverability.NonRecoverable, null) };
        var o = Original(2m, 100m, 15m, 2m, 100m, 15m) with { TaxId = nr };
        var r = new PurchaseReturnInput(Sup, "USD", null, "USD", 2, true, 1m, 50m, true, 57.5m);
        Assert.Equal(PurchaseReturnRefusal.TaxRecoverabilityNotSupported, PurchaseReturnPlanner.Plan(o, r, taxes, Grni, CtlV, true).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.TaxRecoverabilityUndeclared, PurchaseReturnPlanner.Plan(o with { TaxId = null }, r, taxes, Grni, CtlV, true).RefusalCode);
    }

    [Fact]
    public void The_planner_and_lineage_sources_contain_no_posting_call()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend", "Hasm.Infrastructure", "Purchasing"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        foreach (var f in new[] { "PurchaseReturnPlanner.cs", "PurchaseReturnLineage.cs", "LandedCostAllocation.cs", "ExpectedTaxSource.cs" })
        {
            var code = string.Join('\n', File.ReadAllLines(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Purchasing", f)).Where(l => !l.TrimStart().StartsWith("///") && !l.TrimStart().StartsWith("//")));
            Assert.DoesNotContain("PostAsync", code);
            Assert.DoesNotContain("IJournalPoster", code);
            Assert.DoesNotContain("SaveChanges", code);
        }
    }
}
