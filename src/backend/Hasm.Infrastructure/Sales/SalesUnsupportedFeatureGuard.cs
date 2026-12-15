namespace Hasm.Infrastructure.Sales;

public enum SalesPaymentMode { Credit = 1, Cash = 2, Mixed = 3 }

/// <summary>Requested features of a sales document. Tracked-item lines are deliberately NOT a refusal here (D-634 D3, D-640 supersede Q-S9); <see cref="HasTrackedLine"/> is accepted and ignored.</summary>
public sealed record SalesFeatureRequest(
    SalesPaymentMode PaymentMode = SalesPaymentMode.Credit, bool InvoiceLevelDiscount = false, bool InvoiceLevelRoundingAdjustment = false,
    bool RetrospectiveDiscount = false, bool PriceCorrectionAfterPosting = false, bool HasTrackedLine = false);

public sealed record SalesFeatureVerdict(bool Supported, IReadOnlyList<string> Codes);

/// <summary>B2-SAL-7 (PHASE-3.16 Q-S3, Q-S7, Q-S10): maps requested features to stable refusal codes. Credit passes.</summary>
public static class SalesUnsupportedFeatureGuard
{
    public const string PaymentMode = "payment_mode_not_supported";
    public const string InvoiceLevelAdjustment = "invoice_level_adjustment_not_supported";
    public const string RetrospectiveAdjustment = "retrospective_adjustment_not_supported";
    public const string PaymentModeInvalid = "payment_mode_invalid";

    public static SalesFeatureVerdict Evaluate(SalesFeatureRequest r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var codes = new List<string>();
        if (!Enum.IsDefined(r.PaymentMode)) codes.Add(PaymentModeInvalid);
        else if (r.PaymentMode != SalesPaymentMode.Credit) codes.Add(PaymentMode);
        if (r.InvoiceLevelDiscount || r.InvoiceLevelRoundingAdjustment) codes.Add(InvoiceLevelAdjustment);
        if (r.RetrospectiveDiscount || r.PriceCorrectionAfterPosting) codes.Add(RetrospectiveAdjustment);
        return new(codes.Count == 0, codes);
    }
}
