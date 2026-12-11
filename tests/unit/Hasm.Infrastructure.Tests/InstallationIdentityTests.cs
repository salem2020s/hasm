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
        public IInstallationKeyHandle GetOrCreate() => _h ??= new SoftwareKeyHandle(KeyProtection.File, ECDsa.Create(ECCurve.NamedCurves.nistP256), RandomNumberGenerator.GetBytes(32));
    }

    private sealed class FakeProbe(IFileProbe inner, uint uid) : IFileProbe
    {
        public uint EffectiveUid => uid;
        public FileFacts Stat(string path) => inner.Stat(path);
    }

    private string NewDir() => Path.Combine(_root, Guid.NewGuid().ToString("N"));
    private static LinuxFileKeyStore Store(string dir, string secret = "secret-one-0123456789", IFileProbe? probe = null) => new(dir, [new FixedSource(2, secret)], probe);

    private static ProofRequest Request(IInstallationKeyHandle k, byte[]? nonce = null, string challenge = "c1")
    {
        var spki = k.PublicKeySpki;
        return new ProofRequest("req-1", challenge, nonce ?? new byte[32], "HASM-AAAAA-BBBBB-CCCCC-DDDDD-EEEEE", InstallationProofCodec.DeriveInstallationId(spki), spki, "HASM", "1.0.0", "1");
    }

    private static IInstallationKeyHandle NewKey() => new FakeInMemoryStore().GetOrCreate();

    // ---------- proof of possession ----------
    [Fact]
    public void Proof_verifies_with_right_key_and_is_low_s_64_bytes()
    {
        using var k = NewKey();
        var r = Request(k);
        var sig = InstallationProofSigner.Sign(k, r)!;
        Assert.Equal(64, sig.Length);
        Assert.True(InstallationProofCodec.IsLowS(sig));
        Assert.True(InstallationProofVerifier.Verify(r, sig, new InMemoryChallengeLedger()).Valid);
    }

    [Fact]
    public void Signatures_are_always_low_s_over_many_signs()
    {
        using var k = NewKey();
        for (var i = 0; i < 200; i++)
        {
            var sig = InstallationProofSigner.Sign(k, Request(k, RandomNumberGenerator.GetBytes(32), "c" + i))!;
            Assert.True(InstallationProofCodec.IsLowS(sig));
        }
    }

    [Fact]
    public void High_s_twin_is_refused_even_though_cryptographically_valid()
    {
        using var k = NewKey();
        var r = Request(k);
        var sig = InstallationProofSigner.Sign(k, r)!;
        var high = HighTwin(sig);
        Assert.False(InstallationProofCodec.IsLowS(high));
        using var pub = InstallationProofCodec.ImportP256(k.PublicKeySpki)!;
        Assert.True(pub.VerifyData(InstallationProofCodec.SigningInput(InstallationProofCodec.Canonical(r)!), high, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)); // the twin really is valid
        var ledger = new InMemoryChallengeLedger();
        Assert.Equal("proof_invalid", InstallationProofVerifier.Verify(r, high, ledger).Code);
        Assert.True(InstallationProofVerifier.Verify(r, sig, ledger).Valid);   // the refusal did not burn the challenge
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
        var sig = InstallationProofSigner.Sign(k, Request(k))!;
        Assert.Equal(sig, InstallationProofCodec.NormalizeLowS(HighTwin(sig)));
        Assert.Equal(sig, InstallationProofCodec.NormalizeLowS(sig));
    }

    [Fact]
    public void Every_tampered_field_is_refused()
    {
        using var k = NewKey();
        var r = Request(k);
        var sig = InstallationProofSigner.Sign(k, r)!;
        var mutants = new Dictionary<string, ProofRequest>
        {
            ["requestId"] = r with { RequestId = "req-2" }, ["challengeId"] = r with { ChallengeId = "c2" },
            ["nonce"] = r with { Nonce = Enumerable.Repeat((byte)1, 32).ToArray() }, ["code"] = r with { ActivationCode = "HASM-AAAAA-BBBBB-CCCCC-DDDDD-EEEEF" },
            ["product"] = r with { Product = "HASX" }, ["version"] = r with { BuildVersion = "1.0.1" }, ["major"] = r with { BuildMajor = "2" },
        };
        foreach (var (name, m) in mutants) Assert.False(InstallationProofVerifier.Verify(m, sig, new InMemoryChallengeLedger()).Valid, name);
        // installation id and spki are bound by derivation; a different key's identity with the old signature fails
        using var other = NewKey();
        var swapped = r with { PublicKeySpki = other.PublicKeySpki, InstallationId = InstallationProofCodec.DeriveInstallationId(other.PublicKeySpki) };
        Assert.False(InstallationProofVerifier.Verify(swapped, sig, new InMemoryChallengeLedger()).Valid);
        Assert.False(InstallationProofVerifier.Verify(r with { InstallationId = "HI-" + new string('0', 32) }, sig, new InMemoryChallengeLedger()).Valid);
    }

    [Fact]
    public void Signature_bit_flips_and_wrong_lengths_are_refused()
    {
        using var k = NewKey();
        var r = Request(k);
        var sig = InstallationProofSigner.Sign(k, r)!;
        for (var i = 0; i < 64; i++) { var m = (byte[])sig.Clone(); m[i] ^= 1; Assert.False(InstallationProofVerifier.Verify(r, m, new InMemoryChallengeLedger()).Valid, "bit " + i); }
        Assert.False(InstallationProofVerifier.Verify(r, sig[..63], new InMemoryChallengeLedger()).Valid);
        Assert.False(InstallationProofVerifier.Verify(r, [.. sig, 0], new InMemoryChallengeLedger()).Valid);
    }

    [Fact]
    public void Wrong_key_proof_is_refused()
    {
        using var a = NewKey(); using var b = NewKey();
        var r = Request(a);
        var forged = b.SignLowS(InstallationProofCodec.SigningInput(InstallationProofCodec.Canonical(r)!));
        Assert.False(InstallationProofVerifier.Verify(r, forged, new InMemoryChallengeLedger()).Valid);
        Assert.Null(InstallationProofSigner.Sign(b, r));   // signer refuses a request naming another key
    }

    [Fact]
    public void Domain_separation_signature_without_or_with_other_domain_fails()
    {
        using var k = NewKey();
        var r = Request(k);
        var canonical = InstallationProofCodec.Canonical(r)!;
        Assert.False(InstallationProofVerifier.Verify(r, k.SignLowS(canonical), new InMemoryChallengeLedger()).Valid);
        var other = System.Text.Encoding.ASCII.GetBytes("HASM-LICENSE-v1\0").Concat(canonical).ToArray();
        Assert.False(InstallationProofVerifier.Verify(r, k.SignLowS(other), new InMemoryChallengeLedger()).Valid);
    }

    [Fact]
    public void Replayed_challenge_is_refused()
    {
        using var k = NewKey();
        var r = Request(k);
        var sig = InstallationProofSigner.Sign(k, r)!;
        var ledger = new InMemoryChallengeLedger();
        Assert.True(InstallationProofVerifier.Verify(r, sig, ledger).Valid);
        Assert.Equal("challenge_invalid", InstallationProofVerifier.Verify(r, sig, ledger).Code);
    }

    [Fact]
    public void Wrong_curve_and_noncanonical_spki_are_refused()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var spki384 = p384.ExportSubjectPublicKeyInfo();
        Assert.Null(InstallationProofCodec.ImportP256(spki384));
        using var k = NewKey();
        var spki = k.PublicKeySpki;
        Assert.Null(InstallationProofCodec.ImportP256([.. spki, 0]));
        var r = Request(k) with { PublicKeySpki = spki384, InstallationId = InstallationProofCodec.DeriveInstallationId(spki384) };
        var sig = p384.SignData(InstallationProofCodec.SigningInput(InstallationProofCodec.Canonical(r)!), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        Assert.False(InstallationProofVerifier.Verify(r, sig.Length == 64 ? sig : new byte[64], new InMemoryChallengeLedger()).Valid);
    }

    [Fact]
    public void Malformed_requests_are_refused_and_canonical_is_unambiguous()
    {
        using var k = NewKey();
        var r = Request(k);
        Assert.Null(InstallationProofCodec.Canonical(r with { Nonce = new byte[31] }));
        Assert.Null(InstallationProofCodec.Canonical(r with { RequestId = "" }));
        Assert.Null(InstallationProofCodec.Canonical(r with { Product = new string('a', 513) }));
        Assert.Null(InstallationProofCodec.Canonical(r with { Product = "H\0ASM" }));
        // length prefixes: moving a boundary between adjacent fields changes the bytes
        Assert.NotEqual(InstallationProofCodec.Canonical(r with { Product = "AB", BuildVersion = "C" }), InstallationProofCodec.Canonical(r with { Product = "A", BuildVersion = "BC" }));
        Assert.Null(InstallationProofSigner.Sign(k, r with { Nonce = new byte[5] }));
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
        Assert.Equal(["DeriveSubKey", "Protection", "PublicKeySpki", "SignLowS"], handleMembers);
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
        using var a = Store(dir).GetOrCreate();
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
        Store(dir).GetOrCreate().Dispose();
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
        Store(dir).GetOrCreate().Dispose();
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
        Store(dir).GetOrCreate().Dispose();
        Assert.Equal(0, Link(Path.Combine(dir, "installation-key.hks"), Path.Combine(_root, "alias.hks")));
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir).TryOpen()).Code);
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "link")] private static extern int Link(string a, string b);

    [Fact]
    public void Foreign_owner_is_refused()
    {
        var dir = NewDir();
        Store(dir).GetOrCreate().Dispose();
        var probe = new FakeProbe(new LinuxFileProbe(), new LinuxFileProbe().EffectiveUid + 1);
        Assert.Equal("key_store_permissions", Assert.Throws<KeyStoreException>(() => Store(dir, probe: probe).TryOpen()).Code);
    }

    [Fact]
    public void Corrupted_swapped_or_truncated_file_fails_closed_and_is_never_replaced()
    {
        var dirA = NewDir(); var dirB = NewDir();
        using var ka = Store(dirA).GetOrCreate();
        Store(dirB).GetOrCreate().Dispose();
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
        Store(dir).GetOrCreate().Dispose();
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
            using var h = Store(dir).GetOrCreate();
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
        Assert.False(OperatingSystem.IsWindows() ? false : new RuntimePlatformInfo().IsWindows);
    }

    // ---------- state tracker ----------
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void State_tracker_detects_missing_clock_epoch_and_server_staleness()
    {
        using var k = NewKey();
        var path = Path.Combine(NewDir(), "state");
        var t = new InstallationStateTracker(path, k);
        Assert.Equal(StateVerdict.StateMissing, t.Observe(T0, 5, allowFirstUse: false).Verdict);
        Assert.Equal(StateVerdict.FirstUse, t.Observe(T0, 5, true).Verdict);
        Assert.Equal(StateVerdict.Ok, t.Observe(T0.AddMinutes(1), 5, false).Verdict);
        Assert.Equal(StateVerdict.ClockRegressed, t.Observe(T0.AddMinutes(-10), 5, false).Verdict);
        Assert.Equal(StateVerdict.RestoreEpochRegressed, t.Observe(T0.AddMinutes(2), 4, false).Verdict);
        var (v, s) = t.Observe(T0.AddMinutes(3), 6, false);
        Assert.Equal(StateVerdict.Ok, v);
        Assert.Equal(5, s!.Counter);
        Assert.Equal(StateVerdict.Ok, t.CompareWithServer(5));
        Assert.Equal(StateVerdict.StaleVersusServer, t.CompareWithServer(6));
    }

    [Fact]
    public void State_file_rollback_copy_tamper_and_foreign_file_are_detected()
    {
        using var k = NewKey(); using var other = NewKey();
        var dir = NewDir(); var path = Path.Combine(dir, "state");
        var t = new InstallationStateTracker(path, k);
        t.Observe(T0, 1, true);
        var snapshot = File.ReadAllText(path);
        t.Observe(T0.AddMinutes(1), 1, false);
        File.WriteAllText(path, snapshot);                                  // restored old (validly MACed) state: counter lower than before
        Assert.Equal(StateVerdict.StaleVersusServer, t.CompareWithServer(2));
        var edited = snapshot.Replace("|1|", "|9|");                         // forged counter
        File.WriteAllText(path, edited);
        Assert.Equal(StateVerdict.StateTampered, t.Observe(T0, 1, false).Verdict);
        File.WriteAllText(path, snapshot);
        Assert.Equal(StateVerdict.StateTampered, new InstallationStateTracker(path, other).Observe(T0, 1, false).Verdict);   // MAC key is per installation
        File.WriteAllText(path, "garbage");
        Assert.Equal(StateVerdict.StateTampered, t.Observe(T0, 1, false).Verdict);
        File.Delete(path);
        Assert.Equal(StateVerdict.StateMissing, t.Observe(T0, 1, false).Verdict);
    }

    // ---------- inert ----------
    [Fact]
    public void Nothing_in_production_composition_references_the_identity_types()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var rx = new Regex(@"\b(InstallationProof\w*|ProofRequest|IInstallationKeyHandle|IProtectedKeyStore|ProtectedKeyStoreSelector|LinuxFileKeyStore|WindowsCngKeyStore|SoftwareKeyHandle|InstallationStateTracker|InstallationIdentity|IChallengeLedger|InMemoryChallengeLedger)\b");
        var offenders = Directory.EnumerateFiles(Path.Combine(root!, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Replace('\\', '/').Contains("/Licensing/Identity/") && !f.Contains("/obj/") && !f.Contains("/bin/"))
            .Where(f => rx.IsMatch(File.ReadAllText(f))).ToList();
        Assert.Empty(offenders);
    }
}
