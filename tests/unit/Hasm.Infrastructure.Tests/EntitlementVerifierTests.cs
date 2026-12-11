using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Licensing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.2 L1 (inert, migration-free): signed entitlement v2 verifier, key set, version rule and evaluation. Keys are generated in the test (never real signing keys).</summary>
public class EntitlementVerifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string Install = "inst-4444-4444-4444";
    private const string Act = "act-11111111-2222";
    private static readonly string Thumb = new('a', 64);
    private sealed class Audit : IEntitlementAuditSink { public List<(string, string?, string?)> E = []; public void Record(string c, string? s, string? k) => E.Add((c, s, k)); }
    private sealed class ThrowingAudit : IEntitlementAuditSink { public void Record(string c, string? s, string? k) => throw new InvalidOperationException("sink"); }

    private sealed class F
    {
        public ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public IReadOnlyList<EntitlementPublicKey> Keys;
        public F() { Keys = [new("lic-2026-1", Key.ExportSubjectPublicKeyInfo())]; }
        public static EntitlementExpectation Exp(long minSerial = 0, DateTimeOffset? hw = null, string edition = "standard", string product = "HASM", string install = Install, string thumb = "", string? act = Act, string deployment = "standalone")
            => new(product, edition, deployment, install, thumb.Length == 0 ? Thumb : thumb, act, minSerial, hw);
        public static EntitlementPayload Perp(int owned = 1, int updDays = -30, long serial = 20, int seats = 3)
            => new("HASM", "lic-aaaa-bbbb", Act, serial, "perpetual", "standalone", Install, Thumb, "standard", "multi_currency,reports", 5, "concurrent", seats, "none", owned,
                Now.AddDays(updDays), Now.AddDays(300), null, null, null, null, null, Now.AddDays(-400), Now.AddDays(-400));
        public static EntitlementPayload Sub(DateTimeOffset? paid = null, long serial = 10)
            => new("HASM", "lic-aaaa-bbbb", Act, serial, "subscription", "standalone", Install, Thumb, "standard", "", 2, "named", 5, "none", 0, null, null, paid ?? Now.AddDays(300), 30, 30, 60, 30, Now.AddDays(-10), Now.AddDays(-10));
        public static byte[] Sign(ECDsa k, byte[] payload) { while (true) { var s = k.SignData(EntitlementCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (EntitlementCodec.IsLowS(s)) return s; } }
        public string File(EntitlementPayload p, string keyId = "lic-2026-1") { var b = EntitlementCodec.Encode(p); return EntitlementCodec.Assemble(b, keyId, Sign(Key, b)); }
        public EntitlementVerdict V(string f, EntitlementExpectation? e = null, DateTimeOffset? now = null, IReadOnlySet<string>? allow = null, IReadOnlyCollection<string>? reserved = null, IEntitlementAuditSink? a = null, IReadOnlyList<EntitlementPublicKey>? keys = null)
            => EntitlementVerifier.Verify(f, e ?? Exp(), keys ?? Keys, now ?? Now, allow, reserved, a);
    }

    [Fact]
    public void Valid_perpetual_and_subscription_are_accepted_and_audited_sanitised()
    {
        var f = new F(); var a = new Audit();
        var v = f.V(f.File(F.Perp()), a: a);
        Assert.True(v.Valid); Assert.Equal("license_valid", v.Code); Assert.Equal(3, v.Entitlement!.Seats);
        Assert.Equal(("license_valid", "20", "lic-2026-1"), a.E[^1]);
        Assert.True(f.V(f.File(F.Sub())).Valid);
    }

    [Fact]
    public void Trial_limits_are_the_d036_numbers() => Assert.Equal((1, 2, 1, 1, 100), (TrialLimits.Companies, TrialLimits.Users, TrialLimits.Branches, TrialLimits.Warehouses, TrialLimits.PostedBusinessTransactions));

    [Fact]
    public void Codec_round_trips_and_is_canonical_for_both_models()
    {
        foreach (var p in new[] { F.Perp(), F.Sub() })
        {
            var b = EntitlementCodec.Encode(p);
            Assert.True(EntitlementCodec.TryDecode(b, out var q)); Assert.Equal(p, q);
            Assert.False(EntitlementCodec.TryDecode([.. b, (byte)' '], out _));
            var t = Encoding.UTF8.GetString(b);
            Assert.False(EntitlementCodec.TryDecode(Encoding.UTF8.GetBytes(t.Replace("\"seats\":\"3\"", "\"seats\":\"03\"").Replace("\"seats\":\"5\"", "\"seats\":\"05\"")), out _));
            Assert.False(EntitlementCodec.TryDecode(Encoding.UTF8.GetBytes(t.Replace("\"format\":\"2\"", "\"format\":\"1\"")), out _));
        }
    }

    public static IEnumerable<object[]> FieldNames() => EntitlementCodec.Names.Select(n => new object[] { n });

    [Theory, MemberData(nameof(FieldNames))]
    public void Tampering_any_signed_field_invalidates_the_signature(string field)
    {
        var f = new F(); var p = F.Perp(); var b = EntitlementCodec.Encode(p);
        var text = Encoding.UTF8.GetString(b);
        var m = Regex.Match(text, "\"" + field + "\":\"([^\"]*)\"");
        var v = m.Groups[1].Value;
        var repl = v.Length == 0 ? "x" : v[..^1] + (v[^1] == '1' ? "2" : "1");
        var tampered = Encoding.UTF8.GetBytes(text.Replace(m.Value, "\"" + field + "\":\"" + repl + "\""));
        var file = EntitlementCodec.Assemble(tampered, "lic-2026-1", F.Sign(f.Key, b));
        var r = f.V(file);
        Assert.False(r.Valid); Assert.Contains(r.Code, new[] { "license_signature_invalid", "license_malformed" });
        Assert.Equal(EntitlementBasis.Trial, EntitlementEvaluator.Evaluate(file, F.Exp(), new BuildInfo(1, Now), f.Keys, Now).Basis);
    }

    [Fact]
    public void Flipping_bytes_anywhere_is_refused()
    {
        var f = new F(); var file = f.File(F.Sub());
        for (var i = EntitlementCodec.Prefix.Length; i < file.Length; i += 7)
        {
            var c = file[i]; if (c is '.' or ':') continue;
            Assert.False(f.V(file[..i] + (c == 'A' ? 'B' : 'A') + file[(i + 1)..]).Valid, "position " + i);
        }
    }

    [Fact]
    public void Wrong_key_unknown_key_and_swapped_key_set_are_refused()
    {
        var f = new F(); var other = ECDsa.Create(ECCurve.NamedCurves.nistP256); var b = EntitlementCodec.Encode(F.Sub());
        Assert.Equal("license_signature_invalid", f.V(EntitlementCodec.Assemble(b, "lic-2026-1", F.Sign(other, b))).Code);
        Assert.Equal("license_unknown_key", f.V(EntitlementCodec.Assemble(b, "nope", F.Sign(f.Key, b))).Code);
        Assert.Equal("license_signature_invalid", f.V(f.File(F.Sub()), keys: new F().Keys).Code);
    }

    [Fact]
    public void Multiple_keys_rotation_old_key_keeps_verifying_old_entitlements()
    {
        var oldKey = new F(); var newKey = new F();
        IReadOnlyList<EntitlementPublicKey> set = [new("lic-2026-1", oldKey.Key.ExportSubjectPublicKeyInfo()), new("lic-2027-1", newKey.Key.ExportSubjectPublicKeyInfo())];
        var oldFile = oldKey.File(F.Perp()); var newFile = newKey.File(F.Perp(), "lic-2027-1");
        Assert.True(oldKey.V(oldFile, keys: set).Valid); Assert.True(oldKey.V(newFile, keys: set).Valid);
        Assert.Equal("license_signature_invalid", oldKey.V(oldKey.File(F.Perp(), "lic-2027-1"), keys: set).Code); // signed by the wrong key for the id it claims
    }

    [Fact]
    public void Compromised_key_accepts_only_allow_listed_activation_serial_pairs()
    {
        var f = new F(); IReadOnlyList<EntitlementPublicKey> set = [new("lic-2026-1", f.Key.ExportSubjectPublicKeyInfo(), Compromised: true)];
        var file = f.File(F.Perp(serial: 20));
        Assert.Equal("license_key_revoked", f.V(file, keys: set).Code);
        Assert.Equal("license_key_revoked", f.V(file, keys: set, allow: new HashSet<string> { Act + ":21" }).Code);
        Assert.True(f.V(file, keys: set, allow: new HashSet<string> { Act + ":20" }).Valid);
    }

    [Fact]
    public void Key_set_with_a_dot_in_an_id_or_duplicates_fails_closed_deterministically()
    {
        var f = new F(); var file = f.File(F.Sub());
        Assert.Equal("license_key_invalid", f.V(file, keys: [new("lic.2026.1", f.Key.ExportSubjectPublicKeyInfo())]).Code);
        Assert.Equal("license_key_invalid", f.V(file, keys: [new("a", f.Key.ExportSubjectPublicKeyInfo()), new("a", f.Key.ExportSubjectPublicKeyInfo())]).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub(), keyId: "bad.id")).Code); // a '.' in the file's key id is malformed, not a split surprise
        Assert.False(EntitlementCodec.IsKeyId("a.b"));
    }

    [Fact]
    public void Domain_separation_raw_payload_signature_and_other_domain_are_refused()
    {
        var f = new F(); var b = EntitlementCodec.Encode(F.Sub());
        byte[] raw; do raw = f.Key.SignData(b, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); while (!EntitlementCodec.IsLowS(raw));
        Assert.Equal("license_signature_invalid", f.V(EntitlementCodec.Assemble(b, "lic-2026-1", raw)).Code);
        var v1 = Encoding.ASCII.GetBytes("HASM-LICENSE-v1\0").Concat(b).ToArray();
        byte[] old; do old = f.Key.SignData(v1, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); while (!EntitlementCodec.IsLowS(old));
        Assert.Equal("license_signature_invalid", f.V(EntitlementCodec.Assemble(b, "lic-2026-1", old)).Code);
    }

    private static readonly BigInteger N = BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber);

    [Fact]
    public void High_s_twin_is_refused_although_mathematically_valid()
    {
        var f = new F(); var b = EntitlementCodec.Encode(F.Sub()); var sig = F.Sign(f.Key, b);
        var s = new BigInteger(sig.AsSpan(32), isUnsigned: true, isBigEndian: true);
        var twin = (byte[])sig.Clone(); var hi = (N - s).ToByteArray(isUnsigned: true, isBigEndian: true);
        Array.Clear(twin, 32, 32); hi.CopyTo(twin, 64 - hi.Length);
        Assert.True(f.Key.VerifyData(EntitlementCodec.SigningInput(b), twin, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.False(EntitlementCodec.IsLowS(twin));
        Assert.Equal("license_signature_invalid", f.V(EntitlementCodec.Assemble(b, "lic-2026-1", twin)).Code);
    }

    [Fact]
    public void Wrong_curve_trailing_bytes_garbage_rsa_and_reserved_keys_are_key_invalid()
    {
        var f = new F(); var file = f.File(F.Sub());
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384); using var rsa = RSA.Create(2048);
        Assert.Equal("license_key_invalid", f.V(file, keys: [new("lic-2026-1", p384.ExportSubjectPublicKeyInfo())]).Code);
        Assert.Equal("license_key_invalid", f.V(file, keys: [new("lic-2026-1", [.. f.Key.ExportSubjectPublicKeyInfo(), (byte)0])]).Code);
        Assert.Equal("license_key_invalid", f.V(file, keys: [new("lic-2026-1", [1, 2, 3])]).Code);
        Assert.Equal("license_key_invalid", f.V(file, keys: [new("lic-2026-1", rsa.ExportSubjectPublicKeyInfo())]).Code);
        Assert.True(f.V(file, reserved: [new string('0', 64)]).Valid);
        Assert.Equal("license_key_invalid", f.V(file, reserved: [EntitlementCodec.PublicKeyFingerprint(f.Key)]).Code);
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("HLIC2.")] [InlineData("HLIC1.aaaa.k:bbbb")] [InlineData("hlic2.aaaa.k:bbbb")] [InlineData("HLIC2.a.b.c")] [InlineData("HLIC2.!!!!.k:AAAA")] [InlineData("HLIC2.AAAA.:AAAA")] [InlineData("HLIC2.AAAA.k:AAAA=")]
    public void Malformed_input_is_refused_and_falls_to_trial(string? input)
    {
        var f = new F();
        Assert.False(f.V(input!).Valid);
        var e = EntitlementEvaluator.Evaluate(input, F.Exp(), new BuildInfo(1, Now), f.Keys, Now);
        Assert.Equal(EntitlementBasis.Trial, e.Basis); Assert.Null(e.Entitlement);
    }

    [Fact]
    public void Size_cap_single_signature_and_signature_length()
    {
        var f = new F(); var file = f.File(F.Sub()); var b = EntitlementCodec.Encode(F.Sub());
        Assert.Equal("license_malformed", f.V(EntitlementCodec.Prefix + new string('A', EntitlementCodec.MaxFileLength)).Code);
        Assert.Equal("license_malformed", f.V(file + "." + file[(file.IndexOf('.', 6) + 1)..]).Code);
        Assert.Equal("license_malformed", f.V(EntitlementCodec.Assemble(b, "lic-2026-1", new byte[63])).Code);
        Assert.Equal("license_malformed", f.V(EntitlementCodec.Assemble(b, "lic-2026-1", new byte[65])).Code);
        Assert.Equal("license_malformed", f.V(EntitlementCodec.Prefix + EntitlementCodec.Base64UrlEncode(b)).Code);
    }

    [Fact]
    public void Trailing_newline_and_whitespace_policy_is_strict_with_an_explicit_import_helper()
    {
        var f = new F(); var file = f.File(F.Sub());
        foreach (var bad in new[] { file + "\n", file + "\r\n", file + " ", " " + file }) Assert.Equal("license_malformed", f.V(bad).Code);
        Assert.True(f.V(EntitlementCodec.TrimFileEnding(file + "\r\n")).Valid);
        Assert.True(f.V(EntitlementCodec.TrimFileEnding(file + "\n")).Valid);
        Assert.Equal("license_malformed", f.V(EntitlementCodec.TrimFileEnding(file + "\n\n")).Code);
    }

    [Fact]
    public void Base64url_is_strict_no_trailing_bits()
    {
        Assert.True(EntitlementCodec.TryBase64UrlDecode("QQ", out _)); Assert.False(EntitlementCodec.TryBase64UrlDecode("QR", out _));
        Assert.False(EntitlementCodec.TryBase64UrlDecode("QQ+/", out _)); Assert.False(EntitlementCodec.TryBase64UrlDecode("QQ==", out _));
    }

    [Fact]
    public void Every_expectation_part_is_bound_to_a_signed_field()
    {
        var f = new F(); var file = f.File(F.Perp());
        Assert.Equal("license_wrong_product", f.V(file, F.Exp(product: "OTHER")).Code);
        Assert.Equal("license_wrong_product", f.V(f.File(F.Perp() with { Product = "OTHER" })).Code);
        Assert.Equal("license_wrong_edition", f.V(file, F.Exp(edition: "pro")).Code);
        Assert.Equal("license_wrong_deployment", f.V(file, F.Exp(deployment: "server")).Code);
        Assert.Equal("license_wrong_deployment", f.V(f.File(F.Perp() with { Deployment = "cloud" }), F.Exp(deployment: "cloud")).Code);
        Assert.Equal("license_wrong_installation", f.V(file, F.Exp(install: "other-installation")).Code);
        Assert.Equal("license_wrong_key_binding", f.V(file, F.Exp(thumb: new string('b', 64))).Code);
        Assert.Equal("license_wrong_activation", f.V(file, F.Exp(act: "act-other-0000")).Code);
        Assert.Equal("license_downgraded", f.V(file, F.Exp(minSerial: 21)).Code);
        Assert.True(f.V(file, F.Exp(minSerial: 20)).Valid);
        Assert.True(f.V(file, F.Exp(act: null)).Valid); // first import of an offline response: activation id not yet known
    }

    [Fact]
    public void An_empty_or_invalid_expectation_part_refuses_never_matches_an_empty_signed_field()
    {
        var f = new F(); var file = f.File(F.Perp());
        var blank = new[] { F.Exp() with { Product = "" }, F.Exp() with { Edition = "" }, F.Exp() with { Deployment = "" }, F.Exp() with { InstallationId = "" }, F.Exp() with { InstallationKeyThumbprint = "" },
            F.Exp() with { InstallationKeyThumbprint = "ABC" }, F.Exp() with { ActivationId = "" }, F.Exp() with { MinSerial = -1 } };
        foreach (var e in blank) Assert.Equal("license_expectation_invalid", f.V(file, e).Code);
        // a signed empty edition or installation id never matches an empty expectation either
        Assert.Equal("license_expectation_invalid", f.V(f.File(F.Perp() with { Edition = "", InstallationId = "" }), F.Exp(edition: "", install: "")).Code);
    }

    [Fact]
    public void Model_consistency_is_enforced_perpetual_has_no_subscription_fields_and_no_expiry()
    {
        var f = new F();
        Assert.Equal("license_malformed", f.V(f.File(F.Perp() with { PaidThrough = Now.AddDays(5) })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Perp() with { ExpiryGraceDays = 1 })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Perp() with { RenewalNoticeDays = 1 })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Perp(owned: 0))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Perp(owned: 100))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { PermanentMajor = 1 })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { UpdatesUntil = Now })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { PaidThrough = null })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { VerifyIntervalDays = 0 })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { OfflineGraceDays = null })).Code);
        foreach (var bad in new[] { F.Perp() with { Model = "lifetime" }, F.Perp() with { SeatMode = "x" }, F.Perp() with { ClientActivation = "maybe" }, F.Perp(seats: 0), F.Perp(seats: EntitlementCodec.MaxSeats + 1),
                     F.Perp() with { MaxCompanies = 0 }, F.Perp(serial: 0), F.Perp() with { Features = "b,a" }, F.Perp() with { Features = "a,a" }, F.Perp() with { Features = "A" }, F.Perp() with { Features = "a,,b" },
                     F.Perp() with { LicenceId = "x" }, F.Perp() with { ActivationId = "bad id with spaces" } })
            Assert.Equal("license_malformed", f.V(f.File(bad)).Code);
    }

    [Fact]
    public void Windows_not_yet_valid_skew_and_reissue_after_lapsed_maintenance()
    {
        var f = new F();
        Assert.Equal("license_not_yet_valid", f.V(f.File(F.Sub() with { IssuedAt = Now.AddSeconds(1), NotBefore = Now.AddSeconds(1) })).Code); // issuedAt: no skew
        Assert.True(f.V(f.File(F.Sub() with { NotBefore = Now.AddSeconds(60) })).Valid);
        Assert.Equal("license_not_yet_valid", f.V(f.File(F.Sub() with { NotBefore = Now.AddSeconds(61) })).Code);
        Assert.Equal("license_window_invalid", f.V(f.File(F.Sub() with { NotBefore = Now.AddDays(-20), IssuedAt = Now.AddDays(-10) })).Code);
        Assert.Equal("license_window_invalid", f.V(f.File(F.Sub(paid: Now.AddDays(-20)))).Code);
        // review P2: a perpetual entitlement re-issued AFTER its update window lapsed is valid (no window rule for perpetual)
        Assert.True(f.V(f.File(F.Perp(updDays: -100) with { IssuedAt = Now.AddDays(-1), NotBefore = Now.AddDays(-1) })).Valid);
    }

    [Fact]
    public void Clock_moved_back_never_drops_to_trial_and_time_uses_t_eff()
    {
        var f = new F(); var file = f.File(F.Perp());
        var hw = Now.AddDays(2);
        var v = f.V(file, F.Exp(hw: hw));
        Assert.True(v.Valid); Assert.Equal(hw, v.EffectiveTime);
        var e = EntitlementEvaluator.Evaluate(file, F.Exp(hw: hw), new BuildInfo(1, Now), f.Keys, Now);
        Assert.Equal(EntitlementBasis.Perpetual, e.Basis); Assert.Equal(hw, e.NewHighWater);
        // a licence issued just after "now" is valid when the persisted high-water is later (t_eff, not the clock)
        Assert.True(f.V(f.File(F.Sub() with { IssuedAt = Now.AddHours(1), NotBefore = Now.AddHours(1) }), F.Exp(hw: Now.AddHours(2))).Valid);
        Assert.Equal(Now.AddDays(3), EffectiveTime.Compute(Now, Now.AddDays(1), Now.AddDays(3)));
        Assert.Equal(Now, EffectiveTime.Compute(Now, null));
        Assert.Equal(Now, EffectiveTime.Compute(Now, Now.AddDays(-5), Now.AddDays(-9)));
    }

    [Fact]
    public void Expiry_is_never_judged_by_the_verifier_a_long_lapsed_subscription_still_verifies_for_the_state_machine()
    {
        var f = new F();
        Assert.True(f.V(f.File(F.Sub(paid: Now.AddDays(1))), now: Now.AddYears(5)).Valid); // state (read-only, grace) is the state machine's decision on the verified paidThrough
    }

    [Fact]
    public void Version_rule_d233_owned_major_ga_in_update_window_and_newer_major()
    {
        var p = F.Perp(owned: 1, updDays: -30);
        Assert.True(VersionRule.IsBuildEntitled(p, new BuildInfo(1, Now.AddYears(-3))));          // owned major, forever
        Assert.True(VersionRule.IsBuildEntitled(p, new BuildInfo(2, Now.AddDays(-31))));          // major 2 GA inside the update window: entitled with NO re-issue
        Assert.True(VersionRule.IsBuildEntitled(p, new BuildInfo(2, Now.AddDays(-30))));          // boundary: GA == updatesUntil
        Assert.False(VersionRule.IsBuildEntitled(p, new BuildInfo(2, Now.AddDays(-29))));         // major released after maintenance lapsed
        Assert.False(VersionRule.IsBuildEntitled(p with { UpdatesUntil = null }, new BuildInfo(2, Now.AddYears(-9))));
        Assert.Null(VersionRule.IsBuildEntitled(F.Sub(), new BuildInfo(9, Now)));
        // the clock is not an input: the same answer 30 years later (the rule has no time parameter)
        Assert.True(VersionRule.IsBuildEntitled(p, new BuildInfo(2, Now.AddDays(-40))));
    }

    [Fact]
    public void Evaluation_basis_and_fail_closed_to_trial_never_unlimited()
    {
        var f = new F(); var b = new BuildInfo(1, Now.AddYears(-1));
        var perp = EntitlementEvaluator.Evaluate(f.File(F.Perp()), F.Exp(), b, f.Keys, Now);
        Assert.Equal((EntitlementBasis.Perpetual, "license_valid", true), (perp.Basis, perp.Code, perp.BuildEntitled));
        var sub = EntitlementEvaluator.Evaluate(f.File(F.Sub()), F.Exp(), b, f.Keys, Now);
        Assert.Equal((EntitlementBasis.Subscription, null), (sub.Basis, sub.BuildEntitled));
        var newer = EntitlementEvaluator.Evaluate(f.File(F.Perp()), F.Exp(), new BuildInfo(2, Now.AddDays(5)), f.Keys, Now);
        Assert.Equal((EntitlementBasis.Perpetual, false), (newer.Basis, newer.BuildEntitled)); // read-only is the enforcement slice's decision; never Trial for a valid entitlement
        foreach (var bad in new string?[] { null, "", "garbage" })
        {
            var e = EntitlementEvaluator.Evaluate(bad, F.Exp(), b, f.Keys, Now);
            Assert.Equal(EntitlementBasis.Trial, e.Basis); Assert.Null(e.Entitlement);
        }
    }

    [Fact]
    public void Null_arguments_never_throw_and_fail_to_trial()
    {
        var f = new F(); var file = f.File(F.Perp());
        Assert.Equal(EntitlementBasis.Trial, EntitlementEvaluator.Evaluate(file, null!, new BuildInfo(1, Now), f.Keys, Now).Basis);
        Assert.Equal(EntitlementBasis.Trial, EntitlementEvaluator.Evaluate(file, F.Exp(), new BuildInfo(1, Now), null!, Now).Basis);
        Assert.Equal(EntitlementBasis.Trial, EntitlementEvaluator.Evaluate(file, F.Exp(), null!, f.Keys, Now).Basis);
        Assert.Equal("license_verification_error", EntitlementVerifier.Verify(file, null!, f.Keys, Now).Code);
        Assert.Equal("license_verification_error", EntitlementVerifier.Verify(file, F.Exp(), null!, Now).Code);
    }

    [Fact]
    public void A_throwing_audit_sink_never_breaks_or_changes_a_verdict()
    {
        var f = new F(); var s = new ThrowingAudit();
        Assert.True(f.V(f.File(F.Sub()), a: s).Valid);
        Assert.Equal("license_malformed", f.V("garbage", a: s).Code);
        Assert.Equal(EntitlementBasis.Perpetual, EntitlementEvaluator.Evaluate(f.File(F.Perp()), F.Exp(), new BuildInfo(1, Now), f.Keys, Now, audit: s).Basis);
    }

    [Fact]
    public void Audit_values_are_sanitised_and_unauthenticated_input_never_reaches_the_sink()
    {
        var f = new F(); var a = new Audit();
        f.V("HLIC2.secret-material\r\ninjected", a: a);
        var b = EntitlementCodec.Encode(F.Sub(serial: 77));
        f.V(EntitlementCodec.Assemble(b, "lic-2026-1", F.Sign(new F().Key, b)), a: a);
        Assert.All(a.E, e => { Assert.DoesNotContain("secret", e.Item1); Assert.Null(e.Item2); Assert.Null(e.Item3); });
        Assert.Equal("a?b?", EntitlementCodec.AuditSafe("a\nb\r")); Assert.Equal(32, EntitlementCodec.AuditSafe(new string('x', 100)).Length);
        // refusals after authentication carry only the sanitised serial and key id
        var a2 = new Audit(); f.V(f.File(F.Perp()), F.Exp(edition: "x"), a: a2);
        Assert.Equal(("license_wrong_edition", "20", "lic-2026-1"), a2.E[^1]);
    }

    [Fact]
    public void Support_window_is_36_months()
    {
        var rel = new DateTimeOffset(2026, 1, 31, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2029, 1, 31, 0, 0, 0, TimeSpan.Zero), SupportWindow.EndOf(rel));
        Assert.True(SupportWindow.IsSupported(rel, SupportWindow.EndOf(rel).AddSeconds(-1))); Assert.False(SupportWindow.IsSupported(rel, SupportWindow.EndOf(rel)));
    }

    // ---- STRONG wiring scan (review M2; reviewer mutation M4: a DI extension in Licensing/ called from Program.cs must FAIL) ----

    private static string Root()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root); return root!;
    }

    private static IEnumerable<string> ProductionSources(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(p => { var sep = Path.DirectorySeparatorChar; return !p.Contains(sep + "obj" + sep) && !p.Contains(sep + "bin" + sep); });

    private static readonly string[] AllowedLicensingFiles = ["EntitlementCodec.cs", "EntitlementVerifier.cs"];

    [Fact]
    public void Nothing_outside_the_licensing_folder_references_its_types_or_namespace_anywhere_in_src()
    {
        var root = Root(); var sep = Path.DirectorySeparatorChar;
        var types = typeof(EntitlementCodec).Assembly.GetTypes().Where(t => t.Namespace == "Hasm.Infrastructure.Licensing" && !t.IsNested).Select(t => Regex.Escape(t.Name.Split('`')[0])).Distinct().ToList();
        Assert.Contains("EntitlementVerifier", types);
        var re = new Regex(@"\b(" + string.Join("|", types) + @"|Hasm\.Infrastructure\.Licensing|IEntitlementAuditSink|EntitlementEvaluation|EntitlementBasis)\b");
        var hits = ProductionSources(root).Where(p => !p.Contains(sep + "Licensing" + sep + "Entitlement")).Where(p => re.IsMatch(File.ReadAllText(p))).Select(Path.GetFileName).ToList();
        Assert.Empty(hits);
    }

    [Fact]
    public void The_licensing_folder_holds_only_the_two_named_files_and_no_dependency_injection_or_hosting_code()
    {
        var dir = Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Licensing");
        var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(AllowedLicensingFiles.OrderBy(x => x, StringComparer.Ordinal), files);
        foreach (var f in Directory.EnumerateFiles(dir, "*.cs"))
        {
            var code = Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            foreach (var banned in new[] { "Microsoft.Extensions", "IServiceCollection", "AddSingleton", "AddScoped", "AddTransient", "IHostedService", "WebApplication", "MapGet", "MapPost", "Npgsql", "File.", "Directory.", "HttpClient", "Process." })
                Assert.DoesNotContain(banned, code);
        }
    }

    [Fact]
    public void Reflection_no_type_in_the_namespace_has_an_extension_method_or_a_public_dependency_injection_or_configuration_signature()
    {
        var asm = typeof(EntitlementCodec).Assembly;
        var types = asm.GetTypes().Where(t => t.Namespace == "Hasm.Infrastructure.Licensing").ToList();
        Assert.NotEmpty(types);
        Assert.All(types, t => Assert.Contains(t.Name, new[] { "EntitlementCodec", "EntitlementVerifier", "EntitlementEvaluator", "EntitlementPayload", "EntitlementPublicKey", "EntitlementExpectation", "BuildInfo", "IEntitlementAuditSink", "EntitlementVerdict",
            "EntitlementBasis", "EntitlementEvaluation", "EffectiveTime", "VersionRule", "TrialLimits", "SupportWindow" }.Concat(t.Name.StartsWith('<') ? [t.Name] : [])));
        foreach (var t in types)
        {
            foreach (var m in t.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
            {
                Assert.False(m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false), t.Name + "." + m.Name + " is an extension method");
                Assert.DoesNotContain(m.GetParameters(), pr => pr.ParameterType.FullName?.StartsWith("Microsoft.Extensions") == true);
            }
            Assert.DoesNotContain(t.GetInterfaces(), i => i.FullName?.StartsWith("Microsoft.Extensions") == true);
        }
    }

    [Fact]
    public void No_dependency_injection_registration_or_host_composition_mentions_licensing_in_any_host()
    {
        var root = Root();
        var reg = new Regex(@"\bAdd(?:Singleton|Scoped|Transient|Keyed\w*)\s*<[^>]*\b(?:Entitlement(?:Verifier|Evaluator|Codec|PublicKey|Expectation|Verdict)|IEntitlementAuditSink|VersionRule|EffectiveTime)\b");
        foreach (var host in new[] { "Hasm.Api", "Hasm.Admin" })
            foreach (var f in Directory.EnumerateFiles(Path.Combine(root, "src", "backend", host), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
                Assert.DoesNotMatch(reg, File.ReadAllText(f));
        // the extension-method shape the reviewer used (an Add* extension on IServiceCollection that mentions the verifier) exists nowhere in src
        var ext = new Regex(@"this\s+IServiceCollection[^)]*\)[\s\S]{0,2000}?\b(EntitlementVerifier|EntitlementEvaluator|EntitlementCodec)\b");
        Assert.Empty(ProductionSources(root).Where(p => ext.IsMatch(File.ReadAllText(p))).Select(Path.GetFileName));
    }
}
