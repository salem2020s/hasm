using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S6 pure matching: exact match, GRNI clears exactly, refusal matrix, tolerance seam inert. No database (PostgreSQL proofs need the unauthorized clearing register migration, see docs/PHASE-3.15.md S6).</summary>
public class SupplierInvoiceMatcherTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Rcpt = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), TaxId = Guid.NewGuid(), TaxAcc = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new() { [TaxId] = new(TaxRecoverability.FullyRecoverable, TaxAcc) };

    private static ReceiptLineFacts R(decimal qty = 10m, decimal val = 100m, decimal tax = 0m, Guid? taxId = null, decimal pq = 0m, decimal pa = 0m, decimal pt = 0m, string cur = "USD", decimal? rate = null, Guid? sup = null) =>
        new(Rcpt, 1, sup ?? Sup, cur, rate, qty, val, tax, taxId, pq, pa, pt);
    private static SupplierInvoiceInput I(decimal qty, decimal net, decimal tax = 0m, string cur = "USD", decimal? rate = null, int minor = 2, params SupplierInvoiceLine[] more) =>
        new(Sup, cur, rate, minor, [new(Rcpt, 1, qty, net, tax), .. more]);
    private static SupplierInvoiceMatchResult M(SupplierInvoiceInput inv, ReceiptLineFacts r) => SupplierInvoiceMatcher.Match(inv, [r], Taxes, Grni, CtlV, "USD");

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
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, SupplierInvoiceMatcher.Match(I(1.5m, 49.999m, cur: "JOD", minor: 3), [r], Taxes, Grni, CtlV, "JOD").RefusalCode);
        Assert.True(SupplierInvoiceMatcher.Match(I(1.5m, 50.000m, cur: "JOD", minor: 3), [r], Taxes, Grni, CtlV, "JOD").Accepted);
    }

    [Fact]
    public void Tax_difference_undeclared_and_unsupported_recoverability_are_refused()
    {
        var r = R(tax: 15m, taxId: TaxId);
        Assert.Equal(SupplierInvoiceRefusal.TaxDiffersFromOrder, M(I(10m, 100m, 14.99m), r).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.TaxRecoverabilityUndeclared, SupplierInvoiceMatcher.Match(I(10m, 100m, 15m), [r], new Dictionary<Guid, TaxDeclaration>(), Grni, CtlV, "USD").RefusalCode);
        foreach (var rec in new[] { TaxRecoverability.NonRecoverable, TaxRecoverability.PartlyRecoverable })
            Assert.Equal(SupplierInvoiceRefusal.TaxRecoverabilityNotSupported,
                SupplierInvoiceMatcher.Match(I(10m, 100m, 15m), [r], new Dictionary<Guid, TaxDeclaration> { [TaxId] = new(rec, TaxAcc) }, Grni, CtlV, "USD").RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.TaxAccountMissing,
            SupplierInvoiceMatcher.Match(I(10m, 100m, 15m), [r], new Dictionary<Guid, TaxDeclaration> { [TaxId] = new(TaxRecoverability.FullyRecoverable, null) }, Grni, CtlV, "USD").RefusalCode);
    }

    [Fact]
    public void Rate_party_currency_and_missing_mapping_are_refused()
    {
        Assert.Equal(SupplierInvoiceRefusal.FxDifferenceNotSupported, M(I(10m, 100m, cur: "EUR", rate: 1.11m), R(cur: "EUR", rate: 1.10m)).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.PartyDiffers, M(I(10m, 100m), R(sup: Guid.NewGuid())).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.CurrencyDiffers, M(I(10m, 100m, cur: "EUR"), R()).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.MappingMissing, SupplierInvoiceMatcher.Match(I(10m, 100m), [R()], Taxes, null, CtlV, "USD").RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.SupplierControlAccountMissing, SupplierInvoiceMatcher.Match(I(10m, 100m), [R()], Taxes, Grni, null, "USD").RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ReceiptLineNotValued, SupplierInvoiceMatcher.Match(I(10m, 100m), [], Taxes, Grni, CtlV, "USD").RefusalCode);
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
        Assert.DoesNotContain(t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic), f => !f.IsLiteral && !f.IsInitOnly);
        Assert.DoesNotContain(t.GetProperties(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public), p => p.CanWrite);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, M(I(10m, 100.01m), R()).RefusalCode);
    }

    [Fact]
    public void Foreign_currency_needs_valid_rates_by_the_central_validator()
    {
        foreach (var bad in new decimal?[] { null, -1m, 0m })
            Assert.Equal(SupplierInvoiceRefusal.InvalidExchangeRate, M(I(10m, 100m, cur: "EUR", rate: bad), R(cur: "EUR", rate: bad)).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.InvalidExchangeRate, M(I(10m, 100m, cur: "EUR", rate: null), R(cur: "EUR", rate: 1.1m)).RefusalCode);   // invoice side alone
        Assert.Equal(SupplierInvoiceRefusal.InvalidExchangeRate, M(I(10m, 100m, cur: "EUR", rate: 1.1m), R(cur: "EUR", rate: null)).RefusalCode);   // receipt side alone
        // Review L-L: valid and equal rates no longer make a foreign-currency line acceptable (base currency only, D-565 and the clearing register draft)
        Assert.Equal(SupplierInvoiceRefusal.FxDifferenceNotSupported, M(I(10m, 100m, cur: "EUR", rate: 1.1m), R(cur: "EUR", rate: 1.1m)).RefusalCode);
    }

    [Fact]
    public void An_invoice_without_lines_is_refused() =>
        Assert.Equal(SupplierInvoiceRefusal.NoLines, M(new(Sup, "USD", null, 2, []), R()).RefusalCode);

    [Fact]
    public void An_over_cleared_receipt_line_is_refused_with_a_code_and_never_throws()
    {
        Assert.Equal(SupplierInvoiceRefusal.ReceiptLineInconsistent, M(I(1m, 10m), R(pq: 1m, pa: 150m)).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ReceiptLineInconsistent, M(I(1m, 10m), R(pq: 11m, pa: 10m)).RefusalCode);
    }

    [Fact]
    public void Returned_units_cannot_be_invoiced_and_the_combined_series_leaves_no_residue()
    {
        // 100.00 over 3 units: invoice 1 (33.33), return 1 uninvoiced (33.33), the last unit carries the residual 33.34
        var r = R(qty: 3m, val: 100m, pq: 1m, pa: 33.33m) with { QuantityReturned = 1m, AmountReturned = 33.33m };
        Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, M(I(2m, 66.67m), r).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, M(I(1m, 33.33m), r).RefusalCode);
        var ok = M(I(1m, 33.34m), r);
        Assert.True(ok.Accepted);
        Assert.True(ok.Clearing!.Lines[0].IsFinalResidual);
        Assert.Equal(100m, 33.33m + 33.33m + ok.Clearing.Lines[0].GrniDebit);
    }

    [Fact]
    public void A_control_account_validated_for_another_supplier_is_refused()
    {
        var other = new ValidatedSupplierLiabilityAccount(Ctl, Guid.NewGuid(), Guid.NewGuid());
        var res = SupplierInvoiceMatcher.Match(I(10m, 100m), [R()], Taxes, Grni, other, "USD");
        Assert.Equal(SupplierInvoiceRefusal.SupplierControlAccountPartyMismatch, res.RefusalCode);
    }

    [Fact]
    public void A_foreign_currency_line_is_refused_even_at_an_equal_valid_rate_and_the_base_currency_is_still_accepted()
    {
        var eur = SupplierInvoiceMatcher.Match(I(10m, 100m, cur: "EUR", rate: 1.1m), [R(cur: "EUR", rate: 1.1m)], Taxes, Grni, CtlV, "USD");
        Assert.False(eur.Accepted);
        Assert.Equal(SupplierInvoiceRefusal.FxDifferenceNotSupported, eur.RefusalCode);
        Assert.Equal(1, eur.RefusedLine);
        Assert.True(SupplierInvoiceMatcher.Match(I(10m, 100m, cur: "EUR"), [R(cur: "EUR")], Taxes, Grni, CtlV, "EUR").Accepted);   // EUR as the base currency
    }

    /// <summary>
    /// Review M-K worked example (3.15-S6 accounting review 6): valuation 0.05 over 10 units, 2 minor units, one-unit invoices. Each non-final share is round(0.005) = 0.01 (half away from zero), so five invoices consume the whole
    /// rounded valuation. The sixth would push the cumulative cleared value to 0.06 &gt; 0.05 and is REFUSED by the post-addition cap. The final invoice for the remaining units would carry 0.05 - 0.05 = 0 and is refused
    /// (<c>net_amount_not_positive</c>, O5-A). The remaining 5 received units therefore stay uninvoiceable in GRNI: this test records that REFUSAL only; it does not define a rule for the stranded units (none is approved).
    /// </summary>
    [Fact]
    public void Worked_example_sixth_one_unit_clearing_of_a_0_05_valuation_is_refused_by_the_cumulative_cap()
    {
        decimal pq = 0m, pa = 0m;
        for (var k = 1; k <= 5; k++)
        {
            var ok = M(I(1m, 0.01m), R(qty: 10m, val: 0.05m, pq: pq, pa: pa));
            Assert.True(ok.Accepted, $"invoice {k}");
            Assert.Equal(0.01m, ok.Clearing!.Lines[0].GrniDebit);
            Assert.False(ok.Clearing.Lines[0].IsFinalResidual);
            pq += 1m; pa += 0.01m;
        }
        Assert.Equal(0.05m, pa);
        var sixth = M(I(1m, 0.01m), R(qty: 10m, val: 0.05m, pq: pq, pa: pa));
        Assert.False(sixth.Accepted);
        Assert.Equal(SupplierInvoiceRefusal.ClearedValueExceedsRetainedValuation, sixth.RefusalCode);
        Assert.Equal(1, sixth.RefusedLine);
        Assert.Equal(SupplierInvoiceRefusal.NetNotPositive, M(I(5m, 0m), R(qty: 10m, val: 0.05m, pq: pq, pa: pa)).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.NetNotPositive, M(I(5m, 0.01m), R(qty: 10m, val: 0.05m, pq: pq, pa: pa)).RefusalCode);   // any offered net: the derived final share is 0
    }

    /// <summary>Review L-3: the tax cap compares against the ROUNDED ExpectedTax (half away from zero, base minor units): ExpectedTax 0.056 rounds to 0.06, so the final residual share carrying 0.06 is accepted; an unrounded cap (0.056) would wrongly refuse it. Same for 3-decimal minor units (0.0565 to 0.057).</summary>
    [Fact]
    public void Tax_cap_uses_the_rounded_expected_tax_so_the_final_residual_share_is_accepted()
    {
        var two = M(I(1m, 1.00m, 0.06m), R(qty: 1m, val: 1.00m, tax: 0.056m, taxId: TaxId));
        Assert.True(two.Accepted, two.RefusalCode);
        Assert.Equal(0.06m, two.Clearing!.Lines[0].TaxDebit);
        var three = SupplierInvoiceMatcher.Match(I(1m, 1.000m, 0.057m, cur: "JOD", minor: 3), [R(qty: 1m, val: 1.000m, tax: 0.0565m, taxId: TaxId, cur: "JOD")], Taxes, Grni, CtlV, "JOD");
        Assert.True(three.Accepted, three.RefusalCode);
        Assert.Equal(0.057m, three.Clearing!.Lines[0].TaxDebit);
    }

    /// <summary>Review M-1 worked example: 10 units, valuation 1.00, ExpectedTax 0.05 (fully recoverable); one-unit invoices net 0.10 tax 0.01. Five shares clear 0.05 of tax; the sixth would over-clear (0.06 &gt; 0.05) and is refused; (the final residual share then carries tax 0).</summary>
    [Fact]
    public void Worked_example_tax_over_clear_by_rounding_drift_is_refused_by_the_cumulative_tax_cap()
    {
        decimal pq = 0m, pa = 0m, pt = 0m;
        for (var k = 1; k <= 5; k++)
        {
            var ok = M(I(1m, 0.10m, 0.01m), R(qty: 10m, val: 1.00m, tax: 0.05m, taxId: TaxId, pq: pq, pa: pa, pt: pt));
            Assert.True(ok.Accepted, $"invoice {k}");
            pq += 1m; pa += 0.10m; pt += 0.01m;
        }
        Assert.Equal(0.05m, pt);
        var sixth = M(I(1m, 0.10m, 0.01m), R(qty: 10m, val: 1.00m, tax: 0.05m, taxId: TaxId, pq: pq, pa: pa, pt: pt));
        Assert.False(sixth.Accepted);
        Assert.Equal(SupplierInvoiceRefusal.ClearedTaxExceedsExpectedTax, sixth.RefusalCode);
        Assert.Equal(1, sixth.RefusedLine);
        var rest = M(I(5m, 0.50m, 0m), R(qty: 10m, val: 1.00m, tax: 0.05m, taxId: TaxId, pq: pq, pa: pa, pt: pt));
        Assert.True(rest.Accepted);   // the final residual share carries tax 0.05 - 0.05 = 0 (and net 0.50): no over-clear, tax total stays 0.05
        Assert.Equal(0m, rest.Clearing!.Lines[0].TaxDebit);
    }

    [Fact]
    public void The_cumulative_cap_counts_uninvoiced_returns_in_the_same_series()
    {
        // 0.05 over 10 units: 3 invoiced (0.03) and 2 returned uninvoiced (0.02) consume the rounded valuation; a further one-unit share is refused by the cap
        var r = R(qty: 10m, val: 0.05m, pq: 3m, pa: 0.03m) with { QuantityReturned = 2m, AmountReturned = 0.02m };
        Assert.Equal(SupplierInvoiceRefusal.ClearedValueExceedsRetainedValuation, M(I(1m, 0.01m), r).RefusalCode);
    }

    [Fact]
    public void Regression_normal_exact_clearing_still_reaches_zero_residual_under_the_cap()
    {
        // 100.00 over 3 units in one-unit invoices: 33.33, 33.33, final residual 33.34; the cumulative cleared value equals the rounded valuation exactly
        decimal pq = 0m, pa = 0m;
        foreach (var (net, final) in new[] { (33.33m, false), (33.33m, false), (33.34m, true) })
        {
            var ok = M(I(1m, net), R(qty: 3m, val: 100m, pq: pq, pa: pa));
            Assert.True(ok.Accepted);
            Assert.Equal(final, ok.Clearing!.Lines[0].IsFinalResidual);
            pq += 1m; pa += ok.Clearing.Lines[0].GrniDebit;
        }
        Assert.Equal(100m, pa);
        Assert.Equal(0m, 100m - pa);
        // JOD 3 minor units, 10.0005 over 2 units: 5.000 (5.00025 rounded), final 10.001 - 5.000 = 5.001
        var j1 = SupplierInvoiceMatcher.Match(I(1m, 5.000m, cur: "JOD", minor: 3), [R(qty: 2m, val: 10.0005m, cur: "JOD")], Taxes, Grni, CtlV, "JOD");
        Assert.True(j1.Accepted);
        var j2 = SupplierInvoiceMatcher.Match(I(1m, 5.001m, cur: "JOD", minor: 3), [R(qty: 2m, val: 10.0005m, pq: 1m, pa: 5.000m, cur: "JOD")], Taxes, Grni, CtlV, "JOD");
        Assert.True(j2.Accepted);
        Assert.True(j2.Clearing!.Lines[0].IsFinalResidual);
        Assert.Equal(10.001m, 5.000m + j2.Clearing.Lines[0].GrniDebit);
    }

    [Fact]
    public void A_receipt_line_with_zero_valuation_is_refused_not_matched_with_zero_lines() =>
        Assert.Equal(SupplierInvoiceRefusal.NetNotPositive, M(I(10m, 0m), R(val: 0m)).RefusalCode);
}
