using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class SalesUnsupportedFeatureGuardTests
{
    private static IReadOnlyList<string> C(SalesFeatureRequest r) => SalesUnsupportedFeatureGuard.Evaluate(r).Codes;

    [Fact] public void Credit_passes() { var v = SalesUnsupportedFeatureGuard.Evaluate(new()); Assert.True(v.Supported); Assert.Empty(v.Codes); }
    [Fact] public void Cash_refused() { Assert.Equal(["payment_mode_not_supported"], C(new(PaymentMode: SalesPaymentMode.Cash))); }
    [Fact] public void Mixed_refused() { Assert.Equal(["payment_mode_not_supported"], C(new(PaymentMode: SalesPaymentMode.Mixed))); }
    [Fact] public void Invoice_level_discount_refused() { Assert.Equal(["invoice_level_adjustment_not_supported"], C(new(InvoiceLevelDiscount: true))); }
    [Fact] public void Rounding_adjustment_refused_with_same_code_once() { Assert.Equal(["invoice_level_adjustment_not_supported"], C(new(InvoiceLevelDiscount: true, InvoiceLevelRoundingAdjustment: true))); }
    [Fact] public void Retrospective_discount_refused() { Assert.Equal(["retrospective_adjustment_not_supported"], C(new(RetrospectiveDiscount: true))); }
    [Fact] public void Price_correction_after_posting_refused() { Assert.Equal(["retrospective_adjustment_not_supported"], C(new(PriceCorrectionAfterPosting: true))); }
    [Fact] public void Tracked_line_is_not_refused_mutation_proof() { var v = SalesUnsupportedFeatureGuard.Evaluate(new(HasTrackedLine: true)); Assert.True(v.Supported); Assert.DoesNotContain(v.Codes, c => c.Contains("tracked")); }
    [Fact] public void Several_features_report_all_codes_in_fixed_order() { Assert.Equal(["payment_mode_not_supported", "invoice_level_adjustment_not_supported", "retrospective_adjustment_not_supported"], C(new(SalesPaymentMode.Cash, true, false, true))); }
    [Fact] public void Unknown_payment_mode_refused() { Assert.Equal(["payment_mode_invalid"], C(new(PaymentMode: (SalesPaymentMode)9))); }
}
