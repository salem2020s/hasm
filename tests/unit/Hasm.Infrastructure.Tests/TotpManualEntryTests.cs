using Hasm.Infrastructure.Identity;

namespace Hasm.Infrastructure.Tests;

/// <summary>QA-009: the manual-entry fallback of the enrolment contract (otpauth link or QR code not usable on the device). No secret is ever logged by these helpers.</summary>
public class TotpManualEntryTests
{
    private static readonly byte[] Rfc = "12345678901234567890"u8.ToArray();

    [Fact]
    public void Manual_entry_carries_the_same_secret_as_the_otpauth_uri_and_groups_it_in_fours()
    {
        var b32 = Totp.ToBase32(Rfc);
        var uri = Totp.ProvisioningUri("HASM", "ali@example.com", Rfc);
        var manual = Totp.DescribeManualEntry("HASM", "ali@example.com", b32);
        Assert.Contains("secret=" + b32, uri);
        Assert.Equal(b32, manual.SecretBase32);
        Assert.Equal(b32, manual.SecretGrouped.Replace(" ", ""));
        Assert.All(manual.SecretGrouped.Split(' '), g => Assert.InRange(g.Length, 1, 4));
        Assert.Equal("GEZD GNBV GY3T QOJQ GEZD GNBV GY3T QOJQ", manual.SecretGrouped);
        Assert.Equal(("time-based", "SHA1", 6, 30), (manual.Type, manual.Algorithm, manual.Digits, manual.PeriodSeconds));
        Assert.Equal(("HASM", "ali@example.com"), (manual.Issuer, manual.Account));
    }

    [Fact]
    public void Manual_entry_parameters_equal_the_ones_the_uri_declares()
    {
        var uri = Totp.ProvisioningUri("HASM", "x", Rfc);
        Assert.Contains("algorithm=SHA1", uri); Assert.Contains("digits=6", uri); Assert.Contains("period=30", uri);
        var m = Totp.DescribeManualEntry("HASM", "x", Totp.ToBase32(Rfc));
        Assert.Equal((Totp.Digits, Totp.StepSeconds), (m.Digits, m.PeriodSeconds));
    }

    [Fact]
    public void A_secret_that_is_not_a_multiple_of_four_characters_keeps_a_short_last_group_and_an_empty_secret_is_refused()
    {
        Assert.Equal("ABCD EFG", Totp.DescribeManualEntry("HASM", "x", "ABCDEFG").SecretGrouped);
        Assert.Throws<ArgumentException>(() => Totp.DescribeManualEntry("HASM", "x", ""));
        Assert.Throws<ArgumentException>(() => Totp.DescribeManualEntry("HASM", "x", "  "));
    }

    [Fact]
    public void The_uri_label_escapes_a_login_with_reserved_characters_so_the_link_is_well_formed()
    {
        var uri = Totp.ProvisioningUri("HASM", "a b&c=d?e#f@g", Rfc);
        Assert.True(Uri.TryCreate(uri, UriKind.Absolute, out var parsed));
        Assert.Equal("otpauth", parsed!.Scheme);
        Assert.Equal(5, System.Web.HttpUtility.ParseQueryString(parsed.Query).Count);       // exactly secret, issuer, algorithm, digits, period: nothing from the login leaks into the query
    }
}
