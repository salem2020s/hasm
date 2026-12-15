using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw22;

/// <summary>
/// LW-V3 T-CDF-003 (D650 test-composition seam only): the tolerance, when a TEST opens it, is exactly ONE base minor unit at EVERY scale and never defeats the cumulative cap or the sign rule; closed it accepts nothing at any scale.
/// Not an accounting rule and no evidence for activation.
/// </summary>
public sealed class V3InvoiceRoundingSeamScaleTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Rcpt = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid();

    private static SupplierInvoiceMatchResult Match(decimal net, int minor, InvoiceRoundingToleranceOptions? rounding)
    {
        var receipt = new ReceiptLineFacts(Rcpt, 1, Sup, "USD", null, 10m, 100m, 0m, null, 0m, 0m, 0m);
        var invoice = new SupplierInvoiceInput(Sup, "USD", null, minor, [new(Rcpt, 1, 10m, net, 0m)]);
        return SupplierInvoiceMatcher.Match(invoice, [receipt], new Dictionary<Guid, TaxDeclaration>(), Grni, new ValidatedSupplierLiabilityAccount(Ctl, Sup, Guid.NewGuid()), "USD", rounding);
    }

    [Theory]
    [InlineData(0, "101", "102")]
    [InlineData(2, "100.01", "100.02")]
    [InlineData(3, "100.001", "100.002")]
    public void An_opened_tolerance_is_one_minor_unit_of_the_invoice_scale_in_both_directions(int minor, string within, string beyond)
    {
        var open = new InvoiceRoundingToleranceOptions(Enabled: true);
        var w = decimal.Parse(within, System.Globalization.CultureInfo.InvariantCulture);
        var b = decimal.Parse(beyond, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(Match(w, minor, open).Accepted);
        Assert.True(Match(100m - (w - 100m), minor, open).Accepted);                                                              // one unit below
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(100m - (b - 100m), minor, open).RefusalCode);   // two units below
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(b, minor, open).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(w, minor, InvoiceRoundingToleranceOptions.Closed).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(w, minor, null).RefusalCode);
    }

    [Fact]
    public void An_exact_match_never_needs_the_seam_and_an_opened_seam_still_clears_the_retained_valuation_exactly()
    {
        var open = new InvoiceRoundingToleranceOptions(Enabled: true);
        foreach (var rounding in new InvoiceRoundingToleranceOptions?[] { null, open })
        {
            var r = Match(100m, 2, rounding);
            Assert.True(r.Accepted);
            Assert.Equal(100m, r.Clearing!.Journal.Single(l => l.AccountId == Grni).Debit);
        }
        var near = Match(99.99m, 2, open);
        Assert.Equal(100m, near.Clearing!.Journal.Single(l => l.AccountId == Grni).Debit);
        Assert.Equal(near.Clearing.Journal.Sum(l => l.Debit), near.Clearing.Journal.Sum(l => l.Credit));
    }

    [Fact]
    public void The_seam_options_value_has_one_switch_and_no_other_state()
    {
        Assert.Equal(["Enabled"], typeof(InvoiceRoundingToleranceOptions).GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Where(p => p.DeclaringType == typeof(InvoiceRoundingToleranceOptions) && p.Name != "EqualityContract").Select(p => p.Name).Order().ToArray());
    }
}
