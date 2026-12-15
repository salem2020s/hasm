using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

public class FxUnsupportedScopeGuardTests
{
    public static IEnumerable<object[]> Table() =>
    [
        [new FxScopeFacts(FunctionalCurrencyDiffersFromBase: true), "fx_functional_currency_not_supported"],
        [new FxScopeFacts(HyperinflationaryCurrency: true), "fx_hyperinflation_not_supported"],
        [new FxScopeFacts(SeveralRateTypesPerCurrency: true), "fx_multiple_rate_types_not_supported"],
        [new FxScopeFacts(OciItems: true), "fx_oci_not_supported"],
        [new FxScopeFacts(Hedge: true), "fx_hedge_not_supported"],
        [new FxScopeFacts(ForeignOperation: true), "fx_foreign_operation_not_supported"],
        [new FxScopeFacts(CrossCurrencySettlement: true), "fx_settlement_not_supported"],
        [new FxScopeFacts(SameCurrencyUnequalRateSettlement: true), "fx_difference_not_supported"],
        [new FxScopeFacts(ForeignAdvance: true), "fx_advance_not_supported"],
        [new FxScopeFacts(PresentationCurrencyStatements: true), "fx_presentation_currency_not_supported"],
        [new FxScopeFacts(YearEndForeignPosition: true), "fx_year_end_foreign_position_not_supported"],
        [new FxScopeFacts(S6RoundingTolerance: true), "fx_s6_rounding_tolerance_not_supported"],
        [new FxScopeFacts(NetInvestment: true), "fx_net_investment_not_supported"],
        [new FxScopeFacts(UnclassifiedAccountRemeasurement: true), "fx_account_unclassified"],
        [new FxScopeFacts(RateMissingOrStale: true), "fx_closing_rate_missing"],
        [new FxScopeFacts(RateInvalid: true), "fx_rate_invalid"],
        [new FxScopeFacts(RateUnconfirmed: true), "fx_rate_not_independently_confirmed"],
    ];

    [Theory] [MemberData(nameof(Table))]
    public void Each_section_7_item_has_its_code(FxScopeFacts f, string code) { var v = FxUnsupportedScopeGuard.Evaluate(f); Assert.False(v.Supported); Assert.Equal([code], v.Codes); }

    [Fact] public void No_facts_is_supported() { var v = FxUnsupportedScopeGuard.Evaluate(new()); Assert.True(v.Supported); Assert.Empty(v.Codes); }
    [Fact] public void No_code_is_shared_by_two_scopes() { Assert.Equal(FxUnsupportedScopeGuard.AllCodes.Count, FxUnsupportedScopeGuard.AllCodes.Distinct().Count()); Assert.Equal(17, FxUnsupportedScopeGuard.AllCodes.Count); }
    [Fact] public void Table_covers_every_code() { Assert.Equal(FxUnsupportedScopeGuard.AllCodes.Order(), Table().Select(r => (string)r[1]).Order()); }
    [Fact] public void Several_scopes_report_all_codes_in_table_order() { var v = FxUnsupportedScopeGuard.Evaluate(new(Hedge: true, FunctionalCurrencyDiffersFromBase: true)); Assert.Equal(["fx_functional_currency_not_supported", "fx_hedge_not_supported"], v.Codes); }
    [Fact] public void Settlement_code_is_the_existing_one() { Assert.Equal("fx_settlement_not_supported", FxUnsupportedScopeGuard.Settlement); }
}
