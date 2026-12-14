using System.Security.Cryptography;
using Hasm.Infrastructure.Licensing;

namespace Hasm.Infrastructure.Tests;

/// <summary>D-569 L4 (inert): the signed payload-hash allow-list of a compromised entitlement key. Keys are generated in the test.</summary>
public class SignedAllowListTests
{
    private static readonly string H1 = new('a', 64), H2 = new('b', 64);
    private readonly ECDsa _comp = ECDsa.Create(ECCurve.NamedCurves.nistP256), _signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private IReadOnlyList<EntitlementPublicKey> Keys => [new("lic-old", _comp.ExportSubjectPublicKeyInfo(), Compromised: true), new("al-1", _signer.ExportSubjectPublicKeyInfo())];

    private static string Make(ECDsa k, string signerId, byte[] payload) { while (true) { var s = k.SignData(SignedAllowList.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (EntitlementCodec.IsLowS(s)) return SignedAllowList.Assemble(payload, signerId, s); } }
    private string Good(long serial = 5, params string[] h) => Make(_signer, "al-1", SignedAllowList.EncodePayload("lic-old", serial, h.Length == 0 ? [H1, H2] : h));

    [Fact]
    public void A_genuine_list_is_accepted_and_feeds_the_entitlement_verifier_contract()
    {
        var v = SignedAllowList.Verify(Good(), "lic-old", Keys);
        Assert.True(v.Valid); Assert.Equal(5, v.Serial); Assert.Equal(2, v.PayloadHashes.Count); Assert.Contains(H1, v.PayloadHashes);
    }

    [Fact]
    public void A_list_signed_by_the_compromised_key_itself_is_refused()
    {
        var f = Make(_comp, "lic-old", SignedAllowList.EncodePayload("lic-old", 5, [H1]));
        var v = SignedAllowList.Verify(f, "lic-old", Keys);
        Assert.False(v.Valid); Assert.Equal("allowlist_signer_untrusted", v.Code); Assert.Empty(v.PayloadHashes);
    }

    [Fact]
    public void A_signer_that_is_itself_marked_compromised_or_same_material_under_another_id_is_refused()
    {
        IReadOnlyList<EntitlementPublicKey> bothBad = [new("lic-old", _comp.ExportSubjectPublicKeyInfo(), true), new("al-1", _signer.ExportSubjectPublicKeyInfo(), true)];
        Assert.Equal("allowlist_signer_untrusted", SignedAllowList.Verify(Good(), "lic-old", bothBad).Code);
        IReadOnlyList<EntitlementPublicKey> alias = [new("lic-old", _comp.ExportSubjectPublicKeyInfo(), true), new("alias", _comp.ExportSubjectPublicKeyInfo())];
        Assert.Equal("allowlist_signer_untrusted", SignedAllowList.Verify(Make(_comp, "alias", SignedAllowList.EncodePayload("lic-old", 1, [H1])), "lic-old", alias).Code);
    }

    [Fact]
    public void A_reserved_purpose_signer_unknown_signer_or_unmarked_target_is_refused()
    {
        var fp = EntitlementCodec.PublicKeyFingerprint(_signer);
        Assert.Equal("allowlist_signer_untrusted", SignedAllowList.Verify(Good(), "lic-old", Keys, 0, [fp]).Code);
        Assert.Equal("allowlist_unknown_signer", SignedAllowList.Verify(Make(_signer, "nope", SignedAllowList.EncodePayload("lic-old", 5, [H1])), "lic-old", Keys).Code);
        IReadOnlyList<EntitlementPublicKey> unmarked = [new("lic-old", _comp.ExportSubjectPublicKeyInfo()), new("al-1", _signer.ExportSubjectPublicKeyInfo())];
        Assert.Equal("allowlist_key_not_compromised", SignedAllowList.Verify(Good(), "lic-old", unmarked).Code);
        Assert.Equal("allowlist_key_not_compromised", SignedAllowList.Verify(Good(), "other", Keys).Code);
    }

    [Fact]
    public void A_list_bound_to_another_key_a_rollback_and_a_tampered_payload_are_refused()
    {
        Assert.Equal("allowlist_wrong_key", SignedAllowList.Verify(Make(_signer, "al-1", SignedAllowList.EncodePayload("lic-other", 5, [H1])), "lic-old", Keys).Code);
        Assert.Equal("allowlist_downgraded", SignedAllowList.Verify(Good(serial: 4), "lic-old", Keys, minSerial: 5).Code);
        Assert.True(SignedAllowList.Verify(Good(serial: 5), "lic-old", Keys, minSerial: 5).Valid);
        var g = Good(); var tampered = g.Replace(g.Split('.')[1], EntitlementCodec.Base64UrlEncode(SignedAllowList.EncodePayload("lic-old", 5, [H1, new string('c', 64)])));
        Assert.Equal("allowlist_signature_invalid", SignedAllowList.Verify(tampered, "lic-old", Keys).Code);
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("HSAL2.x.y:z")] [InlineData("HSAL1.only")] [InlineData("HSAL1.a.b.c")] [InlineData("HSAL1.AA.al-1:AA")]
    public void Malformed_files_fail_closed_with_an_empty_set(string? file)
    {
        var v = SignedAllowList.Verify(file, "lic-old", Keys);
        Assert.False(v.Valid); Assert.Empty(v.PayloadHashes);
    }

    [Fact]
    public void Authenticated_but_non_canonical_payloads_are_refused()
    {
        foreach (var body in new[] { "HSAL1\nkey=lic-old\nserial=5", "HSAL1\nkey=lic-old\nserial=05\n" + H1, "HSAL1\nkey=lic-old\nserial=5\n" + H2 + "\n" + H1, "HSAL1\nkey=lic-old\nserial=5\n" + H1 + "\n" + H1,
                                     "HSAL1\nkey=lic-old\nserial=5\n" + new string('A', 64), "HSAL1\nkey=lic-old\nserial=5\n" + new string('a', 63), "HSAL1\r\nkey=lic-old\nserial=5\n" + H1, "HSAL1\nkey=lic-old\nserial=-1\n" + H1 })
            Assert.False(SignedAllowList.Verify(Make(_signer, "al-1", System.Text.Encoding.UTF8.GetBytes(body)), "lic-old", Keys).Valid, body);
    }

    [Fact]
    public void Duplicate_key_ids_and_an_oversized_file_fail_closed()
    {
        IReadOnlyList<EntitlementPublicKey> dup = [.. Keys, new("al-1", _signer.ExportSubjectPublicKeyInfo())];
        Assert.Equal("allowlist_invalid", SignedAllowList.Verify(Good(), "lic-old", dup).Code);
        Assert.Equal("allowlist_malformed", SignedAllowList.Verify("HSAL1." + new string('A', SignedAllowList.MaxFileLength), "lic-old", Keys).Code);
    }

    [Fact]
    public void Only_a_signed_list_admits_a_compromised_key_payload_end_to_end()
    {
        var payload = EntitlementCodec.Encode(new("HASM", "lic-aaaa-bbbb", "act-11111111-2222", 20, "perpetual", "standalone", "inst-4444-4444-4444", new string('a', 64), "standard", "", 5, "concurrent", 3, "none", 1,
            new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 6, 1, 0, 0, 0, TimeSpan.Zero), null, null, null, null, null, new DateTimeOffset(2025, 11, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2025, 11, 1, 0, 0, 0, TimeSpan.Zero)));
        var s = _comp.SignData(EntitlementCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        while (!EntitlementCodec.IsLowS(s)) s = _comp.SignData(EntitlementCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var file = EntitlementCodec.Assemble(payload, "lic-old", s);
        var exp = new EntitlementExpectation("HASM", "standard", "standalone", "inst-4444-4444-4444", new string('a', 64), "act-11111111-2222", 0, null);
        var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var ok = SignedAllowList.Verify(Make(_signer, "al-1", SignedAllowList.EncodePayload("lic-old", 1, [hash])), "lic-old", Keys);
        Assert.True(EntitlementVerifier.Verify(file, exp, Keys, now, ok.PayloadHashes.ToHashSet()).Valid);
        var forged = SignedAllowList.Verify(Make(_comp, "lic-old", SignedAllowList.EncodePayload("lic-old", 1, [hash])), "lic-old", Keys);
        Assert.Equal("license_key_revoked", EntitlementVerifier.Verify(file, exp, Keys, now, forged.PayloadHashes.ToHashSet()).Code);
    }
}
