using System.Numerics;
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
        // D-569 key-alias rule: the whole key set is now refused earlier (still a refusal, stricter than the former signer-level code)
        Assert.Equal("allowlist_invalid", SignedAllowList.Verify(Make(_comp, "alias", SignedAllowList.EncodePayload("lic-old", 1, [H1])), "lic-old", alias).Code);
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
        foreach (var body in new[] { "HSAL1\nkey=lic-old\nserial=5\n", "HSAL1\nkey=lic-old", "HSAL1\nkey=lic-old\nserial=5\n\n" + H1, "HSAL1\nkey=lic-old\nserial=05\n" + H1, "HSAL1\nkey=lic-old\nserial=5\n" + H2 + "\n" + H1, "HSAL1\nkey=lic-old\nserial=5\n" + H1 + "\n" + H1,
                                     "HSAL1\nkey=lic-old\nserial=5\n" + new string('A', 64), "HSAL1\nkey=lic-old\nserial=5\n" + new string('a', 63), "HSAL1\r\nkey=lic-old\nserial=5\n" + H1, "HSAL1\nkey=lic-old\nserial=-1\n" + H1 })
            Assert.False(SignedAllowList.Verify(Make(_signer, "al-1", System.Text.Encoding.UTF8.GetBytes(body)), "lic-old", Keys).Valid, body);
    }

    [Fact]
    public void Duplicate_key_ids_and_an_oversized_file_fail_closed()
    {
        IReadOnlyList<EntitlementPublicKey> dup = [.. Keys, new("al-1", _signer.ExportSubjectPublicKeyInfo())];
        Assert.Equal("allowlist_invalid", SignedAllowList.Verify(Good(), "lic-old", dup).Code);
        IReadOnlyList<EntitlementPublicKey> alias = [.. Keys, new("al-alias", _signer.ExportSubjectPublicKeyInfo())]; // same public key under another id
        Assert.Equal("allowlist_invalid", SignedAllowList.Verify(Good(), "lic-old", alias).Code);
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

    private static readonly BigInteger P256Order = BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber);
    private static byte[] HighS(byte[] lowS) { var s = new BigInteger(lowS.AsSpan(32), isUnsigned: true, isBigEndian: true); var hs = (P256Order - s).ToByteArray(isUnsigned: true, isBigEndian: true); var o = new byte[64]; lowS.AsSpan(0, 32).CopyTo(o); hs.CopyTo(o, 64 - hs.Length); return o; }

    [Fact]
    public void Domain_separation_an_entitlement_domain_signature_or_a_raw_signature_never_verifies_an_allow_list()
    {
        var payload = SignedAllowList.EncodePayload("lic-old", 5, [H1]);
        foreach (var input in new[] { EntitlementCodec.SigningInput(payload), payload })
        {
            byte[] sig; do sig = _signer.SignData(input, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); while (!EntitlementCodec.IsLowS(sig));
            var v = SignedAllowList.Verify(SignedAllowList.Assemble(payload, "al-1", sig), "lic-old", Keys);
            Assert.False(v.Valid); Assert.Equal("allowlist_signature_invalid", v.Code);
        }
        // and the reverse: an allow-list signature does not verify as an entitlement signature input
        byte[] good; do good = _signer.SignData(SignedAllowList.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); while (!EntitlementCodec.IsLowS(good));
        Assert.False(_signer.VerifyData(EntitlementCodec.SigningInput(payload), good, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [Fact]
    public void A_mathematically_valid_high_S_signature_is_refused()
    {
        var payload = SignedAllowList.EncodePayload("lic-old", 5, [H1]);
        byte[] low; do low = _signer.SignData(SignedAllowList.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); while (!EntitlementCodec.IsLowS(low));
        var high = HighS(low);
        Assert.False(EntitlementCodec.IsLowS(high));
        Assert.True(_signer.VerifyData(SignedAllowList.SigningInput(payload), high, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)); // the vector is genuinely valid ECDSA
        Assert.True(SignedAllowList.Verify(SignedAllowList.Assemble(payload, "al-1", low), "lic-old", Keys).Valid);
        Assert.Equal("allowlist_signature_invalid", SignedAllowList.Verify(SignedAllowList.Assemble(payload, "al-1", high), "lic-old", Keys).Code);
    }

    [Fact]
    public void A_non_P256_signer_is_refused()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        IReadOnlyList<EntitlementPublicKey> keys = [new("lic-old", _comp.ExportSubjectPublicKeyInfo(), true), new("al-384", p384.ExportSubjectPublicKeyInfo())];
        var payload = SignedAllowList.EncodePayload("lic-old", 5, [H1]);
        byte[] sig; do sig = p384.SignData(SignedAllowList.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation).AsSpan(0, 64).ToArray(); while (!EntitlementCodec.IsLowS(sig)); // 64 bytes shaped like P-256 and low-S, so only the curve check can refuse it
        var v = SignedAllowList.Verify(SignedAllowList.Assemble(payload, "al-384", sig), "lic-old", keys);
        Assert.False(v.Valid); Assert.Equal("allowlist_invalid", v.Code);
    }

    // Golden vector (committed constants, producer-independent): freezes the domain string, the grammar and the base64url framing.
    private const string GvCompromisedSpki = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE1Folm2u5FNwXx/ciI5yn/POe7dyBxP+UE0+ZTnyKl9tuJQOZwL8bmdKVd2lJ4MCmNJuvuxCxtb3Rx11Yaq7Img==";
    private const string GvSignerSpki = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMhUhTLjhpoyua/F7zbgJw/osW5tgyNxEGp5L6Hz4ABEXzPaDWaS5YxhljIu2SmlGEpJsKaBWKBYg5mF1eVdq7Q==";
    private const string GvFile = "HSAL1.SFNBTDEKa2V5PWxpYy1vbGQKc2VyaWFsPTcKMDAxMTIyMzM0NDU1NjY3Nzg4OTlhYWJiY2NkZGVlZmYwMDExMjIzMzQ0NTU2Njc3ODg5OWFhYmJjY2RkZWVmZgoxMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTExMTEx.al-1:-v0xYxiOijli1liT_mo25bvJWcSuf6AfhwjfGojVUcUC0kHZ8_eWpY8dWxpAx-IQm2uAjtxI7Z1VEnwtdDtyLQ";

    [Fact]
    public void Golden_vector_verifies_and_the_frozen_payload_text_is_exact()
    {
        IReadOnlyList<EntitlementPublicKey> keys = [new("lic-old", Convert.FromBase64String(GvCompromisedSpki), true), new("al-1", Convert.FromBase64String(GvSignerSpki))];
        var v = SignedAllowList.Verify(GvFile, "lic-old", keys);
        Assert.True(v.Valid, v.Code); Assert.Equal(7, v.Serial);
        Assert.Equal(["00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff", new string('1', 64)], v.PayloadHashes.OrderBy(x => x, StringComparer.Ordinal));
        EntitlementCodec.TryBase64UrlDecode(GvFile.Split('.')[1], out var pl);
        Assert.Equal("HSAL1\nkey=lic-old\nserial=7\n00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff\n" + new string('1', 64), System.Text.Encoding.UTF8.GetString(pl));
        Assert.Equal("3ff9522ce4bdeb2ab883dd1861c3fc0f0ed253c62742e03b2b63440828f3fbaa", Convert.ToHexString(SHA256.HashData(pl)).ToLowerInvariant());
        Assert.Equal(pl, SignedAllowList.EncodePayload("lic-old", 7, [new string('1', 64), "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff"]));
        Assert.False(SignedAllowList.Verify(GvFile.Replace("al-1:-", "al-1:_"), "lic-old", keys).Valid); // a changed signature byte
    }

    [Fact]
    public void An_empty_list_is_valid_so_a_newer_list_can_admit_nothing()
    {
        var v = SignedAllowList.Verify(Make(_signer, "al-1", SignedAllowList.EncodePayload("lic-old", 9, [])), "lic-old", Keys, minSerial: 5);
        Assert.True(v.Valid); Assert.Empty(v.PayloadHashes); Assert.Equal(9, v.Serial);
        Assert.Equal("allowlist_downgraded", SignedAllowList.Verify(Make(_signer, "al-1", SignedAllowList.EncodePayload("lic-old", 4, [])), "lic-old", Keys, minSerial: 5).Code);
    }

    [Fact]
    public void The_entry_limit_is_reachable_and_exact_and_the_file_limit_does_not_pre_empt_it()
    {
        string[] Many(int n) => Enumerable.Range(0, n).Select(i => i.ToString("x64")).ToArray();
        Assert.True(SignedAllowList.Verify(Make(_signer, "al-1", SignedAllowList.EncodePayload("lic-old", 1, Many(SignedAllowList.MaxEntries))), "lic-old", Keys).Valid);
        var over = Make(_signer, "al-1", System.Text.Encoding.UTF8.GetBytes("HSAL1\nkey=lic-old\nserial=1\n" + string.Join('\n', Many(SignedAllowList.MaxEntries + 1))));
        Assert.Equal("allowlist_malformed", SignedAllowList.Verify(over, "lic-old", Keys).Code);
        Assert.Throws<ArgumentException>(() => SignedAllowList.EncodePayload("lic-old", 1, Many(SignedAllowList.MaxEntries + 1)));
    }

    [Fact]
    public void A_wrong_header_is_malformed_and_a_wrong_key_is_wrong_key()
    {
        Assert.Equal("allowlist_malformed", SignedAllowList.Verify(Make(_signer, "al-1", System.Text.Encoding.UTF8.GetBytes("XXXXX\nkey=lic-old\nserial=1\n" + H1)), "lic-old", Keys).Code);
        Assert.Equal("allowlist_malformed", SignedAllowList.Verify(Make(_signer, "al-1", System.Text.Encoding.UTF8.GetBytes("HSAL1\nserial=1")), "lic-old", Keys).Code);
    }

    [Fact]
    public void EncodePayload_validates_its_inputs()
    {
        Assert.Throws<ArgumentException>(() => SignedAllowList.EncodePayload("bad\nid", 1, [H1]));
        Assert.Throws<ArgumentException>(() => SignedAllowList.EncodePayload("lic-old", -1, [H1]));
        Assert.Throws<ArgumentException>(() => SignedAllowList.EncodePayload("lic-old", 1, [H1, H1]));
        Assert.Throws<ArgumentException>(() => SignedAllowList.EncodePayload("lic-old", 1, [new string('A', 64)]));
        Assert.Throws<ArgumentNullException>(() => SignedAllowList.EncodePayload("lic-old", 1, null!));
    }
}
