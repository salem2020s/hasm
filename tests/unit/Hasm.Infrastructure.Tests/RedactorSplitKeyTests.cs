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

    // Review N-1 (delta review of PR 784): whitespace-only lines between fragments and every Unicode/ASCII line break.
    [Theory]
    [InlineData("token=x\npass\n \nword=")]
    [InlineData("pass \n\t\n word=")]
    [InlineData("pass\u2028word=")]
    [InlineData("token=x\npass\u2028word=")]
    [InlineData("pass\u0085word=")]
    [InlineData("token=x\npass\u0085word=")]
    [InlineData("pass\u2029word=")]
    [InlineData("pass\vword=")]
    [InlineData("pass\fword=")]
    [InlineData("token=x\npa\u2028ss\n\nword=")]                // 3 fragments, mixed breaks, blank line
    [InlineData("pa\r\n\r\nss\u2029wo\u0085rd=")]                // 4 fragments, mixed breaks
    [InlineData("token=x\u2028p\n \na\fss\vword: ")]           // 4 fragments after an earlier value
    [InlineData("token=x\n\n\t \n pass\n\n\n word = ")]      // several blank lines
    public void Blank_lines_and_all_line_break_characters_do_not_hide_a_split_name(string prefix) => CleanAnyBreak(prefix + Secret);

    // Review N-3: a name split by a JSON/C escape written as text (backslash n / backslash r).
    [Theory]
    [InlineData("{\"pass\\nword\":\"")]
    [InlineData("{\"pass\\r\\nword\":\"")]
    [InlineData("token=x {\"to\\nken\": \"")]
    public void A_name_split_by_an_escaped_line_break_is_redacted(string prefix) => CleanAnyBreak(prefix + Secret + "\"}");

    [Fact]
    public void Documented_over_redaction_of_an_ordinary_word_joined_with_a_following_pair()
    {
        // Safe direction (docs/PHASE-4.6.md): "in" + "key: rotated" forms the sensitive name "inkey".
        Assert.DoesNotContain("rotated", LogRedactor.RedactText("user logged in\nkey: rotated"));
        Assert.Contains("C:\\new\\files", LogRedactor.RedactText("path C:\\new\\files ready"));   // escapes that split no name stay as they are
    }

    [Fact]
    public void Adversarial_4_KiB_inputs_stay_fast()
    {
        var inputs = new[]
        {
            string.Concat(Enumerable.Repeat("pass\n \nw=", 400)),
            string.Concat(Enumerable.Repeat("a\u2028", 2000)),
            string.Concat(Enumerable.Repeat("p\\n", 1300)),
            "token=x\n" + string.Concat(Enumerable.Repeat("pa\n\t\nss\u0085", 500)),
            string.Concat(Enumerable.Repeat("key\n=\n", 680)),
        };
        LogRedactor.RedactText("warm\npass\n \nword=x");   // measured warm about 2 to 21 ms each; the bound only catches super-linear regressions under a busy test runner
        foreach (var input in inputs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var o = LogRedactor.RedactText(input);
            sw.Stop();
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"{sw.Elapsed.TotalMilliseconds} ms");
            Assert.DoesNotContain('\n', o);
        }
    }

    private static void CleanAnyBreak(string input)
    {
        var o = LogRedactor.RedactText(input);
        Assert.False(o.Contains(Secret, StringComparison.OrdinalIgnoreCase), "leaked: " + o);
    }

    // Review P-1: a token-like value at the end of a line is never folded into a sensitive name on the next line.
    private const string Hex40 = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b";
    private const string Hex64 = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";
    private const string Jwtish = "ey" + "JhbGciOiJIUzI1NiJ9." + "ey" + "JzdWIiOiIxMjM0NTY3ODkwIn0." + "SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV";   // fake, assembled so the source scan sees no token literal
    private const string B64Tail = "VGhpc0lzQVNlY3JldFZhbHVlRm9yVGVzdHM";

    [Theory]
    [InlineData("id " + Hex40 + "\ntoken: 1", Hex40)]
    [InlineData("id " + Hex64 + "\ntoken: 1", Hex64)]
    [InlineData("id " + Hex40 + "\\ntoken: 1", Hex40)]
    [InlineData("id " + Hex64 + "\\ntoken: 1", Hex64)]
    [InlineData("{\"id\":\"" + Hex64 + "\\ntoken\": \"1\"}", Hex64)]
    [InlineData("auth " + Jwtish + "\npassword=1", "SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV")]
    [InlineData("blob " + B64Tail + "\nsecret: 1", B64Tail)]
    [InlineData("v=" + Hex40 + "\u2028api_key=1", Hex40)]
    public void A_token_like_value_before_a_break_is_never_folded_into_a_name(string input, string value)
    {
        var o = LogRedactor.RedactText(input);
        Assert.DoesNotContain(value, o);
        Assert.DoesNotContain(value[..16], o);
    }

    [Fact]
    public void A_split_name_after_a_token_like_value_on_an_earlier_line_is_still_found()
        => CleanAnyBreak("id " + Hex40 + "\npass\nword=" + Secret);

    // Review P-2: a written \n in a Windows path is not a line break unless it is inside a quoted key.
    [Theory]
    [InlineData(@"C:\data\tokens\new_file=3", @"C:\data\tokens\new_file")]
    [InlineData(@"D:\keys\new\readme.txt", @"D:\keys\new\readme.txt")]
    [InlineData(@"\\server\pass\new_word: x", @"\\server\pass\new_word")]
    public void Windows_paths_with_a_written_backslash_n_are_not_joined(string path, string kept)
        => Assert.Contains(kept, LogRedactor.RedactText(path));
}
