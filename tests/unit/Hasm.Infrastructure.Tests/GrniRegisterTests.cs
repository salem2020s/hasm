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
        public bool Invoice(Guid doc, int no, decimal qty)
        {
            var l = Lines[(doc, no)];
            if (l.QuantityCleared + qty > l.QuantityReceived) return false; // the matcher refuses it too (quantity_exceeds_received)
            var v = ReceiptValuationDerivation.Derive(l.RetainedValuation, l.QuantityReceived, qty, l.QuantityCleared, l.AmountCleared, 2);
            var facts = new ReceiptLineFacts(doc, no, l.SupplierId, "USD", null, l.QuantityReceived, l.RetainedValuation, 0m, null, l.QuantityCleared, l.AmountCleared, 0m);
            var res = SupplierInvoiceMatcher.Match(new(l.SupplierId, "USD", null, 2, [new(doc, no, qty, v.Amount, 0m)]), [facts], new Dictionary<Guid, TaxDeclaration>(), Grni, Ctl);
            if (!res.Accepted) return false;
            LedgerGrni -= res.Clearing!.Journal.Where(j => j.AccountId == Grni).Sum(j => j.Debit - j.Credit);
            Lines[(doc, no)] = l with { QuantityCleared = l.QuantityCleared + qty, AmountCleared = l.AmountCleared + res.Clearing.Lines[0].GrniDebit };
            return true;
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
        foreach (var q in new[] { 3m, 2m, 2m }) { Assert.True(w.Invoice(a, 1, q)); Assert.True(w.Check().Holds); }
        Assert.True(w.Invoice(b, 1, 4m)); Assert.True(w.Check().Holds);
        Assert.False(w.Invoice(b, 1, 7m)); // refused: more than received
        Assert.True(w.Check().Holds);          // a refusal changes nothing
        Assert.True(w.Invoice(b, 1, 6m)); Assert.True(w.Check().Holds);
        var rep = GrniRegister.Build(w.Lines.Values, "USD");
        Assert.Equal(33.33m, rep.OpenValue);
        Assert.Single(rep.OpenItems);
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
