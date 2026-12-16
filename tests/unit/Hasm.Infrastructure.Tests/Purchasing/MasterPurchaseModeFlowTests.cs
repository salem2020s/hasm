using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>M-PUR-07 LOCAL EVIDENCE: direct/separate boundary; no production type registration; no posting.</summary>
public class MasterPurchaseModeFlowTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Ctl = Guid.NewGuid(), Inv1 = Guid.NewGuid(), Grni = Guid.NewGuid(), TaxId = Guid.NewGuid(), TaxA = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly ClearingPeriod March = new(new(2026, 3, 1), new(2026, 3, 31), true);
    private static readonly IReadOnlySet<PurchaseInvoiceMode> Both = new HashSet<PurchaseInvoiceMode> { PurchaseInvoiceMode.Direct, PurchaseInvoiceMode.Separate };

    private static MasterPurchaseModeApplication App(IReadOnlySet<PurchaseInvoiceMode> modes, InMemoryClearingRegister reg, Func<Guid, bool>? isDirect = null) =>
        new(modes, isDirect ?? (_ => false), new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg),new UnconfiguredExpectedTaxSource()));

    private static DirectInvoiceApplicationRequest D(decimal tax = 0m, Guid? taxId = null, bool adj = false) =>
        new(new(Sup, "USD", null, 2, 0m, 0m, [new(Guid.NewGuid(), 2m, 100m, tax, taxId, new ResolvedPurchaseInventoryAccount(Inv1))]),
            new Dictionary<Guid, TaxDeclaration> { [TaxId] = new(TaxRecoverability.FullyRecoverable, TaxA) }, CtlV, "USD", adj);

    private static SupplierInvoiceClearingRequest S(Guid doc) =>
        new(Guid.NewGuid(), new(Sup, "USD", null, 2, [new(doc, 1, 10m, 1000m, 0m, 1)]), new(2026, 3, 1), new(2026, 3, 10), March, new(2026, 3, 10), Grni, CtlV, new Dictionary<Guid, TaxDeclaration>(), "USD");

    private static InMemoryClearingRegister Reg(out Guid doc)
    {
        var r = new InMemoryClearingRegister(); doc = Guid.NewGuid();
        r.Add(new(doc, 1, Sup, 10m, 1000m, 0m, null, new ReceiptRecognitionFact(doc, new(2026, 3, 5), March)));
        return r;
    }

    [Fact]
    public void Modes_are_closed_by_default()
    {
        var reg = Reg(out var doc);
        var none = App(new HashSet<PurchaseInvoiceMode>(), reg);
        Assert.Equal(PurchaseModeRefusal.ModeNotApproved, none.PlanDirect(D()).RefusalCode);
        Assert.Equal(PurchaseModeRefusal.ModeNotApproved, none.PlanSeparate(S(doc)).RefusalCode);
        Assert.Equal(PurchaseModeRefusal.ModeNotApproved, App(new HashSet<PurchaseInvoiceMode> { PurchaseInvoiceMode.Direct }, reg).PlanSeparate(S(doc)).RefusalCode);
    }

    [Fact]
    public void Direct_plan_produces_one_stock_effect_and_an_invoice_journal_without_inventory()
    {
        var r = App(Both, Reg(out _)).PlanDirect(D(15m, TaxId));
        Assert.True(r.Accepted);
        var plan = r.Plan!;
        Assert.Single(plan.Valuations);
        Assert.DoesNotContain(plan.InvoiceJournal, j => j.AccountId == Inv1);
        Assert.Contains(plan.StockSide, j => j.AccountId == Inv1 && j.Debit == 100m);
    }

    [Fact]
    public void Adjustment_missing_tax_evidence_and_unknown_tax_are_refused_in_direct_mode()
    {
        var app = App(Both, Reg(out _));
        Assert.Equal(PurchaseModeRefusal.AdjustmentNotSupported, app.PlanDirect(D(adj: true)).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.TaxRecoverabilityUndeclared, app.PlanDirect(D(15m, null)).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.TaxRecoverabilityUndeclared, app.PlanDirect(D(15m, Guid.NewGuid())).RefusalCode);
    }

    [Fact]
    public void Separate_plan_refuses_a_direct_invoice_receipt_so_stock_is_never_valued_twice()
    {
        var reg = Reg(out var doc);
        Assert.Equal(PurchaseModeRefusal.ReceiptIncompatible, App(Both, reg, id => id == doc).PlanSeparate(S(doc)).RefusalCode);
        Assert.True(App(Both, reg).PlanSeparate(S(doc)).Accepted);
        Assert.Equal(PurchaseModeRefusal.AdjustmentNotSupported, App(Both, reg).PlanSeparate(S(doc), isAdjustment: true).RefusalCode);
    }
}
