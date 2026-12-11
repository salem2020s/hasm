using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Ledger;

/// <summary>
/// One entered exchange rate. <b>Direction:</b> <see cref="Rate"/> is the number of BASE-currency units for ONE unit of <see cref="CurrencyCode"/>
/// (1 USD = 0.7100000000 JOD). Rows are never changed or deleted.
/// </summary>
public sealed record ExchangeRateView(long Id, string CurrencyCode, decimal Rate, DateOnly ValidFrom, DateTimeOffset EnteredAtUtc, Guid EnteredBy, string? Note);

/// <summary>The rate a document applied, preserved on the document itself (slice S5) so later rate maintenance never recalculates it.</summary>
public sealed record AppliedRate(long RateId, string CurrencyCode, decimal Rate, DateOnly ValidFrom);

public sealed record ExchangeRateInput(string? CurrencyCode, decimal? Rate, DateOnly? ValidFrom, string? Note);

/// <summary>A foreign currency of the company with its latest entry (any date) and the id that guards concurrent entry for it.</summary>
public sealed record ExchangeRateCurrencyView(string CurrencyCode, string? NameEn, int? MinorUnits, ExchangeRateView? Latest, long LatestId);

public sealed record ExchangeRateOverview(string BaseCurrency, int? BaseMinorUnits, IReadOnlyList<ExchangeRateCurrencyView> Currencies);

/// <summary>Exact decimal currency arithmetic. No floating point anywhere.</summary>
public static class CurrencyMath
{
    public const int RateScale = 10;
    public const decimal MaxRate = 9_999_999_999.9999999999m;

    /// <summary>Rounds half away from zero to the currency's minor units (the company-wide rounding rule for base amounts).</summary>
    public static decimal RoundToMinor(decimal amount, int minorUnits) => Math.Round(amount, minorUnits, MidpointRounding.AwayFromZero);

    /// <summary>Foreign amount x rate, rounded half away from zero to the base currency's minor units. Overflow throws (never wraps or truncates).</summary>
    public static decimal ConvertToBase(decimal foreignAmount, decimal rate, int baseMinorUnits)
    {
        ExchangeRateValidator.RequireValid(rate);   // central gate: no conversion with a zero, negative, out-of-range or over-precise rate
        return RoundToMinor(checked(foreignAmount * rate), baseMinorUnits);
    }

    public static int ScaleOf(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0xFF;
}

public static class ExchangeRateValidation
{
    public static bool TryNormalize(ExchangeRateInput? input, out string currency, out decimal rate, out DateOnly validFrom, out string? note, out List<FieldError> errors)
    {
        errors = [];
        currency = ""; rate = 0; validFrom = default; note = null;
        if (input is null) { errors.Add(new("body", "required")); return false; }
        var c = input.CurrencyCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(c)) errors.Add(new("currencyCode", "required"));
        else if (c.Length != 3 || !c.All(ch => ch is >= 'A' and <= 'Z')) errors.Add(new("currencyCode", "invalid_format"));
        else currency = c;
        var rr = ExchangeRateValidator.Check(input.Rate);
        if (rr != ExchangeRateCheck.Ok) errors.Add(new("rate", ExchangeRateValidator.FieldCode(rr)));
        else rate = ExchangeRateValidator.Normalize(input.Rate!.Value);
        if (input.ValidFrom is null) errors.Add(new("validFrom", "required"));
        else if (input.ValidFrom < new DateOnly(2000, 1, 1) || input.ValidFrom > new DateOnly(2100, 12, 31)) errors.Add(new("validFrom", "out_of_range"));
        else validFrom = input.ValidFrom.Value;
        var n = input.Note?.Trim();
        if (n is { Length: > 200 }) errors.Add(new("note", "too_long"));
        else if (!string.IsNullOrEmpty(n)) note = n;
        return errors.Count == 0;
    }
}

