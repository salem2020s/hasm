using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S9 GRNI register: the identity "GRNI balance = sum of open receipt value" after every operation (oracle: a simulated ledger fed by receipt valuations and the S6 clearing journal), inconsistency reporting.</summary>
public class GrniRegisterTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Sup2 = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid();

    private sealed class World
    {
        public readonly Dictionary<(Guid, int), GrniReceiptLine> Lines = new();
        public decimal LedgerGrni; // credit-positive
        public void Receive(Guid doc, int no, Guid sup, decimal qty, decimal val) { Lines[(doc, no)] = new(doc, no, sup, "USD", qty, val, 0m, 0m); LedgerGrni += val; }

        /// <summary>The invoice net asked for is the derived series value when it can be derived; a quantity the series cannot derive is submitted with a zero net so that the MATCHER itself refuses it (no harness guard).</summary>
        public SupplierInvoiceMatchResult Invoice(Guid doc, int no, decimal qty)
        {
            var l = Lines[(doc, no)];
            decimal net = 0m;
            try { net = ReceiptValuationDerivation.Derive(l.RetainedValuation, l.QuantityReceived, qty, l.QuantityCleared + l.QuantityReturned, l.AmountCleared + l.AmountReturned, 2).Amount; } catch (ArgumentOutOfRangeException) { }
            var facts = new ReceiptLineFacts(doc, no, l.SupplierId, "USD", null, l.QuantityReceived, l.RetainedValuation, 0m, null, l.QuantityCleared, l.AmountCleared, 0m, l.QuantityReturned, l.AmountReturned, 0m);
            var res = SupplierInvoiceMatcher.Match(new(l.SupplierId, "USD", null, 2, [new(doc, no, qty, net, 0m)]), [facts], new Dictionary<Guid, TaxDeclaration>(), Grni, new ValidatedSupplierLiabilityAccount(Ctl, l.SupplierId, Guid.NewGuid()), "USD");
            if (!res.Accepted) return res;
            LedgerGrni -= res.Clearing!.Journal.Where(j => j.AccountId == Grni).Sum(j => j.Debit - j.Credit);
            Lines[(doc, no)] = l with { QuantityCleared = l.QuantityCleared + qty, AmountCleared = l.AmountCleared + res.Clearing.Lines[0].GrniDebit };
            return res;
        }

        /// <summary>An uninvoiced return through the real S8 planner; the engine issue cost is the original cost by construction of the scenario.</summary>
        public PurchaseReturnPlanResult Return(Guid doc, int no, decimal qty)
        {
            var l = Lines[(doc, no)];
            decimal expected = 0m;
            try { expected = ReceiptValuationDerivation.Derive(l.RetainedValuation, l.QuantityReceived, qty, l.QuantityCleared + l.QuantityReturned, l.AmountCleared + l.AmountReturned, 2).Amount; } catch (ArgumentOutOfRangeException) { }
            var o = new PurchaseReturnOriginal(doc, no, l.SupplierId, "USD", null, l.QuantityReceived, l.RetainedValuation, 0m, null, true, false, l.QuantityCleared, l.AmountCleared, 0m, l.QuantityReturned, l.AmountReturned, 0m, 0m, 0m, 0m, Guid.NewGuid());
            var res = PurchaseReturnPlanner.Plan(o, new(l.SupplierId, "USD", null, "USD", 2, true, qty, expected, true, null), new Dictionary<Guid, TaxDeclaration>(), Grni, new ValidatedSupplierLiabilityAccount(Ctl, l.SupplierId, Guid.NewGuid()));
            if (!res.Accepted) return res;
            LedgerGrni -= res.Plan!.Journal.Where(j => j.AccountId == Grni).Sum(j => j.Debit - j.Credit);
            Lines[(doc, no)] = l with { QuantityReturned = l.QuantityReturned + qty, AmountReturned = l.AmountReturned + res.Plan.Cost };
            return res;
        }
        public GrniReconciliation Check() => GrniRegister.Reconcile(LedgerGrni, GrniRegister.Build(Lines.Values, "USD"));
    }

    [Fact]
    public void Identity_holds_after_every_operation_of_a_mixed_sequence()
    {
        var w = new World();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        Assert.True(w.Check().Holds);
        w.Receive(a, 1, Sup, 7m, 1000000.01m); Assert.True(w.Check().Holds);
        w.Receive(a, 2, Sup, 3m, 33.33m); Assert.True(w.Check().Holds);
        w.Receive(b, 1, Sup2, 10m, 99.99m); Assert.True(w.Check().Holds);
        foreach (var q in new[] { 3m, 2m, 2m }) { Assert.True(w.Invoice(a, 1, q).Accepted); Assert.True(w.Check().Holds); }
        Assert.True(w.Invoice(b, 1, 4m).Accepted); Assert.True(w.Check().Holds);
        Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, w.Invoice(b, 1, 7m).RefusalCode); // refused by the matcher itself
        Assert.True(w.Check().Holds);          // a refusal changes nothing
        Assert.True(w.Invoice(b, 1, 6m).Accepted); Assert.True(w.Check().Holds);
        var rep = GrniRegister.Build(w.Lines.Values, "USD");
        Assert.Equal(33.33m, rep.OpenValue);
        Assert.Single(rep.OpenItems);
    }

    [Fact]
    public void M1_identity_holds_after_every_return_and_100_over_3_units_leaves_no_residue()
    {
        var w = new World();
        Guid a = Guid.NewGuid();
        w.Receive(a, 1, Sup, 3m, 100m);
        Assert.True(w.Invoice(a, 1, 1m).Accepted); Assert.True(w.Check().Holds);          // 33.33
        Assert.True(w.Return(a, 1, 1m).Accepted); Assert.True(w.Check().Holds);           // 33.33 uninvoiced
        Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, w.Invoice(a, 1, 2m).RefusalCode); // returned unit cannot be invoiced
        Assert.True(w.Check().Holds);
        Assert.True(w.Invoice(a, 1, 1m).Accepted); Assert.True(w.Check().Holds);          // residual 33.34
        Assert.Equal(0m, w.LedgerGrni);
        Assert.Empty(GrniRegister.Build(w.Lines.Values, "USD").OpenItems);
        Assert.False(w.Return(a, 1, 1m).Accepted); // nothing uninvoiced is left; an invoiced-goods return is not part of this harness and needs its own credit and cost
        Assert.True(w.Check().Holds);
    }

    [Fact]
    public void Open_items_are_ordered_and_totalled_by_supplier()
    {
        Guid d = Guid.NewGuid();
        var rep = GrniRegister.Build([new(d, 2, Sup, "USD", 2m, 20m, 0m, 0m), new(d, 1, Sup, "USD", 4m, 40m, 1m, 10m), new(d, 3, Sup2, "USD", 1m, 5m, 1m, 5m)], "USD");
        Assert.Equal([1, 2], rep.OpenItems.Select(o => o.LineNo));
        Assert.Equal(3m, rep.OpenItems[0].OpenQuantity);
        Assert.Equal(30m, rep.OpenItems[0].OpenValue);
        var t = Assert.Single(rep.BySupplier);
        Assert.Equal((50m, 2), (t.OpenValue, t.OpenItems));
        Assert.Equal(50m, rep.OpenValue);
    }

    [Theory]
    [InlineData(5, 6, 10, 0, GrniInconsistencyCodes.ClearedExceedsReceived)]
    [InlineData(5, 2, 10, 11, GrniInconsistencyCodes.ClearedValueExceedsValuation)]
    [InlineData(5, 5, 10, 9, GrniInconsistencyCodes.FullyClearedWithValueLeft)]
    [InlineData(5, -1, 10, 0, GrniInconsistencyCodes.NegativeFigure)]
    public void A_broken_line_is_reported_and_the_identity_never_holds(int recv, int clq, int val, int clv, string code)
    {
        Guid d = Guid.NewGuid();
        var rep = GrniRegister.Build([new(d, 1, Sup, "USD", recv, val, clq, clv)], "USD");
        Assert.Equal(code, Assert.Single(rep.Inconsistencies).Code);
        Assert.False(GrniRegister.Reconcile(rep.OpenValue, rep).Holds);
    }

    [Fact]
    public void A_foreign_currency_receipt_line_is_refused_until_3_18()
    {
        var rep = GrniRegister.Build([new(Guid.NewGuid(), 1, Sup, "EUR", 1m, 10m, 0m, 0m)], "USD");
        Assert.Equal(GrniInconsistencyCodes.ForeignCurrencyNotSupported, Assert.Single(rep.Inconsistencies).Code);
        Assert.False(GrniRegister.Reconcile(0m, rep).Holds);
    }

    [Fact]
    public void A_duplicate_line_is_reported_and_a_ledger_difference_is_shown()
    {
        Guid d = Guid.NewGuid();
        var l = new GrniReceiptLine(d, 1, Sup, "USD", 1m, 10m, 0m, 0m);
        var rep = GrniRegister.Build([l, l], "USD");
        Assert.Equal(GrniInconsistencyCodes.DuplicateLine, Assert.Single(rep.Inconsistencies).Code);
        var ok = GrniRegister.Build([l], "USD");
        var r = GrniRegister.Reconcile(10.01m, ok);
        Assert.False(r.Holds);
        Assert.Equal(0.01m, r.Difference);
    }
}
