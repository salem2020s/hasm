using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.Tests;

/// <summary>V-25: the key-identifier pattern is anchored with \z, so a trailing line feed (which $ would accept) is never part of a valid identifier (an id becomes a file name).</summary>
public class KeyIdAnchorTests
{
    [Theory]
    [InlineData("k1", true)]
    [InlineData("k1\n", false)]
    [InlineData("k1\r\n", false)]
    [InlineData("\nk1", false)]
    [InlineData("k1 ", false)]
    public void The_audit_key_id_rejects_any_trailing_newline(string id, bool valid) => Assert.Equal(valid, AuditKeyRing.IsValidKeyId(id));

    [Theory]
    [InlineData("e1", true)]
    [InlineData("e1\n", false)]
    [InlineData("e1\r\n", false)]
    [InlineData("\ne1", false)]
    [InlineData("e1 ", false)]
    public void The_encryption_key_id_rejects_any_trailing_newline(string id, bool valid) => Assert.Equal(valid, KekRing.IsValidKeyId(id));
}
