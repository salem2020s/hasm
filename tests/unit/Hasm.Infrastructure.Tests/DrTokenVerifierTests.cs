using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Approvals;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.1 S7 (inert, migration-free): DR token verifier with keys generated in the test (never real custody keys).</summary>
public class DrTokenVerifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Install = "11111111-1111-1111-1111-111111111111";
    private static readonly Guid Target = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed class Clock(DateTimeOffset t) : TimeProvider { public DateTimeOffset T = t; public override DateTimeOffset GetUtcNow() => T; }
    private sealed class Registry(DrKeySet s) : IDrKeyRegistry { public Task<DrKeySet> GetAsync(CancellationToken ct) => Task.FromResult(s); }
    private sealed class Audit : IDrTokenAuditSink { public List<(string, string?, string?, string[])> Events = []; public void Record(string c, string? o, string? n, IReadOnlyList<string> k) => Events.Add((c, o, n, k.ToArray())); }
    private sealed class ThrowingRegistry : IDrKeyRegistry { public Task<DrKeySet> GetAsync(CancellationToken ct) => throw new InvalidOperationException("secret-key-material"); }

    private sealed class Fixture
    {
        public ECDsa[] Keys = [ECDsa.Create(ECCurve.NamedCurves.nistP256), ECDsa.Create(ECCurve.NamedCurves.nistP256), ECDsa.Create(ECCurve.NamedCurves.nistP256)];
        public Clock Clock = new(Now);
        public InMemoryDrNonceStore Nonces = new();
        public Audit Audit = new();
        public DrKeySet Set;
        public DrTokenVerifier Verifier;
        public Fixture(DateTimeOffset? restore = null, IReadOnlyList<DrPublicKey>? keys = null)
        {
            Set = new DrKeySet(Install, restore ?? Now.AddDays(-30), keys ?? Keys.Select((k, i) => new DrPublicKey("k" + (i + 1), k.ExportSubjectPublicKeyInfo())).ToList());
            Verifier = new DrTokenVerifier(new Registry(Set), Nonces, Clock, Audit);
        }
        public static DrTokenPayload Payload(string? nonce = null, string op = "mfa.dr.reset", string? install = null, string? target = null, DateTimeOffset? issued = null, TimeSpan? nbOff = null, TimeSpan? life = null, string reason = "lost authenticator")
        {
            var i = issued ?? Now.AddMinutes(-5);
            return new(op, install ?? Install, target ?? Target.ToString("D"), i, i + (nbOff ?? TimeSpan.Zero), i + (life ?? TimeSpan.FromHours(1)), nonce ?? DrTokenCodec.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)), reason);
        }
        public static byte[] Sign(ECDsa k, byte[] payload)
        {
            while (true) { var s = k.SignData(DrTokenCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (DrTokenCodec.IsLowS(s)) return s; }
        }
        public string Token(DrTokenPayload p, params int[] signers) { var b = DrTokenCodec.Encode(p); return DrTokenCodec.Assemble(b, signers.Select(i => ("k" + (i + 1), Sign(Keys[i], b)))); }
        public Task<DrTokenVerdict> Verify(string t, string op = "mfa.dr.reset", Guid? target = null) => Verifier.VerifyAsync(t, new DrTokenExpectation(op, target ?? Target, null), default);
    }

    [Fact]
    public async Task Two_distinct_keys_are_accepted_and_audited_without_a_session()
    {
        var f = new Fixture(); var p = Fixture.Payload();
        var v = await f.Verify(f.Token(p, 0, 2));
        Assert.True(v.Accepted); Assert.Equal(new[] { "k1", "k3" }, v.SignerKeyIds);
        Assert.Equal(("dr_token_accepted", "mfa.dr.reset", p.Nonce), (f.Audit.Events[^1].Item1, f.Audit.Events[^1].Item2, f.Audit.Events[^1].Item3));
        Assert.DoesNotContain(typeof(DrTokenVerdict).GetProperties(), x => x.Name.Contains("Session", StringComparison.OrdinalIgnoreCase));
    }

    [Fact] public async Task One_signature_is_below_threshold() => Assert.Equal("dr_token_threshold_not_met", (await new Fixture().Let(f => f.Verify(f.Token(Fixture.Payload(), 0)))).Code);

    [Fact]
    public async Task Same_key_twice_or_same_public_key_under_two_ids_counts_once()
    {
        var f = new Fixture(); var p = Fixture.Payload(); var b = DrTokenCodec.Encode(p);
        var dup = DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(f.Keys[0], b)), ("k1", Fixture.Sign(f.Keys[0], b))]);
        Assert.Equal("dr_token_duplicate_signer", (await f.Verify(dup)).Code);
        var spki = f.Keys[0].ExportSubjectPublicKeyInfo();
        var g = new Fixture(keys: [new("a", spki), new("b", spki), new("c", f.Keys[1].ExportSubjectPublicKeyInfo())]);
        var t = DrTokenCodec.Assemble(b, [("a", Fixture.Sign(f.Keys[0], b)), ("b", Fixture.Sign(f.Keys[0], b))]);
        Assert.Equal("dr_token_duplicate_signer", (await g.Verify(t)).Code);
    }

    [Fact]
    public async Task Replay_is_refused_and_a_refused_token_does_not_burn_the_nonce()
    {
        var f = new Fixture(); var p = Fixture.Payload();
        Assert.Equal("dr_token_wrong_target", (await f.Verify(f.Token(p, 0, 1), target: Guid.NewGuid())).Code);
        Assert.True((await f.Verify(f.Token(p, 0, 1))).Accepted);
        Assert.Equal("dr_token_replayed", (await f.Verify(f.Token(p, 1, 2))).Code);
    }

    [Fact]
    public async Task Expired_not_yet_valid_and_clock_skew()
    {
        var f = new Fixture();
        Assert.Equal("dr_token_expired", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddHours(-3), life: TimeSpan.FromHours(1)), 0, 1))).Code);
        Assert.Equal("dr_token_expired", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddHours(-2), life: TimeSpan.FromHours(2)), 0, 1))).Code); // now == expiresAt
        Assert.Equal("dr_token_not_yet_valid", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddMinutes(-1), nbOff: TimeSpan.FromMinutes(10)), 0, 1))).Code);
        Assert.True((await f.Verify(f.Token(Fixture.Payload(issued: Now.AddSeconds(-10), nbOff: TimeSpan.FromSeconds(50)), 0, 1))).Accepted); // inside 60 s skew
        Assert.Equal("dr_token_not_yet_valid", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddSeconds(61)), 0, 1))).Code);
    }

    [Fact]
    public async Task Lifetime_over_24h_and_inverted_windows_are_refused()
    {
        var f = new Fixture();
        Assert.Equal("dr_token_window_invalid", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddHours(-1), life: TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1)), 0, 1))).Code);
        Assert.Equal("dr_token_window_invalid", (await f.Verify(f.Token(Fixture.Payload(life: TimeSpan.Zero), 0, 1))).Code);
        Assert.Equal("dr_token_window_invalid", (await f.Verify(f.Token(Fixture.Payload(nbOff: TimeSpan.FromMinutes(-1)), 0, 1))).Code);
    }

    [Fact]
    public async Task Wrong_operation_target_installation_and_disallowed_operation_are_refused()
    {
        var f = new Fixture();
        Assert.Equal("dr_token_wrong_operation", (await f.Verify(f.Token(Fixture.Payload(op: "emergency.activate"), 0, 1))).Code);
        Assert.Equal("dr_token_wrong_target", (await f.Verify(f.Token(Fixture.Payload(target: Guid.NewGuid().ToString("D")), 0, 1))).Code);
        Assert.Equal("dr_token_wrong_installation", (await f.Verify(f.Token(Fixture.Payload(install: Guid.NewGuid().ToString("D")), 0, 1))).Code);
        Assert.Equal("dr_token_operation_not_allowed", (await f.Verify(f.Token(Fixture.Payload(op: "run.as.admin"), 0, 1), "run.as.admin")).Code);
    }

    [Fact]
    public async Task Token_issued_before_the_restore_epoch_is_refused()
    {
        var f = new Fixture(restore: Now.AddMinutes(-4));
        Assert.Equal("dr_token_before_restore_epoch", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddMinutes(-5)), 0, 1))).Code);
        Assert.True((await f.Verify(f.Token(Fixture.Payload(issued: Now.AddMinutes(-3)), 0, 1))).Accepted);
    }

    [Fact]
    public async Task Key_change_without_target_binds_to_the_installation_id()
    {
        var f = new Fixture(); var p = Fixture.Payload(op: "dr.keys.change", target: Install);
        Assert.True((await f.Verifier.VerifyAsync(f.Token(p, 1, 2), new DrTokenExpectation("dr.keys.change", null, null), default)).Accepted);
    }

    [Fact]
    public async Task Forged_signature_unknown_key_and_wrong_key_are_refused()
    {
        var f = new Fixture(); var p = Fixture.Payload(); var b = DrTokenCodec.Encode(p);
        var rogue = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Equal("dr_token_signature_invalid", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(rogue, b))]))).Code);
        Assert.Equal("dr_token_unknown_key", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(f.Keys[0], b)), ("k9", Fixture.Sign(rogue, b))]))).Code);
        Assert.Equal("dr_token_signature_invalid", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", new byte[64]), ("k2", new byte[64])]))).Code);
        // one valid + one forged is NOT accepted even though a valid quorum could be formed from the others
        Assert.Equal("dr_token_signature_invalid", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(f.Keys[1], b)), ("k3", Fixture.Sign(rogue, b))]))).Code);
    }

    [Fact]
    public async Task Signature_does_not_verify_without_the_domain_prefix_or_over_a_different_hash()
    {
        var f = new Fixture(); var b = DrTokenCodec.Encode(Fixture.Payload());
        var raw = f.Keys.Select(k => k.SignData(b, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)).ToArray();
        Assert.NotEqual("dr_token_accepted", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", raw[0]), ("k2", raw[1])]))).Code);
        var sha384 = f.Keys.Select(k => k.SignData(DrTokenCodec.SigningInput(b), HashAlgorithmName.SHA384, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)).ToArray();
        Assert.NotEqual("dr_token_accepted", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", sha384[0]), ("k2", sha384[1])]))).Code);
    }

    [Fact]
    public async Task High_S_malleated_signature_is_refused()
    {
        var f = new Fixture(); var p = Fixture.Payload(); var b = DrTokenCodec.Encode(p);
        var good = Fixture.Sign(f.Keys[0], b);
        var n = new System.Numerics.BigInteger(Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551"), true, true);
        var s = new System.Numerics.BigInteger(good.AsSpan(32), true, true);
        var twin = (n - s).ToByteArray(true, true); var mal = (byte[])good.Clone(); Array.Clear(mal, 32, 32); twin.CopyTo(mal, 64 - twin.Length);
        // the twin is mathematically valid ECDSA, proving the low-S rule is what stops it
        Assert.True(f.Keys[0].VerifyData(DrTokenCodec.SigningInput(b), mal, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.False(DrTokenCodec.IsLowS(mal));
        Assert.Equal("dr_token_signature_invalid", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", mal), ("k2", Fixture.Sign(f.Keys[1], b))]))).Code);
    }

    [Fact]
    public async Task Der_encoded_signature_is_refused_by_the_fixed_length_rule()
    {
        var f = new Fixture(); var b = DrTokenCodec.Encode(Fixture.Payload());
        var der = f.Keys[0].SignData(DrTokenCodec.SigningInput(b), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.Equal("dr_token_malformed", (await f.Verify(DrTokenCodec.Assemble(b, [("k1", der), ("k2", Fixture.Sign(f.Keys[1], b))]))).Code);
    }

    [Fact]
    public async Task Wrong_curve_and_garbage_registered_keys_are_refused()
    {
        var f = new Fixture(); var b = DrTokenCodec.Encode(Fixture.Payload());
        var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var g = new Fixture(keys: [new("k1", p384.ExportSubjectPublicKeyInfo()), new("k2", f.Keys[1].ExportSubjectPublicKeyInfo()), new("k3", [1, 2, 3])]);
        Assert.Equal("dr_token_key_invalid", (await g.Verify(DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(f.Keys[1], b))]))).Code);
        Assert.Equal("dr_token_key_invalid", (await g.Verify(DrTokenCodec.Assemble(b, [("k3", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(f.Keys[1], b))]))).Code);
        var trailing = f.Keys[0].ExportSubjectPublicKeyInfo().Concat(new byte[] { 0 }).ToArray();
        var h = new Fixture(keys: [new("k1", trailing), new("k2", f.Keys[1].ExportSubjectPublicKeyInfo())]);
        Assert.Equal("dr_token_key_invalid", (await h.Verify(DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(f.Keys[1], b))]))).Code);
    }

    [Theory]
    [InlineData("operation")] [InlineData("installationId")] [InlineData("target")] [InlineData("issuedAt")] [InlineData("notBefore")] [InlineData("expiresAt")] [InlineData("nonce")] [InlineData("reason")]
    public async Task Tampering_with_any_signed_field_is_refused(string field)
    {
        var f = new Fixture(); var p = Fixture.Payload(); var b = DrTokenCodec.Encode(p);
        var sigs = new[] { ("k1", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(f.Keys[1], b)) };
        var text = Encoding.UTF8.GetString(b);
        var i = text.IndexOf("\"" + field + "\":\"", StringComparison.Ordinal) + field.Length + 4;
        var chars = text.ToCharArray(); chars[i] = chars[i] == 'a' ? 'b' : 'a';
        var tampered = DrTokenCodec.Assemble(Encoding.UTF8.GetBytes(new string(chars)), sigs);
        var v = await f.Verify(tampered);
        Assert.False(v.Accepted);
    }

    [Fact]
    public async Task Non_canonical_payload_extra_fields_and_reordering_are_refused()
    {
        var f = new Fixture(); var p = Fixture.Payload(); var canon = Encoding.UTF8.GetString(DrTokenCodec.Encode(p));
        foreach (var variant in new[] { canon.Replace("{", "{ "), canon[..^1] + ",\"x\":\"1\"}", canon.Replace("\"operation\":\"mfa.dr.reset\",", "") , canon.Replace("lost", "\\u006cost")})
        {
            var b = Encoding.UTF8.GetBytes(variant);
            var t = DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(f.Keys[1], b))]);
            Assert.Equal("dr_token_malformed", (await f.Verify(t)).Code); // properly signed but not canonical
        }
    }

    [Fact]
    public async Task Malformed_and_oversized_input_is_refused_without_throwing()
    {
        var f = new Fixture();
        var good = f.Token(Fixture.Payload(), 0, 1);
        foreach (var t in new[] { "", "garbage", "HDR1.", "HDR1.AAAA", "HDR1.!!!.k1:AA", good + "=", good.Replace("HDR1.", "HDR2."), "HDR1." + new string('A', 9000), good + ".k1:", good + ".:AAAA", good + ".bad key:AAAA" })
            Assert.False((await f.Verify(t)).Accepted);
        Assert.False((await f.Verifier.VerifyAsync(null!, new DrTokenExpectation("mfa.dr.reset", Target, null), default)).Accepted);
        var many = Fixture.Payload(); var b = DrTokenCodec.Encode(many);
        Assert.Equal("dr_token_malformed", (await f.Verify(DrTokenCodec.Assemble(b, Enumerable.Range(0, 9).Select(i => ("k" + i, new byte[64]))))).Code);
    }

    [Fact]
    public async Task Weak_nonce_and_empty_or_long_reason_are_refused()
    {
        var f = new Fixture();
        Assert.Equal("dr_token_malformed", (await f.Verify(f.Token(Fixture.Payload(nonce: "AAAA"), 0, 1))).Code);
        Assert.Equal("dr_token_malformed", (await f.Verify(f.Token(Fixture.Payload(reason: ""), 0, 1))).Code);
        Assert.Equal("dr_token_malformed", (await f.Verify(f.Token(Fixture.Payload(reason: new string('x', 501)), 0, 1))).Code);
    }

    [Fact]
    public async Task Internal_failures_fail_closed_and_never_leak_the_exception_text()
    {
        var a = new Audit();
        var f = new Fixture();
        var v = new DrTokenVerifier(new ThrowingRegistry(), new InMemoryDrNonceStore(), f.Clock, a);
        var r = await v.VerifyAsync(f.Token(Fixture.Payload(), 0, 1), new DrTokenExpectation("mfa.dr.reset", Target, null), default);
        Assert.Equal("dr_token_verification_error", r.Code);
        Assert.DoesNotContain("secret-key-material", string.Join('|', a.Events.Select(e => e.Item1)) + r.Code);
    }

    [Fact]
    public async Task Concurrent_replays_consume_the_nonce_once()
    {
        var f = new Fixture(); var t = f.Token(Fixture.Payload(), 0, 1);
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => f.Verify(t)));
        Assert.Equal(1, results.Count(r => r.Accepted));
    }

    [Fact]
    public void Unavailable_verifier_remains_the_only_registration_and_this_verifier_is_not_referenced_by_production_wiring()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var hits = Directory.EnumerateFiles(Path.Combine(root!, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(x => !x.EndsWith("DrTokenVerifier.cs") && File.ReadAllText(x).Contains("DrTokenVerifier(", StringComparison.Ordinal) && !File.ReadAllText(x).Contains("UnavailableDrTokenVerifier(", StringComparison.Ordinal)).ToList();
        Assert.Empty(hits);
    }
}

internal static class FixtureExt { public static TR Let<T, TR>(this T t, Func<T, TR> f) => f(t); }
