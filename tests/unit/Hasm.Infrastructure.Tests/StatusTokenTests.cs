using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Licensing;
using Hasm.Infrastructure.Licensing.State;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.2 L1 remainder + L6 client acceptance (inert, migration-free): HSTS2 status token verifier and its import into the licence state. Throwaway keys only.</summary>
public class StatusTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string Install = "HI-0123456789ABCDEF0123456789ABCDEF";
    private const string Act = "act-11111111-2222";
    private const string Lic = "lic-aaaa-bbbb";
    private static readonly string Thumb = new('a', 64);
    private static readonly TrustedBuild Build1 = new("HASM", "standard", "standalone", 1, Now.AddDays(-500));

    private sealed class Clock(DateTimeOffset t) : TimeProvider { public DateTimeOffset T = t; public override DateTimeOffset GetUtcNow() => T; }
    private sealed class Binding : IInstallationBinding
    {
        public string InstallationId => Install; public string KeyThumbprint => Thumb;
        public bool ProvesPossessionOf(string t) => t == Thumb;
    }
    private sealed class Store : ILicenceStateStore
    {
        public PersistedLicenceState? Value; public int Saves;
        public PersistedLicenceState? Load() => Value;
        public bool TrySave(PersistedLicenceState? expected, PersistedLicenceState next)
        {
            if (!Equals(expected ?? PersistedLicenceState.Empty, Value ?? PersistedLicenceState.Empty)) return false;
            Saves++; Value = next; return true;
        }
    }

    private sealed class Rig
    {
        public readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public readonly Store St = new(); public readonly Clock C = new(Now);
        public IReadOnlyList<EntitlementPublicKey> Keys => [new("lic-2026-1", Key.ExportSubjectPublicKeyInfo())];
        public LicenceStateService Svc() => new(Build1, AppEditionCatalogue.Release1, Keys, new Binding(), St, C);
        public string Ent(EntitlementPayload p)
        {
            var b = EntitlementCodec.Encode(p);
            while (true) { var s = Key.SignData(EntitlementCodec.SigningInput(b), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (EntitlementCodec.IsLowS(s)) return EntitlementCodec.Assemble(b, "lic-2026-1", s); }
        }
        public string Tok(StatusTokenPayload p, string keyId = "lic-2026-1", ECDsa? k = null) => Tok(StatusTokenVerifier.Encode(p), keyId, k);
        public string Tok(byte[] payload, string keyId = "lic-2026-1", ECDsa? k = null)
        {
            while (true) { var s = (k ?? Key).SignData(StatusTokenVerifier.SigningInput(payload), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); if (EntitlementCodec.IsLowS(s)) return StatusTokenVerifier.Assemble(payload, keyId, s); }
        }
    }

    private static EntitlementPayload Sub(long serial = 5, DateTimeOffset? paid = null) =>
        new("HASM", Lic, Act, serial, "subscription", "standalone", Install, Thumb, "standard", "", 2, "concurrent", 5, "none", 0, null, null, paid ?? Now.AddDays(300), 30, 30, 60, 30, Now.AddDays(-10), Now.AddDays(-10));
    private static EntitlementPayload Perp() =>
        new("HASM", Lic, Act, 5, "perpetual", "standalone", Install, Thumb, "standard", "", 2, "concurrent", 5, "none", 1, Now.AddDays(-30), Now.AddDays(300), null, null, null, null, null, Now.AddDays(-400), Now.AddDays(-400));
    private static StatusTokenPayload Tp(string status = "good", DateTimeOffset? server = null, DateTimeOffset? paid = null) =>
        new(Lic, Act, Thumb, status, server ?? Now, paid ?? Now.AddDays(300), (server ?? Now).AddDays(30), (server ?? Now).AddDays(90));

    private static StatusTokenVerdict V(Rig r, string? t, EntitlementPayload? e = null, DateTimeOffset? now = null, StatusTokenInfo? prev = null, DateTimeOffset? hw = null, IReadOnlyList<EntitlementPublicKey>? keys = null, IReadOnlyCollection<string>? reserved = null)
        => StatusTokenVerifier.Verify(t, e ?? Sub(), keys ?? r.Keys, now ?? Now, prev, hw, reserved);

    [Fact]
    public void A_valid_token_is_accepted_with_exact_fields()
    {
        var r = new Rig(); var v = V(r, r.Tok(Tp("suspended")));
        Assert.True(v.Valid); Assert.Equal("status_token_valid", v.Code);
        Assert.Equal(new StatusTokenInfo(Now, Now.AddDays(300), Now.AddDays(30), Now.AddDays(90), "suspended", Lic, Act, Thumb), v.Info);
        foreach (var s in new[] { "good", "cancelled" }) Assert.True(V(r, r.Tok(Tp(s))).Valid);
    }

    public static IEnumerable<object[]> Fields() => new[] { "format", "licenceId", "activationId", "installationKey", "status", "serverTime", "paidThrough", "checkAfter", "offlineUntil" }.Select(n => new object[] { n });

    [Theory, MemberData(nameof(Fields))]
    public void Tampering_any_signed_field_is_refused(string field)
    {
        var r = new Rig(); var b = StatusTokenVerifier.Encode(Tp()); var sigged = r.Tok(b);
        var text = Encoding.UTF8.GetString(b);
        var m = Regex.Match(text, "\"" + field + "\":\"([^\"]*)\"");
        var val = m.Groups[1].Value; var repl = val[..^1] + (val[^1] == '1' ? "2" : "1");
        var tampered = Encoding.UTF8.GetBytes(text.Replace(m.Value, "\"" + field + "\":\"" + repl + "\""));
        var parts = sigged[StatusTokenVerifier.Prefix.Length..].Split('.');
        var file = StatusTokenVerifier.Prefix + EntitlementCodec.Base64UrlEncode(tampered) + "." + parts[1];
        var v = V(r, file);
        Assert.False(v.Valid); Assert.Null(v.Info);
        Assert.Contains(v.Code, new[] { "status_token_signature_invalid", "status_token_malformed" });
    }

    [Fact]
    public void An_authentic_bound_token_with_an_unknown_status_fails_closed_to_suspended()
    {
        var r = new Rig();
        foreach (var st in new[] { "revoked", "GOOD", "Good", "g\u043eod" /* Cyrillic o */, "good\u0301" /* combining mark */, "good ", "active" })
        {
            var v = V(r, r.Tok(Tp(st)));
            Assert.True(v.Valid, st); Assert.Equal(st, v.Info!.Status);
            Assert.Equal(SubscriptionState.Suspended, SubscriptionStateMachine.Evaluate(Sub(), v.Info, Now)); // read-only, never Full
        }
        var (rr, svc) = Imported(); var u = new UsageSnapshot(1, 1, 1, 1, 0, true);
        Assert.True(svc.ImportStatusToken(rr.Tok(Tp("revoked"))).Accepted);
        Assert.Equal(SubscriptionState.Suspended, svc.Current(u).SubscriptionState);
        rr.C.T = Now.AddMinutes(1);
        Assert.True(svc.ImportStatusToken(rr.Tok(Tp("good", Now.AddMinutes(1)))).Accepted);
        Assert.Equal(Capability.Full, svc.Current(u).Capability);
    }

    [Fact]
    public void Signed_tokens_with_empty_status_or_bad_ids_are_refused_after_authenticity()
    {
        var r = new Rig();
        Assert.Equal("status_token_malformed", V(r, r.Tok(Tp(""))).Code);
        Assert.Equal("status_token_malformed", V(r, r.Tok(Tp(new string('x', 33)))).Code);
        Assert.Equal("status_token_malformed", V(r, r.Tok(Tp() with { LicenceId = "short" })).Code);
        Assert.Equal("status_token_malformed", V(r, r.Tok(Tp() with { InstallationKey = new string('A', 64) })).Code);
    }

    [Fact]
    public void Bindings_to_the_verified_entitlement_are_enforced()
    {
        var r = new Rig();
        Assert.Equal("status_token_wrong_licence", V(r, r.Tok(Tp() with { LicenceId = "lic-other-1" })).Code);
        Assert.Equal("status_token_wrong_activation", V(r, r.Tok(Tp() with { ActivationId = "act-99999999-0000" })).Code);
        Assert.Equal("status_token_wrong_key_binding", V(r, r.Tok(Tp() with { InstallationKey = new string('b', 64) })).Code);
        Assert.Equal("status_token_not_applicable", V(r, r.Tok(Tp()), Perp()).Code);
        Assert.Equal("status_token_verification_error", StatusTokenVerifier.Verify(r.Tok(Tp()), null, r.Keys, Now).Code);
    }

    [Fact]
    public void Key_confusion_unknown_wrong_compromised_reserved_and_domain_separation()
    {
        var r = new Rig();
        Assert.Equal("status_token_unknown_key", V(r, r.Tok(Tp(), "lic-2026-2")).Code);
        Assert.Equal("status_token_signature_invalid", V(r, r.Tok(Tp(), "lic-2026-1", ECDsa.Create(ECCurve.NamedCurves.nistP256))).Code); // other key under the known id
        var comp = new[] { new EntitlementPublicKey("lic-2026-1", r.Key.ExportSubjectPublicKeyInfo(), true) };
        Assert.Equal("status_token_key_revoked", V(r, r.Tok(Tp()), keys: comp).Code);
        var fp = EntitlementCodec.PublicKeyFingerprint(r.Key);
        Assert.Equal("status_token_key_invalid", V(r, r.Tok(Tp()), reserved: [fp]).Code);
        Assert.Equal("status_token_key_invalid", V(r, r.Tok(Tp()), keys: [.. r.Keys, .. r.Keys]).Code); // duplicate id
        Assert.Equal("status_token_key_invalid", V(r, r.Tok(Tp()), keys: [new("lic-2026-1", r.Key.ExportSubjectPublicKeyInfo()), new("lic-alias", r.Key.ExportSubjectPublicKeyInfo(), true)]).Code); // same key under two ids (alias of a compromised key)
        Assert.Equal("status_token_key_invalid", V(r, r.Tok(Tp()), keys: [new("bad.id", r.Key.ExportSubjectPublicKeyInfo())]).Code);
        Assert.Equal("status_token_key_invalid", V(r, r.Tok(Tp()), keys: [new("lic-2026-1", [1, 2, 3])]).Code);
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Assert.Equal("status_token_key_invalid", V(r, r.Tok(Tp()), keys: [new("lic-2026-1", p384.ExportSubjectPublicKeyInfo())]).Code);
        // an ENTITLEMENT signature (entitlement domain) over the token payload never verifies a token
        var b = StatusTokenVerifier.Encode(Tp());
        var es = r.Key.SignData(EntitlementCodec.SigningInput(b), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        while (!EntitlementCodec.IsLowS(es)) es = r.Key.SignData(EntitlementCodec.SigningInput(b), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        Assert.Equal("status_token_signature_invalid", V(r, StatusTokenVerifier.Assemble(b, "lic-2026-1", es)).Code);
        // and a token is never accepted as an entitlement
        var asEnt = r.Tok(Tp()).Replace("HSTS2.", "HLIC2.");
        Assert.False(EntitlementVerifier.Verify(asEnt, new("HASM", "standard", "standalone", Install, Thumb, Act, 0, null), r.Keys, Now).Valid);
    }

    [Fact]
    public void High_s_twin_signature_is_refused()
    {
        var r = new Rig(); var b = StatusTokenVerifier.Encode(Tp());
        var s = r.Key.SignData(StatusTokenVerifier.SigningInput(b), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var n = new System.Numerics.BigInteger(Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551"), true, true);
        var sv = new System.Numerics.BigInteger(s.AsSpan(32), true, true);
        var other = n - sv; var ob = other.ToByteArray(true, true); var twin = new byte[64]; s.AsSpan(0, 32).CopyTo(twin); ob.CopyTo(twin, 64 - ob.Length);
        var low = EntitlementCodec.IsLowS(s) ? s : twin; var high = EntitlementCodec.IsLowS(s) ? twin : s;
        Assert.True(V(r, StatusTokenVerifier.Assemble(b, "lic-2026-1", low)).Valid);
        Assert.Equal("status_token_signature_invalid", V(r, StatusTokenVerifier.Assemble(b, "lic-2026-1", high)).Code);
    }

    [Fact]
    public void Truncation_oversize_whitespace_and_framing_are_refused_at_every_prefix()
    {
        var r = new Rig(); var t = r.Tok(Tp());
        for (var i = 0; i < t.Length; i++) Assert.False(V(r, t[..i]).Valid, "prefix " + i);
        Assert.False(V(r, t + "x").Valid); Assert.False(V(r, t + "\n").Valid); Assert.False(V(r, " " + t).Valid); Assert.False(V(r, t.ToLowerInvariant()).Valid);
        Assert.False(V(r, null).Valid); Assert.False(V(r, "").Valid);
        Assert.Equal("status_token_malformed", V(r, "HSTS2." + new string('A', 9000)).Code);
        Assert.Equal("status_token_malformed", V(r, t.Replace("HSTS2.", "HSTS1.")).Code);
        Assert.Equal("status_token_malformed", V(r, t + ".extra").Code);
        Assert.Equal("status_token_malformed", V(r, t.Replace(':', ';')).Code);
        Assert.Equal("status_token_malformed", V(r, t.Replace("=", "")+"=").Code);
        Assert.Equal("status_token_malformed", V(r, "HSTS2.éم." + "x:y").Code); // non-ASCII
    }

    [Fact]
    public void Non_canonical_payloads_are_refused_even_when_signed()
    {
        var r = new Rig(); var good = Encoding.UTF8.GetString(StatusTokenVerifier.Encode(Tp()));
        foreach (var bad in new[] { " " + good, good.Replace("{\"format\":\"2\",", "{ \"format\":\"2\","), good.Replace("\"status\":\"good\"", "\"status\":\"go\\u006fd\""),
            good.TrimEnd('}') + ",\"extra\":\"1\"}", good.Replace("\"format\":\"2\"", "\"format\":\"3\""), good.Replace("\"serverTime\":\"", "\"serverTime\":\"x"),
            good.Replace("{\"format\":\"2\",\"licenceId\"", "{\"licenceId\"").Replace("\"activationId\"", "\"format\":\"2\",\"activationId\""), "[]", "null", "{}" })
            Assert.Equal("status_token_malformed", V(r, r.Tok(Encoding.UTF8.GetBytes(bad))).Code);
        Assert.Equal("status_token_malformed", V(r, r.Tok([0xFF, 0xFE, 0x00])).Code);
        Assert.Equal("status_token_malformed", V(r, r.Tok(Encoding.UTF8.GetBytes(good.Replace("2026-12-11T12:00:00Z", "2026-12-11T12:00:00+00:00")))).Code);
    }

    [Fact]
    public void Replay_of_an_older_token_is_refused_equal_time_only_when_identical_and_clock_rollback_gains_nothing()
    {
        var r = new Rig(); var older = r.Tok(Tp("good", Now.AddDays(-5)));
        var stored = V(r, r.Tok(Tp("suspended", Now))).Info!;
        Assert.Equal("status_token_stale", V(r, older, prev: stored).Code);
        // same signed second: identical content is an idempotent re-import; different content (a "good" over a "suspended") is refused
        Assert.True(V(r, r.Tok(Tp("suspended", Now)), prev: stored).Valid);
        Assert.Equal("status_token_stale", V(r, r.Tok(Tp("good", Now)), prev: stored).Code);
        Assert.Equal("status_token_stale", V(r, r.Tok(Tp("suspended", Now, Now.AddDays(301))), prev: stored).Code);
        Assert.True(V(r, r.Tok(Tp("good", Now.AddSeconds(1))), prev: stored, now: Now.AddSeconds(1)).Valid);
        // a clock moved far back: still verified (signed times; no clock refusal) and t_eff never drops below the high-water
        var v = V(r, r.Tok(Tp("good", Now)), now: Now.AddYears(-3), hw: Now.AddMinutes(10));
        Assert.True(v.Valid); Assert.Equal(Now.AddMinutes(10), v.EffectiveTime);
        Assert.Equal(Now.AddMinutes(30), V(r, r.Tok(Tp("good", Now.AddMinutes(30)))).EffectiveTime);
    }

    [Fact]
    public void Server_time_window_and_future_bound_are_enforced_at_the_boundaries()
    {
        var r = new Rig(); var e = Sub(); // issuedAt = Now - 10 days
        var skew = StatusTokenVerifier.ServerTimeSkew;
        Assert.Equal(TimeSpan.FromHours(1), skew);
        Assert.True(V(r, r.Tok(Tp("good", Now + skew))).Valid);
        Assert.Equal("status_token_not_yet_valid", V(r, r.Tok(Tp("good", Now + skew + TimeSpan.FromSeconds(1)))).Code);
        Assert.Equal("status_token_not_yet_valid", V(r, r.Tok(Tp("good", Now.AddYears(50)))).Code);
        Assert.Equal("status_token_not_yet_valid", V(r, r.Tok(Tp("good", Now.AddYears(50)) with { CheckAfter = Now.AddYears(50), OfflineUntil = Now.AddYears(51) })).Code);
        Assert.True(V(r, r.Tok(Tp("good", Now.AddDays(3))), hw: Now.AddDays(3)).Valid);
        Assert.Equal("status_token_not_yet_valid", V(r, r.Tok(Tp("good", Now.AddDays(3))), now: Now.AddYears(-2)).Code);
        Assert.True(V(r, r.Tok(Tp("good", e.IssuedAt))).Valid);
        Assert.Equal("status_token_window_invalid", V(r, r.Tok(Tp("good", e.IssuedAt.AddSeconds(-1)))).Code);
        Assert.Equal("status_token_window_invalid", V(r, r.Tok(Tp("good", e.IssuedAt.AddDays(-400)))).Code);
        var t = Tp();
        Assert.True(V(r, r.Tok(t with { CheckAfter = t.ServerTime })).Valid);
        Assert.True(V(r, r.Tok(t with { OfflineUntil = t.CheckAfter })).Valid);
        Assert.Equal("status_token_window_invalid", V(r, r.Tok(t with { CheckAfter = t.ServerTime.AddSeconds(-1) })).Code);
        Assert.Equal("status_token_window_invalid", V(r, r.Tok(t with { OfflineUntil = t.CheckAfter.AddSeconds(-1) })).Code);
        Assert.Equal("status_token_window_invalid", V(r, r.Tok(t with { ServerTime = t.OfflineUntil.AddSeconds(1) })).Code);
    }

    [Fact]
    public void Verifier_never_throws_on_hostile_input()
    {
        var r = new Rig();
        foreach (var s in new[] { "HSTS2..", "HSTS2.:.", "HSTS2.AA.:", "HSTS2.AA.a:AA", "HSTS2." + new string('.', 50), new string('\0', 20), "HSTS2.\ud800.x:y" })
            Assert.False(Record.Exception(() => V(r, s)) is not null || V(r, s).Valid);
        Assert.Equal("status_token_verification_error", StatusTokenVerifier.Verify(r.Tok(Tp()), Sub(), null!, Now).Code);
    }

    // ------------------------------------------------------------------ service integration
    private static (Rig, LicenceStateService) Imported(EntitlementPayload? e = null)
    {
        var r = new Rig(); var s = r.Svc(); Assert.True(s.Import(r.Ent(e ?? Sub())).Accepted); return (r, s);
    }

    [Fact]
    public void Service_imports_a_token_stores_it_and_it_drives_the_state()
    {
        var (r, s) = Imported(); var u = new UsageSnapshot(1, 1, 1, 1, 0, true);
        Assert.Equal(Capability.Full, s.Current(u).Capability);
        var res = s.ImportStatusToken(r.Tok(Tp("suspended")) + "\n");
        Assert.True(res.Accepted, res.Code); Assert.Equal("status_token_imported", res.Code);
        var snap = s.Current(u);
        Assert.Equal(Capability.ReadOnly, snap.Capability); Assert.Equal(SubscriptionState.Suspended, snap.SubscriptionState);
        // a later good token lifts it
        r.C.T = Now.AddDays(1);
        Assert.True(s.ImportStatusToken(r.Tok(Tp("good", Now.AddDays(1)))).Accepted);
        Assert.Equal(Capability.Full, s.Current(u).Capability);
    }

    [Fact]
    public void Service_refuses_replay_of_an_old_good_token_after_a_suspension()
    {
        var (r, s) = Imported(); var good = r.Tok(Tp("good", Now.AddDays(-1)));
        r.C.T = Now.AddDays(1);
        Assert.True(s.ImportStatusToken(r.Tok(Tp("suspended", Now.AddDays(1)))).Accepted);
        var before = r.St.Value; var saves = r.St.Saves;
        var res = s.ImportStatusToken(good);
        Assert.False(res.Accepted); Assert.Equal("status_token_stale", res.Code);
        Assert.Equal(before, r.St.Value); Assert.Equal(saves, r.St.Saves);
        Assert.Equal(Capability.ReadOnly, s.Current(new UsageSnapshot(1, 1, 1, 1, 0, true)).Capability);
    }

    [Fact]
    public void Service_refusals_never_change_stored_state()
    {
        var r = new Rig(); var s = r.Svc();
        Assert.Equal("license_absent", s.ImportStatusToken(r.Tok(Tp())).Code); // no entitlement
        Assert.Null(r.St.Value);
        Assert.True(s.Import(r.Ent(Sub())).Accepted);
        var snapshot = r.St.Value; var saves = r.St.Saves;
        foreach (var bad in new string?[] { null, "", "garbage", r.Tok(Tp() with { ActivationId = "act-99999999-0000" }), r.Tok(Tp(), "lic-x"), r.Tok(Tp("")) })
            Assert.False(s.ImportStatusToken(bad).Accepted);
        Assert.Equal(snapshot, r.St.Value); Assert.Equal(saves, r.St.Saves);
        // perpetual: a token is never applicable
        var (r2, s2) = Imported(Perp());
        Assert.Equal("status_token_not_applicable", s2.ImportStatusToken(r2.Tok(Tp())).Code);
    }

    [Fact]
    public void Token_server_time_raises_the_high_water_and_never_lowers_it()
    {
        var (r, s) = Imported(); r.C.T = Now.AddDays(5);
        Assert.True(s.ImportStatusToken(r.Tok(Tp("good", Now.AddDays(5)))).Accepted);
        Assert.Equal(Now.AddDays(5), r.St.Value!.HighWater);
        // the clock now rolls back: t_eff stays at the token's time
        r.C.T = Now.AddYears(-2); s.Invalidate();
        Assert.Equal(Now.AddDays(5), s.Current(new UsageSnapshot(1, 1, 1, 1, 0, true)).EffectiveTime);
    }

    [Fact]
    public void WithToken_is_monotone()
    {
        var info = new StatusTokenInfo(Now, Now, Now, Now, "good");
        const string Sg = "HSTS2.x";
        Assert.Null(PersistedLicenceState.WithToken(PersistedLicenceState.Empty, Sg, info, null));
        Assert.Null(PersistedLicenceState.WithToken(new PersistedLicenceState("HLIC2.x", Act, 1, Now, Sg), Sg, info with { Status = "suspended" }, info)); // equal time, different content
        Assert.NotNull(PersistedLicenceState.WithToken(new PersistedLicenceState("HLIC2.x", Act, 1, Now, Sg), Sg, info, info));                             // identical re-import
        Assert.Null(PersistedLicenceState.WithToken(PersistedLicenceState.Empty, Sg, null!, null));
        Assert.Null(PersistedLicenceState.WithToken(new PersistedLicenceState("HLIC2.x", Act, 1, Now), "", info, null));
        var st = new PersistedLicenceState("HLIC2.x", Act, 1, Now.AddDays(10), Sg);
        Assert.Null(PersistedLicenceState.WithToken(st, Sg, info with { ServerTime = Now.AddSeconds(-1) }, info));
        var n = PersistedLicenceState.WithToken(st, Sg, info with { ServerTime = Now.AddDays(1) }, info)!;
        Assert.Equal(Now.AddDays(10), n.HighWater);
        Assert.Equal(Now.AddDays(20), PersistedLicenceState.WithToken(st, Sg, info with { ServerTime = Now.AddDays(20) }, info)!.HighWater);
    }

    // review N1 (D-569): the stored token is the SIGNED string and is re-verified on every evaluation; a hand-edited row can never extend a subscription.
    [Fact]
    public void A_hand_edited_stored_token_cannot_turn_an_expired_subscription_back_to_full()
    {
        var r = new Rig(); var s = r.Svc(); var u = new UsageSnapshot(1, 1, 1, 1, 0, true);
        Assert.True(s.Import(r.Ent(Sub(5, Now.AddDays(20)))).Accepted);
        r.C.T = Now.AddDays(400); s.Invalidate();
        Assert.Equal(Capability.ReadOnly, s.Current(u).Capability);                 // expired
        var edited = r.St.Value!;
        string[] forged = [
            "HSTS2.x",                                                                  // garbage
            r.Tok(Tp("good", Now.AddDays(399), Now.AddDays(3000)), "lic-2026-1", ECDsa.Create(ECCurve.NamedCurves.nistP256)), // validly shaped, signed by an attacker key
            r.Tok(Tp("good", Now.AddDays(399), Now.AddDays(3000)), "lic-unknown-9"),   // unknown key id
        ];
        foreach (var f in forged)
        {
            r.St.Value = edited with { SignedStatusToken = f }; s.Invalidate();
            Assert.Equal(Capability.ReadOnly, s.Current(u).Capability);
        }
        // the genuine signed token (signed by the real key) IS honoured, which proves the path is live and the rejection above is the signature
        r.St.Value = edited with { SignedStatusToken = r.Tok(Tp("good", Now.AddDays(399), Now.AddDays(3000))) }; s.Invalidate();
        Assert.Equal(Capability.Full, s.Current(u).Capability);
    }

    [Fact]
    public void A_stored_token_of_a_compromised_key_is_treated_as_absent_and_an_unsigned_row_shape_is_not_well_formed()
    {
        // D3: the ENTITLEMENT is signed by key A (stays valid), the TOKEN by key B; only B is later marked compromised, so the only thing that can change the outcome is the compromised-key rule for tokens
        var r = new Rig(); var keyB = ECDsa.Create(ECCurve.NamedCurves.nistP256); var u = new UsageSnapshot(1, 1, 1, 1, 0, true);
        EntitlementPublicKey[] both = [new("lic-2026-1", r.Key.ExportSubjectPublicKeyInfo()), new("lic-2026-2", keyB.ExportSubjectPublicKeyInfo())];
        var s0 = new LicenceStateService(Build1, AppEditionCatalogue.Release1, both, new Binding(), r.St, r.C);
        Assert.True(s0.Import(r.Ent(Sub(5, Now.AddDays(20)))).Accepted);
        Assert.True(s0.ImportStatusToken(r.Tok(Tp("suspended"), "lic-2026-2", keyB)).Accepted);
        Assert.Equal(SubscriptionState.Suspended, s0.Current(u).SubscriptionState);
        EntitlementPublicKey[] compromised = [both[0], new("lic-2026-2", keyB.ExportSubjectPublicKeyInfo(), true)];
        var comp = new LicenceStateService(Build1, AppEditionCatalogue.Release1, compromised, new Binding(), r.St, r.C);
        var after = comp.Current(u);
        Assert.Equal(Basis(after), EntitlementBasis.Subscription);                    // the entitlement (key A) still verifies
        Assert.Equal(SubscriptionState.RenewalNotice, after.SubscriptionState);       // the compromised key's token is absent: the entitlement's own state, not Suspended
        Assert.False((r.St.Value! with { EntitlementFile = null, ActivationId = null, HighestSerial = 0 }).IsWellFormed); // a token without an entitlement
        Assert.False((r.St.Value! with { SignedStatusToken = "not-a-token" }).IsWellFormed);
    }

    private static EntitlementBasis Basis(LicenceSnapshot s) => s.Basis;

    [Fact]
    public void Activation_response_is_accepted_atomically_with_entitlement_and_token()
    {
        var r = new Rig(); var s = r.Svc();
        var res = s.AcceptActivationResponse(new(Act, Lic, r.Ent(Sub()), r.Tok(Tp("good"))));
        Assert.True(res.Accepted, res.Code); Assert.Equal(1, r.St.Saves);
        Assert.NotNull(r.St.Value!.SignedStatusToken); Assert.Equal(Act, r.St.Value.ActivationId);
        Assert.Equal(Capability.Full, s.Current(new UsageSnapshot(1, 1, 1, 1, 0, true)).Capability);
    }

    [Fact]
    public void Activation_response_with_one_bad_part_changes_nothing()
    {
        var r = new Rig(); var s = r.Svc(); var ent = r.Ent(Sub());
        foreach (var bad in new ActivationResponseData?[]
        {
            null, new(Act, Lic, null, null), new("act-other-0000", Lic, ent, null), new(Act, "lic-other-1", ent, null), new(null, null, ent, null),
            new(Act, Lic, ent, "HSTS2.garbage"), new(Act, Lic, ent, r.Tok(Tp(""))), new(Act, Lic, ent, r.Tok(Tp() with { ActivationId = "act-99999999-0000" })),
            new(Act, Lic, ent.Replace("HLIC2.", "HLIC1."), null), new(Act, Lic, ent[..^3], null),
        })
        {
            var res = s.AcceptActivationResponse(bad);
            Assert.False(res.Accepted, res.Code);
        }
        Assert.Null(r.St.Value); Assert.Equal(0, r.St.Saves);
        // a perpetual entitlement with a token is refused whole
        Assert.Equal("status_token_not_applicable", s.AcceptActivationResponse(new(Act, Lic, r.Ent(Perp()), r.Tok(Tp()))).Code);
        Assert.Null(r.St.Value);
        // a perpetual entitlement without a token is fine
        Assert.True(s.AcceptActivationResponse(new(Act, Lic, r.Ent(Perp()), null)).Accepted);
    }

    [Fact]
    public void Activation_response_refresh_cannot_downgrade_or_replay_a_token()
    {
        var r = new Rig(); var s = r.Svc();
        Assert.True(s.AcceptActivationResponse(new(Act, Lic, r.Ent(Sub(6)), r.Tok(Tp("good", Now)))).Accepted);
        Assert.Equal("license_downgraded", s.AcceptActivationResponse(new(Act, Lic, r.Ent(Sub(5)), null)).Code);
        Assert.Equal("status_token_stale", s.AcceptActivationResponse(new ActivationResponseData(Act, Lic, r.Ent(Sub(7)), r.Tok(Tp("good", Now.AddDays(-1))))).Code);
        Assert.Equal(6, r.St.Value!.HighestSerial);
    }

    [Fact]
    public void An_unsigned_response_server_time_has_no_field_and_cannot_move_t_eff()
    {
        Assert.DoesNotContain(typeof(ActivationResponseData).GetProperties(), p => p.Name.Contains("Time", StringComparison.OrdinalIgnoreCase));
        var r = new Rig(); var s = r.Svc();
        Assert.True(s.AcceptActivationResponse(new(Act, Lic, r.Ent(Sub()), null)).Accepted);
        Assert.True(r.St.Value!.HighWater <= Now);
    }

    [Fact]
    public void Evaluator_t_eff_includes_a_verified_token_server_time_only_upwards()
    {
        var r = new Rig(); var e = r.Ent(Sub()); var exp = new EntitlementExpectation("HASM", "standard", "standalone", Install, Thumb, Act, 0, null);
        var future = new StatusTokenInfo(Now.AddDays(3), Now.AddDays(300), Now.AddDays(33), Now.AddDays(93), "good", Lic, Act, Thumb);
        Assert.Equal(Now.AddDays(3), EntitlementEvaluator.Evaluate(e, exp, new BuildInfo(1, Now), r.Keys, Now, token: future).NewHighWater);
        var past = future with { ServerTime = Now.AddDays(-30) };
        Assert.Equal(Now, EntitlementEvaluator.Evaluate(e, exp, new BuildInfo(1, Now), r.Keys, Now, token: past).NewHighWater);
    }

    [Fact]
    public void The_stored_token_is_bound_and_a_foreign_or_unbound_token_never_applies()
    {
        var r = new Rig(); var e = Sub(); var exp = new EntitlementExpectation("HASM", "standard", "standalone", Install, Thumb, Act, 0, null);
        var file = r.Ent(e);
        StatusTokenInfo Info(string st = "suspended", string? lic = Lic, string? act = Act, string? key = null) => new(Now, Now.AddDays(300), Now.AddDays(30), Now.AddDays(90), st, lic, act, key ?? Thumb);
        Assert.Equal(SubscriptionState.Suspended, EntitlementEvaluator.Evaluate(file, exp, new BuildInfo(1, Now), r.Keys, Now, token: Info()).State);
        foreach (var foreign in new[] { Info(lic: "lic-other-1"), Info(act: "act-99999999-0000"), Info(key: new string('b', 64)), Info(lic: null), Info(act: null), new StatusTokenInfo(Now, Now.AddDays(300), Now.AddDays(30), Now.AddDays(90), "suspended") })
            Assert.Equal(SubscriptionState.Active, EntitlementEvaluator.Evaluate(file, exp, new BuildInfo(1, Now), r.Keys, Now, token: foreign).State);
        // the verifier fills the binding from the signed payload
        var v = V(r, r.Tok(Tp("good")));
        Assert.Equal((Lic, Act, Thumb), (v.Info!.LicenceId, v.Info.ActivationId, v.Info.InstallationKey));
        // a stored token of another licence (a real signed token for a different licence) is ignored on read: the service shows the entitlement's own state, not Suspended
        var (rr, s) = Imported(); var u = new UsageSnapshot(1, 1, 1, 1, 0, true);
        rr.St.Value = rr.St.Value! with { SignedStatusToken = rr.Tok(Tp("suspended") with { LicenceId = "lic-other-1" }) };
        s.Invalidate();
        Assert.Equal(SubscriptionState.Active, s.Current(u).SubscriptionState);
    }

    [Fact]
    public void The_subscription_state_uses_the_token_raised_effective_time()
    {
        var r = new Rig(); var e = Sub(5, Now.AddDays(300)); var exp = new EntitlementExpectation("HASM", "standard", "standalone", Install, Thumb, Act, 0, null);
        // the clock says Now; the signed server time is 1 hour later; a checkAfter that lies between the two decides the state (VerifyDue only with the raised t_eff)
        var tok = new StatusTokenInfo(Now.AddHours(1), Now.AddDays(300), Now.AddMinutes(30), Now.AddDays(90), "good", Lic, Act, Thumb);
        var ev = EntitlementEvaluator.Evaluate(r.Ent(e), exp, new BuildInfo(1, Now), r.Keys, Now, token: tok);
        Assert.Equal(SubscriptionState.VerifyDue, ev.State); Assert.Equal(Now.AddHours(1), ev.NewHighWater);
        Assert.Equal(SubscriptionState.Active, EntitlementEvaluator.Evaluate(r.Ent(e), exp, new BuildInfo(1, Now), r.Keys, Now, token: tok with { ServerTime = Now.AddMinutes(-5), CheckAfter = Now.AddMinutes(30) }).State);
    }

    [Fact]
    public void Import_without_proof_of_key_possession_is_refused_and_changes_nothing()
    {
        var r = new Rig(); var good = r.Svc(); Assert.True(good.Import(r.Ent(Sub())).Accepted);
        var lost = new LicenceStateService(Build1, AppEditionCatalogue.Release1, r.Keys, new NoProof(), r.St, r.C);
        var saves = r.St.Saves; var before = r.St.Value;
        var res = lost.ImportStatusToken(r.Tok(Tp()));
        Assert.False(res.Accepted); Assert.Equal("license_wrong_installation", res.Code);
        Assert.Equal(saves, r.St.Saves); Assert.Equal(before, r.St.Value);
    }

    private sealed class NoProof : IInstallationBinding
    {
        public string InstallationId => Install; public string KeyThumbprint => Thumb;
        public bool ProvesPossessionOf(string t) => false;
    }

    private sealed class RacingStore(Store inner) : ILicenceStateStore
    {
        public PersistedLicenceState? Load() => inner.Load();
        public bool TrySave(PersistedLicenceState? expected, PersistedLicenceState next) => false; // another writer won the compare-and-set
    }

    [Fact]
    public void A_compare_and_set_conflict_is_reported_and_nothing_is_saved()
    {
        var r = new Rig(); Assert.True(r.Svc().Import(r.Ent(Sub())).Accepted);
        var svc = new LicenceStateService(Build1, AppEditionCatalogue.Release1, r.Keys, new Binding(), new RacingStore(r.St), r.C);
        var saves = r.St.Saves; var before = r.St.Value;
        Assert.Equal("license_state_conflict", svc.ImportStatusToken(r.Tok(Tp())).Code);
        Assert.Equal("license_state_conflict", svc.AcceptActivationResponse(new(Act, Lic, r.Ent(Sub(6)), r.Tok(Tp()))).Code);
        Assert.Equal(saves, r.St.Saves); Assert.Equal(before, r.St.Value);
    }

    [Fact]
    public void Source_has_no_secrets_or_io()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        var code = Regex.Replace(File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Licensing", "StatusTokenVerifier.cs")), @"//[^\n]*", "");
        foreach (var banned in new[] { "PRIVATE KEY", "ExportPkcs8", "ExportECPrivateKey", "File.", "Directory.", "HttpClient", "Npgsql", "Microsoft.Extensions", "Environment." }) Assert.DoesNotContain(banned, code);
    }
}
