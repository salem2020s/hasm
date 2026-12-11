using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Core;
using Hasm.Licensing.Service.Signing;

namespace Hasm.Licensing.Service.Tests;

public class CryptoAndCodeTests
{
    private static readonly byte[] Pepper = RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void Codes_are_unique_well_formed_and_roundtrip_normalisation()
    {
        var seen = new HashSet<string>();
        for (var i = 0; i < 2000; i++)
        {
            var c = Codes.Generate();
            Assert.Matches("^HASM(-[0-9A-HJKMNP-TV-Z]{4}){7}$", c);
            Assert.True(seen.Add(c));
            Assert.NotNull(Codes.Normalize(c));
            Assert.Equal(Codes.Normalize(c), Codes.Normalize(c.ToLowerInvariant().Replace("-", " ")));
        }
    }

    [Fact]
    public void Codes_reject_typos_wrong_length_and_garbage()
    {
        var c = Codes.Generate();
        // a 10-bit check detects all but ~1/1024 of single-character typos: allow at most 2 undetected of 27 positions (probability of failing by chance below 3e-6)
        var undetected = 0;
        for (var pos = 5; pos < c.Length; pos++)
        {
            if (c[pos] == '-') continue;
            var alt = c.ToCharArray(); alt[pos] = alt[pos] == '2' ? '3' : '2';
            if (Codes.Normalize(new string(alt)) is not null) undetected++;
        }
        Assert.True(undetected <= 2, $"undetected typos: {undetected}");
        Assert.Null(Codes.Normalize(null)); Assert.Null(Codes.Normalize("")); Assert.Null(Codes.Normalize("HASM-1234")); Assert.Null(Codes.Normalize(new string('A', 100)));
        Assert.Null(Codes.Normalize("XXXX" + c[4..]));
    }

    [Fact]
    public void Code_hash_is_keyed_deterministic_and_pepper_dependent()
    {
        var n = Codes.Normalize(Codes.Generate())!;
        Assert.Equal(Codes.Hash(Pepper, n), Codes.Hash(Pepper, n));
        Assert.NotEqual(Codes.Hash(Pepper, n), Codes.Hash(RandomNumberGenerator.GetBytes(32), n));
        Assert.Equal(32, Codes.Hash(Pepper, n).Length);
        Assert.Throws<InvalidOperationException>(() => new StaticPepperProvider(new byte[8]));
    }