/// <summary>Outcome of the central exchange-rate check.</summary>
public enum ExchangeRateCheck { Ok, Missing, NotPositive, OutOfRange, TooManyDecimals }

/// <summary>Thrown when a rate that must be valid is not. Stable code <see cref="ExchangeRateValidator.InvalidCode"/>.</summary>
public sealed class InvalidExchangeRateException(ExchangeRateCheck reason) : Exception("invalid_exchange_rate: " + reason)
{
    public ExchangeRateCheck Reason { get; } = reason;
}

/// <summary>
/// THE central exchange-rate validator (owner directive 2026-12-10: removing rate EQUALITY restrictions never authorizes invalid rates). A usable rate is a present, strictly positive decimal not above
/// <see cref="CurrencyMath.MaxRate"/> with at most <see cref="CurrencyMath.RateScale"/> decimals (never rounded silently). It says nothing about whether two documents' rates must match (they need not, IAS 21):
/// it only rejects missing, zero, negative or otherwise unusable rates. Every path that enters, stores, resolves or applies a rate goes through here; <c>ExchangeRateValidatorTests.No_backend_rate_path_bypasses_the_central_validator</c> scans for bypasses.
/// </summary>
public static class ExchangeRateValidator
{
    /// <summary>Stable machine code for a rate that is missing or unusable where a valid rate is required.</summary>
    public const string InvalidCode = "invalid_exchange_rate";

    public static ExchangeRateCheck Check(decimal? rate)
    {
        if (rate is null) return ExchangeRateCheck.Missing;
        var r = rate.Value;
        if (r <= 0) return ExchangeRateCheck.NotPositive;
        if (r > CurrencyMath.MaxRate) return ExchangeRateCheck.OutOfRange;
        if (CurrencyMath.ScaleOf(r) > CurrencyMath.RateScale && r != decimal.Round(r, CurrencyMath.RateScale)) return ExchangeRateCheck.TooManyDecimals;
        return ExchangeRateCheck.Ok;
    }

    /// <summary>The field-level error code historically returned for each failure (unchanged for existing clients).</summary>
    public static string FieldCode(ExchangeRateCheck c) => c switch
    {
        ExchangeRateCheck.Missing => "required",
        ExchangeRateCheck.NotPositive => "must_be_positive",
        ExchangeRateCheck.OutOfRange => "out_of_range",
        ExchangeRateCheck.TooManyDecimals => "too_many_decimals",
        _ => "",
    };

    /// <summary>Canonical stored scale of an ALREADY VALID rate (drops only trailing zeros beyond the scale; never rounds a digit).</summary>
    public static decimal Normalize(decimal validRate) => decimal.Round(validRate, CurrencyMath.RateScale);

    public static bool IsValid(decimal? rate) => Check(rate) == ExchangeRateCheck.Ok;

    /// <summary>Throws <see cref="InvalidExchangeRateException"/> unless the rate is valid.</summary>
    public static void RequireValid(decimal? rate)
    {
        var c = Check(rate);
        if (c != ExchangeRateCheck.Ok) throw new InvalidExchangeRateException(c);
    }

    /// <summary>
    /// The rate to apply for a document currency: the base currency is identity 1 (and only the base currency; same currency with another rate is refused); any other currency needs a valid rate.
    /// </summary>
    public static ExchangeRateCheck CheckForCurrency(string? currency, string? baseCurrency, decimal? rate)
    {
        var same = !string.IsNullOrWhiteSpace(currency) && string.Equals(currency.Trim(), baseCurrency?.Trim(), StringComparison.OrdinalIgnoreCase);
        if (same) return rate is null || rate == 1m ? ExchangeRateCheck.Ok : ExchangeRateCheck.OutOfRange;
        return Check(rate);
    }

    /// <summary>A rate read back from storage (resolved effective rate): defense in depth against a corrupt or hand-edited row.</summary>
    public static AppliedRate RequireValid(AppliedRate applied) { RequireValid(applied.Rate); return applied; }
}
