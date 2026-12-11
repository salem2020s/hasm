using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hasm.Licensing.Contracts;

namespace Hasm.Licensing.Service.Tests;

/// <summary>
/// GOLDEN VECTORS of the entitlement format v2 (<c>tests/licensing/vectors/entitlement-v2.json</c>): signed with THROWAWAY keys (only the public keys are in the file; the private keys never leave the generator run).
/// The service tests verify every case with <see cref="EntitlementVerifier"/>; the application-side verifier suite loads the SAME file and must reach the same code for each case (no reference between the code bases).
/// Regenerate (only when the format intentionally changes) with HASM_REGENERATE_VECTORS=1.
/// </summary>
public class VectorTests
{
    private static string VectorPath([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "vectors", "entitlement-v2.json"));
    private static readonly string Now = "2027-03-01T10:00:00Z";
    private static readonly string Thumb = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("vector-installation-key"))).ToLowerInvariant();

    private static EntitlementPayload Perp() => new("2", "HASM", "lic-0001-aaaa-bbbb-cccc", "act-0001-aaaa-bbbb-cccc", "2", "perpetual", "standalone", "inst-vector-0001", Thumb, "standard", "multi_currency,reports", "3", "named", "5", "none", "1",
        "2028-01-01T00:00:00Z", "2029-01-01T00:00:00Z", "", "", "", "", "", "2027-03-01T09:00:00Z", "2027-03-01T09:00:00Z");
    private static EntitlementPayload Sub() => Perp() with { Model = "subscription", SeatMode = "concurrent", Seats = "2", PermanentMajor = "0", UpdatesUntil = "", SupportUntil = "", PaidThrough = "2028-03-01T00:00:00Z", ExpiryGraceDays = "30", VerifyIntervalDays = "30", OfflineGraceDays = "60", RenewalNoticeDays = "30" };

    private sealed record Case(string Name, string File, string Expect, JsonObject? Expectation = null, string[]? AllowList = null);

    private static string Sign(ECDsa key, string keyId, byte[] payload, string domain = SigningDomains.Entitlement, bool highS = false, bool lowS = true)
    {
        var sig = key.SignData(Canon.Message(domain, payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        if (lowS) sig = P256.NormalizeLowS(sig);
        if (highS) { var l = P256.NormalizeLowS(sig); sig = FlipS(l); }
        return Envelopes.Encode(Envelopes.EntitlementPrefix, payload, keyId, sig);
    }

    private static byte[] FlipS(byte[] low)
    {
        var n = System.Numerics.BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber);
        var s = new System.Numerics.BigInteger(low.AsSpan(32), true, true); var b = (n - s).ToByteArray(true, true);
        var r = (byte[])low.Clone(); Array.Clear(r, 32, 32); b.CopyTo(r, 64 - b.Length); return r;
    }

    private static JsonObject Exp(Action<JsonObject> f) { var o = DefaultExpectation(); f(o); return o; }
    private static JsonObject DefaultExpectation() => new() { ["product"] = "HASM", ["edition"] = "standard", ["deployment"] = "standalone", ["installationId"] = "inst-vector-0001", ["installationKeyThumbprint"] = Thumb, ["activationId"] = "act-0001-aaaa-bbbb-cccc", ["minSerial"] = 1, ["highWater"] = null };

    private static (JsonObject Doc, List<Case> Cases) Generate()
    {
        using var k1 = ECDsa.Create(ECCurve.NamedCurves.nistP256); using var k2 = ECDsa.Create(ECCurve.NamedCurves.nistP256); using var rogue = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string S(EntitlementPayload p, string id = "vec-key-1", bool high = false, string domain = SigningDomains.Entitlement) => Sign(k1, id, p.ToCanonicalBytes(), domain, high);
        var good = S(Perp());
        var cases = new List<Case>();
        void Add(string n, string file, string expect, JsonObject? ex = null, string[]? allow = null) => cases.Add(new(n, file, expect, ex, allow));
        Add("valid_perpetual", good, "license_valid");
        Add("valid_subscription", S(Sub()), "license_valid");
        Add("valid_not_before_within_skew", S(Perp() with { NotBefore = "2027-03-01T10:00:30Z" }), "license_valid");
        var compBytes = Perp().ToCanonicalBytes();
        var compFile = Sign(k2, "vec-key-2", compBytes);
        var compHash = EntitlementVerifier.PayloadHash(compBytes);
        Add("valid_compromised_key_with_payload_hash_allow_list", compFile, "license_valid", null, [compHash]);
        Add("compromised_key_without_allow_list", compFile, "license_key_revoked");
        Add("compromised_key_allow_list_other_payload_hash", compFile, "license_key_revoked", null, [EntitlementVerifier.PayloadHash(Perp() with { Serial = "1" } is var o1 ? o1.ToCanonicalBytes() : [])]);
        Add("compromised_key_allow_listed_pair_but_forged_installation_key", Sign(k2, "vec-key-2", (Perp() with { InstallationKey = new string('b', 64), Seats = "100000", PermanentMajor = "99" }).ToCanonicalBytes()), "license_key_revoked", Exp(o => o["installationKeyThumbprint"] = new string('b', 64)), [compHash]);
        Add("compromised_key_first_import_refused_even_when_allow_listed", compFile, "license_key_revoked", Exp(o => o["activationId"] = null), [compHash]);
        Add("valid_activation_unknown_first_import", good, "license_valid", Exp(o => o["activationId"] = null));
        // envelope and encoding
        Add("empty_file", "", "license_malformed");
        Add("old_prefix_hlic1", "HLIC1." + good[6..], "license_malformed");
        Add("oversize", good + new string('A', 9000), "license_malformed");
        Add("extra_dot", good + ".x", "license_malformed");
        Add("padded_base64_payload", good.Replace(".vec-key-1:", "=.vec-key-1:"), "license_malformed");
        var payloadB64 = good[6..good.IndexOf('.', 6)];
        var last = payloadB64[^1]; var alt = "AQgw"[("AQgw".Contains(last) ? "AQgw".IndexOf(last) + 1 : 0) % 4];
        Add("non_canonical_base64_tail", good.Replace(payloadB64 + ".", payloadB64[..^1] + (last == 'A' ? 'B' : 'A') + "."), "license_malformed");
        // a 64-byte signature leaves 4 unused bits in its last base64 character: flipping the lowest one decodes to the SAME bytes in a lenient decoder, so only a strict decoder refuses it
        const string Alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
        Add("non_canonical_base64_signature_tail", good[..^1] + Alpha[Alpha.IndexOf(good[^1]) ^ 1], "license_malformed");
        Add("pretty_json_signed", Sign(k1, "vec-key-1", Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Perp().ToCanonicalBytes()).Replace(",", ", "))), "license_malformed");
        Add("missing_field", Sign(k1, "vec-key-1", Encoding.UTF8.GetBytes("{\"format\":\"2\"}")), "license_malformed");
        Add("fractional_second_time", S(Perp() with { IssuedAt = "2027-03-01T09:00:00.5Z" }), "license_malformed");
        Add("bad_key_id_chars", good.Replace(".vec-key-1:", ".vec key:"), "license_malformed");
        // signature
        Add("tampered_payload_old_signature", good.Replace(payloadB64, Canon.B64(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Perp().ToCanonicalBytes()).Replace("lic-0001", "lic-0002")))), "license_signature_invalid");
        Add("wrong_domain", S(Perp(), domain: SigningDomains.Status), "license_signature_invalid");
        Add("high_s", S(Perp(), high: true), "license_signature_invalid");
        Add("signed_by_other_key", Sign(rogue, "vec-key-1", Perp().ToCanonicalBytes()), "license_signature_invalid");
        Add("unknown_key_id", S(Perp(), id: "no-such-key"), "license_unknown_key");
        // bindings (in verifier order)
        Add("wrong_product_signed", S(Perp() with { Product = "OTHER" }), "license_wrong_product");
        Add("lowercase_product_signed", S(Perp() with { Product = "hasm" }), "license_wrong_product");
        Add("wrong_edition_expectation", good, "license_wrong_edition", Exp(o => o["edition"] = "pro"));
        Add("wrong_deployment_expectation", good, "license_wrong_deployment", Exp(o => o["deployment"] = "server"));
        Add("unknown_deployment_signed", S(Perp() with { Deployment = "cloud" }), "license_wrong_deployment");
        Add("wrong_installation", good, "license_wrong_installation", Exp(o => o["installationId"] = "inst-other-0002"));
        Add("wrong_key_binding", good, "license_wrong_key_binding", Exp(o => o["installationKeyThumbprint"] = new string('a', 64)));
        Add("uppercase_key_binding_signed", S(Perp() with { InstallationKey = Thumb.ToUpperInvariant() }), "license_wrong_key_binding");
        Add("wrong_activation", good, "license_wrong_activation", Exp(o => o["activationId"] = "act-9999-aaaa-bbbb-cccc"));
        Add("downgraded_serial", good, "license_downgraded", Exp(o => o["minSerial"] = 3));
        Add("issued_in_future", S(Perp() with { IssuedAt = "2027-03-01T11:00:00Z", NotBefore = "2027-03-01T11:00:00Z" }), "license_not_yet_valid");
        Add("not_before_beyond_skew", S(Perp() with { NotBefore = "2027-03-01T10:01:30Z" }), "license_not_yet_valid");
        Add("high_water_clock_rollback_still_valid", good, "license_valid", Exp(o => o["highWater"] = "2027-02-01T00:00:00Z"));
        Add("expectation_thumbprint_not_hex", good, "license_expectation_invalid", Exp(o => o["installationKeyThumbprint"] = "XYZ"));
        Add("expectation_empty_edition", good, "license_expectation_invalid", Exp(o => o["edition"] = ""));
        // shape and numeric bounds (signed correctly, still refused)
        Add("short_licence_id", S(Perp() with { LicenceId = "abc" }), "license_malformed");
        Add("edition_empty", S(Perp() with { Edition = "" }), "license_wrong_edition");
        Add("seats_zero", S(Perp() with { Seats = "0" }), "license_malformed");
        Add("seats_over_limit", S(Perp() with { Seats = "100001" }), "license_malformed");
        Add("seats_plus_sign", S(Perp() with { Seats = "+5" }), "license_malformed");
        Add("companies_over_limit", S(Perp() with { MaxCompanies = "10001" }), "license_malformed");
        Add("serial_zero", S(Perp() with { Serial = "0" }), "license_malformed");
        Add("serial_leading_zero", S(Perp() with { Serial = "02" }), "license_malformed");
        Add("bad_model", S(Perp() with { Model = "lifetime" }), "license_malformed");
        Add("bad_seat_mode", S(Perp() with { SeatMode = "floating" }), "license_malformed");
        Add("bad_client_activation", S(Perp() with { ClientActivation = "maybe" }), "license_malformed");
        Add("features_unsorted", S(Perp() with { Features = "reports,multi_currency" }), "license_malformed");
        Add("features_duplicate", S(Perp() with { Features = "reports,reports" }), "license_malformed");
        Add("features_uppercase", S(Perp() with { Features = "Reports" }), "license_malformed");
        Add("perpetual_major_zero", S(Perp() with { PermanentMajor = "0" }), "license_malformed");
        Add("perpetual_major_100", S(Perp() with { PermanentMajor = "100" }), "license_malformed");
        Add("perpetual_major_leading_zero", S(Perp() with { PermanentMajor = "01" }), "license_malformed");
        Add("perpetual_with_paid_through", S(Perp() with { PaidThrough = "2028-03-01T00:00:00Z" }), "license_malformed");
        Add("perpetual_with_grace_days", S(Perp() with { ExpiryGraceDays = "30" }), "license_malformed");
        Add("perpetual_missing_updates_until", S(Perp() with { UpdatesUntil = "" }), "license_malformed");
        Add("perpetual_missing_support_until", S(Perp() with { SupportUntil = "" }), "license_malformed");
        Add("serial_leading_space", S(Perp() with { Serial = " 2" }), "license_malformed");
        Add("serial_beyond_int32_is_valid", S(Perp() with { Serial = "4294967296" }), "license_valid");
        Add("serial_beyond_int64", S(Perp() with { Serial = "9223372036854775808" }), "license_malformed");
        Add("key_id_64_chars_unknown", S(Perp(), id: new string('k', 64)), "license_unknown_key");
        Add("key_id_65_chars", S(Perp(), id: new string('k', 65)), "license_malformed");
        Add("verify_interval_zero_subscription", S(Sub() with { VerifyIntervalDays = "0" }), "license_malformed");
        Add("subscription_with_updates_until", S(Sub() with { UpdatesUntil = "2028-01-01T00:00:00Z" }), "license_malformed");
        Add("subscription_with_support_until", S(Sub() with { SupportUntil = "2029-01-01T00:00:00Z" }), "license_malformed");
        Add("subscription_major_nonzero", S(Sub() with { PermanentMajor = "1" }), "license_malformed");
        Add("subscription_missing_paid_through", S(Sub() with { PaidThrough = "" }), "license_malformed");
        Add("subscription_verify_interval_zero", S(Sub() with { VerifyIntervalDays = "0" }), "license_malformed");
        Add("subscription_days_over_limit", S(Sub() with { OfflineGraceDays = "3651" }), "license_malformed");
        Add("subscription_missing_grace", S(Sub() with { ExpiryGraceDays = "" }), "license_malformed");
        Add("issued_after_not_before", S(Perp() with { IssuedAt = "2027-03-01T09:30:00Z" , NotBefore = "2027-03-01T09:00:00Z" }), "license_window_invalid");
        Add("subscription_not_before_at_paid_through", S(Sub() with { PaidThrough = "2027-03-01T09:00:00Z" }), "license_window_invalid");
        var doc = new JsonObject
        {
            ["format"] = "hasm-entitlement-vectors/1",
            ["note"] = "Signed with throwaway keys; only public keys are listed. Application-side and service-side verifiers must produce the stated code for every case (code order of the verifier: malformed, signature, key, product, edition, deployment, installation, key binding, activation, shape, window, downgrade, not yet valid).",
            ["now"] = Now,
            ["keys"] = new JsonArray(
                new JsonObject { ["keyId"] = "vec-key-1", ["spki"] = Canon.B64(k1.ExportSubjectPublicKeyInfo()), ["compromised"] = false },
                new JsonObject { ["keyId"] = "vec-key-2", ["spki"] = Canon.B64(k2.ExportSubjectPublicKeyInfo()), ["compromised"] = true }),
            ["expectation"] = DefaultExpectation(),
        };
        var arr = new JsonArray();
        foreach (var c in cases)
        {
            var o = new JsonObject { ["name"] = c.Name, ["file"] = c.File, ["expect"] = c.Expect };
            if (c.Expectation is not null) o["expectation"] = c.Expectation.DeepClone();
            if (c.AllowList is not null) o["allowList"] = new JsonArray(c.AllowList.Select(a => (JsonNode)a).ToArray());
            arr.Add(o);
        }
        doc["cases"] = arr;
        return (doc, cases);
    }

    [Fact]
    public void Regenerate_vectors_when_explicitly_requested()
    {
        if (Environment.GetEnvironmentVariable("HASM_REGENERATE_VECTORS") != "1") return;
        File.WriteAllText(VectorPath(), Generate().Doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    private static string? Str(JsonNode? n) => n is null ? null : n.GetValue<string>();

    private static EntitlementExpectation Expectation(JsonNode e) => new(Str(e["product"])!, Str(e["edition"])!, Str(e["deployment"])!, Str(e["installationId"])!, Str(e["installationKeyThumbprint"])!, Str(e["activationId"]),
        e["minSerial"]!.GetValue<long>(), Str(e["highWater"]) is { } h ? DateTime.Parse(h, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal) : null);

    [Fact]
    public void Every_golden_vector_gets_its_expected_result()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "vectors", "entitlement-v2.json");
        var doc = JsonNode.Parse(File.ReadAllText(path))!;
        var now = DateTime.Parse(Str(doc["now"])!, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        var keys = doc["keys"]!.AsArray().Select(k => new TrustedKey(Str(k!["keyId"])!, Canon.TryFromB64(Str(k["spki"])!)!, k["compromised"]!.GetValue<bool>() ? KeyState.Compromised : KeyState.Active)).ToList();
        var cases = doc["cases"]!.AsArray();
        Assert.True(cases.Count >= 60);
        var failures = new List<string>();
        foreach (var c in cases)
        {
            var exp = Expectation(c!["expectation"] ?? doc["expectation"]!);
            var allow = c["allowList"]?.AsArray().Select(a => a!.GetValue<string>()).ToHashSet();
            var r = EntitlementVerifier.Verify(Str(c["file"]), exp, keys, now, allow);
            if (r.Code != Str(c["expect"])) failures.Add($"{Str(c["name"])}: expected {Str(c["expect"])} got {r.Code}");
        }
        Assert.Empty(failures);
        // the file really contains both valid and invalid cases and no private key material
        Assert.Contains(cases, c => Str(c!["expect"]) == "license_valid");
        Assert.DoesNotContain("PRIVATE", File.ReadAllText(path));
    }

    [Fact]
    public void Committed_vectors_equal_a_fresh_generation_in_structure()
    {
        // keys differ per generation, so compare the case NAMES and expected codes: a new rule needs a new vector and a deliberate regeneration
        var doc = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", "entitlement-v2.json")))!;
        var committed = doc["cases"]!.AsArray().Select(c => Str(c!["name"]) + "=" + Str(c["expect"])).ToList();
        Assert.Equal(Generate().Cases.Select(c => c.Name + "=" + c.Expect).ToList(), committed);
    }
}
