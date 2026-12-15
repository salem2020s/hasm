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
    private static readonly Guid Company = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset Epoch = Now.AddDays(-30);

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
            Set = new DrKeySet(Install, restore ?? Epoch, keys ?? Keys.Select((k, i) => new DrPublicKey("k" + (i + 1), k.ExportSubjectPublicKeyInfo())).ToList());
            Verifier = new DrTokenVerifier(new Registry(Set), Nonces, Clock, Audit);
        }
        public static DrTokenPayload Payload(string? nonce = null, string op = "mfa.dr.reset", string? install = null, string? target = null, string kind = "user", string? company = null, DateTimeOffset? epoch = null, DateTimeOffset? issued = null, TimeSpan? nbOff = null, TimeSpan? life = null, string reason = "lost authenticator")
        {
            var i = issued ?? Now.AddMinutes(-5);
            return new(op, install ?? Install, kind, kind is "user" or "user-in-company" ? (target ?? Target.ToString("D")) : "", kind is "company" or "user-in-company" ? (company ?? Company.ToString("D")) : "", DrTokenCodec.FormatTime(epoch ?? Epoch), i, i + (nbOff ?? TimeSpan.Zero), i + (life ?? TimeSpan.FromHours(1)), nonce ?? DrTokenCodec.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)), reason);
        }
        public static byte[] Sign(ECDsa k, byte[] payload)
        {
            while (true) { var s = k.SignData(DrTokenCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (DrTokenCodec.IsLowS(s)) return s; }
        }
        public string Token(DrTokenPayload p, params int[] signers) { var b = DrTokenCodec.Encode(p); return DrTokenCodec.Assemble(b, signers.Select(i => ("k" + (i + 1), Sign(Keys[i], b)))); }
        public Task<DrTokenVerdict> Verify(string t, string op = "mfa.dr.reset", Guid? target = null) => Verifier.VerifyAsync(t, new DrTokenExpectation(op, target ?? Target, null), default);
        public Task<DrTokenVerdict> VerifyExp(string t, DrTokenExpectation e) => Verifier.VerifyAsync(t, e, default);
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
        Assert.True((await f.Verify(f.Token(Fixture.Payload(issued: Now.AddSeconds(-10), nbOff: TimeSpan.FromSeconds(50)), 0, 1))).Accepted); // notBefore keeps the 60 s skew; issuedAt gets none
        Assert.Equal("dr_token_not_yet_valid", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddSeconds(1)), 0, 1))).Code);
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
        var e = Now.AddMinutes(-4); var f = new Fixture(restore: e);
        Assert.Equal("dr_token_before_restore_epoch", (await f.Verify(f.Token(Fixture.Payload(epoch: e, issued: Now.AddMinutes(-5)), 0, 1))).Code);
        Assert.True((await f.Verify(f.Token(Fixture.Payload(epoch: e, issued: Now.AddMinutes(-3)), 0, 1))).Accepted);
        Assert.Equal("dr_token_wrong_restore_epoch", (await f.Verify(f.Token(Fixture.Payload(issued: Now.AddMinutes(-3)), 0, 1))).Code); // signed epoch differs from the installation's
    }

    [Fact]
    public async Task Key_change_without_target_binds_to_the_installation_id()
    {
        var f = new Fixture(); var p = Fixture.Payload(op: "dr.keys.change", kind: "installation");
        Assert.True((await f.Verifier.VerifyAsync(f.Token(p, 1, 2), new DrTokenExpectation("dr.keys.change", null, null), default)).Accepted);
    }

    [Fact]
    public async Task Every_part_of_the_expectation_must_be_bound_same_user_other_company_and_each_part()
    {
        var f = new Fixture(); var other = Guid.NewGuid();
        var both = f.Token(Fixture.Payload(kind: "user-in-company"), 0, 1);
        var userOnly = f.Token(Fixture.Payload(kind: "user"), 0, 1);
        var companyOnly = f.Token(Fixture.Payload(kind: "company"), 0, 1);
        var inst = f.Token(Fixture.Payload(kind: "installation"), 0, 1);
        // same user, other company (the review finding)
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(both, new("mfa.dr.reset", Target, other))).Code);
        // token bound to a user only does not cover an expectation that also carries a company, and vice versa
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(userOnly, new("mfa.dr.reset", Target, Company))).Code);
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(both, new("mfa.dr.reset", Target, null))).Code);
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(both, new("mfa.dr.reset", null, Company))).Code);
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(both, new("mfa.dr.reset", other, Company))).Code);
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(companyOnly, new("mfa.dr.reset", null, other))).Code);
        // a user or company token never satisfies an installation-level expectation, and the installation token satisfies nothing else
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(userOnly, new("mfa.dr.reset", null, null))).Code);
        Assert.Equal("dr_token_wrong_target", (await f.VerifyExp(inst, new("mfa.dr.reset", Target, null))).Code);
        // wrong operation, installation, restore epoch (one per part)
        Assert.Equal("dr_token_wrong_operation", (await f.VerifyExp(both, new("emergency.activate", Target, Company))).Code);
        Assert.Equal("dr_token_wrong_installation", (await f.VerifyExp(f.Token(Fixture.Payload(kind: "user-in-company", install: Guid.NewGuid().ToString("D")), 0, 1), new("mfa.dr.reset", Target, Company))).Code);
        Assert.Equal("dr_token_wrong_restore_epoch", (await f.VerifyExp(f.Token(Fixture.Payload(kind: "user-in-company", epoch: Epoch.AddDays(-1)), 0, 1), new("mfa.dr.reset", Target, Company))).Code);
        // none of the refusals burned a nonce: the exact match is still accepted, once
        Assert.True((await f.VerifyExp(both, new("mfa.dr.reset", Target, Company))).Accepted);
        Assert.Equal("dr_token_replayed", (await f.VerifyExp(both, new("mfa.dr.reset", Target, Company))).Code);
    }

    [Fact]
    public async Task Unauthenticated_strings_never_reach_the_audit_sink_and_authenticated_ones_are_sanitised()
    {
        var f = new Fixture(); var rogue = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var evil = Fixture.Payload(op: "x\r\nFORGED audit line\u0007"); var b = DrTokenCodec.Encode(evil);
        await f.Verify(DrTokenCodec.Assemble(b, [("k1", Fixture.Sign(rogue, b)), ("k2", Fixture.Sign(f.Keys[1], b))]));
        Assert.All(f.Audit.Events, e => { Assert.Null(e.Item2); Assert.Null(e.Item3); });
        // authenticated but hostile operation text: sanitised and limited
        var signedEvil = Fixture.Payload(op: "x\r\nFORGED" + new string('a', 200)); var b2 = DrTokenCodec.Encode(signedEvil);
        await f.Verify(DrTokenCodec.Assemble(b2, [("k1", Fixture.Sign(f.Keys[0], b2)), ("k2", Fixture.Sign(f.Keys[1], b2))]));
        var op = f.Audit.Events[^1].Item2!; Assert.True(op.Length <= 64); Assert.DoesNotContain('\n', op); Assert.DoesNotContain('\r', op);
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
    [InlineData("operation")] [InlineData("installationId")] [InlineData("targetKind")] [InlineData("userId")] [InlineData("companyId")] [InlineData("restoreEpoch")] [InlineData("issuedAt")] [InlineData("notBefore")] [InlineData("expiresAt")] [InlineData("nonce")] [InlineData("reason")]
    public async Task Tampering_with_any_signed_field_is_refused(string field)
    {
        var f = new Fixture(); var p = Fixture.Payload(kind: "user-in-company"); var b = DrTokenCodec.Encode(p);
        var sigs = new[] { ("k1", Fixture.Sign(f.Keys[0], b)), ("k2", Fixture.Sign(f.Keys[1], b)) };
        var text = Encoding.UTF8.GetString(b);
        var i = text.IndexOf("\"" + field + "\":\"", StringComparison.Ordinal) + field.Length + 4;
        var chars = text.ToCharArray(); chars[i] = chars[i] == 'a' ? 'b' : 'a';
        var tampered = DrTokenCodec.Assemble(Encoding.UTF8.GetBytes(new string(chars)), sigs);
        var v = await f.VerifyExp(tampered, new DrTokenExpectation("mfa.dr.reset", Target, Company));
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

    private static string RepoRoot()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root); return root!;
    }

    /// <summary>The ONLY production files that may name the verifier SEAM types (never the real verifier, registry or nonce store): the first grant (S4) and the two S6b/S7b consumers, each fail closed through its single public constructor.</summary>
    private static readonly string[] SeamConsumers = ["FirstGrant.cs", "EmergencyAccount.cs", "DrReset.cs"];

    /// <summary>Whole-word scan of every production .cs file for the S7 types. Pinned: only DrTokenVerifier.cs may name them; FirstGrant.cs may name IDrTokenVerifier/UnavailableDrTokenVerifier only.</summary>
    internal static List<string> WiringViolations(IEnumerable<(string Path, string Text)> files)
    {
        var banned = new System.Text.RegularExpressions.Regex(@"(?<![A-Za-z0-9_])(DrTokenVerifier|IDrKeyRegistry|IDrNonceStore|InMemoryDrNonceStore|DrKeySet|DrTokenCodec|DrVerifierComposition|DrKeyRegistryDocument|DrInstallationId|UnavailableDrKeyRegistry|UnavailableDrNonceStore)(?![A-Za-z0-9_])");
        var res = new List<string>();
        foreach (var (path, text) in files)
        {
            var name = System.IO.Path.GetFileName(path);
            if (name == "DrTokenVerifier.cs") continue;
            // no production type may IMPLEMENT the seam outside DrTokenVerifier.cs, except the fail-closed UnavailableDrTokenVerifier in FirstGrant.cs (review M-1: an accept-all nested verifier in a seam consumer)
            foreach (System.Text.RegularExpressions.Match impl in System.Text.RegularExpressions.Regex.Matches(text, @"(?:class|record|struct)\s+(\w+)[^{;=]*:\s*[^{;=]*(?<![A-Za-z0-9_])IDrTokenVerifier(?![A-Za-z0-9_])"))
                if (!(name == "FirstGrant.cs" && impl.Groups[1].Value == "UnavailableDrTokenVerifier")) res.Add(name + ": implements IDrTokenVerifier (" + impl.Groups[1].Value + ")");
            foreach (var m in banned.Matches(text).Cast<System.Text.RegularExpressions.Match>()) res.Add(name + ": " + m.Value);
            if (!SeamConsumers.Contains(name) && System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![A-Za-z0-9_])(IDrTokenVerifier|UnavailableDrTokenVerifier)(?![A-Za-z0-9_])")) res.Add(name + ": seam type used outside the reviewed seam consumers");
        }
        return res;
    }

    [Fact]
    public void Unavailable_verifier_is_the_only_registration_and_the_real_verifier_is_not_wired_anywhere()
    {
        var files = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories).Where(x => !x.Contains("/obj/") && !x.Contains("/bin/")).Select(x => (x, File.ReadAllText(x))).ToList();
        Assert.Empty(WiringViolations(files));
        foreach (var consumer in SeamConsumers)
        {
            var text = files.Single(f => f.x.EndsWith("/" + consumer)).Item2;
            Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(text, @"new UnavailableDrTokenVerifier\(\)").Count);
        }
        foreach (var type in new[] { typeof(FirstGrantService), typeof(EmergencyAccountService), typeof(DrResetService) })
            Assert.DoesNotContain(type.GetConstructors().Where(c => c.IsPublic).SelectMany(c => c.GetParameters()), p => p.ParameterType == typeof(IDrTokenVerifier) || p.ParameterType == typeof(IDrKeyRegistry) || p.ParameterType == typeof(IDrNonceStore));
    }

    [Fact]
    public void The_public_constructors_hold_exactly_the_unavailable_verifier_and_no_other_production_type_implements_the_seam()
    {
        var audit = (Hasm.Infrastructure.Audit.AuditTrail)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Hasm.Infrastructure.Audit.AuditTrail));
        var keys = new Hasm.Infrastructure.Security.IdentityKeys(new Hasm.Infrastructure.Security.InMemoryKekRing("k1", new byte[32]));
        Assert.IsType<UnavailableDrTokenVerifier>(new EmergencyAccountService("Host=x", TimeProvider.System, audit, keys, new Hasm.Infrastructure.Identity.TotpSecretProtector(new Hasm.Infrastructure.Security.InMemoryKekRing("k1", new byte[32])), new Hasm.Infrastructure.Identity.PasswordService(1000), null).VerifierInUse);
        Assert.IsType<UnavailableDrTokenVerifier>(new DrResetService("Host=x", TimeProvider.System, audit, keys).VerifierInUse);
        Assert.IsType<UnavailableDrTokenVerifier>(new FirstGrantService("Host=x", TimeProvider.System, audit, null!).VerifierInUse);
        var implementers = typeof(IDrTokenVerifier).Assembly.GetTypes().Where(t => !t.IsInterface && typeof(IDrTokenVerifier).IsAssignableFrom(t)).Select(t => t.Name).Order().ToArray();
        Assert.Equal(["DrTokenVerifier", "UnavailableDrTokenVerifier"], implementers);
    }

    [Fact]
    public void The_wiring_scan_catches_di_registration_and_a_second_constructor_mutations()
    {
        var m10 = new[] { ("Startup.cs", "services.AddSingleton<IDrTokenVerifier, DrTokenVerifier>();") };
        Assert.NotEmpty(WiringViolations(m10));
        var m10b = new[] { ("Startup.cs", "services.AddSingleton<IDrTokenVerifier, UnavailableDrTokenVerifier>();") };
        Assert.NotEmpty(WiringViolations(m10b)); // even the seam type outside FirstGrant.cs is a new registration point
        var m11 = new[] { ("FirstGrant.cs", "public FirstGrantService(string c) : this(c, new DrTokenVerifier(r, n, t)) { }") };
        Assert.NotEmpty(WiringViolations(m11));
        Assert.Empty(WiringViolations([("FirstGrant.cs", "new UnavailableDrTokenVerifier(); IDrTokenVerifier v;")]));
        Assert.Empty(WiringViolations([("EmergencyAccount.cs", "new UnavailableDrTokenVerifier(); IDrTokenVerifier v;"), ("DrReset.cs", "new UnavailableDrTokenVerifier(); IDrTokenVerifier v;")]));
        Assert.NotEmpty(WiringViolations([("EmergencyAccount.cs", "new DrTokenVerifier(r, n, t)")]));   // the real verifier, registry and nonce store are never named by a consumer
        Assert.NotEmpty(WiringViolations([("Program.cs", "new UnavailableDrTokenVerifier()")]));
        Assert.NotEmpty(WiringViolations([("Program.cs", "var v = DrVerifierComposition.Create(r, n, TimeProvider.System);")]));   // T-IDN-003 review M-1
        foreach (var t in new[] { "DrKeyRegistryDocument.TryParse(b, out s, out c)", "DrInstallationId.TryParse(x, out i)", "new UnavailableDrKeyRegistry()", "new UnavailableDrNonceStore()" })
            Assert.NotEmpty(WiringViolations([("Program.cs", t)]));
        // the reviewer's mutation (review M-1): an accept-all verifier declared in a seam consumer, with the unavailable one kept as an unused field, MUST now fail
        var mutation = "sealed class AcceptAll : IDrTokenVerifier { public Task<DrTokenVerdict> VerifyAsync(string t, DrTokenExpectation e, CancellationToken c) => Task.FromResult(new DrTokenVerdict(true, \"x\", [])); } static readonly object U = new UnavailableDrTokenVerifier();";
        Assert.NotEmpty(WiringViolations([("EmergencyAccount.cs", mutation)]));
        Assert.NotEmpty(WiringViolations([("DrReset.cs", "internal sealed record Ok(int A) : IDrTokenVerifier;")]));           // a new seam consumer must be added to SeamConsumers by name, in a reviewed change
    }
}

