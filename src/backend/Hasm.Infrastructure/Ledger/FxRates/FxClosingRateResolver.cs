using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

public sealed record FxClosingRateResolution(bool Resolved, FxSourcedRate? Rate, string? Code);

/// <summary>
/// B2-FXS-4 (PHASE-3.18 F10/F11, Q-FX-2, D-666): resolves the confirmed Closing (or confirmed Estimated) rate effective EXACTLY at the period-end date; never an earlier date.
/// Superseded, rejected and proposed rows are ignored. Two confirmed rates for one currency and date are refused. An Estimated rate needs the method note; any resolved rate needs an independent confirmer. No rate is seeded or fetched.
/// </summary>
public static class FxClosingRateResolver
{
    public const string Missing = "fx_closing_rate_missing";
    public const string Multiple = "fx_multiple_rates_not_supported";
    public const string Invalid = "fx_rate_invalid";
    public const string NotIndependentlyConfirmed = "fx_rate_not_independently_confirmed";
    public const string EstimateNeedsNote = "fx_estimated_rate_needs_method_note";

    public static FxClosingRateResolution Resolve(IEnumerable<FxSourcedRate> rates, string? currencyCode, DateOnly periodEnd)
    {
        ArgumentNullException.ThrowIfNull(rates);
        if (string.IsNullOrWhiteSpace(currencyCode)) return new(false, null, Missing);
        var c = rates.Where(r => r.Status == FxRateStatus.Confirmed && r.Kind is FxRateKind.Closing or FxRateKind.Estimated
                                 && r.EffectiveDate == periodEnd && string.Equals(r.CurrencyCode, currencyCode, StringComparison.OrdinalIgnoreCase)).ToList();
        if (c.Count == 0) return new(false, null, Missing);
        if (c.Count > 1) return new(false, null, Multiple);
        var r = c[0];
        if (!ExchangeRateValidator.IsValid(r.Rate)) return new(false, null, Invalid);
        if (r.ConfirmedBy is not { } by || by == Guid.Empty || by == r.EnteredBy) return new(false, null, NotIndependentlyConfirmed);
        if (r.Kind == FxRateKind.Estimated && string.IsNullOrWhiteSpace(r.MethodNote)) return new(false, null, EstimateNeedsNote);
        return new(true, r, null);
    }
}
