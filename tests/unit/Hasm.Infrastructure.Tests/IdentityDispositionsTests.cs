using Hasm.Infrastructure.Identity;

namespace Hasm.Infrastructure.Tests;

/// <summary>Identity integrity S-2c part 2: the strict, fail-closed disposition file of the reviewed tagging (owner decision OD-3). Pure parsing, no database.</summary>
public class IdentityDispositionsTests
{
    private static readonly Guid A = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid B = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public void A_valid_file_parses_comments_and_blank_lines_are_ignored_and_the_digest_is_stable_and_order_independent()
    {
        var one = IdentityDispositions.Parse($"# reviewed 2026-12-16\n\n{A} accept verified in person with the owner\r\n{B:N} accept checked against the HR list\n");
        var two = IdentityDispositions.Parse($"{B} accept checked against the HR list\n{A} accept verified in person with the owner");
        Assert.True(one.Ok);
        Assert.Equal(2, one.Accepted.Count);
        Assert.Equal("verified in person with the owner", one.Accepted[A]);
        Assert.Equal(one.Digest, two.Digest);
        Assert.Equal(64, one.Digest.Length);
        Assert.NotEqual(one.Digest, IdentityDispositions.Parse($"{A} accept verified in person with the owner").Digest);
    }

    [Theory]
    [InlineData(null, "dispositions_missing")]
    [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa accept", "line_1_malformed")]
    [InlineData("not-a-guid accept a long enough reason", "line_1_bad_user_id")]
    [InlineData("00000000-0000-0000-0000-000000000000 accept a long enough reason", "line_1_bad_user_id")]
    [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa revoke a long enough reason", "line_1_unknown_disposition")]
    [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa ACCEPT a long enough reason", "line_1_unknown_disposition")]
    [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa accept short", "line_1_reason_too_short")]
    [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa accept a long enough reason\u0007", "line_1_reason_invalid")]
    public void A_malformed_line_refuses_the_whole_file(string? text, string error)
    {
        var parsed = IdentityDispositions.Parse(text);
        Assert.False(parsed.Ok);
        Assert.Equal(error, parsed.Error);
        Assert.Empty(parsed.Accepted);
    }

    [Fact]
    public void A_duplicate_user_a_too_long_reason_and_an_oversized_file_are_refused_and_the_error_names_the_line_not_the_content()
    {
        var dup = IdentityDispositions.Parse($"{A} accept a long enough reason\n{A:N} accept another long reason");
        Assert.Equal("line_2_duplicate_user", dup.Error);
        Assert.Equal("line_1_reason_too_long", IdentityDispositions.Parse($"{A} accept {new string('x', IdentityDispositions.MaxReason + 1)}").Error);
        Assert.Equal("dispositions_too_large", IdentityDispositions.Parse(new string('#', IdentityDispositions.MaxFileBytes + 1)).Error);
        var many = string.Join("\n", Enumerable.Range(1, IdentityDispositions.MaxEntries + 1).Select(i => $"{new Guid(i, 0, 0, new byte[8])} accept 0123456789"));
        Assert.True(many.Length < IdentityDispositions.MaxFileBytes);
        Assert.Equal("dispositions_too_many", IdentityDispositions.Parse(many).Error);
    }
}
