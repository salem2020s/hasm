using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Owner decision E-2 (D-602, V-18, OR-19): no authoritative tax source exists, so any taxed line is refused; an untaxed line needs none; a configured source must agree with the invoice tax.</summary>
public class ExpectedTaxSourceTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Rc = Guid.NewGuid(), Tax = Guid.NewGuid();
    private static SupplierInvoiceInput Inv(decimal tax) => new(Sup, "USD", null, 2, [new(Rc, 1, 10m, 100m, tax)]);
    private static ReceiptLineFacts Facts(decimal expectedTax = 0m, Guid? taxId = null) => new(Rc, 1, Sup, "USD", null, 10m, 100m, expectedTax, taxId, 0m, 0m, 0m);
    private sealed class Fixed(decimal tax) : IExpectedTaxSource { public ExpectedTaxResult Resolve(ExpectedTaxRequest r) => new(tax, "evidence-1", null); }

    [Fact] public void Unconfigured_source_refuses_every_request() => Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, new UnconfiguredExpectedTaxSource().Resolve(new(Rc, 1, null, 1m, 0m, new(2026, 1, 1))).RefusalCode);
    [Fact] public void Untaxed_invoice_and_facts_need_no_source() => Assert.Null(ExpectedTaxGate.Check(Inv(0m), [Facts()], new UnconfiguredExpectedTaxSource(), new(2026, 1, 1)));
    [Fact] public void Invoice_tax_without_a_source_is_refused() => Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new UnconfiguredExpectedTaxSource(), new(2026, 1, 1)));
    [Fact] public void Sealed_order_tax_alone_is_not_authoritative() => Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, ExpectedTaxGate.Check(Inv(0m), [Facts(15m, Tax)], new UnconfiguredExpectedTaxSource(), new(2026, 1, 1)));
    [Fact] public void A_declared_tax_id_alone_needs_a_source() => Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, ExpectedTaxGate.Check(Inv(0m), [Facts(0m, Tax)], new UnconfiguredExpectedTaxSource(), new(2026, 1, 1)));
    [Fact] public void A_configured_source_that_agrees_passes() => Assert.Null(ExpectedTaxGate.Check(Inv(15m), [Facts(15m, Tax)], new Fixed(15m), new(2026, 1, 1)));
    [Fact] public void A_configured_source_that_disagrees_refuses_without_capping() => Assert.Equal(ExpectedTaxRefusal.DiffersFromExpectedSource, ExpectedTaxGate.Check(Inv(16m), [Facts(15m, Tax)], new Fixed(15m), new(2026, 1, 1)));
}
