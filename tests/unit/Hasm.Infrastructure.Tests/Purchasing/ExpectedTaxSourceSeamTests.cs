using Hasm.Infrastructure.Purchasing;
using Xunit;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>E-2 / D-602 / V-18 / OR-19: the expected-tax seam fails closed. No regime is configured anywhere, so a taxed line is refused; a source that answers badly (throws, nothing, negative, no evidence) is refused as well; an untaxed line needs no source.</summary>
public sealed class ExpectedTaxSourceSeamTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Rc = Guid.NewGuid(), Tax = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 15);
    private static SupplierInvoiceInput Inv(decimal tax) => new(Sup, "USD", null, 2, [new(Rc, 1, 10m, 100m, tax)]);
    private static ReceiptLineFacts Facts(decimal expectedTax = 0m, Guid? taxId = null) => new(Rc, 1, Sup, "USD", null, 10m, 100m, expectedTax, taxId, 0m, 0m, 0m);

    private sealed class Stub(Func<ExpectedTaxRequest, ExpectedTaxResult?> f) : IExpectedTaxSource { public ExpectedTaxResult Resolve(ExpectedTaxRequest r) => f(r)!; }

    [Fact]
    public void The_only_shipped_source_refuses_everything_and_is_the_default_posture()
    {
        var s = new UnconfiguredExpectedTaxSource();
        Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, s.Resolve(new(Rc, 1, Tax, 100m, 15m, Day)).RefusalCode);
        Assert.Null(s.Resolve(new(Rc, 1, Tax, 100m, 15m, Day)).ExpectedTax);
        Assert.False(s.Resolve(new(Rc, 1, null, 100m, 0m, Day)).Resolved);
    }

    [Fact]
    public void No_production_type_other_than_the_unconfigured_source_implements_the_port()
    {
        var impls = typeof(IExpectedTaxSource).Assembly.GetTypes().Where(t => typeof(IExpectedTaxSource).IsAssignableFrom(t) && t.IsClass && !t.IsAbstract).ToList();
        Assert.Equal([typeof(UnconfiguredExpectedTaxSource)], impls);
    }

    [Theory]
    [InlineData(15, false)]   // invoice tax
    [InlineData(0, true)]     // declared tax id on the receipt facts
    public void A_taxed_line_with_no_regime_is_refused_not_capped(int tax, bool taxIdOnly)
    {
        var facts = taxIdOnly ? Facts(0m, Tax) : Facts();
        Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, ExpectedTaxGate.Check(Inv(tax), [facts], new UnconfiguredExpectedTaxSource(), Day));
    }

    [Fact]
    public void An_untaxed_line_needs_no_source_even_when_the_source_would_throw()
    {
        var boom = new Stub(_ => throw new InvalidOperationException("must not be asked"));
        Assert.Null(ExpectedTaxGate.Check(Inv(0m), [Facts()], boom, Day));
    }

    [Fact]
    public void A_source_that_throws_returns_nothing_is_negative_or_has_no_evidence_is_refused_as_unusable()
    {
        Assert.Equal(ExpectedTaxRefusal.SourceAnswerUnusable, ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(_ => throw new InvalidOperationException()), Day));
        Assert.Equal(ExpectedTaxRefusal.SourceAnswerUnusable, ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(_ => null), Day));
        Assert.Equal(ExpectedTaxRefusal.SourceAnswerUnusable, ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(_ => new(-15m, "ev", null)), Day));
        Assert.Equal(ExpectedTaxRefusal.SourceAnswerUnusable, ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(_ => new(15m, null, null)), Day));
        Assert.Equal(ExpectedTaxRefusal.SourceAnswerUnusable, ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(_ => new(15m, "  ", null)), Day));
    }

    [Fact]
    public void A_source_refusal_code_is_passed_through_and_an_empty_refusal_falls_back_to_not_configured()
    {
        Assert.Equal("some_code", ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(_ => ExpectedTaxResult.Refuse("some_code")), Day));
        Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(_ => new(null, null, null)), Day));
    }

    [Fact]
    public void A_resolved_answer_must_equal_the_invoice_tax_exactly_there_is_no_tolerance()
    {
        var src = new Stub(_ => new(15m, "ev-1", null));
        Assert.Null(ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], src, Day));
        Assert.Equal(ExpectedTaxRefusal.DiffersFromExpectedSource, ExpectedTaxGate.Check(Inv(15.01m), [Facts(15m, Tax)], src, Day));
        Assert.Equal(ExpectedTaxRefusal.DiffersFromExpectedSource, ExpectedTaxGate.Check(Inv(14.99m), [Facts(15m, Tax)], src, Day));
    }

    [Fact]
    public void The_request_carries_the_receipt_line_the_tax_id_the_invoice_figures_and_the_tax_point()
    {
        ExpectedTaxRequest? seen = null;
        ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Stub(r => { seen = r; return new(15m, "ev", null); }), Day);
        Assert.Equal(new ExpectedTaxRequest(Rc, 1, Tax, 100m, 15m, Day), seen);
    }
}
