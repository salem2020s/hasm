namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>Scope facts. All false = the supported base-equals-functional single-rate case.</summary>
public sealed record FxScopeFacts(
    bool FunctionalCurrencyDiffersFromBase = false, bool HyperinflationaryCurrency = false, bool SeveralRateTypesPerCurrency = false,
    bool OciItems = false, bool Hedge = false, bool ForeignOperation = false, bool CrossCurrencySettlement = false,
    bool SameCurrencyUnequalRateSettlement = false, bool ForeignAdvance = false, bool PresentationCurrencyStatements = false);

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

    /// <summary>Every code in evaluation order (the table pinned by tests).</summary>
    public static readonly IReadOnlyList<string> AllCodes = [FunctionalCurrency, Hyperinflation, RateTypes, Oci, HedgeCode, ForeignOp, Settlement, Difference, Advance, Presentation];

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
        return new(codes.Count == 0, codes);
    }
}
