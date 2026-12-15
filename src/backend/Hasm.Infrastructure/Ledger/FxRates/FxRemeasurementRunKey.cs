using System.Globalization;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>Idempotency key of a remeasurement run (PHASE-3.18 F9): company, period-end, currency, account, item-or-party.</summary>
public sealed record FxRemeasurementRunKey(Guid CompanyId, DateOnly PeriodEnd, string CurrencyCode, Guid AccountId, string ItemOrParty)
{
    public string Text => string.Join('|', CompanyId.ToString("N"), PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), CurrencyCode.ToUpperInvariant(), AccountId.ToString("N"), ItemOrParty);
}

/// <summary>Delta comparator result. <see cref="Delta"/> = target - current carrying (signed base movement of the carrying); <see cref="Gain"/> is the signed P&amp;L (positive = gain) from <see cref="FxDifferenceArithmetic.RemeasurementDifference"/>.</summary>
public sealed record FxRemeasurementDelta(FxRemeasurementRunKey Key, decimal Target, decimal Carrying, decimal Delta, decimal Gain)
{
    public bool IsZero => Delta == 0m;
}

/// <summary>B2-FXS-2: pure run-key builder and delta comparator (F8 delta method, F9 idempotent re-run). Plans arithmetic only; posts nothing.</summary>
public static class FxRemeasurementPlanner
{
    public const string KeyInvalid = "fx_run_key_invalid";

    public static FxRemeasurementRunKey Key(Guid companyId, DateOnly periodEnd, string? currencyCode, Guid accountId, string? itemOrParty)
    {
        if (companyId == Guid.Empty || accountId == Guid.Empty || string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Length != 3 || string.IsNullOrWhiteSpace(itemOrParty))
            throw new ArgumentException(KeyInvalid);
        return new(companyId, periodEnd, currencyCode.ToUpperInvariant(), accountId, itemOrParty.Trim());
    }

    public static FxRemeasurementDelta Plan(FxRemeasurementRunKey key, FxItemSide side, decimal foreignOutstanding, decimal currentCarrying, decimal closingRate, int baseMinorUnits)
    {
        ArgumentNullException.ThrowIfNull(key);
        var target = FxDifferenceArithmetic.BaseValue(foreignOutstanding, closingRate, baseMinorUnits);
        var gain = FxDifferenceArithmetic.RemeasurementDifference(side, foreignOutstanding, currentCarrying, closingRate, baseMinorUnits);
        return new(key, target, currentCarrying, target - currentCarrying, gain);
    }
}
