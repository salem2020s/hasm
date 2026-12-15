namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>Scope facts. All false = the supported base-equals-functional single-rate case.</summary>
public sealed record FxScopeFacts(
    bool FunctionalCurrencyDiffersFromBase = false, bool HyperinflationaryCurrency = false, bool SeveralRateTypesPerCurrency = false,
    bool OciItems = false, bool Hedge = false, bool ForeignOperation = false, bool CrossCurrencySettlement = false,
    bool SameCurrencyUnequalRateSettlement = false, bool ForeignAdvance = false, bool PresentationCurrencyStatements = false,
    bool YearEndForeignPosition = false, bool S6RoundingTolerance = false, bool NetInvestment = false,
    bool UnclassifiedAccountRemeasurement = false, bool RateMissingOrStale = false, bool RateInvalid = false, bool RateUnconfirmed = false);

public sealed record FxScopeVerdict(bool Supported, IReadOnlyList<string> Codes);

/// <summary>B2-FXS-5 (PHASE-3.18 section 7, Q-FX-3, D-646): maps scope facts to stable refusal codes. No code is shared by two scopes. Pure.</summary>
public static class FxUnsupportedScopeGuard
{
    public const string FunctionalCurrency = "fx_functional_currency_not_supported";
    public const string Hyperinflation = "fx_hyperinflation_not_supported";
    public const string RateTypes = "fx_multiple_rate_types_not_supported";
    public const string Oci = "fx_oci_not_supported";
    public const string HedgeCode = "fx_hedge_not_supported";
    public const string ForeignOp = "fx_foreign_operation_not_supported";
    public const string Settlement = "fx_settlement_not_supported";
    public const string Difference = "fx_difference_not_supported";
    public const string Advance = "fx_advance_not_supported";
    public const string Presentation = "fx_presentation_currency_not_supported";

    /// <summary>Year end with any foreign balance-sheet position and D-459 residuals ("revaluation policy needed"; the year-end check keeps blocking as foreign_currency_balances).</summary>
    public const string YearEndPosition = "fx_year_end_foreign_position_not_supported";
    /// <summary>The 3.15 S6 rounding tolerance (activation disabled).</summary>
    public const string S6Tolerance = "fx_s6_rounding_tolerance_not_supported";
    public const string NetInvestmentCode = "fx_net_investment_not_supported";
    /// <summary>Remeasurement of unclassified accounts: the existing deriver code.</summary>
    public const string Unclassified = FxMonetaryClassificationDeriver.Unclassified;
    /// <summary>Missing or stale rate: the closing-rate resolver never falls back to an earlier date, so stale is the missing code (no separate stale policy exists in the docs).</summary>
    public const string RateMissing = FxClosingRateResolver.Missing;
    public const string RateInvalidCode = FxClosingRateResolver.Invalid;
    public const string RateUnconfirmed = FxClosingRateResolver.NotIndependentlyConfirmed;

    /// <summary>Every code in evaluation order (the table pinned by tests).</summary>
    public static readonly IReadOnlyList<string> AllCodes = [FunctionalCurrency, Hyperinflation, RateTypes, Oci, HedgeCode, ForeignOp, Settlement, Difference, Advance, Presentation, YearEndPosition, S6Tolerance, NetInvestmentCode, Unclassified, RateMissing, RateInvalidCode, RateUnconfirmed];

    public static FxScopeVerdict Evaluate(FxScopeFacts f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var codes = new List<string>();
        if (f.FunctionalCurrencyDiffersFromBase) codes.Add(FunctionalCurrency);
        if (f.HyperinflationaryCurrency) codes.Add(Hyperinflation);
        if (f.SeveralRateTypesPerCurrency) codes.Add(RateTypes);
        if (f.OciItems) codes.Add(Oci);
        if (f.Hedge) codes.Add(HedgeCode);
        if (f.ForeignOperation) codes.Add(ForeignOp);
        if (f.CrossCurrencySettlement) codes.Add(Settlement);
        if (f.SameCurrencyUnequalRateSettlement) codes.Add(Difference);
        if (f.ForeignAdvance) codes.Add(Advance);
        if (f.PresentationCurrencyStatements) codes.Add(Presentation);
        if (f.YearEndForeignPosition) codes.Add(YearEndPosition);
        if (f.S6RoundingTolerance) codes.Add(S6Tolerance);
        if (f.NetInvestment) codes.Add(NetInvestmentCode);
        if (f.UnclassifiedAccountRemeasurement) codes.Add(Unclassified);
        if (f.RateMissingOrStale) codes.Add(RateMissing);
        if (f.RateInvalid) codes.Add(RateInvalidCode);
        if (f.RateUnconfirmed) codes.Add(RateUnconfirmed);
        return new(codes.Count == 0, codes);
    }
}
