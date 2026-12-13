using System.Text;
using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S1 revision (TR-4.6-REDACTOR-LIMITS): adversarial canaries for the limits that can be closed deterministically. Fake values only.</summary>
public class RedactorRevisionTests
{
    private const string Canary = "Cnry-Rev-8c41d0e2f7";

    private static void Clean(string output, string why)
    {
        Assert.False(output.Contains(Canary, StringComparison.OrdinalIgnoreCase), why + ": leaked: " + output);
        Assert.DoesNotContain('\r', output); Assert.DoesNotContain('\n', output);
    }

    [Theory]
    [InlineData("pass\nword=")]
    [InlineData("pass\r\nword=")]
    [InlineData("pass  \n   word: ")]
    [InlineData("to\nken=")]
    [InlineData("api\n_key=")]
    [InlineData("sec\r\nret = ")]
    public void A_key_name_split_over_two_lines_is_redacted(string prefix) => Clean(LogRedactor.RedactText("before " + prefix + Canary + " after"), prefix);

    [Theory]
    [InlineData("p\u0430ssword=")]           // Cyrillic a
    [InlineData("passw\u043Erd=")]           // Cyrillic o
    [InlineData("\u0440assword=")]           // Cyrillic er
    [InlineData("t\u043Eken=")]
    [InlineData("s\u0435cret:")]             // Cyrillic ie
    [InlineData("\u03C1assword=")]           // Greek rho
    [InlineData("\uFF50\uFF41\uFF53\uFF53\uFF57\uFF4F\uFF52\uFF44=")]   // fullwidth letters
    [InlineData("\u0430pi_k\u0435y=")]
    public void A_look_alike_character_in_the_key_name_is_redacted(string prefix) => Clean(LogRedactor.RedactText("x " + prefix + Canary), prefix);

    [Theory]
    [InlineData("{\"\\u0070assword\":\"")]
    [InlineData("{\"pass\\u0077ord\":\"")]
    [InlineData("{\"\\u0074oken\": \"")]
    [InlineData("{\"\\x70assword\":\"")]
    [InlineData("{\"\\\\u0070assword\":\"")]   // double escaped
    public void A_json_escaped_key_name_is_redacted_in_text(string prefix) => Clean(LogRedactor.RedactText(prefix + Canary + "\"}"), prefix);

    [Fact]
    public void A_json_escaped_key_name_is_redacted_by_the_json_redactor()
    {
        Clean(LogRedactor.RedactJson("{\"\\u0070assword\":\"" + Canary + "\",\"ok\":1}"), "json");
        Clean(LogRedactor.RedactJson("{\"a\":{\"\\u0074oken\":\"" + Canary + "\"}}"), "nested json");
    }

    private static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));

    [Fact]
    public void Base64_encoded_password_pairs_and_values_with_a_visible_key_are_redacted()
    {
        Clean(LogRedactor.RedactText("password=" + B64(Canary)), "visible key, base64 value");
        Clean(LogRedactor.RedactText("password: \"" + B64(Canary) + "\""), "visible key quoted");
        Clean(LogRedactor.RedactText("blob " + B64("password=" + Canary) + " end"), "base64 of the whole pair");
        Clean(LogRedactor.RedactText("blob " + B64("Server=x;Pwd=" + Canary + ";") + " end"), "base64 of a connection string");
        Clean(LogRedactor.RedactText("blob " + B64("password=" + Canary).Replace('+', '-').Replace('/', '_').TrimEnd('=')), "base64url without padding");
    }

    [Fact]
    public void Ordinary_text_is_not_altered_by_the_hardening_views()
    {
        const string benign = "Invoice 4711 posted\nby cashier\nin branch Cairo: total 1500.00";
        Assert.Equal(LogRedactor.RedactText("Invoice 4711 posted\\nby cashier\\nin branch Cairo: total 1500.00"), LogRedactor.RedactText(benign));
        Assert.Equal("Привет мир: 100", LogRedactor.RedactText("Привет мир: 100"));
        Assert.Equal("Arabic \u0645\u0631\u062D\u0628\u0627 ok", LogRedactor.RedactText("Arabic \u0645\u0631\u062D\u0628\u0627 ok"));
        Assert.Equal("char \\u0041 kept", LogRedactor.RedactText("char \\u0041 kept"));   // an escape that exposes no credential is left as written
        Assert.Equal("aGVsbG8gd29ybGQ= is hello", LogRedactor.RedactText("aGVsbG8gd29ybGQ= is hello"));   // base64 of "hello world": no credential pair, kept
    }

    [Fact]
    public void Combined_evasions_and_forging_stay_closed()
    {
        Clean(LogRedactor.RedactText("INFO ok\r\npa\r\nss\u0432ord=" + Canary), "split plus look-alike (Cyrillic ve is not a letter alias: still caught by the plain name after collapse)");
        Clean(LogRedactor.RedactText("{\"p\\u0430ssword\":\"" + Canary + "\"}"), "escape producing a look-alike");
    }

    [Fact]
    public void Hardening_respects_the_total_time_budget()
    {
        var crafted = string.Concat(Enumerable.Repeat("pa\nss\u0430word=\\u0070", 600));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var o = LogRedactor.RedactText(crafted);
        sw.Stop();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), sw.Elapsed.ToString());
        Assert.DoesNotContain('\n', o);
    }

    [Fact]
    public void Remaining_open_limits_are_real_and_documented()
    {
        // OPEN by design (docs/PHASE-4.6.md): free prose with no key name or pattern cannot be recognised. This test pins the honest limit so a silent change is noticed.
        Assert.Contains("hunter", LogRedactor.RedactText("my login phrase is hunter and nothing else"));
        // a recovery word list (mnemonic) without a key name is not recognised
        Assert.Contains("abandon", LogRedactor.RedactText("abandon ability able about above absent absorb abstract absurd abuse access accident"));
    }
}