public class DrInertComposition
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Install = "11111111-1111-1111-1111-111111111111";

    private static string Doc(string install, string[] ids, byte[][] spkis, string epoch = "2026-11-10T12:00:00Z")
        => "{\"installationId\":\"" + install + "\",\"latestRestoreEpoch\":\"" + epoch + "\",\"keys\":[" + string.Join(",", ids.Select((id, i) => "{\"keyId\":\"" + id + "\",\"publicKey\":\"" + DrTokenCodec.Base64UrlEncode(spkis[i]) + "\"}")) + "]}";
    private static byte[] Key() => ECDsa.Create(ECCurve.NamedCurves.nistP256).ExportSubjectPublicKeyInfo();
    private static bool Parse(string json, out string code) => DrKeyRegistryDocument.TryParse(Encoding.UTF8.GetBytes(json), out _, out code);

    [Fact]
    public void Gate_is_off_and_composition_returns_the_unavailable_verifier_in_every_case()
    {
        Assert.False(DrVerifierComposition.GateEnabled);
        Assert.IsType<UnavailableDrTokenVerifier>(DrVerifierComposition.Create(null, null, TimeProvider.System));
        Assert.IsType<UnavailableDrTokenVerifier>(DrVerifierComposition.Create(new UnavailableDrKeyRegistry(), new UnavailableDrNonceStore(), TimeProvider.System));
        // even with real-looking stores the compiled gate keeps it off; the internal overload shows what the gate-on rules would be
        Assert.IsType<UnavailableDrTokenVerifier>(DrVerifierComposition.Create(false, new UnavailableDrKeyRegistry(), new InMemoryDrNonceStore(), TimeProvider.System));
        Assert.IsType<UnavailableDrTokenVerifier>(DrVerifierComposition.Create(true, new UnavailableDrKeyRegistry(), new UnavailableDrNonceStore(), TimeProvider.System));
        Assert.IsType<UnavailableDrTokenVerifier>(DrVerifierComposition.Create(true, null, new UnavailableDrNonceStore(), TimeProvider.System));
        // L-1: the in-memory (test-only) nonce store is excluded even with the gate on; a positive control proves the rule is not vacuous
        var reg = new FixedRegistry(new DrKeySet(Install, Now, []));
        Assert.IsType<UnavailableDrTokenVerifier>(DrVerifierComposition.Create(true, reg, new InMemoryDrNonceStore(), TimeProvider.System));
        Assert.IsType<DrTokenVerifier>(DrVerifierComposition.Create(true, reg, new OtherStore(), TimeProvider.System));
    }

    [Fact]
    public async Task Unavailable_stores_make_even_a_valid_token_fail_closed_without_leaking()
    {
        var v = new DrTokenVerifier(new UnavailableDrKeyRegistry(), new UnavailableDrNonceStore(), new FakeClock(Now));
        var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var payload = DrTokenCodec.Encode(new DrTokenPayload("mfa.dr.reset", Install, "user", Guid.NewGuid().ToString("D"), "", "2026-11-10T12:00:00Z", Now.AddMinutes(-5), Now.AddMinutes(-5), Now.AddHours(1), DrTokenCodec.Base64UrlEncode(new byte[16]), "r"));
        byte[] Sig() { while (true) { var s = k.SignData(DrTokenCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (DrTokenCodec.IsLowS(s)) return s; } }
        var token = DrTokenCodec.Assemble(payload, [("k1", Sig()), ("k2", Sig())]);
        var verdict = await v.VerifyAsync(token, new DrTokenExpectation("mfa.dr.reset", null, null), default);
        Assert.False(verdict.Accepted); Assert.Equal("dr_token_verification_error", verdict.Code);
        Assert.False((await new UnavailableDrTokenVerifier().VerifyAsync(token, new DrTokenExpectation("mfa.dr.reset", null, null), default)).Accepted);
    }

    private sealed class FakeClock(DateTimeOffset t) : TimeProvider { public DateTimeOffset T = t; public override DateTimeOffset GetUtcNow() => T; }

    [Fact]
    public void Installation_id_must_be_a_non_empty_lower_case_canonical_guid()
    {
        Assert.True(DrInstallationId.TryParse(Install, out var c)); Assert.Equal(Install, c);
        foreach (var bad in new[] { "", "00000000-0000-0000-0000-000000000000", Install.ToUpperInvariant().Replace("1", "A"), "{" + Install + "}", Install.Replace("-", ""), " " + Install, "AAAAAAAA-1111-1111-1111-111111111111" })
            Assert.False(DrInstallationId.TryParse(bad, out _), bad);
        Assert.False(DrInstallationId.TryParse(null, out _));
    }

    [Fact]
    public void Registry_document_reads_valid_input_and_refuses_every_defect()
    {
        byte[] a = Key(), b = Key(), c = Key();
        Assert.True(DrKeyRegistryDocument.TryParse(Encoding.UTF8.GetBytes(Doc(Install, ["k1", "k2", "k3"], [a, b, c])), out var set, out var code));
        Assert.Equal("dr_registry_ok", code); Assert.Equal(Install, set.InstallationId); Assert.Equal(3, set.Keys.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero), set.LatestRestoreEpoch);
        Assert.False(Parse(Doc("not-a-guid", ["k1", "k2"], [a, b]), out code)); Assert.Equal("dr_registry_installation_invalid", code);
        Assert.False(Parse(Doc(Install, ["k1", "k1"], [a, b]), out code)); Assert.Equal("dr_registry_duplicate_key", code);
        Assert.False(Parse(Doc(Install, ["k1", "k2"], [a, a]), out code)); Assert.Equal("dr_registry_duplicate_key", code);
        Assert.False(Parse(Doc(Install, ["k1"], [a]), out code)); Assert.Equal("dr_registry_too_few_keys", code);
        Assert.False(Parse(Doc(Install, ["k1", "k2"], [a, [1, 2, 3]]), out code)); Assert.Equal("dr_registry_key_invalid", code);
        var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384).ExportSubjectPublicKeyInfo();
        Assert.False(Parse(Doc(Install, ["k1", "k2"], [a, p384]), out code)); Assert.Equal("dr_registry_key_invalid", code);
        Assert.False(Parse(Doc(Install, ["k1", "k2"], [a, b], epoch: "2026-11-10 12:00"), out _));
        Assert.True(DrKeyRegistryDocument.TryParse(Encoding.UTF8.GetBytes(Doc(Install, ["k1", "k2"], [a, b], epoch: "2026-11-10T12:00:00Z")), out _, out _, Now));
        Assert.False(DrKeyRegistryDocument.TryParse(Encoding.UTF8.GetBytes(Doc(Install, ["k1", "k2"], [a, b], epoch: "2026-12-11T12:00:00Z")), out _, out code, Now)); Assert.Equal("dr_registry_epoch_in_future", code);
        Assert.False(Parse(Doc(Install, ["bad id", "k2"], [a, b]), out _));
        Assert.False(Parse(Doc(Install, ["k1", "k2"], [a, b]).Replace("\"keys\"", "\"extra\":\"x\",\"keys\""), out _));
        Assert.False(Parse("[]", out _)); Assert.False(Parse("{", out _)); Assert.False(Parse("", out _));
        Assert.False(DrKeyRegistryDocument.TryParse(new byte[DrKeyRegistryDocument.MaxBytes + 1], out _, out _));
        var many = Enumerable.Range(0, DrKeyRegistryDocument.MaxKeys + 1).Select(_ => Key()).ToArray();
        Assert.False(Parse(Doc(Install, many.Select((_, i) => "k" + i).ToArray(), many), out _));
    }

    [Fact]
    public async Task Replay_after_consumption_is_refused_and_a_nonce_past_expiry_is_refused_as_expired_not_replayed()
    {
        var keys = new[] { ECDsa.Create(ECCurve.NamedCurves.nistP256), ECDsa.Create(ECCurve.NamedCurves.nistP256) };
        var set = new DrKeySet(Install, Now.AddDays(-30), keys.Select((k, i) => new DrPublicKey("k" + (i + 1), k.ExportSubjectPublicKeyInfo())).ToList());
        var clock = new FakeClock(Now);
        var v = new DrTokenVerifier(new FixedRegistry(set), new InMemoryDrNonceStore(), clock);
        var target = Guid.NewGuid();
        var payload = DrTokenCodec.Encode(new DrTokenPayload("mfa.dr.reset", Install, "user", target.ToString("D"), "", DrTokenCodec.FormatTime(set.LatestRestoreEpoch), Now.AddMinutes(-5), Now.AddMinutes(-5), Now.AddMinutes(30), DrTokenCodec.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)), "lost device"));
        string Tok() => DrTokenCodec.Assemble(payload, keys.Select((k, i) => ("k" + (i + 1), Sign(k, payload))));
        var e = new DrTokenExpectation("mfa.dr.reset", target, null);
        Assert.True((await v.VerifyAsync(Tok(), e, default)).Accepted);
        Assert.Equal("dr_token_replayed", (await v.VerifyAsync(Tok(), e, default)).Code);
        clock.T = Now.AddMinutes(31);
        Assert.Equal("dr_token_expired", (await v.VerifyAsync(Tok(), e, default)).Code); // expiry is checked before the nonce store: no nonce state is needed after expiry
    }

    private sealed class OtherStore : IDrNonceStore { public Task<bool> TryConsumeAsync(string n, DateTimeOffset e, CancellationToken c) => Task.FromResult(true); }
    private static byte[] Sign(ECDsa k, byte[] payload) { while (true) { var s = k.SignData(DrTokenCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (DrTokenCodec.IsLowS(s)) return s; } }
    private sealed class FixedRegistry(DrKeySet s) : IDrKeyRegistry { public Task<DrKeySet> GetAsync(CancellationToken ct) => Task.FromResult(s); }
}

internal static class FixtureExt { public static TR Let<T, TR>(this T t, Func<T, TR> f) => f(t); }
