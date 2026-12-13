using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Licensing.Identity;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.2 slice L2 (inert installation identity). Windows adapters are NOT exercised here (NOT VERIFIED on Windows).</summary>
public sealed class InstallationIdentityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hasm-l2-" + Guid.NewGuid().ToString("N"));
    public InstallationIdentityTests() { Directory.CreateDirectory(_root); }
    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private sealed class FixedSource(byte id, string secret) : IWrapSecretSource
    {
        public byte Id => id;
        public byte[]? TryGet() => secret.Length == 0 ? null : System.Text.Encoding.ASCII.GetBytes(secret);
    }

    private sealed class FakeInMemoryStore : IProtectedKeyStore
    {
        private IInstallationKeyHandle? _h;
        public KeyProtection Protection => KeyProtection.File;
        public IInstallationKeyHandle? TryOpen() => _h;
        public KeyCreation GetOrCreate()
        {
            if (_h is not null) return new KeyCreation(_h, false);
            _h = new SoftwareKeyHandle(KeyProtection.File, ECDsa.Create(ECCurve.NamedCurves.nistP256), RandomNumberGenerator.GetBytes(32));
            return new KeyCreation(_h, true);
        }
    }

    private sealed class OverrideProbe(Func<string, FileFacts, FileFacts> f) : IFileProbe
    {
        private readonly LinuxFileProbe _real = new();
        public uint EffectiveUid => _real.EffectiveUid;
        public FileFacts Stat(string path) => f(path, _real.Stat(path));
    }

    private string NewDir() => Path.Combine(_root, Guid.NewGuid().ToString("N"));
    private static LinuxFileKeyStore Store(string dir, string secret = "secret-one-0123456789", IFileProbe? probe = null) => new(dir, [new FixedSource(2, secret)], probe);
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static IInstallationKeyHandle NewKey() => new FakeInMemoryStore().GetOrCreate().Handle;

    private static ActivateProof Activate(IInstallationKeyHandle k, InMemoryChallengeLedger ledger, out IssuedChallenge ch, Func<ActivateProof, IssuedChallenge, ActivateProof>? _ = null)
    {
        var spki = k.PublicKeySpki;
        var id = InstallationProofCodec.DeriveInstallationId(spki);
        ch = ledger.Issue(id, Now);
        return MakeActivate(k, ch);
    }

    private static ActivateProof MakeActivate(IInstallationKeyHandle k, IssuedChallenge ch, string? id = null, string requestId = "req-1", string code = "HASM-AAAAA-BBBBB-CCCCC-DDDDD-EEEEE", string protection = "file", string deployment = "standalone", string product = "HASM", string version = "1.0.0", int major = 1, string ga = "2026-12-01T00:00:00Z")
    {
        var spki = k.PublicKeySpki;
        return new ActivateProof(requestId, code, ch.ChallengeId, InstallationProofCodec.B64(ch.Nonce), spki, id ?? InstallationProofCodec.DeriveInstallationId(spki), protection, deployment, product, version, major, ga);
    }

    // ---------- proof of possession ----------
    [Fact]
    public void Proof_verifies_with_right_key_and_is_low_s_64_bytes()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        var m = Activate(k, ledger, out _);
        var sig = InstallationProofSigner.Sign(k, m)!;
        Assert.Equal(64, sig.Length);
        Assert.True(InstallationProofCodec.IsLowS(sig));
        Assert.True(InstallationProofVerifier.Verify(m, k.PublicKeySpki, sig, ledger, Now).Valid);
    }

    [Fact]
    public void Escaper_sensitive_characters_are_pinned_on_the_client_side()
    {
        // characters the JSON default encoder escapes; the service test pins the identical escaped text (same JavaScriptEncoder.Default set explicitly on both sides)
        var nonce = InstallationProofCodec.B64(new byte[32]);
        var m = new RefreshProof("refresh", "00000000-0000-0000-0000-000000000001", "req-12345678", "c1", nonce, 3, "1+<'\u00E9", 1, "2026-06-01").Canonical()!;
        Assert.Contains("\"buildVersion\":\"1\\u002B\\u003C\\u0027\\u00E9\"", System.Text.Encoding.UTF8.GetString(m));
    }

    [Fact]
    public void Canonical_bytes_match_the_service_contract_field_list_exactly()
    {
        // identical to ProofMessages.Activate / Refresh / Release in Hasm.Licensing.Contracts (feature/4.2-l3a-local): same names, same order, all strings
        var nonce = InstallationProofCodec.B64(new byte[32]);
        var spki = new byte[] { 1, 2, 3 };
        var act = new ActivateProof("r1", "CODE", "c1", nonce, spki, "HI-X", "tpm", "server", "HASM", "1.2.3", 1, "2026-12-01T00:00:00Z");
        Assert.Equal("{\"op\":\"activate\",\"requestId\":\"r1\",\"challengeId\":\"c1\",\"nonce\":\"" + nonce + "\",\"activationCode\":\"CODE\",\"publicKeySpki\":\"AQID\",\"installationId\":\"HI-X\",\"keyProtection\":\"tpm\",\"deployment\":\"server\",\"product\":\"HASM\",\"buildVersion\":\"1.2.3\",\"buildMajor\":\"1\",\"buildMajorGaDate\":\"2026-12-01T00:00:00Z\"}",
            System.Text.Encoding.UTF8.GetString(act.Canonical()!));
        Assert.Equal("{\"op\":\"status\",\"activationId\":\"a1\",\"requestId\":\"r1\",\"challengeId\":\"c1\",\"nonce\":\"" + nonce + "\",\"entitlementSerial\":\"7\",\"buildVersion\":\"1.2.3\",\"buildMajor\":\"1\",\"buildMajorGaDate\":\"2026-12-01T00:00:00Z\"}",
            System.Text.Encoding.UTF8.GetString(new RefreshProof("status", "a1", "r1", "c1", nonce, 7, "1.2.3", 1, "2026-12-01T00:00:00Z").Canonical()!));
        Assert.Equal("{\"op\":\"release\",\"activationId\":\"a1\",\"requestId\":\"r1\",\"challengeId\":\"c1\",\"nonce\":\"" + nonce + "\",\"caseId\":\"K1\"}",
            System.Text.Encoding.UTF8.GetString(new ReleaseProof("a1", "r1", "c1", nonce, "K1").Canonical()!));
        Assert.Equal("invalid", new RefreshProof("delete", "a1", "r1", "c1", nonce, 7, "1.2.3", 1, "x").Operation);
    }

    [Fact]
    public void Signatures_are_always_low_s_over_many_signs()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        for (var i = 0; i < 200; i++) Assert.True(InstallationProofCodec.IsLowS(InstallationProofSigner.Sign(k, Activate(k, ledger, out _))!));
    }

    [Fact]
    public void High_s_twin_is_refused_even_though_cryptographically_valid()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        var m = Activate(k, ledger, out _);
        var sig = InstallationProofSigner.Sign(k, m)!;
        var high = HighTwin(sig);
        Assert.False(InstallationProofCodec.IsLowS(high));
        using var pub = InstallationProofCodec.ImportP256(k.PublicKeySpki)!;
        Assert.True(pub.VerifyData(m.SigningInput()!, high, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)); // the twin really is valid
        Assert.Equal("proof_invalid", InstallationProofVerifier.Verify(m, k.PublicKeySpki, high, ledger, Now).Code);
        Assert.True(InstallationProofVerifier.Verify(m, k.PublicKeySpki, sig, ledger, Now).Valid);   // the refusal did not burn the challenge
    }

    private static byte[] HighTwin(byte[] sig)
    {
        var n = new System.Numerics.BigInteger(Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551"), isUnsigned: true, isBigEndian: true);
        var s = new System.Numerics.BigInteger(sig.AsSpan(32), isUnsigned: true, isBigEndian: true);
        var t = (n - s).ToByteArray(isUnsigned: true, isBigEndian: true);
        var res = (byte[])sig.Clone();
        Array.Clear(res, 32, 32);
        t.CopyTo(res, 64 - t.Length);
        return res;
    }

    [Fact]
    public void NormalizeLowS_maps_high_to_low_and_keeps_low()
    {
        using var k = NewKey();
        var sig = InstallationProofSigner.Sign(k, Activate(k, new InMemoryChallengeLedger(), out _))!;
        Assert.Equal(sig, InstallationProofCodec.NormalizeLowS(HighTwin(sig)));
        Assert.Equal(sig, InstallationProofCodec.NormalizeLowS(sig));
    }

    [Fact]
    public void Every_tampered_activation_field_is_refused()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        var m = Activate(k, ledger, out var ch);
        var sig = InstallationProofSigner.Sign(k, m)!;
        var mutants = new Dictionary<string, ActivateProof>
        {
            ["requestId"] = MakeActivate(k, ch, requestId: "req-2"), ["code"] = MakeActivate(k, ch, code: "HASM-AAAAA-BBBBB-CCCCC-DDDDD-EEEEF"),
            ["keyProtection"] = MakeActivate(k, ch, protection: "tpm"), ["deployment"] = MakeActivate(k, ch, deployment: "server"),
            ["product"] = MakeActivate(k, ch, product: "HASX"), ["version"] = MakeActivate(k, ch, version: "1.0.1"), ["major"] = MakeActivate(k, ch, major: 2),
            ["majorGaDate"] = MakeActivate(k, ch, ga: "2026-12-02T00:00:00Z"),
            ["challengeId"] = new ActivateProof("req-1", "HASM-AAAAA-BBBBB-CCCCC-DDDDD-EEEEE", "other", m.Nonce, k.PublicKeySpki, m.InstallationId, "file", "standalone", "HASM", "1.0.0", 1, "2026-12-01T00:00:00Z"),
            ["nonce"] = new ActivateProof("req-1", "HASM-AAAAA-BBBBB-CCCCC-DDDDD-EEEEE", ch.ChallengeId, InstallationProofCodec.B64(Enumerable.Repeat((byte)1, 32).ToArray()), k.PublicKeySpki, m.InstallationId, "file", "standalone", "HASM", "1.0.0", 1, "2026-12-01T00:00:00Z"),
        };
        foreach (var (name, mm) in mutants) Assert.False(InstallationProofVerifier.Verify(mm, k.PublicKeySpki, sig, new InMemoryChallengeLedger(), Now).Valid, name);
        using var other = NewKey();
        Assert.False(InstallationProofVerifier.Verify(m, other.PublicKeySpki, sig, ledger, Now).Valid);
        Assert.True(InstallationProofVerifier.Verify(m, k.PublicKeySpki, sig, ledger, Now).Valid);
    }

    [Fact]
    public void Operation_tag_prevents_cross_operation_replay()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        var id = InstallationProofCodec.DeriveInstallationId(k.PublicKeySpki);
        var ch = ledger.Issue(id, Now); var nonce = InstallationProofCodec.B64(ch.Nonce);
        var refresh = new RefreshProof("refresh", "a1", "r1", ch.ChallengeId, nonce, 3, "1.0.0", 1, "2026-12-01T00:00:00Z");
        var status = new RefreshProof("status", "a1", "r1", ch.ChallengeId, nonce, 3, "1.0.0", 1, "2026-12-01T00:00:00Z");
        var release = new ReleaseProof("a1", "r1", ch.ChallengeId, nonce, "K1");
        var sig = InstallationProofSigner.Sign(k, refresh)!;
        Assert.False(InstallationProofVerifier.Verify(status, k.PublicKeySpki, sig, ledger, Now).Valid);
        Assert.False(InstallationProofVerifier.Verify(release, k.PublicKeySpki, sig, ledger, Now).Valid);
        Assert.Null(InstallationProofSigner.Sign(k, new RefreshProof("activate", "a1", "r1", ch.ChallengeId, nonce, 3, "1.0.0", 1, "x")));
        Assert.True(InstallationProofVerifier.Verify(refresh, k.PublicKeySpki, sig, ledger, Now).Valid);
    }

    [Fact]
    public void Signature_bit_flips_and_wrong_lengths_are_refused()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        var m = Activate(k, ledger, out _);
        var sig = InstallationProofSigner.Sign(k, m)!;
        for (var i = 0; i < 64; i++) { var x = (byte[])sig.Clone(); x[i] ^= 1; Assert.False(InstallationProofVerifier.Verify(m, k.PublicKeySpki, x, ledger, Now).Valid, "bit " + i); }
        Assert.False(InstallationProofVerifier.Verify(m, k.PublicKeySpki, sig[..63], ledger, Now).Valid);
        Assert.False(InstallationProofVerifier.Verify(m, k.PublicKeySpki, [.. sig, 0], ledger, Now).Valid);
    }

    [Fact]
    public void Wrong_key_proof_is_refused()
    {
        using var a = NewKey(); using var b = NewKey(); var ledger = new InMemoryChallengeLedger();
        var m = Activate(a, ledger, out _);
        Assert.False(InstallationProofVerifier.Verify(m, a.PublicKeySpki, b.SignProof(m), ledger, Now).Valid);
        Assert.Null(InstallationProofSigner.Sign(b, m));   // signer refuses a request naming another key
    }

    [Fact]
    public void Installation_id_not_derived_from_the_key_is_refused_even_when_correctly_signed()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        var spki = k.PublicKeySpki;
        var ch = ledger.Issue("HI-" + new string('0', 32), Now);
        var m = MakeActivate(k, ch, id: "HI-" + new string('0', 32));
        var sig = k.SignProof(m);   // raw handle signs it; only the verifier's recomputation stops it
        Assert.True(InstallationProofCodec.IsLowS(sig));
        Assert.Equal("proof_invalid", InstallationProofVerifier.Verify(m, spki, sig, ledger, Now).Code);
        Assert.Null(InstallationProofSigner.Sign(k, m));
    }

    [Fact]
    public void Domain_separation_signature_without_or_with_other_domain_fails()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        var m = Activate(k, ledger, out _);
        var canonical = m.Canonical()!;
        using var raw = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var m2 = Activate(k, ledger, out _);
        // a key that is not the installation key, signing the right bytes, must fail; and the installation key's signature over the bytes WITHOUT the domain is not obtainable through the handle
        Assert.False(InstallationProofVerifier.Verify(m, k.PublicKeySpki, InstallationProofCodec.NormalizeLowS(raw.SignData(m.SigningInput()!, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)), ledger, Now).Valid);
        var spki = raw.ExportSubjectPublicKeyInfo();
        var idRaw = InstallationProofCodec.DeriveInstallationId(spki);
        var ch = ledger.Issue(idRaw, Now);
        var mr = new ActivateProof("r", "C", ch.ChallengeId, InstallationProofCodec.B64(ch.Nonce), spki, idRaw, "file", "standalone", "HASM", "1", 1, "g");
        byte[] Sign(byte[] input) => InstallationProofCodec.NormalizeLowS(raw.SignData(input, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.True(InstallationProofVerifier.Verify(mr, spki, Sign(mr.SigningInput()!), ledger, Now).Valid);   // control: the right domain verifies
        var ch2 = ledger.Issue(idRaw, Now);
        var mr2 = new ActivateProof("r", "C", ch2.ChallengeId, InstallationProofCodec.B64(ch2.Nonce), spki, idRaw, "file", "standalone", "HASM", "1", 1, "g");
        Assert.False(InstallationProofVerifier.Verify(mr2, spki, Sign(mr2.Canonical()!), ledger, Now).Valid);   // no domain
        Assert.False(InstallationProofVerifier.Verify(mr2, spki, Sign(System.Text.Encoding.ASCII.GetBytes("HASM-LICENSE-v1\0").Concat(mr2.Canonical()!).ToArray()), ledger, Now).Valid);   // other domain
        _ = canonical; _ = m2;
    }

    [Fact]
    public void Challenge_ledger_binds_nonce_installation_expiry_and_single_use()
    {
        using var k = NewKey(); using var other = NewKey();
        var id = InstallationProofCodec.DeriveInstallationId(k.PublicKeySpki);
        var ledger = new InMemoryChallengeLedger();
        var ch = ledger.Issue(id, Now);
        Assert.False(ledger.TryConsume(ch.ChallengeId, new byte[32], id, Now));                                              // wrong nonce
        Assert.False(ledger.TryConsume(ch.ChallengeId, ch.Nonce, InstallationProofCodec.DeriveInstallationId(other.PublicKeySpki), Now));   // issued to another installation
        Assert.False(ledger.TryConsume(ch.ChallengeId, ch.Nonce, id, Now.AddMinutes(5).AddSeconds(1)));                      // expired
        Assert.False(ledger.TryConsume("unknown", ch.Nonce, id, Now));
        Assert.True(ledger.TryConsume(ch.ChallengeId, ch.Nonce, id, Now.AddMinutes(5)));                                      // failures above did not consume it
        Assert.False(ledger.TryConsume(ch.ChallengeId, ch.Nonce, id, Now));                                                   // single use
    }

    [Fact]
    public void Verifier_refuses_challenge_issued_to_other_installation_wrong_nonce_expired_and_replay()
    {
        using var k = NewKey(); using var other = NewKey(); var ledger = new InMemoryChallengeLedger();
        var id = InstallationProofCodec.DeriveInstallationId(k.PublicKeySpki);
        var foreign = ledger.Issue(InstallationProofCodec.DeriveInstallationId(other.PublicKeySpki), Now);
        var mf = MakeActivate(k, foreign);
        Assert.Equal("challenge_invalid", InstallationProofVerifier.Verify(mf, k.PublicKeySpki, InstallationProofSigner.Sign(k, mf)!, ledger, Now).Code);
        var ch = ledger.Issue(id, Now);
        var wrongNonce = new ActivateProof("r", "C", ch.ChallengeId, InstallationProofCodec.B64(new byte[32]), k.PublicKeySpki, id, "file", "standalone", "HASM", "1", 1, "g");
        Assert.Equal("challenge_invalid", InstallationProofVerifier.Verify(wrongNonce, k.PublicKeySpki, InstallationProofSigner.Sign(k, wrongNonce)!, ledger, Now).Code);
        var m = MakeActivate(k, ch); var sig = InstallationProofSigner.Sign(k, m)!;
        Assert.Equal("challenge_invalid", InstallationProofVerifier.Verify(m, k.PublicKeySpki, sig, ledger, Now.AddMinutes(6)).Code);
        Assert.True(InstallationProofVerifier.Verify(m, k.PublicKeySpki, sig, ledger, Now).Valid);
        Assert.Equal("challenge_invalid", InstallationProofVerifier.Verify(m, k.PublicKeySpki, sig, ledger, Now).Code);   // replay
    }

    [Fact]
    public void Wrong_curve_and_noncanonical_spki_are_refused()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var spki384 = p384.ExportSubjectPublicKeyInfo();
        Assert.Null(InstallationProofCodec.ImportP256(spki384));
        using var k = NewKey();
        Assert.Null(InstallationProofCodec.ImportP256([.. k.PublicKeySpki, 0]));
        var ledger = new InMemoryChallengeLedger();
        var id = InstallationProofCodec.DeriveInstallationId(spki384);
        var ch = ledger.Issue(id, Now);
        var m = new ActivateProof("r", "C", ch.ChallengeId, InstallationProofCodec.B64(ch.Nonce), spki384, id, "file", "standalone", "HASM", "1", 1, "g");
        Assert.False(InstallationProofVerifier.Verify(m, spki384, new byte[64], ledger, Now).Valid);
    }

    [Fact]
    public void Malformed_fields_are_refused_including_surrogates_and_c1_controls()
    {
        using var k = NewKey(); var ledger = new InMemoryChallengeLedger();
        Activate(k, ledger, out var ch);
        Assert.NotNull(MakeActivate(k, ch).Canonical());
        Assert.Null(MakeActivate(k, ch, requestId: "").Canonical());
        Assert.Null(MakeActivate(k, ch, product: new string('a', 513)).Canonical());
        Assert.Null(MakeActivate(k, ch, product: "H\0ASM").Canonical());
        Assert.Null(MakeActivate(k, ch, product: "H\u0085ASM").Canonical());      // C1 NEL
        Assert.Null(MakeActivate(k, ch, product: "H\u007fASM").Canonical());
        Assert.Null(MakeActivate(k, ch, product: "H\ud800ASM").Canonical());      // unpaired high surrogate
        Assert.Null(MakeActivate(k, ch, product: "H\udc00ASM").Canonical());      // unpaired low surrogate
        Assert.NotNull(MakeActivate(k, ch, product: "H\ud83d\ude00ASM").Canonical());   // a valid pair is fine
        Assert.Null(new ReleaseProof("a", "r", ch.ChallengeId, "short", "K").Canonical());
        Assert.Null(InstallationProofSigner.Sign(k, MakeActivate(k, ch, deployment: "")));
    }

    [Fact]
    public void Installation_id_is_derived_stable_and_key_specific()
    {
        using var a = NewKey(); using var b = NewKey();
        var ia = InstallationIdentity.From(a);
        Assert.Equal(ia.InstallationId, InstallationIdentity.From(a).InstallationId);
        Assert.NotEqual(ia.InstallationId, InstallationIdentity.From(b).InstallationId);
        Assert.Matches("^HI-[0-9A-F]{32}$", ia.InstallationId);
    }

    // ---------- key never exported ----------
    [Fact]
    public void Public_api_surface_has_no_private_key_export()
    {
        var forbidden = new[] { typeof(ECDsa), typeof(ECParameters), typeof(AsymmetricAlgorithm), typeof(CngKey) };
        var types = typeof(IInstallationKeyHandle).Assembly.GetExportedTypes().Where(t => t.Namespace == "Hasm.Infrastructure.Licensing.Identity");
        foreach (var t in types)
            foreach (var m in t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var ret = m switch { MethodInfo mi => mi.ReturnType, PropertyInfo pi => pi.PropertyType, FieldInfo fi => fi.FieldType, _ => null };
                if (ret is null) continue;
                Assert.DoesNotContain(ret, forbidden);
                Assert.DoesNotMatch("(?i)pkcs8|private|export(?!ed)", m.Name);
            }
        var handleMembers = typeof(IInstallationKeyHandle).GetMembers().Select(m => m.Name).Where(n => !n.StartsWith("get_") && n != "Dispose").Order().ToArray();
        Assert.Equal(["DeriveSubKey", "Protection", "ProtectionDetail", "PublicKeySpki", "SignProof"], handleMembers);
        // no general signing entry point: the only signing member takes the closed ProofMessage type, which cannot be subclassed outside the assembly
        Assert.All(typeof(ProofMessage).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance), c => Assert.False(c.IsPublic || c.IsFamily));
        Assert.Empty(typeof(SoftwareKeyHandle).GetFields(BindingFlags.Public | BindingFlags.Instance));
    }

    [Fact]
    public void Ids_errors_and_results_never_carry_key_material()
    {
        using var k = NewKey();
        var ex = Assert.Throws<KeyStoreException>(() => k.DeriveSubKey(""));
        Assert.Equal("key_store_invalid_purpose", ex.Message);
        Assert.DoesNotContain(Convert.ToHexString(k.PublicKeySpki), ex.ToString());
        Assert.Equal(32, k.DeriveSubKey("a").Length);
        Assert.NotEqual(k.DeriveSubKey("a"), k.DeriveSubKey("b"));
    }

    // ---------- Linux file store ----------
    [Fact]
    public void File_store_creates_0600_encrypted_file_in_0700_dir_and_reopens_same_key()
    {
        var dir = NewDir();
        using var a = Store(dir).GetOrCreate().Handle;
        var path = Path.Combine(dir, "installation-key.hks");
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(dir));
        var bytes = File.ReadAllBytes(path);
        var spki = a.PublicKeySpki;
        Assert.Equal(-1, bytes.AsSpan().IndexOf(spki.AsSpan(spki.Length - 40)));   // public point not visible: the whole blob is encrypted
        using var b = Store(dir).TryOpen()!;
        Assert.Equal(a.PublicKeySpki, b.PublicKeySpki);
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    [Fact]
    public void File_store_try_open_without_key_is_null_and_never_creates()
    {
        var dir = NewDir();
        Assert.Null(Store(dir).TryOpen());
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void Group_or_other_readable_file_or_dir_is_refused()
    {
        var dir = NewDir();
        Store(dir).GetOrCreate().Handle.Dispose();
        var path = Path.Combine(dir, "installation-key.hks");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir).TryOpen()).Code);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir).TryOpen()).Code);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir).GetOrCreate()).Code);
    }

    [Fact]
    public void Symlinked_key_file_and_symlinked_dir_are_refused()
    {
        var dir = NewDir();
        Store(dir).GetOrCreate().Handle.Dispose();
        var path = Path.Combine(dir, "installation-key.hks");
        var real = Path.Combine(_root, "real.hks");
        File.Move(path, real);
        File.CreateSymbolicLink(path, real);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir).TryOpen()).Code);
        var linkDir = NewDir();
        Directory.CreateSymbolicLink(linkDir, dir);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(linkDir).TryOpen()).Code);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(linkDir).GetOrCreate()).Code);
    }

    [Fact]
    public void Hardlinked_key_file_is_refused()
    {
        var dir = NewDir();
        Store(dir).GetOrCreate().Handle.Dispose();
        Assert.Equal(0, Link(Path.Combine(dir, "installation-key.hks"), Path.Combine(_root, "alias.hks")));
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir).TryOpen()).Code);
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "link")] private static extern int Link(string a, string b);

    [Fact]
    public void Foreign_owner_is_refused()
    {
        var dir = NewDir();
        Store(dir).GetOrCreate().Handle.Dispose();
        var all = new OverrideProbe((_, f) => f with { OwnerUid = f.OwnerUid + 1 });
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir, probe: all).TryOpen()).Code);
        // the FILE check on its own (directory looks right): isolates the file-owner check
        var fileOnly = new OverrideProbe((p, f) => p.EndsWith(".hks") ? f with { OwnerUid = f.OwnerUid + 1 } : f);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir, probe: fileOnly).TryOpen()).Code);
    }

    [Fact]
    public void Each_permission_check_is_isolated()
    {
        var dir = NewDir();
        Store(dir).GetOrCreate().Handle.Dispose();
        string Open(IFileProbe p) => Assert.Throws<KeyStoreException>(() => Store(dir, probe: p).TryOpen()).Code;
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p.EndsWith(".hks") ? f with { IsSymlink = true } : f)));                 // file symlink only
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p == dir ? f with { IsSymlink = true } : f)));                          // directory symlink only
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p == dir ? f with { Mode = f.Mode | UnixFileMode.GroupRead } : f)));                         // directory group bit only
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p == dir ? f with { Mode = f.Mode | UnixFileMode.OtherExecute } : f)));                     // directory other bit only
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p == dir ? f with { OwnerUid = f.OwnerUid + 1 } : f)));                                     // directory owner only
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p.EndsWith(".hks") ? f with { Mode = f.Mode | UnixFileMode.GroupWrite } : f)));             // file group bit only
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p.EndsWith(".hks") ? f with { LinkCount = 2 } : f)));                                       // file link count only
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p.EndsWith(".hks") ? f with { Mode = f.Mode | UnixFileMode.SetUser } : f)));                // file setuid only
        // every parent component is checked too
        var parent = Path.GetDirectoryName(dir)!;
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p == parent ? f with { Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupWrite } : f)));   // group-writable parent
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p == parent ? f with { IsSymlink = true, IsDirectory = false, OwnerUid = 1000 } : f)));  // attacker-owned symlink parent
        Assert.Equal("key_store_permissions", Open(new OverrideProbe((p, f) => p == parent ? f with { OwnerUid = f.OwnerUid + 1 } : f)));                                         // parent owned by another user
    }

    [Fact]
    public void Parent_directory_group_writable_on_disk_is_refused()
    {
        var parent = NewDir(); Directory.CreateDirectory(parent);
        File.SetUnixFileMode(parent, (UnixFileMode)0x1FF);   // 0777 without sticky
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(Path.Combine(parent, "k")).GetOrCreate()).Code);
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Store(Path.Combine(parent, "k")).GetOrCreate().Handle.Dispose();
    }

    [Fact]
    public void Corrupted_swapped_or_truncated_file_fails_closed_and_is_never_replaced()
    {
        var dirA = NewDir(); var dirB = NewDir();
        using var ka = Store(dirA).GetOrCreate().Handle;
        Store(dirB).GetOrCreate().Handle.Dispose();
        var pa = Path.Combine(dirA, "installation-key.hks");
        var original = File.ReadAllBytes(pa);
        for (var i = 0; i < original.Length; i += 7)
        {
            var m = (byte[])original.Clone(); m[i] ^= 0x40;
            File.WriteAllBytes(pa, m);
            Assert.Throws<KeyStoreException>(() => Store(dirA).TryOpen());
            Assert.Throws<KeyStoreException>(() => Store(dirA).GetOrCreate());   // no silent re-creation
        }
        File.WriteAllBytes(pa, original[..20]);
        Assert.Throws<KeyStoreException>(() => Store(dirA).TryOpen());
        // another key file under a different wrap secret (swap from another machine) does not open
        File.WriteAllBytes(pa, File.ReadAllBytes(Path.Combine(dirB, "installation-key.hks")));
        using var swapped = Store(dirA).TryOpen()!;                       // same secret: opens, but it is a DIFFERENT identity
        Assert.NotEqual(ka.PublicKeySpki, swapped.PublicKeySpki);
        Assert.Equal("key_store_corrupt", Assert.Throws<KeyStoreException>(() => Store(dirA, "another-machine-secret-xyz").TryOpen()).Code);
    }

    [Fact]
    public void Unavailable_wrap_source_refuses_open_and_create()
    {
        var dir = NewDir();
        Store(dir).GetOrCreate().Handle.Dispose();
        Assert.Equal("key_store_wrap_source_unavailable", Assert.Throws<KeyStoreException>(() => Store(dir, "").TryOpen()).Code);
        Assert.Equal("key_store_no_wrap_source", Assert.Throws<KeyStoreException>(() => Store(NewDir(), "").GetOrCreate()).Code);
    }

    [Fact]
    public void Mounted_secret_source_refuses_loose_permissions_and_symlinks()
    {
        var f = Path.Combine(_root, "secret"); File.WriteAllText(f, "0123456789abcdef0123");
        File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Assert.NotNull(new MountedSecretWrapSource(f).TryGet());
        File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        Assert.Null(new MountedSecretWrapSource(f).TryGet());
        File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var l = Path.Combine(_root, "link"); File.CreateSymbolicLink(l, f);
        Assert.Null(new MountedSecretWrapSource(l).TryGet());
        Assert.Null(new MountedSecretWrapSource(Path.Combine(_root, "none")).TryGet());
        Assert.Null(new SystemdCredentialWrapSource(null).TryGet());
    }

    [Fact]
    public void First_run_generation_is_exactly_one_key_under_concurrency()
    {
        var dir = NewDir();
        var results = new byte[16][];
        Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
        {
            using var h = Store(dir).GetOrCreate().Handle;
            results[i] = h.PublicKeySpki;
        });
        Assert.All(results, r => Assert.Equal(results[0], r));
        Assert.Single(Directory.GetFiles(dir, "*.hks"));
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    // ---------- selection with a fake OS ----------
    private sealed class FakeOs(bool win, bool lin) : IPlatformInfo
    {
        public bool IsWindows => win; public bool IsLinux => lin; public bool WindowsTpmAvailable => false;
    }

    [Fact]
    public void Selector_picks_adapter_by_platform_and_refuses_unknown()
    {
        var w = new FakeInMemoryStore(); var l = new FakeInMemoryStore();
        Assert.Same(w, ProtectedKeyStoreSelector.Select(new FakeOs(true, false), () => w, () => l));
        Assert.Same(l, ProtectedKeyStoreSelector.Select(new FakeOs(false, true), () => w, () => l));
        Assert.Equal("key_store_unsupported_platform", Assert.Throws<KeyStoreException>(() => ProtectedKeyStoreSelector.Select(new FakeOs(false, false), () => w, () => l)).Code);
        Assert.Equal(OperatingSystem.IsWindows(), new RuntimePlatformInfo().IsWindows);
    }

    // ---------- weak wrap source, atomic publication, bootstrap ----------
    [Fact]
    public void Machine_id_only_wrap_source_is_refused_unless_explicitly_allowed_and_is_reported()
    {
        var mid = Path.Combine(_root, "machine-id"); File.WriteAllText(mid, "0123456789abcdef0123456789abcdef");
        var dir = NewDir();
        Assert.Equal("key_store_weak_wrap_source", Assert.Throws<KeyStoreException>(() => new LinuxFileKeyStore(dir, [new SystemdCredentialWrapSource(null), new MachineIdWrapSource(mid)]).GetOrCreate()).Code);
        Assert.False(File.Exists(Path.Combine(dir, "installation-key.hks")));
        var allowed = new LinuxFileKeyStore(dir, [new SystemdCredentialWrapSource(null), new MachineIdWrapSource(mid)], allowMachineIdSource: true);
        using var h = allowed.GetOrCreate().Handle;
        Assert.Equal("file:machine-id", h.ProtectionDetail);
        Assert.Equal("key_store_weak_wrap_source", Assert.Throws<KeyStoreException>(() => new LinuxFileKeyStore(dir, [new MachineIdWrapSource(mid)]).TryOpen()).Code);   // strict policy also refuses to open
        var strong = NewDir();
        var secret = Path.Combine(_root, "wrap"); File.WriteAllText(secret, "0123456789abcdef0123456789"); File.SetUnixFileMode(secret, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        using var s = new LinuxFileKeyStore(strong, [new MountedSecretWrapSource(secret), new MachineIdWrapSource(mid)]).GetOrCreate().Handle;
        Assert.Equal("file:mounted-secret", s.ProtectionDetail);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Publication_is_kernel_atomic_without_the_lock_exactly_one_key_and_never_overwritten(bool renameNoReplace)
    {
        for (var round = 0; round < 8; round++)
        {
            var dir = NewDir();
            var results = new KeyCreation[16];
            Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
            {
                for (var attempt = 0; ; attempt++)
                {
                    try { results[i] = new LinuxFileKeyStore(dir, [new FixedSource(2, "secret-one-0123456789")], useRenameNoReplace: renameNoReplace) { SkipCreationLockForTests = true }.GetOrCreate(); return; }
                    catch (KeyStoreException e) when (!renameNoReplace && e.Code == "key_store_permissions" && attempt < 200) { Thread.Sleep(1); }   // link() fallback: transient link count 2 between link and unlink, refused fail-closed
                }
            });
            var winner = Store(dir).TryOpen()!;
            Assert.All(results, r => Assert.Equal(winner.PublicKeySpki, r.Handle.PublicKeySpki));   // everybody ended with the single published key
            Assert.Equal(1, results.Count(r => r.Created));
            Assert.Single(Directory.GetFiles(dir, "*.hks"));
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        }
    }

    [Fact]
    public void Existing_key_file_is_never_overwritten_by_creation()
    {
        var dir = NewDir();
        using var first = Store(dir).GetOrCreate().Handle;
        var path = Path.Combine(dir, "installation-key.hks");
        var before = File.ReadAllBytes(path);
        // a second store whose TryOpen sees nothing wrong must not publish; force the publication path by hiding the file from TryOpen only once is not possible, so assert via the race above and the content here
        for (var i = 0; i < 5; i++) Assert.False(Store(dir).GetOrCreate().Created);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Created_flag_and_bootstrap_never_allow_first_use_for_an_existing_key()
    {
        var dir = NewDir(); var state = Path.Combine(NewDir(), "state");
        var r1 = InstallationBootstrap.OpenOrCreate(Store(dir), state, T0, 3);
        Assert.True(r1.KeyCreated); Assert.Equal(StateVerdict.FirstUse, r1.Verdict); r1.Key.Dispose();
        var r2 = InstallationBootstrap.OpenOrCreate(Store(dir), state, T0.AddMinutes(1), 3);
        Assert.False(r2.KeyCreated); Assert.Equal(StateVerdict.Ok, r2.Verdict); r2.Key.Dispose();
        File.Delete(state);                                                    // attacker deletes the state file to reset the high-waters
        var r3 = InstallationBootstrap.OpenOrCreate(Store(dir), state, T0.AddMinutes(-60), 0);
        Assert.False(r3.KeyCreated); Assert.Equal(StateVerdict.StateMissing, r3.Verdict);
        Assert.False(File.Exists(state));                                      // and no state was fabricated
        r3.Key.Dispose();
        // existing key with a state file that never existed
        var dir2 = NewDir(); Store(dir2).GetOrCreate().Handle.Dispose();
        var r4 = InstallationBootstrap.OpenOrCreate(Store(dir2), Path.Combine(NewDir(), "state"), T0, 1);
        Assert.Equal(StateVerdict.StateMissing, r4.Verdict);
        r4.Key.Dispose();
    }

    // ---------- state tracker ----------
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void State_tracker_detects_missing_clock_epoch_and_server_staleness()
    {
        using var k = NewKey();
        var path = Path.Combine(NewDir(), "state");
        var t = new InstallationStateTracker(path, k);
        Assert.Equal(StateVerdict.StateMissing, t.Observe(T0, 5).Verdict);
        Assert.Equal(StateVerdict.FirstUse, t.InitializeFirstUse(T0, 5).Verdict);
        Assert.Equal(StateVerdict.StateTampered, t.InitializeFirstUse(T0, 5).Verdict);   // cannot re-initialise over a valid state
        Assert.Equal(StateVerdict.Ok, t.Observe(T0.AddMinutes(1), 5).Verdict);
        Assert.Equal(StateVerdict.ClockRegressed, t.Observe(T0.AddMinutes(-10), 5).Verdict);
        Assert.Equal(StateVerdict.RestoreEpochRegressed, t.Observe(T0.AddMinutes(2), 4).Verdict);
        var (v, s) = t.Observe(T0.AddMinutes(3), 6);
        Assert.Equal(StateVerdict.Ok, v);
        Assert.Equal(5, s!.Counter);
        Assert.Equal(StateVerdict.Ok, t.CompareWithServer(5));
        Assert.Equal(StateVerdict.StaleVersusServer, t.CompareWithServer(6));
    }

    [Fact]
    public void State_counter_is_serialised_across_independent_tracker_instances()
    {
        using var k = NewKey();
        var path = Path.Combine(NewDir(), "state");
        new InstallationStateTracker(path, k).InitializeFirstUse(T0, 1);
        Parallel.For(0, 32, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => new InstallationStateTracker(path, k).Observe(T0.AddSeconds(i), 1));   // separate instances: only the file lock serialises them
        Assert.Equal(34, new InstallationStateTracker(path, k).Observe(T0.AddMinutes(2), 1).State!.Counter);
    }

    [Fact]
    public void State_file_rollback_copy_tamper_and_foreign_file_are_detected()
    {
        using var k = NewKey(); using var other = NewKey();
        var dir = NewDir(); var path = Path.Combine(dir, "state");
        var t = new InstallationStateTracker(path, k);
        t.InitializeFirstUse(T0, 1);
        var snapshot = File.ReadAllText(path);
        t.Observe(T0.AddMinutes(1), 1);
        File.WriteAllText(path, snapshot);                                  // restored old (validly MACed) state: counter lower than before
        Assert.Equal(StateVerdict.StaleVersusServer, t.CompareWithServer(2));
        var edited = snapshot.Replace("|1|", "|9|");                         // forged counter
        File.WriteAllText(path, edited);
        Assert.Equal(StateVerdict.StateTampered, t.Observe(T0, 1).Verdict);
        File.WriteAllText(path, snapshot);
        Assert.Equal(StateVerdict.StateTampered, new InstallationStateTracker(path, other).Observe(T0, 1).Verdict);   // MAC key is per installation
        File.WriteAllText(path, "garbage");
        Assert.Equal(StateVerdict.StateTampered, t.Observe(T0, 1).Verdict);
        File.Delete(path);
        Assert.Equal(StateVerdict.StateMissing, t.Observe(T0, 1).Verdict);
    }

    // ---------- inert ----------
    private static string SrcRoot()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        return Path.Combine(root!, "src");
    }

    private static IEnumerable<string> ProductionFiles() =>
        // src/licensing is the separate central licensing service (own deployable, never references Hasm.Infrastructure: pinned by its own test); its identically named wire types are not application composition
        Directory.EnumerateFiles(SrcRoot(), "*.cs", SearchOption.AllDirectories).Where(f => { var n = f.Replace('\\', '/'); return !n.Contains("/obj/") && !n.Contains("/bin/") && !n.Contains("/src/licensing/"); });

    private static bool InIdentityFolder(string f) => f.Replace('\\', '/').Contains("/Licensing/Identity/");

    // DI registration or hosting inside the identity folder itself
    private static readonly Regex Registration = new(@"IServiceCollection|ServiceDescriptor|\bAdd(Keyed)?(Singleton|Scoped|Transient)\b|\bTryAdd\w*|AddHostedService|IHostedService|BackgroundService|Microsoft\.Extensions\.(DependencyInjection|Hosting)", RegexOptions.Compiled);
    // any mention of the namespace, a namespace alias or the parent-relative form from outside the folder
    private static readonly Regex Namespace = new(@"Licensing\.Identity\b|\bnamespace\s+Hasm\.Infrastructure\.Licensing\b[\s\S]*\bIdentity\s*\.\s*[A-Z]", RegexOptions.Compiled);

    [Fact]
    public void Nothing_in_production_composition_references_the_identity_namespace_or_types()
    {
        var names = typeof(IInstallationKeyHandle).Assembly.GetTypes().Where(t => t.Namespace == "Hasm.Infrastructure.Licensing.Identity" && !t.IsNested && !t.Name.StartsWith('<')).Select(t => t.Name.Split('`')[0]).Distinct().ToList();
        var typeRx = new Regex(@"\b(" + string.Join("|", names.Select(Regex.Escape)) + @")\b");
        var outside = ProductionFiles().Where(f => !InIdentityFolder(f)).Where(f => { var t = File.ReadAllText(f); return Namespace.IsMatch(t) || typeRx.IsMatch(t); }).ToList();
        Assert.Empty(outside);
        var inside = ProductionFiles().Where(InIdentityFolder).Where(f => Registration.IsMatch(File.ReadAllText(f))).ToList();
        Assert.Empty(inside);
    }

    [Fact]
    public void Wiring_scan_catches_the_reviewers_mutations()
    {
        Assert.Matches(Registration, "services.AddSingleton<IProtectedKeyStore>(_ => new LinuxFileKeyStore(d, s));");
        Assert.Matches(Registration, "public static void Add(IServiceCollection s) { }");
        Assert.Matches(Namespace, "using KS = Hasm.Infrastructure.Licensing.Identity;");
        Assert.Matches(Namespace, "namespace Hasm.Infrastructure.Licensing;\nclass X { Identity.MachineIdWrapSource m; }");
        Assert.DoesNotMatch(Namespace, "namespace Hasm.Infrastructure.Licensing;\nclass X { }");
    }

    [Fact]
    public void No_type_outside_the_identity_namespace_exposes_or_holds_identity_types()
    {
        var asm = typeof(IInstallationKeyHandle).Assembly;
        const string ns = "Hasm.Infrastructure.Licensing.Identity";
        bool Identity(Type? t) { while (t is not null && (t.IsArray || t.IsByRef || t.IsPointer)) t = t.GetElementType(); return t is not null && (t.Namespace == ns || (t.IsGenericType && t.GetGenericArguments().Any(Identity))); }
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var t in asm.GetTypes().Where(t => t.Namespace != ns && !(t.DeclaringType?.Namespace == ns)))
        {
            Assert.DoesNotContain(t.GetFields(flags), f => Identity(f.FieldType));
            Assert.DoesNotContain(t.GetProperties(flags), p => Identity(p.PropertyType));
            Assert.DoesNotContain(t.GetMethods(flags).Concat<MethodBase>(t.GetConstructors(flags)), m => m.GetParameters().Any(p => Identity(p.ParameterType)) || (m is MethodInfo mi && Identity(mi.ReturnType)));
        }
    }

    [Fact]
    public void State_lock_file_that_is_a_symlink_or_foreign_is_refused_with_a_typed_code()
    {
        using var k = NewKey();
        var dir = NewDir(); Directory.CreateDirectory(dir);
        var statePath = Path.Combine(dir, "state.hst");
        var tracker = new InstallationStateTracker(statePath, k);
        File.CreateSymbolicLink(statePath + ".lock", Path.Combine(dir, "elsewhere"));
        Assert.Equal("state_lock_permissions", Assert.Throws<KeyStoreException>(() => tracker.CompareWithServer(1)).Message);
        File.Delete(statePath + ".lock");
        var foreign = new InstallationStateTracker(statePath, k, new OverrideProbe((p, f) => p.EndsWith(".lock") ? f with { Exists = true, IsRegular = true, IsSymlink = false, OwnerUid = f.OwnerUid + 1 } : f));
        Assert.Equal("state_lock_permissions", Assert.Throws<KeyStoreException>(() => foreign.CompareWithServer(1)).Message);
    }

    [Fact]
    public void A_libc_without_renameat2_falls_back_to_link_and_still_publishes_exactly_one_key()
    {
        var dir = NewDir();
        var store = new LinuxFileKeyStore(dir, [new FixedSource(2, "secret-one-0123456789")], null, false, useRenameNoReplace: false);
        Assert.True(store.GetOrCreate().Created);
        Assert.False(store.GetOrCreate().Created);
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }
}

