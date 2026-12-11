using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S6 pure matching: exact match, GRNI clears exactly, refusal matrix, tolerance seam inert. No database (PostgreSQL proofs need the unauthorized clearing register migration, see docs/PHASE-3.15.md S6).</summary>
public class SupplierInvoiceMatcherTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Rcpt = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), TaxId = Guid.NewGuid(), TaxAcc = Guid.NewGuid();
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new() { [TaxId] = new(TaxRecoverability.FullyRecoverable, TaxAcc) };

    private static ReceiptLineFacts R(decimal qty = 10m, decimal val = 100m, decimal tax = 0m, Guid? taxId = null, decimal pq = 0m, decimal pa = 0m, decimal pt = 0m, string cur = "USD", decimal? rate = null, Guid? sup = null) =>
        new(Rcpt, 1, sup ?? Sup, cur, rate, qty, val, tax, taxId, pq, pa, pt);
    private static SupplierInvoiceInput I(decimal qty, decimal net, decimal tax = 0m, string cur = "USD", decimal? rate = null, int minor = 2, params SupplierInvoiceLine[] more) =>
        new(Sup, cur, rate, minor, [new(Rcpt, 1, qty, net, tax), .. more]);
    private static SupplierInvoiceMatchResult M(SupplierInvoiceInput inv, ReceiptLineFacts r) => SupplierInvoiceMatcher.Match(inv, [r], Taxes, Grni, Ctl);

    [Fact]
    public void Full_invoice_clears_exactly_the_valuation_and_the_journal_balances()
    {
        var res = M(I(10m, 100m, 15m), R(tax: 15m, taxId: TaxId));
        Assert.True(res.Accepted);
        var j = res.Clearing!.Journal;
        Assert.Equal(j.Sum(x => x.Debit), j.Sum(x => x.Credit));
        Assert.Equal(100m, j.Single(x => x.AccountId == Grni).Debit);
        Assert.Equal(15m, j.Single(x => x.AccountId == TaxAcc).Debit);
        Assert.Equal(115m, j.Single(x => x.AccountId == Ctl).Credit);
        Assert.Equal(100m, res.Clearing.Lines.Sum(l => l.GrniDebit));
    }

    [Fact]
    public void Partial_then_final_invoicing_clears_exactly_the_valuation_with_the_residual_on_the_final_one()
    {
        var r = R(qty: 7m, val: 1000000m);
        decimal cleared = 0m, q = 0m;
        foreach (var take in new[] { 3m, 2m, 2m })
        {
            var v = ReceiptValuationDerivation.Derive(1000000m, 7m, take, q, cleared, 2);
            var res = M(I(take, v.Amount), r with { QuantityAlreadyCleared = q, AmountAlreadyCleared = cleared });
            Assert.True(res.Accepted);
            cleared += res.Clearing!.Lines[0].GrniDebit; q += take;
            Assert.Equal(q == 7m, res.Clearing.Lines[0].IsFinalResidual);
        }
        Assert.Equal(1000000m, cleared);
    }

    [Fact]
    public void Nothing_is_left_to_clear_twice()
    {
        var r = R(pq: 10m, pa: 100m);
        Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, M(I(1m, 10m), r).RefusalCode);
    }

    [Theory]
    [InlineData("99.99")]
    [InlineData("100.01")]
    [InlineData("0")]
    public void Any_difference_in_value_even_one_minor_unit_is_refused(string net) =>
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, M(I(10m, decimal.Parse(net)), R()).RefusalCode);

    [Fact]
    public void Overbilling_is_refused() => Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, M(I(10.5m, 105m), R()).RefusalCode);

    [Fact]
    public void Short_closed_line_keeps_its_recorded_valuation_and_a_sub_minor_residue_difference_is_refused()
    {
        var r = R(qty: 1.5m, val: 50.000m) with { CurrencyCode = "JOD" };
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, M(I(1.5m, 49.999m, cur: "JOD", minor: 3), r).RefusalCode);
        Assert.True(M(I(1.5m, 50.000m, cur: "JOD", minor: 3), r).Accepted);
    }

    [Fact]
    public void Tax_difference_undeclared_and_unsupported_recoverability_are_refused()
    {
        var r = R(tax: 15m, taxId: TaxId);
        Assert.Equal(SupplierInvoiceRefusal.TaxDiffersFromOrder, M(I(10m, 100m, 14.99m), r).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.TaxRecoverabilityUndeclared, SupplierInvoiceMatcher.Match(I(10m, 100m, 15m), [r], new Dictionary<Guid, TaxDeclaration>(), Grni, Ctl).RefusalCode);
        foreach (var rec in new[] { TaxRecoverability.NonRecoverable, TaxRecoverability.PartlyRecoverable })
            Assert.Equal(SupplierInvoiceRefusal.TaxRecoverabilityNotSupported,
                SupplierInvoiceMatcher.Match(I(10m, 100m, 15m), [r], new Dictionary<Guid, TaxDeclaration> { [TaxId] = new(rec, TaxAcc) }, Grni, Ctl).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.TaxAccountMissing,
            SupplierInvoiceMatcher.Match(I(10m, 100m, 15m), [r], new Dictionary<Guid, TaxDeclaration> { [TaxId] = new(TaxRecoverability.FullyRecoverable, null) }, Grni, Ctl).RefusalCode);
    }

    [Fact]
    public void Rate_party_currency_and_missing_mapping_are_refused()
    {
        Assert.Equal(SupplierInvoiceRefusal.FxDifferenceNotSupported, M(I(10m, 100m, cur: "EUR", rate: 1.11m), R(cur: "EUR", rate: 1.10m)).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.PartyDiffers, M(I(10m, 100m), R(sup: Guid.NewGuid())).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.CurrencyDiffers, M(I(10m, 100m, cur: "EUR"), R()).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.MappingMissing, SupplierInvoiceMatcher.Match(I(10m, 100m), [R()], Taxes, null, Ctl).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.SupplierControlAccountMissing, SupplierInvoiceMatcher.Match(I(10m, 100m), [R()], Taxes, Grni, null).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ReceiptLineNotValued, SupplierInvoiceMatcher.Match(I(10m, 100m), [], Taxes, Grni, Ctl).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.NonPositiveQuantity, M(I(0m, 0m), R()).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.DuplicateReceiptLine, M(I(5m, 50m, more: new SupplierInvoiceLine(Rcpt, 1, 5m, 50m, 0m)), R()).RefusalCode);
    }

    [Fact]
    public void Rounding_tolerance_seam_is_inert_and_has_no_state_to_enable()
    {
        Assert.False(InvoiceRoundingTolerance.Enabled);
        Assert.False(InvoiceRoundingTolerance.Accepts(100.01m, 100m, 2));
        Assert.False(InvoiceRoundingTolerance.Accepts(100m, 100m, 2));
        var t = typeof(InvoiceRoundingTolerance);
        Assert.True(t.IsAbstract && t.IsSealed);
        Assert.Empty(t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Where(f => !f.IsLiteral && !f.IsInitOnly));
        Assert.Empty(t.GetProperties(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).Where(p => p.CanWrite));
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, M(I(10m, 100.01m), R()).RefusalCode);
    }
}
