using System.Numerics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Licensing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.2 S1 (inert, migration-free): licence verifier and entitlement evaluation; keys are generated in the test (never real signing keys).</summary>
public class LicenseVerifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string Install = "44444444-4444-4444-4444-444444444444";
    private sealed class Audit : ILicenseAuditSink { public List<(string, string?, string?)> E = []; public void Record(string c, string? s, string? k) => E.Add((c, s, k)); }

    private sealed class F
    {
        public ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public IReadOnlyList<LicensePublicKey> Keys;
        public F() { Keys = [new("lic1", Key.ExportSubjectPublicKeyInfo())]; }
        public static LicenseExpectation Exp(long minSerial = 0, DateTimeOffset? hw = null, int major = 1, string edition = "standard", string product = "HASM", string install = Install) => new(product, edition, install, minSerial, hw, major);
        public static LicensePayload Sub(DateTimeOffset? end = null, int seats = 5, string mode = "named", long serial = 10, string edition = "standard", string product = "HASM", string install = Install, DateTimeOffset? issued = null, DateTimeOffset? nb = null)
            => new(product, edition, "subscription", mode, seats, install, serial, 0, issued ?? Now.AddDays(-10), nb ?? issued ?? Now.AddDays(-10), end ?? Now.AddDays(300), null);
        public static LicensePayload Perp(DateTimeOffset? maint = null, int owned = 1, int seats = 3, long serial = 20)
            => new("HASM", "standard", "perpetual", "concurrent", seats, Install, serial, owned, Now.AddDays(-400), Now.AddDays(-400), null, maint ?? Now.AddDays(-30));
        public static byte[] Sign(ECDsa k, byte[] payload) { while (true) { var s = k.SignData(LicenseCodec.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (LicenseCodec.IsLowS(s)) return s; } }
        public string File(LicensePayload p, string keyId = "lic1") { var b = LicenseCodec.Encode(p); return LicenseCodec.Assemble(b, keyId, Sign(Key, b)); }
        public string FileRaw(byte[] payload) => LicenseCodec.Assemble(payload, "lic1", Sign(Key, payload));
        public LicenseVerdict V(string f, LicenseExpectation? e = null, DateTimeOffset? now = null, IReadOnlyCollection<string>? reserved = null, ILicenseAuditSink? a = null) => LicenseVerifier.Verify(f, e ?? Exp(), Keys, now ?? Now, reserved, a);
        public Entitlement Ev(string? f, LicenseExpectation? e = null, DateTimeOffset? now = null) => LicenseEvaluator.Evaluate(f, e ?? Exp(), Keys, now ?? Now);
    }

    private static void AssertTrial(Entitlement e, string code) { Assert.Equal(EntitlementMode.Trial, e.Mode); Assert.Equal(code, e.Code); Assert.Equal(TrialLimits.Users, e.Seats); Assert.True(e.PostingAllowed); }

    [Fact]
    public void Valid_subscription_is_accepted_and_audited_sanitised()
    {
        var f = new F(); var a = new Audit();
        var v = f.V(f.File(F.Sub()), a: a);
        Assert.True(v.Valid); Assert.Equal("license_valid", v.Code); Assert.Equal(5, v.License!.Seats);
        Assert.Equal(("license_valid", "10", "lic1"), a.E[^1]);
    }

    [Fact]
    public void Trial_limits_are_the_d036_numbers() => Assert.Equal((1, 2, 1, 1, 100), (TrialLimits.Companies, TrialLimits.Users, TrialLimits.Branches, TrialLimits.Warehouses, TrialLimits.PostedBusinessTransactions));

    [Fact]
    public void Codec_round_trips_and_is_canonical()
    {
        var p = F.Sub(); var b = LicenseCodec.Encode(p);
        Assert.True(LicenseCodec.TryDecode(b, out var q)); Assert.Equal(p, q);
        Assert.False(LicenseCodec.TryDecode([.. b, (byte)' '], out _));
        var s = System.Text.Encoding.UTF8.GetString(b).Replace("\"seats\":\"5\"", "\"seats\":\"05\"");
        Assert.False(LicenseCodec.TryDecode(System.Text.Encoding.UTF8.GetBytes(s), out _));
        var sp = System.Text.Encoding.UTF8.GetString(b).Replace("\"seats\":\"5\"", "\"seats\":\"+5\"");
        Assert.False(LicenseCodec.TryDecode(System.Text.Encoding.UTF8.GetBytes(sp), out _));
    }

    [Theory]
    [InlineData("product")] [InlineData("edition")] [InlineData("kind")] [InlineData("seatMode")] [InlineData("seats")] [InlineData("installationId")]
    [InlineData("serial")] [InlineData("ownedMajor")] [InlineData("issuedAt")] [InlineData("notBefore")] [InlineData("subscriptionEnd")] [InlineData("maintenanceEnd")]
    public void Tampering_any_signed_field_invalidates_the_signature(string field)
    {
        var f = new F(); var b = LicenseCodec.Encode(F.Sub());
        var text = System.Text.Encoding.UTF8.GetString(b);
        var m = Regex.Match(text, "\"" + field + "\":\"([^\"]*)\"");
        var repl = m.Groups[1].Value.Length == 0 ? "x" : m.Groups[1].Value[..^1] + (m.Groups[1].Value[^1] == '1' ? "2" : "1");
        var tampered = System.Text.Encoding.UTF8.GetBytes(text.Replace(m.Value, "\"" + field + "\":\"" + repl + "\""));
        var file = LicenseCodec.Assemble(tampered, "lic1", F.Sign(f.Key, b)); // signature of the ORIGINAL payload
        var v = f.V(file);
        Assert.False(v.Valid); Assert.Contains(v.Code, new[] { "license_signature_invalid", "license_malformed" });
        AssertTrial(f.Ev(file), v.Code);
    }

    [Fact]
    public void Flipping_any_signature_or_payload_byte_is_refused()
    {
        var f = new F(); var file = f.File(F.Sub());
        for (var i = LicenseCodec.Prefix.Length; i < file.Length; i += 7)
        {
            var c = file[i]; if (c is '.' or ':') continue;
            var t = file[..i] + (c == 'A' ? 'B' : 'A') + file[(i + 1)..];
            Assert.False(f.V(t).Valid, "position " + i);
        }
    }

    [Fact]
    public void Wrong_key_unknown_key_id_and_swapped_key_are_refused()
    {
        var f = new F(); var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var b = LicenseCodec.Encode(F.Sub());
        Assert.Equal("license_signature_invalid", f.V(LicenseCodec.Assemble(b, "lic1", F.Sign(other, b))).Code);
        Assert.Equal("license_unknown_key", f.V(LicenseCodec.Assemble(b, "nope", F.Sign(f.Key, b))).Code);
        var swapped = new F(); // a different key registered under the same id does not verify the file
        Assert.Equal("license_signature_invalid", LicenseVerifier.Verify(f.File(F.Sub()), F.Exp(), swapped.Keys, Now).Code);
    }

    [Fact]
    public void Domain_separation_a_signature_over_the_raw_payload_is_refused()
    {
        var f = new F(); var b = LicenseCodec.Encode(F.Sub());
        var raw = f.Key.SignData(b, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        while (!LicenseCodec.IsLowS(raw)) raw = f.Key.SignData(b, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        Assert.Equal("license_signature_invalid", f.V(LicenseCodec.Assemble(b, "lic1", raw)).Code);
    }

    private static readonly BigInteger N = BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber);

    [Fact]
    public void High_s_twin_signature_is_refused_even_though_mathematically_valid()
    {
        var f = new F(); var b = LicenseCodec.Encode(F.Sub());
        var sig = F.Sign(f.Key, b);
        var s = new BigInteger(sig.AsSpan(32), isUnsigned: true, isBigEndian: true);
        var twin = (byte[])sig.Clone();
        var hi = (N - s).ToByteArray(isUnsigned: true, isBigEndian: true);
        Array.Clear(twin, 32, 32); hi.CopyTo(twin, 64 - hi.Length);
        Assert.True(f.Key.VerifyData(LicenseCodec.SigningInput(b), twin, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)); // the twin IS valid maths
        Assert.False(LicenseCodec.IsLowS(twin));
        var v = f.V(LicenseCodec.Assemble(b, "lic1", twin));
        Assert.Equal("license_signature_invalid", v.Code);
        AssertTrial(f.Ev(LicenseCodec.Assemble(b, "lic1", twin)), "license_signature_invalid");
    }

    [Fact]
    public void Wrong_curve_key_and_trailing_bytes_and_garbage_key_are_key_invalid()
    {
        var b = LicenseCodec.Encode(F.Sub());
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var f = new F(); var sig = F.Sign(f.Key, b); var file = LicenseCodec.Assemble(b, "lic1", sig);
        Assert.Equal("license_key_invalid", LicenseVerifier.Verify(file, F.Exp(), [new("lic1", p384.ExportSubjectPublicKeyInfo())], Now).Code);
        Assert.Equal("license_key_invalid", LicenseVerifier.Verify(file, F.Exp(), [new("lic1", [.. f.Key.ExportSubjectPublicKeyInfo(), (byte)0])], Now).Code);
        Assert.Equal("license_key_invalid", LicenseVerifier.Verify(file, F.Exp(), [new("lic1", [1, 2, 3])], Now).Code);
        using var rsa = RSA.Create(2048);
        Assert.Equal("license_key_invalid", LicenseVerifier.Verify(file, F.Exp(), [new("lic1", rsa.ExportSubjectPublicKeyInfo())], Now).Code);
    }

    [Fact]
    public void Reserved_other_purpose_key_is_refused_distinct_keys_per_purpose()
    {
        var f = new F(); var file = f.File(F.Sub());
        Assert.True(f.V(file, reserved: [new string('0', 64)]).Valid);
        Assert.Equal("license_key_invalid", f.V(file, reserved: [LicenseCodec.PublicKeyFingerprint(f.Key).ToLowerInvariant()]).Code);
    }

    [Fact]
    public void Signature_must_be_exactly_one_and_64_bytes()
    {
        var f = new F(); var file = f.File(F.Sub());
        Assert.Equal("license_malformed", f.V(file + "." + file[(file.IndexOf('.', 6) + 1)..]).Code);
        var b = LicenseCodec.Encode(F.Sub());
        Assert.Equal("license_malformed", f.V(LicenseCodec.Assemble(b, "lic1", new byte[63])).Code);
        Assert.Equal("license_malformed", f.V(LicenseCodec.Assemble(b, "lic1", new byte[65])).Code);
        Assert.Equal("license_malformed", f.V(LicenseCodec.Prefix + LicenseCodec.Base64UrlEncode(b)).Code);
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("HLIC1.")] [InlineData("HLIC2.aaaa.k:bbbb")] [InlineData("hlic1.aaaa.k:bbbb")] [InlineData("HLIC1.a.b.c")] [InlineData("HLIC1.!!!!.k:AAAA")] [InlineData("HLIC1.AAAA.:AAAA")] [InlineData("HLIC1.AAAA.k:AAAA=")]
    public void Malformed_input_is_refused_and_falls_to_trial(string? input)
    {
        var f = new F();
        Assert.False(f.V(input!).Valid);
        Assert.Equal(EntitlementMode.Trial, f.Ev(input).Mode);
    }

    [Fact]
    public void Oversize_file_is_refused()
    {
        var f = new F();
        Assert.Equal("license_malformed", f.V(LicenseCodec.Prefix + new string('A', LicenseCodec.MaxFileLength)).Code);
    }

    [Fact]
    public void Non_canonical_base64_with_trailing_bits_is_refused()
    {
        var f = new F(); var b = LicenseCodec.Encode(F.Sub());
        var enc = LicenseCodec.Base64UrlEncode(b);
        // a 1-byte payload tail encodes to 2 chars carrying 4 spare bits: setting them must be refused
        Assert.True(LicenseCodec.TryBase64UrlDecode("QQ", out _)); Assert.False(LicenseCodec.TryBase64UrlDecode("QR", out _));
        Assert.False(LicenseCodec.TryBase64UrlDecode(enc + "=", out _));
        Assert.False(LicenseCodec.TryBase64UrlDecode("QQ+/", out _)); Assert.False(LicenseCodec.TryBase64UrlDecode("Q Q", out _));
    }

    [Fact]
    public void Wrong_product_edition_installation_are_refused_and_bound_to_the_signed_payload()
    {
        var f = new F();
        Assert.Equal("license_wrong_product", f.V(f.File(F.Sub(product: "OTHER"))).Code);
        Assert.Equal("license_wrong_product", f.V(f.File(F.Sub()), F.Exp(product: "OTHER")).Code);
        Assert.Equal("license_wrong_edition", f.V(f.File(F.Sub(edition: "pro"))).Code);
        Assert.Equal("license_wrong_edition", f.V(f.File(F.Sub()), F.Exp(edition: "pro")).Code);
        Assert.Equal("license_wrong_installation", f.V(f.File(F.Sub(install: "other"))).Code);
        Assert.Equal("license_wrong_installation", f.V(f.File(F.Sub()), F.Exp(install: "other")).Code);
        Assert.Equal("license_wrong_installation", f.V(f.File(F.Sub(install: "")), F.Exp(install: "")).Code);
        AssertTrial(f.Ev(f.File(F.Sub(edition: "pro"))), "license_wrong_edition");
    }

    [Fact]
    public void Not_yet_valid_and_skew()
    {
        var f = new F();
        Assert.Equal("license_not_yet_valid", f.V(f.File(F.Sub(issued: Now.AddMinutes(10), nb: Now.AddMinutes(10)))).Code);
        Assert.Equal("license_not_yet_valid", f.V(f.File(F.Sub(issued: Now.AddSeconds(1), nb: Now.AddSeconds(1)))).Code); // issuedAt gets no skew
        Assert.True(f.V(f.File(F.Sub(issued: Now.AddDays(-1), nb: Now.AddSeconds(60)))).Valid);
        Assert.Equal("license_not_yet_valid", f.V(f.File(F.Sub(issued: Now.AddDays(-1), nb: Now.AddSeconds(61)))).Code);
    }

    [Fact]
    public void Inverted_windows_and_bad_shapes_are_refused()
    {
        var f = new F();
        Assert.Equal("license_window_invalid", f.V(f.File(F.Sub(end: Now.AddDays(-20)))).Code);
        Assert.Equal("license_window_invalid", f.V(f.File(F.Sub(issued: Now.AddDays(-1), nb: Now.AddDays(-2)))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { OwnedMajor = 1 })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { MaintenanceEnd = Now.AddDays(5) })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Perp() with { SubscriptionEnd = Now.AddDays(5) })).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Perp(owned: 0))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub(seats: 0))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub(seats: LicenseCodec.MaxSeats + 1))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub(mode: "unlimited"))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub(serial: 0))).Code);
        Assert.Equal("license_malformed", f.V(f.File(F.Sub() with { Kind = "lifetime" })).Code);
    }

    [Fact]
    public void Anti_downgrade_serial_below_the_highest_accepted_is_refused()
    {
        var f = new F();
        Assert.Equal("license_downgraded", f.V(f.File(F.Sub(serial: 9)), F.Exp(minSerial: 10)).Code);
        Assert.True(f.V(f.File(F.Sub(serial: 10)), F.Exp(minSerial: 10)).Valid);
        AssertTrial(f.Ev(f.File(F.Sub(serial: 9)), F.Exp(minSerial: 10)), "license_downgraded");
    }

    [Fact]
    public void Clock_regression_beyond_skew_fails_closed_and_never_lowers_the_high_water()
    {
        var f = new F(); var file = f.File(F.Sub());
        var hw = Now.AddDays(2);
        var e = f.Ev(file, F.Exp(hw: hw));
        AssertTrial(e, "license_clock_regression"); Assert.Equal(hw, e.NewHighWater);
        Assert.True(f.V(file, F.Exp(hw: Now.AddSeconds(60))).Valid);
        Assert.Equal("license_clock_regression", f.V(file, F.Exp(hw: Now.AddSeconds(61))).Code);
    }

    [Fact]
    public void High_water_advances_only_forward()
    {
        var f = new F(); var file = f.File(F.Sub());
        Assert.Equal(Now, f.Ev(file).NewHighWater);
        Assert.Equal(Now, f.Ev(file, F.Exp(hw: Now.AddSeconds(-5))).NewHighWater);
        Assert.Equal(Now.AddSeconds(30), f.Ev(file, F.Exp(hw: Now.AddSeconds(30))).NewHighWater);
    }

    [Fact]
    public void Subscription_active_then_read_only_after_expiry_with_drafts_kept_semantics()
    {
        var f = new F(); var file = f.File(F.Sub(end: Now.AddDays(1)));
        var live = f.Ev(file);
        Assert.Equal((EntitlementMode.Licensed, 5, true), (live.Mode, live.Seats, live.PostingAllowed));
        var end = Now.AddDays(1);
        Assert.Equal(EntitlementMode.Licensed, f.Ev(file, now: end.AddSeconds(-1)).Mode);
        var ro = f.Ev(file, now: end);
        Assert.Equal((EntitlementMode.ReadOnly, "license_subscription_expired", false), (ro.Mode, ro.Code, ro.PostingAllowed));
        Assert.Equal(EntitlementMode.ReadOnly, f.Ev(file, now: end.AddYears(5)).Mode);
    }

    [Fact]
    public void Perpetual_expired_maintenance_keeps_the_owned_version_but_not_a_newer_major()
    {
        var f = new F(); var file = f.File(F.Perp(maint: Now.AddDays(-30), owned: 2));
        var owned = f.Ev(file, F.Exp(major: 2));
        Assert.Equal((EntitlementMode.Licensed, "license_maintenance_expired", false, true), (owned.Mode, owned.Code, owned.MaintenanceActive, owned.PostingAllowed));
        Assert.Equal(EntitlementMode.Licensed, f.Ev(file, F.Exp(major: 1)).Mode);
        AssertTrial(f.Ev(file, F.Exp(major: 3)), "license_version_not_entitled");
        var live = f.File(F.Perp(maint: Now.AddDays(30), owned: 2));
        Assert.Equal(("license_active", true), (f.Ev(live, F.Exp(major: 3)).Code, f.Ev(live, F.Exp(major: 3)).MaintenanceActive));
        Assert.Equal(EntitlementMode.Licensed, f.Ev(file, now: Now.AddYears(30), e: F.Exp(major: 2)).Mode); // perpetual never goes read-only
    }

    [Fact]
    public void Missing_or_null_file_is_trial_never_unlimited()
    {
        var f = new F();
        foreach (var s in new string?[] { null, "", "garbage" }) { var e = f.Ev(s); Assert.Equal(EntitlementMode.Trial, e.Mode); Assert.Equal(TrialLimits.Users, e.Seats); Assert.Null(e.SeatMode); }
    }

    [Fact]
    public void Support_window_is_36_months()
    {
        var rel = new DateTimeOffset(2026, 1, 31, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2029, 1, 31, 0, 0, 0, TimeSpan.Zero), SupportWindow.EndOf(rel));
        Assert.True(SupportWindow.IsSupported(rel, SupportWindow.EndOf(rel).AddSeconds(-1)));
        Assert.False(SupportWindow.IsSupported(rel, SupportWindow.EndOf(rel)));
    }

    [Fact]
    public void Audit_values_are_sanitised_and_never_carry_file_or_key_material()
    {
        var f = new F(); var a = new Audit();
        f.V("HLIC1.secret-material\r\ninjected", a: a);
        var b = LicenseCodec.Encode(F.Sub(serial: 77));
        f.V(LicenseCodec.Assemble(b, "lic1", F.Sign(new F().Key, b)), a: a);
        Assert.All(a.E, e => { Assert.DoesNotContain("secret", e.Item1); Assert.Null(e.Item2); });
        Assert.Equal("a?b?", LicenseCodec.AuditSafe("a\nb\r"));
        Assert.Equal(32, LicenseCodec.AuditSafe(new string('x', 100)).Length);
    }

    [Fact]
    public void Verifier_never_throws_on_hostile_keys_or_input_and_surfaces_no_exception_text()
    {
        var f = new F();
        var v = LicenseVerifier.Verify(f.File(F.Sub()), F.Exp(), null!, Now);
        Assert.False(v.Valid); Assert.Equal("license_verification_error", v.Code);
        Assert.Equal(EntitlementMode.Trial, LicenseEvaluator.Evaluate(f.File(F.Sub()), F.Exp(), null!, Now).Mode);
    }

    [Fact]
    public void Licence_for_one_installation_does_not_verify_on_another()
    {
        var f = new F(); var file = f.File(F.Sub());
        AssertTrial(f.Ev(file, F.Exp(install: "55555555-5555-5555-5555-555555555555")), "license_wrong_installation");
    }

    [Fact]
    public void Nothing_in_production_constructs_or_references_the_licence_verifier_outside_its_own_folder()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var re = new Regex(@"\b(LicenseVerifier|LicenseEvaluator|LicenseCodec|LicenseExpectation|LicensePublicKey|LicensePayload|ILicenseAuditSink|EntitlementMode|Entitlement|TrialLimits|SupportWindow)\b");
        var sep = Path.DirectorySeparatorChar;
        var hits = Directory.EnumerateFiles(Path.Combine(root!, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains(sep + "obj" + sep) && !p.Contains(sep + "bin" + sep) && !p.Contains(sep + "Licensing" + sep))
            .Where(p => re.IsMatch(File.ReadAllText(p))).Select(Path.GetFileName).ToList();
        Assert.Empty(hits);
        // no registration anywhere in non-comment code of the Api and Admin hosts either
        foreach (var host in new[] { "Hasm.Api", "Hasm.Admin" })
            Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(root!, "src", "backend", host), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(sep + "obj" + sep)), p => File.ReadAllText(p).Contains("Licensing"));
    }
}
