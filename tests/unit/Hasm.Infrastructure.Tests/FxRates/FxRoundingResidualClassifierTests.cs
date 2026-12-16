using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

public class FxRoundingResidualClassifierTests
{
    [Fact]
    public void Plan_example_2_is_a_residual_not_a_gain()
    {
        // Receipts at 0.7101 (settled 23.668 + 23.668 + 23.675 = 71.011); USD cash 100.00 at base 71.011 vs 100.00 x 0.7101 = 71.010.
        var v = FxRoundingResidualClassifier.Classify(100.00m, 71.011m, 0.7101m, 0.7101m, 3);
        Assert.Equal(FxRemainderClass.RoundingResidual, v.Class); Assert.Equal(0.001m, v.Remainder);
    }
    [Fact] public void Plan_example_2_settled_sums_reproduce() { Assert.Equal(71.011m, FxDifferenceArithmetic.BaseValue(33.33m, 0.7101m, 3) + FxDifferenceArithmetic.BaseValue(33.33m, 0.7101m, 3) + FxDifferenceArithmetic.BaseValue(33.34m, 0.7101m, 3)); }
    [Fact] public void Zero_foreign_with_base_remainder_is_residual() { var v = FxRoundingResidualClassifier.Classify(0m, 0.002m, 0.7m, 0.75m, 3); Assert.Equal(FxRemainderClass.RoundingResidual, v.Class); Assert.Equal(0.002m, v.Remainder); }
    [Fact] public void Changed_rate_remainder_is_difference() { var v = FxRoundingResidualClassifier.Classify(1000m, 709m, 0.709m, 0.712m, 3); Assert.Equal(FxRemainderClass.ExchangeDifference, v.Class); Assert.Equal(-3m, v.Remainder); }
    [Fact] public void No_remainder_is_none() { Assert.Equal(FxRemainderClass.None, FxRoundingResidualClassifier.Classify(1000m, 712m, 0.712m, 0.712m, 3).Class); Assert.Equal(FxRemainderClass.None, FxRoundingResidualClassifier.Classify(0m, 0m, 0.7m, 0.7m, 3).Class); }
    [Fact] public void Residual_posting_request_returns_pinned_code() { var v = FxRoundingResidualClassifier.Classify(100.00m, 71.011m, 0.7101m, 0.7101m, 3); Assert.Equal("fx_residual_treatment_not_decided", FxRoundingResidualClassifier.RefusePosting(v)); }
    [Fact] public void Residual_never_reaches_exchange_account() { Assert.False(FxRoundingResidualClassifier.MayReachExchangeAccount(FxRoundingResidualClassifier.Classify(100.00m, 71.011m, 0.7101m, 0.7101m, 3))); }
    [Fact] public void Difference_may_reach_exchange_account_and_is_not_refused() { var v = FxRoundingResidualClassifier.Classify(1000m, 709m, 0.709m, 0.712m, 3); Assert.True(FxRoundingResidualClassifier.MayReachExchangeAccount(v)); Assert.Null(FxRoundingResidualClassifier.RefusePosting(v)); }
    [Fact] public void Negative_foreign_refused() { Assert.Throws<ArgumentOutOfRangeException>(() => FxRoundingResidualClassifier.Classify(-1m, 0m, 1m, 1m, 3)); }
}
