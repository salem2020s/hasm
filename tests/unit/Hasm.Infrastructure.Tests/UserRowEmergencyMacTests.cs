using System.Buffers.Binary;
using System.Text;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// D-575: the emergency flag of system migration 0048 is covered by the user-row tag WITHOUT changing the tag of any existing row. The golden values were produced by the implementation BEFORE this change
/// (batch/3-migrations at b11f9a9b, where the flag was not covered), so a non-emergency row must still produce exactly them: no existing installation needs a re-tag. The decoding test proves the
/// appended trailing boolean cannot make two different rows share a canonical input.
/// </summary>
public class UserRowEmergencyMacTests
{
    private static readonly byte[] Master = Enumerable.Repeat((byte)1, 32).ToArray();
    private static IdentityKeys Keys() => new(new InMemoryKekRing("k1", Master));

    private static UserRow Row() => new(Guid.Parse("33333333-3333-3333-3333-333333333333"), "alice", "pbkdf2$hash", 0, true, 2, 5,
        [1, 2, 3], new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero), null, "k1", null);

    // produced by UserRow.ComputeTag / UserRow.ReportDigest at b11f9a9b (pre-change), for Row() under key k1 of Master
    private const string GoldenTag = "3aef44aedbb8924148c4c17a8cb70e03b5d2ab667fa9c995cbe5e5d0b813242b";
    private const string GoldenReportDigest = "d11dc18d858ac3348c11841c39ddf9804998429c4e78637ba10487235ebd014e";

    private static MacInput PreChangeInput(UserRow r, string keyId) => new MacInput(UserRow.Domain)
        .Add(r.Id).Add(r.Login).Add(r.PasswordHash).Add((long)r.State).Add(r.IsAdministrator).Add((long)r.MfaState).Add(r.Revision)
        .Add(r.CodeHash).Add(r.CodeExpiresAt).Add(r.CodeConsumedAt).Add(keyId);

    /// <summary>Decodes the canonical TLV bytes (1-byte type, 4-byte big-endian length, value) completely; throws on any trailing or truncated byte, so the parse is unique.</summary>
    private static List<(byte Type, byte[] Value)> Decode(byte[] bytes)
    {
        var items = new List<(byte, byte[])>(); var i = 0;
        while (i < bytes.Length)
        {
            if (i + 5 > bytes.Length) throw new FormatException("truncated header");
            var type = bytes[i]; var len = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(i + 1, 4));
            if (len < 0 || i + 5 + len > bytes.Length) throw new FormatException("truncated value");
            items.Add((type, bytes.AsSpan(i + 5, len).ToArray())); i += 5 + len;
        }
        return items;
    }

    [Fact]
    public void A_non_emergency_row_keeps_its_pre_change_tag_and_report_digest_byte_for_byte()
    {
        var keys = Keys(); var key = keys.Active();
        var row = Row();
        Assert.False(row.IsEmergency);                                                                                  // the default: every row written before 0048 reads false
        Assert.Equal(GoldenTag, Convert.ToHexStringLower(row.ComputeTag(keys, key)));
        Assert.Equal(GoldenReportDigest, Convert.ToHexStringLower(row.ReportDigest()));
        Assert.Equal(GoldenTag, Convert.ToHexStringLower(keys.Mac(key, IdentityKeys.UserPurpose, PreChangeInput(row, key.Id))));   // the documented field list, nothing appended
        Assert.True((row with { Tag = Convert.FromHexString(GoldenTag) }).IsValid(keys));                              // a stored pre-change tag still verifies
        Assert.Equal(false, (row with { Tag = Convert.FromHexString(GoldenTag) }).TrustedEmergency(keys));
    }

    [Fact]
    public void An_emergency_row_appends_exactly_one_trailing_true_boolean_to_the_tag_and_the_report_digest()
    {
        var keys = Keys(); var key = keys.Active();
        var row = Row() with { IsEmergency = true };
        Assert.Equal(Convert.ToHexStringLower(keys.Mac(key, IdentityKeys.UserPurpose, PreChangeInput(row, key.Id).Add(true))), Convert.ToHexStringLower(row.ComputeTag(keys, key)));
        Assert.NotEqual(GoldenTag, Convert.ToHexStringLower(row.ComputeTag(keys, key)));
        Assert.NotEqual(GoldenReportDigest, Convert.ToHexStringLower(row.ReportDigest()));
        var digestInput = new MacInput("hasm.report.user.v1").Add(row.Id).Add(row.Login).Add(row.PasswordHash).Add((long)row.State).Add(row.IsAdministrator).Add((long)row.MfaState).Add(row.Revision)
            .Add(row.CodeHash).Add(row.CodeExpiresAt).Add(row.CodeConsumedAt).Add(row.KeyId).Add(true);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(digestInput.ToBytes()), row.ReportDigest());
    }

    [Fact]
    public void Flipping_the_flag_either_way_without_the_key_makes_the_row_fail_verification_and_the_flag_is_never_trusted()
    {
        var keys = Keys(); var key = keys.Active();
        var plain = Row(); var plainTagged = plain with { Tag = plain.ComputeTag(keys, key) };
        var set = plainTagged with { IsEmergency = true };                                                           // set by SQL, tag unchanged
        Assert.False(set.IsValid(keys));
        Assert.Null(set.TrustedEmergency(keys));
        var emergency = Row() with { IsEmergency = true }; var emergencyTagged = emergency with { Tag = emergency.ComputeTag(keys, key) };
        Assert.True(emergencyTagged.IsValid(keys));
        Assert.Equal(true, emergencyTagged.TrustedEmergency(keys));
        var cleared = emergencyTagged with { IsEmergency = false };                                                  // cleared by SQL (escapes the emergency allow-list): refused too
        Assert.False(cleared.IsValid(keys));
        Assert.Null(cleared.TrustedEmergency(keys));
        Assert.Null((emergency with { Tag = null }).TrustedEmergency(keys));                                         // an untagged row never yields a flag
        Assert.Null(emergencyTagged.TrustedEmergency(new IdentityKeys(new InMemoryKekRing("k1", Enumerable.Repeat((byte)9, 32).ToArray()))));   // another installation's key
        Assert.Null((emergencyTagged with { KeyId = "k2" }).TrustedEmergency(keys));                                 // a key id that is not accepted
    }

    [Fact]
    public void The_canonical_input_is_unambiguous_twelve_items_without_the_flag_thirteen_with_a_trailing_true_and_no_field_can_smuggle_the_suffix()
    {
        var key = Keys().Active();
        var plain = PreChangeInput(Row(), key.Id).ToBytes();
        var emergency = PreChangeInput(Row(), key.Id).Add(true).ToBytes();
        var p = Decode(plain); var e = Decode(emergency);
        Assert.Equal(12, p.Count);                                                                                    // domain + 11 fields
        Assert.Equal(13, e.Count);
        Assert.Equal((byte)5, e[12].Type); Assert.Equal([1], e[12].Value);                                            // one boolean item, value 1
        Assert.Equal((byte)3, p[11].Type); Assert.Equal("k1", Encoding.UTF8.GetString(p[11].Value));                  // the key id stays last of the pre-change list
        Assert.Equal((byte)1, p[0].Type); Assert.Equal(UserRow.Domain, Encoding.UTF8.GetString(p[0].Value));          // same domain: no re-tag, no new domain
        // smuggling attempt: a key id (or any string field) whose bytes are exactly the encoded suffix. The field's own length prefix absorbs them, so the input of the non-emergency row differs.
        var suffix = emergency[plain.Length..];
        Assert.Equal(new byte[] { 5, 0, 0, 0, 1, 1 }, suffix);
        var smuggled = PreChangeInput(Row(), key.Id + Encoding.Latin1.GetString(suffix)).ToBytes();
        Assert.NotEqual(emergency, smuggled);
        Assert.Equal(12, Decode(smuggled).Count);
        var smuggledLogin = PreChangeInput(Row() with { Login = "alice" + Encoding.Latin1.GetString(suffix) }, key.Id).ToBytes();
        Assert.NotEqual(emergency, smuggledLogin);
        // a list of fields can never be a different list: equal bytes decode to equal item lists (the parse consumes every byte exactly once)
        Assert.Throws<FormatException>(() => Decode([.. plain, 5, 0, 0, 0]));
        Assert.NotEqual(plain, emergency);
        Assert.Equal(plain, emergency[..plain.Length]);                                                               // the only relation: a strict prefix, which a complete parse distinguishes (12 vs 13 items)
    }

    [Fact]
    public void Every_covered_field_including_the_flag_changes_the_tag()
    {
        var keys = Keys(); var key = keys.Active();
        var row = Row(); var tag = row.ComputeTag(keys, key);
        var mutations = new Dictionary<string, UserRow>
        {
            ["id"] = row with { Id = Guid.NewGuid() }, ["login"] = row with { Login = "bob" }, ["password"] = row with { PasswordHash = "x" }, ["state"] = row with { State = 1 },
            ["administrator"] = row with { IsAdministrator = false }, ["mfa"] = row with { MfaState = 1 }, ["revision"] = row with { Revision = 6 }, ["code hash"] = row with { CodeHash = null },
            ["code expiry"] = row with { CodeExpiresAt = null }, ["code consumed"] = row with { CodeConsumedAt = row.CodeExpiresAt }, ["emergency"] = row with { IsEmergency = true },
        };
        foreach (var (name, changed) in mutations) Assert.False(IdentityKeys.Equal(tag, changed.ComputeTag(keys, key)), name);
    }
}
