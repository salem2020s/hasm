using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-47 review M-1: a key name split over line breaks must be found independent of any value before it. The old global view
/// (all breaks removed, adopted only when the total pair count rose) was defeated by an earlier unquoted value that swallowed the
/// rest of the joined text. Fake values only.
/// </summary>
public class RedactorSplitKeyTests
{
    private const string Secret = "SECRETVAL1";

    private static void Clean(string input)
    {
        var o = LogRedactor.RedactText(input);
        Assert.False(o.Contains(Secret, StringComparison.OrdinalIgnoreCase), "leaked: " + o);
        Assert.DoesNotContain('\n', o); Assert.DoesNotContain('\r', o);
    }

    [Fact]
    public void The_review_proof_of_concept_is_closed() => Clean("token=x\npass\nword=" + Secret);

    [Theory]
    [InlineData("token=x\r\npass\r\nword: ")]
    [InlineData("token=x pass\nword=")]                       // the name starts on the line of the earlier value
    [InlineData("a=1;secret=x\npa\nss\nword=")]                 // three fragments after an earlier pair
    [InlineData("token=x\np\na\ns\ns\nw\no\nr\nd=")]            // one character per line
    [InlineData("api_key: v\n\"pass\nword\"=\"")]               // quoted name
    [InlineData("Bearer abcdef\npass\nword=")]
    [InlineData("session=abc  \n  pass \n word = ")]           // spaces around the breaks
    [InlineData("token=x\nconnection\n_string=Host=db;Password=")]
    [InlineData("token=x\nto\nken=")]
    [InlineData("token=x\npa\nss\\u0077ord=")]                  // split plus a JSON escape
    [InlineData("token=x\npаss\nword=")]                   // split plus a look-alike
    [InlineData("password=first\npass\nword=")]                 // the same name twice
    public void A_split_name_after_an_earlier_value_is_redacted(string prefix) => Clean(prefix + Secret);

    [Fact]
    public void The_bundle_line_pair_check_ignores_an_earlier_value_on_the_first_line()
    {
        Assert.True(LogRedactor.JoinedLinesExposePair("token=x pass", "word=" + Secret));
        Assert.True(LogRedactor.JoinedLinesExposePair("token=x", "pass") is false);
    }

    [Theory]
    [InlineData("2026-12-13 10:00:01 INFO Started\n2026-12-13 10:00:02 WARN Disk 91% full\n   at Some.Method()\n2026-12-13 10:00:03 INFO Done")]
    [InlineData("first line\nsecond: value\nthird = 3")]
    [InlineData("company 42 migrated\r\nduration: 17 ms\r\n")]
    [InlineData("Status\n: ok\nCount\n= 3")]
    public void Ordinary_multi_line_text_is_unchanged(string text) => Assert.Equal(LogRedactor.Neutralise(text), LogRedactor.RedactText(text));

    [Fact]
    public void Line_breaks_that_do_not_split_a_name_are_kept()
    {
        var o = LogRedactor.RedactText("token=x\nhello: world");
        Assert.Equal(LogRedactor.Neutralise("token=" + LogRedactor.Redacted + "\nhello: world"), o);
    }

    [Fact]
    public void Many_line_breaks_stay_within_the_time_budget()
    {
        var crafted = "token=x\n" + string.Concat(Enumerable.Repeat("pass\nw=\n", 500));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var o = LogRedactor.RedactText(crafted);
        sw.Stop();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), sw.Elapsed.ToString());
        Assert.DoesNotContain('\n', o);
    }
}
