using System.Text;
using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>Found by the S8 evidence suite: the bundle redacts line by line, so a key name split over two lines hid its value; PostgreSQL "Key (col)=(value)" detail lines leaked row data. Both closed here.</summary>
public class BundleLineRedactionRevisionTests
{
    private const string Canary = "Cnry-Line-5c2e90ab11";
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

    private static string Plain(string content) => Encoding.UTF8.GetString(SupportBundle.BuildPlain([new("log-1.txt", content)], Now));

    [Theory]
    [InlineData("pass\nword=")]
    [InlineData("pass\r\nword=")]
    [InlineData("api_\nkey: ")]
    [InlineData("to\nken = ")]
    public void A_key_split_over_two_log_lines_is_redacted_in_the_bundle(string split) => Assert.DoesNotContain(Canary, Plain("2026-12-13 INFO start\n" + split + Canary + "\n2026-12-13 INFO end"));

    [Fact]
    public void Ordinary_multi_line_logs_are_unchanged_by_the_pair_check()
    {
        const string log = "2026-12-13 10:00:01 INFO Started\n2026-12-13 10:00:02 WARN Disk 91% full\n   at Some.Method()\n2026-12-13 10:00:03 INFO Done";
        var doc = Plain(log);
        Assert.Contains("2026-12-13 10:00:01 INFO Started\\n2026-12-13 10:00:02 WARN Disk 91% full\\n   at Some.Method()\\n2026-12-13 10:00:03 INFO Done", doc);
    }

    [Fact]
    public void The_pair_check_is_symmetric_with_the_single_text_redactor()
    {
        Assert.True(LogRedactor.JoinedLinesExposePair("pass", "word=" + Canary));
        Assert.False(LogRedactor.JoinedLinesExposePair("hello", "world"));
        Assert.False(LogRedactor.JoinedLinesExposePair("", "password=x"));
        Assert.False(LogRedactor.JoinedLinesExposePair(new string('a', 5000), new string('b', 5000)));
    }

    [Theory]
    [InlineData("ERROR: duplicate key value violates unique constraint \"ix\"\nDETAIL: Key (email)=(")]
    [InlineData("DETAIL:  Key (tax_id, branch)=(")]
    public void Postgres_key_detail_values_are_redacted(string prefix)
    {
        var o = LogRedactor.RedactText(prefix + Canary + ") already exists.");
        Assert.DoesNotContain(Canary, o); Assert.Contains("already exists.", o); Assert.Contains("Key (", o);
        Assert.DoesNotContain(Canary, Plain(prefix + Canary + ") already exists."));
    }
}
