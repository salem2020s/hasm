using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Tests;

/// <summary>Central exchange-rate validator (owner directive 2026-12-10): equality is not required, validity is. Plus a guard that no rate path bypasses it.</summary>
public class ExchangeRateValidatorTests
{
    [Fact] public void Missing_rate_is_refused() => Assert.Equal(ExchangeRateCheck.Missing, ExchangeRateValidator.Check(null));
    [Theory, InlineData("0"), InlineData("0.0000000000"), InlineData("-1"), InlineData("-0.0000000001")]
    public void Zero_and_negative_are_refused(string v) => Assert.Equal(ExchangeRateCheck.NotPositive, ExchangeRateValidator.Check(decimal.Parse(v, System.Globalization.CultureInfo.InvariantCulture)));
    [Fact] public void Overflow_range_is_refused()
    {
        Assert.Equal(ExchangeRateCheck.OutOfRange, ExchangeRateValidator.Check(decimal.MaxValue));
        Assert.Equal(ExchangeRateCheck.OutOfRange, ExchangeRateValidator.Check(CurrencyMath.MaxRate + 0.0000000001m));
        Assert.Equal(ExchangeRateCheck.Ok, ExchangeRateValidator.Check(CurrencyMath.MaxRate));
    }
    [Fact] public void Over_precise_rate_is_refused_not_rounded()
    {
        Assert.Equal(ExchangeRateCheck.TooManyDecimals, ExchangeRateValidator.Check(0.12345678901m));
        Assert.Equal(ExchangeRateCheck.Ok, ExchangeRateValidator.Check(0.71000000000000m));   // trailing zeros are not extra precision
        Assert.Equal(ExchangeRateCheck.Ok, ExchangeRateValidator.Check(0.0000000001m));
    }
    [Fact] public void Field_codes_are_unchanged() => Assert.Equal(["required", "must_be_positive", "out_of_range", "too_many_decimals"],
        new[] { ExchangeRateCheck.Missing, ExchangeRateCheck.NotPositive, ExchangeRateCheck.OutOfRange, ExchangeRateCheck.TooManyDecimals }.Select(ExchangeRateValidator.FieldCode));
    [Fact] public void Stable_code() => Assert.Equal("invalid_exchange_rate", ExchangeRateValidator.InvalidCode);
    [Fact] public void RequireValid_throws_with_reason()
    {
        Assert.Equal(ExchangeRateCheck.NotPositive, Assert.Throws<InvalidExchangeRateException>(() => ExchangeRateValidator.RequireValid(0m)).Reason);
        Assert.Throws<InvalidExchangeRateException>(() => ExchangeRateValidator.RequireValid(new AppliedRate(1, "USD", -2m, new DateOnly(2026, 1, 1))));
    }
    [Fact] public void Base_currency_identity_only_for_same_currency()
    {
        Assert.Equal(ExchangeRateCheck.Ok, ExchangeRateValidator.CheckForCurrency("usd", "USD", 1m));
        Assert.Equal(ExchangeRateCheck.Ok, ExchangeRateValidator.CheckForCurrency("USD", "USD", null));
        Assert.NotEqual(ExchangeRateCheck.Ok, ExchangeRateValidator.CheckForCurrency("USD", "USD", 0.9m));   // same currency never carries another rate
        Assert.NotEqual(ExchangeRateCheck.Ok, ExchangeRateValidator.CheckForCurrency("EUR", "USD", null));
        Assert.NotEqual(ExchangeRateCheck.Ok, ExchangeRateValidator.CheckForCurrency("EUR", "USD", 0m));
        Assert.Equal(ExchangeRateCheck.Ok, ExchangeRateValidator.CheckForCurrency("EUR", "USD", 1m));   // a foreign currency may legitimately trade at 1
    }
    [Fact] public void Different_rates_for_the_same_currency_are_all_valid() =>   // IAS 21: no equality requirement between document and settlement rates
        Assert.All(new[] { 0.70m, 0.7100000000m, 0.73m, 1.5m }, r => Assert.True(ExchangeRateValidator.IsValid(r)));
    [Theory, InlineData("0"), InlineData("-3")]
    public void ConvertToBase_refuses_invalid_rates(string rate) =>
        Assert.Throws<InvalidExchangeRateException>(() => CurrencyMath.ConvertToBase(10m, decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture), 2));

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    /// <summary>Guard: any backend file that resolves, overrides or converts with a rate must route through the central validator; the range constants live only in the validator's home file.</summary>
    [Fact] public void No_backend_rate_path_bypasses_the_central_validator()
    {
        var offenders = new List<string>();
        foreach (var f in Directory.EnumerateFiles(Path.Combine(Root(), "src", "backend"), "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var name = Path.GetFileName(f); var t = File.ReadAllText(f);
            if (name == "ExchangeRateModel.cs") continue;
            var usesRate = t.Contains("ExchangeRateService.ResolveAsync(") || t.Contains("CurrencyMath.ConvertToBase(") || t.Contains("RateOverride!") || t.Contains("RateOverride.Value");
            if (usesRate && !t.Contains("ExchangeRateValidator.") && name != "ExchangeRateService.cs") offenders.Add(name + ": uses a rate without ExchangeRateValidator");
            if (t.Contains("CurrencyMath.MaxRate") || t.Contains("CurrencyMath.RateScale")) offenders.Add(name + ": duplicates the rate range check outside ExchangeRateValidator");
        }
        Assert.True(offenders.Count == 0, string.Join("; ", offenders));
    }

    [Fact] public void Routed_paths_reference_the_validator()
    {
        string S(params string[] p) => File.ReadAllText(Path.Combine([Root(), "src", "backend", "Hasm.Infrastructure", .. p]));
        Assert.Contains("ExchangeRateValidator.Check(l.RateOverride)", S("Ledger", "JournalService.cs"));
        Assert.Contains("ExchangeRateValidator.IsValid(applied.Rate)", S("Ledger", "JournalService.cs"));
        Assert.Contains("ExchangeRateValidator.IsValid(applied.Rate)", S("Commercial", "CommercialDocumentService.cs"));
        Assert.Contains("ExchangeRateValidator.Check(input.Rate)", S("Ledger", "ExchangeRateModel.cs"));
    }
}
