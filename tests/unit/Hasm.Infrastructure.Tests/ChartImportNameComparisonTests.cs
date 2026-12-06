using System.Globalization;
using System.Reflection;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.Tests;

// F-202 / PKG-WIN-09: the "possible duplicate" name check of the chart-of-accounts import must not depend on the
// host culture (Windows regional settings). SameName is private, so it is reached by reflection.
public class ChartImportNameComparisonTests
{
    private static bool SameName(string? a, string? b)
    {
        var m = typeof(ChartOfAccountsImportAdapter).GetMethod("SameName", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("SameName not found");
        return (bool)m.Invoke(null, [a, b])!;
    }

    private static T Under<T>(string culture, Func<T> action)
    {
        var old = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = new CultureInfo(culture); return action(); }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Theory]
    [InlineData("Income", "INCOME")]
    [InlineData(" Income ", "income")]
    [InlineData("Işık", "IŞIK")]
    [InlineData("Title", "TITLE")]
    public void Same_name_outcome_is_identical_under_en_US_and_tr_TR(string a, string b)
    {
        // Guard against a vacuous pass: the Turkish culture must really differ from the invariant one here (ICU present).
        Assert.Equal("ı", Under("tr-TR", () => "I".ToLower()));
        var en = Under("en-US", () => SameName(a, b));
        var tr = Under("tr-TR", () => SameName(a, b));
        Assert.Equal(en, tr);
    }

    [Theory]
    [InlineData("Income", "INCOME")]
    [InlineData(" Income ", "income")]
    [InlineData("Title", "TITLE")]
    public void Case_and_whitespace_differences_are_the_same_name(string a, string b) =>
        Assert.True(Under("en-US", () => SameName(a, b)));

    // M-1 of the PR 542 review: the guard must keep treating canonically equivalent / ignorable-character variants as the same name
    // (these were "same" under the previous culture-sensitive comparison and are NOT under OrdinalIgnoreCase).
    [Theory]
    [InlineData("الصندوق", "الصـندوق")]            // tatweel
    [InlineData("بنك\u200cمصر", "بنكمصر")]          // ZWNJ
    [InlineData("بنك\u200dمصر", "بنكمصر")]          // ZWJ
    [InlineData("Caf\u00e9", "Cafe\u0301")]       // precomposed vs combining accent
    [InlineData("حساب ١٢", "حساب 12")]            // Arabic-Indic vs Latin digits
    public void Arabic_and_accent_variants_are_the_same_name_under_every_culture(string a, string b)
    {
        foreach (var c in new[] { "en-US", "ar-SA", "tr-TR", "de-DE" })
            Assert.True(Under(c, () => SameName(a, b)), c);
        // distinguishes the chosen comparison from an ordinal one
        Assert.False(string.Equals(a, b, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Different_names_are_not_the_same()
    {
        Assert.False(Under("tr-TR", () => SameName("Income", "Expense")));
        Assert.False(SameName(null, "x"));
    }
}
