using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>M-PUR-03 LOCAL EVIDENCE: the application plan composes the real clearing service over the facts reader (in-memory register double) and projects the B2 line state; no stock, no posting, E-7 stays fail-closed.</summary>
public class MasterSupplierClearingApplicationTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly ClearingPeriod March = new(new(2026, 3, 1), new(2026, 3, 31), true);

    private static InMemoryClearingRegister Reg(out Guid doc, decimal qty = 10m, decimal val = 1000m, decimal tax = 0m, Guid? taxId = null)
    {
        var r = new InMemoryClearingRegister(); doc = Guid.NewGuid();
        r.Add(new(doc, 1, Sup, qty, val, tax, taxId, new ReceiptRecognitionFact(doc, new(2026, 3, 5), March)));
        return r;
    }
    private static SupplierInvoiceClearingRequest Q(Guid doc, decimal qty, decimal net, decimal tax = 0m) =>
        new(Guid.NewGuid(), new(Sup, "USD", null, 2, [new(doc, 1, qty, net, tax, 1)]), new(2026, 3, 1), new(2026, 3, 10), March, new(2026, 3, 10), Grni, CtlV, new Dictionary<Guid, TaxDeclaration>(), "USD");

    [Fact]
    public void Final_untaxed_invoice_gives_one_plan_and_projects_the_final_residual_state()
    {
        var reg = Reg(out var doc);
        var r = new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m));
        Assert.True(r.Accepted);
        var s = Assert.Single(r.ProjectedStates);
        Assert.Equal(ReceiptLineClearingState.FinalResidualCleared, s.State);
        Assert.Empty(reg.Rows);   // planning wrote nothing
    }

    [Fact]
    public void Partial_invoice_is_refused_with_the_e7_code_and_nothing_is_projected()
    {
        var reg = Reg(out var doc);
        var r = new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 4m, 400m));
        Assert.False(r.Accepted);
        Assert.Equal(ClearingServiceRefusal.PartialInvoicePolicyNotVerified, r.RefusalCode);
        Assert.Empty(r.ProjectedStates);
    }

    private sealed class UnknownTaxFacts(IClearingFactsReader inner) : IClearingFactsReader, IClearingTaxFactsStatus
    {
        public bool ExpectedTaxKnown => false;
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) => inner.ReadReceiptFacts(keys);
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => inner.ReadReceiptRecognition(ids);
    }

    private sealed class FixedTax(decimal tax, string? evidence = "EV-1") : IExpectedTaxSource
    {
        public ExpectedTaxResult Resolve(ExpectedTaxRequest r) => new(tax, evidence, null);
    }

    [Fact]
    public void Unknown_expected_tax_never_becomes_an_accepted_zero_tax_transaction()
    {
        var reg = Reg(out var doc);
        // the untaxed-looking invoice would pass the service gate on its own; with facts that cannot know the tax it is refused
        var refused = new MasterSupplierClearingApplication(new UnknownTaxFacts(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m));
        Assert.False(refused.Accepted);
        Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, refused.RefusalCode);
        Assert.True(new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m)).Accepted);   // explicitly established facts keep the E-2 untaxed path
        // an evidenced source answer equal to the invoice tax is accepted; a different answer or an answer without evidence is refused
        Assert.True(new MasterSupplierClearingApplication(new UnknownTaxFacts(reg), new FixedTax(0m)).Plan(Q(doc, 10m, 1000m)).Accepted);
        Assert.Equal(ExpectedTaxRefusal.DiffersFromExpectedSource, new MasterSupplierClearingApplication(new UnknownTaxFacts(reg), new FixedTax(5m)).Plan(Q(doc, 10m, 1000m)).RefusalCode);
        Assert.Equal(ExpectedTaxRefusal.SourceAnswerUnusable, new MasterSupplierClearingApplication(new UnknownTaxFacts(reg), new FixedTax(0m, null)).Plan(Q(doc, 10m, 1000m)).RefusalCode);
    }

    private sealed class PlainDecorator(IClearingFactsReader inner) : IClearingFactsReader
    {
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) => inner.ReadReceiptFacts(keys);
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => inner.ReadReceiptRecognition(ids);
    }

    /// <summary>Review N1: the unknown-tax protection is default-deny, not opt-in. A plain decorator that hides the status interface cannot turn an unknown-tax reader into an accepted zero-tax plan.</summary>
    [Fact]
    public void A_plain_decorator_around_an_unknown_tax_reader_cannot_produce_an_accepted_zero_tax_plan()
    {
        var reg = Reg(out var doc);
        var hidden = new PlainDecorator(new UnknownTaxFacts(reg));
        var refused = new MasterSupplierClearingApplication(hidden, new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m));
        Assert.False(refused.Accepted); Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, refused.RefusalCode);
        Assert.False(new MasterSupplierClearingApplication(new PlainDecorator(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m)).Accepted);   // missing status never means known zero
        Assert.Equal(ExpectedTaxRefusal.DiffersFromExpectedSource, new MasterSupplierClearingApplication(hidden, new FixedTax(5m)).Plan(Q(doc, 10m, 1000m)).RefusalCode);   // the authorized tax-source validation still applies
        Assert.True(new MasterSupplierClearingApplication(hidden, new FixedTax(0m)).Plan(Q(doc, 10m, 1000m)).Accepted);                  // evidenced source answer equal to the invoice tax
        Assert.True(new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m)).Accepted);   // explicitly established zero tax is legitimate
        Assert.Empty(reg.Rows);
    }

    private sealed class FlippingTaxFacts(IClearingFactsReader inner) : IClearingFactsReader, IClearingTaxFactsStatus
    {
        public bool Known = true;
        public bool ExpectedTaxKnown => Known;
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) => inner.ReadReceiptFacts(keys);
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => inner.ReadReceiptRecognition(ids);
    }

    /// <summary>Review L3 (PROBE-N1): wrapping a reader that reports unknown tax in EstablishedTaxFacts is refused; the wrapper can no longer launder an unknown-tax reader into an accepted zero-tax plan.</summary>
    [Fact]
    public void Wrapping_an_unknown_tax_reader_in_EstablishedTaxFacts_is_refused()
    {
        var reg = Reg(out var doc);
        Assert.Throws<ArgumentException>(() => new EstablishedTaxFacts(new UnknownTaxFacts(reg)));
        Assert.Throws<ArgumentNullException>(() => new EstablishedTaxFacts(null!));
        // a wrapper around a wrapper stays established, a reader that reports KNOWN tax is accepted, a plain reader is established only by the explicit wrapping
        Assert.True(new EstablishedTaxFacts(new EstablishedTaxFacts(reg)).ExpectedTaxKnown);
        Assert.True(new EstablishedTaxFacts(new FlippingTaxFacts(reg)).ExpectedTaxKnown);
        Assert.True(new MasterSupplierClearingApplication(new EstablishedTaxFacts(new PlainDecorator(reg)), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m)).Accepted);
        Assert.False(new MasterSupplierClearingApplication(new PlainDecorator(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m)).Accepted);
        // the status is re-read: an inner reader that later reports unknown makes the wrapper unknown and the plan is refused
        var flip = new FlippingTaxFacts(reg); var wrapped = new EstablishedTaxFacts(flip); flip.Known = false;
        Assert.False(wrapped.ExpectedTaxKnown);
        Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, new MasterSupplierClearingApplication(wrapped, new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m)).RefusalCode);
    }

    [Fact]
    public void Missing_tax_evidence_is_refused()
    {
        var tax = Guid.NewGuid(); var reg = Reg(out var doc, tax: 150m, taxId: tax);
        var r = new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg), new UnconfiguredExpectedTaxSource()).Plan(Q(doc, 10m, 1000m, 150m));
        Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, r.RefusalCode);
    }

    [Fact]
    public void Unknown_receipt_and_value_difference_are_refused_by_the_real_service()
    {
        var reg = Reg(out var doc); var app = new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg), new UnconfiguredExpectedTaxSource());
        Assert.Equal(ClearingDateRefusal.ReceiptRecognitionUnknown, app.Plan(Q(Guid.NewGuid(), 10m, 1000m)).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, app.Plan(Q(doc, 10m, 1000.01m)).RefusalCode);
    }

    private sealed class OneLine(ReceiptLineFacts f) : IClearingFactsReader
    {
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) => [f];
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => [new(f.ReceiptDocumentId, new(2026, 3, 5), March)];
    }

    /// <summary>
    /// F3 / M21 (clearing_projection_inconsistent): the projected-state refusal is a defensive second line behind the matcher's own caps. This sweep documents WHY it is an equivalent mutant: over adversarial facts (returns, prior
    /// clearings, retained values that round up/down, negative and over-cap figures) every outcome is either an accepted plan whose projected state is derived, or a refusal from the matcher/service; the projection refusal is never what refuses
    /// and an accepted plan never carries an inconsistent register line.
    /// </summary>
    [Fact]
    public void The_projection_refusal_is_never_the_deciding_refusal_over_adversarial_facts()
    {
        var doc = Guid.NewGuid(); var accepted = 0;
        foreach (var retained in new[] { 1000m, 1000.004m, 1000.006m, 0m, -1m })
        foreach (var qCleared in new[] { 0m, 4m, 10m, 11m, -1m })
        foreach (var aCleared in new[] { 0m, 400m, 1000m, 1001m })
        foreach (var qRet in new[] { 0m, 2m, 10m })
        foreach (var aRet in new[] { 0m, 200m, 1000.01m })
        foreach (var qty in new[] { 1m, 6m, 10m })
        foreach (var net in new[] { 100m, 600m, 1000m, 1000.01m })
        {
            var f = new ReceiptLineFacts(doc, 1, Sup, "USD", null, 10m, retained, 0m, null, qCleared, aCleared, 0m, qRet, aRet, 0m);
            var r = new MasterSupplierClearingApplication(new EstablishedTaxFacts(new OneLine(f)),new UnconfiguredExpectedTaxSource()).Plan(Q(doc, qty, net));
            if (r.Accepted) { accepted++; Assert.All(r.ProjectedStates, s => Assert.True(Enum.IsDefined(s.State))); }
            else
            {
                Assert.NotEqual(MasterSupplierClearingApplication.ProjectionInconsistent, r.RefusalCode);
                Assert.DoesNotContain(r.RefusalCode, new[] { GrniInconsistencyCodes.ClearedExceedsReceived, GrniInconsistencyCodes.ClearedValueExceedsValuation, GrniInconsistencyCodes.FullyClearedWithValueLeft, GrniInconsistencyCodes.NegativeFigure });
            }
        }
        Assert.True(accepted > 0);
    }

    [Fact]
    public void Plan_rows_append_once_and_a_second_plan_from_the_same_facts_is_refused_on_replan()
    {
        var reg = Reg(out var doc); var app = new MasterSupplierClearingApplication(new EstablishedTaxFacts(reg), new UnconfiguredExpectedTaxSource());
        var p =app.Plan(Q(doc, 10m, 1000m)).Plan!;
        Assert.True(reg.Append(p.ToRows(Guid.NewGuid()), p.Snapshots).Appended);
        Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, app.Plan(Q(doc, 10m, 1000m)).RefusalCode);
    }
}