    private static EntitlementPayload Payload(string model = "perpetual") => model == "perpetual"
        ? new("2", "HASM", Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), "1", "perpetual", "standalone", "inst-12345678", new string('a', 64), "standard", "a,b", "3", "named", "5", "none", "1", "2028-01-01T00:00:00Z", "2029-01-01T00:00:00Z", "", "", "", "", "", "2027-03-01T10:00:00Z", "2027-03-01T10:00:00Z")
        : new("2", "HASM", Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), "1", "subscription", "standalone", "inst-12345678", new string('a', 64), "standard", "a", "1", "concurrent", "2", "none", "0", "", "", "2028-03-01T00:00:00Z", "30", "30", "60", "30", "2027-03-01T10:00:00Z", "2027-03-01T10:00:00Z");

    private static (string Line, StaticKeySet Keys, ECDsa Key) Issue(EntitlementPayload p, string keyId = "k1", KeyState st = KeyState.Active, string domain = SigningDomains.Entitlement, bool highS = false)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var bytes = p.ToCanonicalBytes();
        var sig = P256.NormalizeLowS(key.SignData(Canon.Message(domain, bytes), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        if (highS) sig = ToHighS(sig);
        return (Envelopes.Encode(Envelopes.EntitlementPrefix, bytes, keyId, sig), new StaticKeySet([new TrustedKey(keyId, key.ExportSubjectPublicKeyInfo(), st)]), key);
    }

    private static (string Line, int Dummy, int Dummy2) IssueWith(ECDsa key, EntitlementPayload p)
    {
        var bytes = p.ToCanonicalBytes();
        var sig = P256.NormalizeLowS(key.SignData(Canon.Message(SigningDomains.Entitlement, bytes), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        return (Envelopes.Encode(Envelopes.EntitlementPrefix, bytes, "k1", sig), 0, 0);
    }

    private static byte[] ToHighS(byte[] sig)
    {
        var n = BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber);
        var s = new BigInteger(sig.AsSpan(32), true, true);
        var hs = n - s; var b = hs.ToByteArray(true, true); var r = (byte[])sig.Clone(); Array.Clear(r, 32, 32); b.CopyTo(r, 64 - b.Length); return r;
    }

    [Theory]
    [InlineData("perpetual")]
    [InlineData("subscription")]
    public void Valid_entitlement_verifies(string model)
    {
        var (line, keys, _) = Issue(Payload(model));
        var r = EntitlementVerifier.Verify(line, keys);
        Assert.True(r.Ok, r.Error);
        Assert.Equal(model, r.Payload!.Model);
    }

    [Fact]
    public void Tampering_any_single_field_breaks_the_signature()
    {
        var p = Payload();
        var (line, keys, _) = Issue(p);
        Envelopes.TryDecode(Envelopes.EntitlementPrefix, line, out var payload, out var keyId, out var sig);
        var vals = p.Values();
        for (var i = 0; i < vals.Length; i++)
        {
            var changed = (string[])vals.Clone(); changed[i] = changed[i] + "x";
            var forged = Canon.Build(EntitlementPayload.FieldNames.Select((n, k) => (n, changed[k])).ToArray());
            var l = Envelopes.Encode(Envelopes.EntitlementPrefix, forged, keyId, sig);
            // a text field changes the signed bytes (signature); a typed field that no longer parses strictly is refused earlier as malformed
            Assert.Contains(EntitlementVerifier.Verify(l, keys).Error, new[] { "license_signature_invalid", "license_malformed" });
            if (EntitlementPayload.FieldNames[i] is "licenceId" or "activationId" or "installationId" or "installationKey" or "edition" or "features" or "model" or "deployment" or "product")
                Assert.Equal("license_signature_invalid", EntitlementVerifier.Verify(l, keys).Error);
        }
    }

    [Fact]
    public void Wrong_key_wrong_domain_high_s_and_malformed_are_refused()
    {
        var p = Payload();
        var (line, keys, _) = Issue(p);
        var other = new StaticKeySet([new TrustedKey("k1", ECDsa.Create(ECCurve.NamedCurves.nistP256).ExportSubjectPublicKeyInfo(), KeyState.Active)]);
        Assert.Equal("license_signature_invalid", EntitlementVerifier.Verify(line, other).Error);
        var (statusDomain, k2, _) = Issue(p, domain: SigningDomains.Status);
        Assert.Equal("license_signature_invalid", EntitlementVerifier.Verify(statusDomain, k2).Error);
        var (hi, k3, _) = Issue(p, highS: true);
        Assert.Equal("license_signature_invalid", EntitlementVerifier.Verify(hi, k3).Error);
        Assert.Equal("license_unknown_key", EntitlementVerifier.Verify(line.Replace(".k1:", ".zz:"), keys).Error);
        Assert.Equal("license_malformed", EntitlementVerifier.Verify("HLIC2.!!!.k1:AAAA", keys).Error);
        Assert.Equal("license_malformed", EntitlementVerifier.Verify("HLIC1." + line[6..], keys).Error);
        Assert.Equal("license_malformed", EntitlementVerifier.Verify(line + new string('A', 9000), keys).Error);   // oversize
        Assert.Equal("license_malformed", EntitlementVerifier.Verify("", keys).Error);
    }

    [Fact]
    public void Inconsistent_payloads_are_refused_even_when_correctly_signed()
    {
        // perpetual carrying subscription fields, subscription with bad permanentMajor, unknown enum values, serial 0
        // payloads that are correctly SIGNED but break a rule: the verifier (same order and codes as the application-side verifier) still refuses them
        foreach (var (bad, code) in new (EntitlementPayload, string)[]
        {
            (Payload() with { PaidThrough = "2028-03-01T00:00:00Z" }, "license_malformed"),
            (Payload() with { PermanentMajor = "0" }, "license_malformed"),
            (Payload() with { PermanentMajor = "100" }, "license_malformed"),
            (Payload() with { Model = "lifetime" }, "license_malformed"),
            (Payload() with { SeatMode = "floating" }, "license_malformed"),
            (Payload() with { Deployment = "cloud" }, "license_wrong_deployment"),
            (Payload() with { Serial = "0" }, "license_malformed"),
            (Payload() with { Serial = "01" }, "license_malformed"),
            (Payload() with { Seats = "100001" }, "license_malformed"),
            (Payload() with { Features = "b,a" }, "license_malformed"),
            (Payload() with { Format = "1" }, "license_malformed"),
            (Payload() with { Product = "hasm" }, "license_wrong_product"),
            (Payload("subscription") with { PermanentMajor = "2" }, "license_malformed"),
            (Payload("subscription") with { OfflineGraceDays = "" }, "license_malformed"),
            (Payload("subscription") with { VerifyIntervalDays = "0" }, "license_malformed"),
            (Payload("subscription") with { UpdatesUntil = "2028-01-01T00:00:00Z" }, "license_malformed"),
            (Payload("subscription") with { PaidThrough = "2027-03-01T10:00:00Z" }, "license_window_invalid"),
        })
        {
            var (line, keys, _) = Issue(bad);
            Assert.Equal(code, EntitlementVerifier.Verify(line, keys).Error);
        }
    }

    [Fact]
    public void Base64url_decoding_is_strict()
    {
        var b = RandomNumberGenerator.GetBytes(64);
        var enc = Canon.B64(b);
        Assert.Equal(b, Canon.TryFromB64(enc));
        const string Alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
        Assert.Null(Canon.TryFromB64(enc[..^1] + Alpha[Alpha.IndexOf(enc[^1]) ^ 1]));   // same bytes in a lenient decoder, non-zero trailing bits
        Assert.Null(Canon.TryFromB64(enc + "=")); Assert.Null(Canon.TryFromB64(enc[..^1])); Assert.Null(Canon.TryFromB64("ab+/")); Assert.Null(Canon.TryFromB64(" " + enc)); Assert.Null(Canon.TryFromB64(""));
    }

    [Fact]
    public void Non_canonical_payload_is_refused()
    {
        var p = Payload();
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pretty = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(p.ToCanonicalBytes()).Replace(",", ", "));
        var sig = P256.NormalizeLowS(key.SignData(Canon.Message(SigningDomains.Entitlement, pretty), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        var keys = new StaticKeySet([new TrustedKey("k1", key.ExportSubjectPublicKeyInfo(), KeyState.Active)]);
        Assert.Equal("license_malformed", EntitlementVerifier.Verify(Envelopes.Encode(Envelopes.EntitlementPrefix, pretty, "k1", sig), keys).Error);
    }

    [Fact]
    public void Compromised_key_is_accepted_only_through_the_allow_list_and_retired_keys_stay_valid()
    {
        var p = Payload();
        var (line, keys, key) = Issue(p, st: KeyState.Compromised);
        Assert.Equal("license_key_revoked", EntitlementVerifier.Verify(line, keys).Error);
        var hash = EntitlementVerifier.PayloadHash(p.ToCanonicalBytes());
        Assert.True(EntitlementVerifier.Verify(line, keys, h => h == hash).Ok);
        Assert.Equal("license_key_revoked", EntitlementVerifier.Verify(line, keys, h => false).Error);
        // FORGED-FILE PROBE: the attacker holds the compromised key and signs a file for an allow-listed (activation, serial) pair with their own installation key and maximal rights
        var forged = p with { InstallationKey = new string('b', 64), InstallationId = "inst-attacker-1", Seats = "100000", PermanentMajor = "99" };
        var (forgedLine, _, _) = IssueWith(key, forged);
        Assert.Equal("license_key_revoked", EntitlementVerifier.Verify(forgedLine, keys, h => h == hash).Error);
        var retired = new StaticKeySet([new TrustedKey("k1", key.ExportSubjectPublicKeyInfo(), KeyState.Retired)]);
        Assert.True(EntitlementVerifier.Verify(line, retired).Ok);
    }

    [Fact]
    public void Low_s_normalisation_makes_every_signature_acceptable()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        for (var i = 0; i < 50; i++)
        {
            var msg = RandomNumberGenerator.GetBytes(40);
            var sig = key.SignData(msg, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            var low = P256.NormalizeLowS(sig);
            Assert.True(P256.IsLowS(low));
            Assert.True(P256.Verify(key.ExportSubjectPublicKeyInfo(), msg, low));
            Assert.False(P256.Verify(key.ExportSubjectPublicKeyInfo(), msg, ToHighS(low)));
        }
    }

    [Fact]
    public void Non_p256_or_garbage_public_keys_are_rejected()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Assert.Null(P256.TryImportSpki(p384.ExportSubjectPublicKeyInfo()));
        Assert.Null(P256.TryImportSpki(new byte[100]));
        Assert.Null(P256.TryImportSpki([1, 2, 3]));
    }

    [Fact]
    public async Task Test_signer_generates_ephemeral_keys_and_key_vault_adapter_is_an_inert_stub()
    {
        using var a = new LocalTestSigner("t1"); using var b = new LocalTestSigner("t1");
        Assert.NotEqual(a.PublicKeySpki, b.PublicKeySpki);
        var stub = new KeyVaultSignerStub("kv1", a.PublicKeySpki);
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.SignAsync([1], default));
        // the service assembly pulls in no Azure SDK and no HASM domain code
        var refs = typeof(ActivationService).Assembly.GetReferencedAssemblies().Select(n => n.Name!).ToList();
        Assert.DoesNotContain(refs, n => n.StartsWith("Azure", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Hasm.Infrastructure", StringComparison.Ordinal) || n.StartsWith("Hasm.Api", StringComparison.Ordinal));
    }

    [Fact]
    public void Wire_dtos_carry_no_customer_business_data_and_are_pinned()
    {
        var pinned = new Dictionary<string, string[]>
        {
            ["ChallengeRequest"] = ["InstallationId"],
            ["ChallengeResponse"] = ["ChallengeId", "Nonce", "ExpiresAt"],
            ["InstallationInfo"] = ["PublicKeySpki", "InstallationId", "KeyProtection", "Deployment"],
            ["BuildInfo"] = ["Version", "Major", "MajorGaDate"],
            ["ActivationRequest"] = ["RequestId", "ActivationCode", "ChallengeId", "Installation", "Product", "Build", "Proof"],
            ["ActivationResponse"] = ["ActivationId", "LicenceId", "Entitlement", "StatusToken", "ServerTime"],
            ["RefreshRequest"] = ["RequestId", "ChallengeId", "EntitlementSerial", "Build", "Proof"],
            ["StatusResponse"] = ["StatusToken"],
            ["ReleaseRequest"] = ["RequestId", "ChallengeId", "CaseId", "Proof"],
            ["ReleaseResponse"] = ["ReleaseReceipt"],
            ["KeyInfoDto"] = ["KeyId", "State", "PublicKeySpki"],
            ["KeysResponse"] = ["Keys"],
            ["ErrorResponse"] = ["Code"],
        };
        var types = typeof(ActivationRequest).Assembly.GetTypes().Where(t => t.Namespace == "Hasm.Licensing.Contracts" && t.IsSealed && t.Name != "ErrorCodes" && t.GetProperties().Length > 0
            && (t.Name.EndsWith("Request") || t.Name.EndsWith("Response") || t.Name.EndsWith("Info") || t.Name.EndsWith("Dto"))).ToList();
        Assert.Equal(pinned.Keys.OrderBy(x => x), types.Select(t => t.Name).OrderBy(x => x));
        foreach (var t in types)
            Assert.Equal(pinned[t.Name], t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.Name != "EqualityContract").Select(p => p.Name).ToArray());
        // and the signed payloads
        var forbidden = new[] { "name", "mail", "company", "user", "invoice", "journal", "account", "host", "count", "usage", "ip" };
        foreach (var n in EntitlementPayload.FieldNames.Concat(StatusPayload.FieldNames).Concat(ReleaseReceiptPayload.FieldNames))
            Assert.DoesNotContain(forbidden, f => n.Contains(f, StringComparison.OrdinalIgnoreCase) && n is not ("maxCompanies" or "installationId"));
    }

    [Fact]
    public void Schema_loader_is_contiguous_and_forward_only()
    {
        var m = ServiceSchema.Load();
        Assert.NotEmpty(m);
        Assert.Equal(Enumerable.Range(1, m.Count), m.Select(x => x.Number));
        Assert.DoesNotContain(m, x => System.Text.RegularExpressions.Regex.IsMatch(x.Sql, @"(?im)^\s*DROP\s"));
    }
}
