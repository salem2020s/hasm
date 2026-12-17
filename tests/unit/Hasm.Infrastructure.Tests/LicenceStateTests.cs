using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Licensing;
using Hasm.Infrastructure.Licensing.State;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.2 L4a (inert, migration-free in code): licence state service, capability derivation, read-only/limit enforcement policy and seam, Trial counter logic. Throwaway keys only.</summary>
public class LicenceStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string Install = "HI-0123456789ABCDEF0123456789ABCDEF";
    private const string Act = "act-11111111-2222";
    private static readonly string Thumb = new('a', 64);
    private static readonly TrustedBuild Build1 = new("HASM", "standard", "standalone", 1, Now.AddDays(-500));

    // ------------------------------------------------------------------ fixtures
    private sealed class Clock(DateTimeOffset t) : TimeProvider
    {
        public DateTimeOffset T = t;
        public override DateTimeOffset GetUtcNow() => T;
    }

    private sealed class Binding : IInstallationBinding
    {
        public string InstallationId { get; set; } = Install;
        public string KeyThumbprint { get; set; } = Thumb;
        public bool Holds = true, Throw;
        public bool ProvesPossessionOf(string t) => Throw ? throw new InvalidOperationException("tpm") : Holds && t == KeyThumbprint;
    }

    private sealed class Store : ILicenceStateStore
    {
        public PersistedLicenceState? Value;
        public int Loads, Saves;
        public bool ThrowOnLoad, RefuseSave, ThrowOnSave;
        public PersistedLicenceState? Load() { Loads++; return ThrowOnLoad ? throw new InvalidOperationException("db") : Value; }
        public bool TrySave(PersistedLicenceState? expected, PersistedLicenceState next)
        {
            if (ThrowOnSave) throw new InvalidOperationException("db");
            if (RefuseSave || !Equals(expected ?? PersistedLicenceState.Empty, Value ?? PersistedLicenceState.Empty)) return false;
            Saves++; Value = next; return true;
        }
    }

    private sealed class Signer
    {
        public readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public IReadOnlyList<EntitlementPublicKey> Keys => [new("lic-2026-1", Key.ExportSubjectPublicKeyInfo())];
        public string File(EntitlementPayload p)
        {
            var b = EntitlementCodec.Encode(p);
            while (true)
            {
                var s = Key.SignData(EntitlementCodec.SigningInput(b), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
                if (EntitlementCodec.IsLowS(s)) return EntitlementCodec.Assemble(b, "lic-2026-1", s);
            }
        }
    }

    private static EntitlementPayload Perp(int owned = 1, long serial = 5, string features = "multi_currency", int companies = 3, string seatMode = "named", int seats = 4, string act = Act, string edition = "standard", string install = Install)
        => new("HASM", "lic-aaaa-bbbb", act, serial, "perpetual", "standalone", install, Thumb, edition, features, companies, seatMode, seats, "none", owned,
            Now.AddDays(-30), Now.AddDays(300), null, null, null, null, null, Now.AddDays(-400), Now.AddDays(-400));

    private static EntitlementPayload Sub(DateTimeOffset? paid = null, long serial = 5, DateTimeOffset? issued = null)
        => new("HASM", "lic-aaaa-bbbb", Act, serial, "subscription", "standalone", Install, Thumb, "standard", "", 2, "concurrent", 5, "none", 0, null, null,
            paid ?? Now.AddDays(300), 30, 30, 60, 30, issued ?? Now.AddDays(-10), issued ?? Now.AddDays(-10));

    private sealed class Rig
    {
        public readonly Signer S = new();
        public readonly Store St = new();
        public readonly Binding B = new();
        public readonly Clock C = new(Now);
        public TrustedBuild Build = Build1;
        public LicenceStateService Svc(TimeSpan? cache = null, AppEditionCatalogue? cat = null) => new(Build, cat ?? AppEditionCatalogue.Release1, S.Keys, B, St, C, cacheFor: cache);
    }

    private static UsageSnapshot U(int companies = 1, int users = 1, int branches = 1, int warehouses = 1, long trial = 0, bool consistent = true) => new(companies, users, branches, warehouses, trial, consistent);

    // ------------------------------------------------------------------ catalogue and trusted build
    [Fact]
    public void Release1_catalogue_is_standard_only_and_invalid_codes_are_rejected()
    {
        Assert.Equal(["standard"], AppEditionCatalogue.Release1.Codes);
        Assert.Equal("standard", AppEditionCatalogue.Release1.ExpectedEdition(Build1));
        Assert.Null(AppEditionCatalogue.Release1.ExpectedEdition(Build1 with { Edition = "enterprise" }));
        Assert.Null(AppEditionCatalogue.Release1.ExpectedEdition(null!));
        foreach (var bad in new[] { "", "Standard", "std-1", new string('a', 33) }) Assert.Throws<ArgumentException>(() => new AppEditionCatalogue([bad]));
        Assert.Throws<ArgumentException>(() => new AppEditionCatalogue(["a", "a"]));
        Assert.Throws<ArgumentException>(() => new AppEditionCatalogue([null!]));
    }

    [Fact]
    public void An_uncatalogued_build_edition_refuses_every_file_even_one_signed_for_that_edition()
    {
        var r = new Rig { Build = Build1 with { Edition = "enterprise" } };
        var res = r.Svc().Import(r.S.File(Perp(edition: "enterprise")));
        Assert.False(res.Accepted); Assert.Equal("license_expectation_invalid", res.Code);
        Assert.Null(r.St.Value);
        // and the edition is never taken from the file: a catalogued build refuses a file of another edition
        var r2 = new Rig();
        Assert.Equal("license_wrong_edition", r2.Svc().Import(r2.S.File(Perp(edition: "enterprise"))).Code);
    }

    // ------------------------------------------------------------------ derivation (pure)
    public static IEnumerable<object[]> TrialUsage() =>
    [
        [U(), LicenceStateKind.TrialActive, Capability.TrialRules],
        [U(trial: 99), LicenceStateKind.TrialActive, Capability.TrialRules],
        [U(trial: 100), LicenceStateKind.TrialLimitReached, Capability.TrialRules],
        [U(trial: 101), LicenceStateKind.UnlicensedOverLimit, Capability.ReadOnly],
        [U(companies: 2), LicenceStateKind.UnlicensedOverLimit, Capability.ReadOnly],
        [U(users: 2), LicenceStateKind.TrialActive, Capability.TrialRules],
        [U(users: 3), LicenceStateKind.UnlicensedOverLimit, Capability.ReadOnly],
        [U(branches: 2), LicenceStateKind.UnlicensedOverLimit, Capability.ReadOnly],
        [U(warehouses: 2), LicenceStateKind.UnlicensedOverLimit, Capability.ReadOnly],
        [U(companies: 0, users: 0, branches: 0, warehouses: 0), LicenceStateKind.TrialActive, Capability.TrialRules],
        [U(trial: 5, consistent: false), LicenceStateKind.TrialLimitReached, Capability.TrialRules],
        [U(trial: -1), LicenceStateKind.TrialLimitReached, Capability.TrialRules],
        [U(users: -1), LicenceStateKind.TrialLimitReached, Capability.TrialRules],
        [U(companies: 2, consistent: false), LicenceStateKind.UnlicensedOverLimit, Capability.ReadOnly],
    ];

    [Theory, MemberData(nameof(TrialUsage))]
    public void Trial_state_follows_the_d036_limits_and_fails_closed(UsageSnapshot u, LicenceStateKind kind, Capability cap)
    {
        var s = LicenceStateDerivation.Derive(new EntitlementEvaluation(EntitlementBasis.Trial, "license_absent", null, null, Now), u, Now);
        Assert.Equal((kind, cap), (s.Kind, s.Capability));
        Assert.Equal(EntitlementBasis.Trial, s.Basis); Assert.Null(s.Entitlement);
        Assert.Equal(LicenceLimits.Trial, s.Limits);
        Assert.Equal((1, 2, 1, 1, 100L), (s.Limits.Companies, s.Limits.Users!.Value, s.Limits.Branches!.Value, s.Limits.Warehouses!.Value, s.Limits.TrialTransactions!.Value));
        Assert.Empty(s.Limits.Features);
    }

    [Fact]
    public void Null_inputs_and_a_licensed_basis_without_payload_fail_closed_to_trial()
    {
        Assert.Equal(LicenceStateKind.TrialLimitReached, LicenceStateDerivation.Derive(null, null, Now).Kind);   // no usage: posting refused, nothing granted
        Assert.Equal(EntitlementBasis.Trial, LicenceStateDerivation.Derive(new EntitlementEvaluation(EntitlementBasis.Perpetual, "license_valid", null, true, Now, Capability.Full), U(), Now).Basis);
        // a perpetual basis carrying a subscription payload (and vice versa) is inconsistent: Trial, never Full
        var sub = Sub();
        var s = LicenceStateDerivation.Derive(new EntitlementEvaluation(EntitlementBasis.Perpetual, "license_valid", sub, true, Now, Capability.Full), U(), Now);
        Assert.Equal((EntitlementBasis.Trial, Capability.TrialRules), (s.Basis, s.Capability));
        var p = LicenceStateDerivation.Derive(new EntitlementEvaluation(EntitlementBasis.Subscription, "license_valid", Perp(), null, Now, Capability.Full, SubscriptionState.Active), U(), Now);
        Assert.Equal(EntitlementBasis.Trial, p.Basis);
        var noState = LicenceStateDerivation.Derive(new EntitlementEvaluation(EntitlementBasis.Subscription, "license_valid", sub, null, Now, Capability.Full, null), U(), Now);
        Assert.Equal(EntitlementBasis.Trial, noState.Basis);
    }

    [Fact]
    public void Perpetual_capability_is_full_only_when_the_evaluator_and_the_build_rule_agree_and_never_trial()
    {
        var e = Perp();
        Assert.Equal((LicenceStateKind.PerpetualActive, Capability.Full), K(LicenceStateDerivation.Derive(new(EntitlementBasis.Perpetual, "license_valid", e, true, Now, Capability.Full), U(), Now)));
        Assert.Equal((LicenceStateKind.PerpetualVersionNotEntitled, Capability.ReadOnly), K(LicenceStateDerivation.Derive(new(EntitlementBasis.Perpetual, "x", e, false, Now, Capability.ReadOnly), U(), Now)));
        Assert.Equal((LicenceStateKind.PerpetualVersionNotEntitled, Capability.ReadOnly), K(LicenceStateDerivation.Derive(new(EntitlementBasis.Perpetual, "x", e, false, Now, Capability.Full), U(), Now)));
        Assert.Equal((LicenceStateKind.PerpetualVersionNotEntitled, Capability.ReadOnly), K(LicenceStateDerivation.Derive(new(EntitlementBasis.Perpetual, "x", e, true, Now, Capability.ReadOnly), U(), Now)));
        Assert.Equal((LicenceStateKind.PerpetualVersionNotEntitled, Capability.ReadOnly), K(LicenceStateDerivation.Derive(new(EntitlementBasis.Perpetual, "x", e, null, Now, Capability.Full), U(), Now)));
        // usage above Trial limits is irrelevant to a licensed state
        Assert.Equal(Capability.Full, LicenceStateDerivation.Derive(new(EntitlementBasis.Perpetual, "license_valid", e, true, Now, Capability.Full), U(companies: 9, users: 99, trial: 5000), Now).Capability);
    }

    private static (LicenceStateKind, Capability) K(LicenceSnapshot s) => (s.Kind, s.Capability);

    [Theory]
    [InlineData(SubscriptionState.Active, true)]
    [InlineData(SubscriptionState.RenewalNotice, true)]
    [InlineData(SubscriptionState.VerifyDue, true)]
    [InlineData(SubscriptionState.ExpiryGrace, true)]
    [InlineData(SubscriptionState.ReadOnlyExpired, false)]
    [InlineData(SubscriptionState.ReadOnlyUnverified, false)]
    [InlineData(SubscriptionState.Suspended, false)]
    public void Subscription_capability_depends_only_on_the_state_and_disagreement_is_read_only(SubscriptionState st, bool full)
    {
        var e = Sub();
        foreach (var evalCap in new[] { Capability.Full, Capability.ReadOnly, Capability.TrialRules })
        {
            var s = LicenceStateDerivation.Derive(new(EntitlementBasis.Subscription, "x", e, null, Now, evalCap, st), U(), Now);
            var expectFull = full && evalCap == Capability.Full;
            Assert.Equal(expectFull ? Capability.Full : Capability.ReadOnly, s.Capability);
            Assert.Equal(expectFull ? LicenceStateKind.SubscriptionFull : LicenceStateKind.SubscriptionReadOnly, s.Kind);
            Assert.Equal(st, s.SubscriptionState);
        }
    }

    [Fact]
    public void Licensed_limits_come_from_signed_fields()
    {
        var named = LicenceStateDerivation.LimitsOf(Perp(companies: 7, seatMode: "named", seats: 12, features: "cheques,multi_currency"));
        Assert.Equal((7, 12, (int?)null, (int?)null, (long?)null), (named.Companies, named.Users!.Value, named.Branches, named.Warehouses, named.TrialTransactions));
        Assert.True(named.Features.SetEquals(["cheques", "multi_currency"]));
        var conc = LicenceStateDerivation.LimitsOf(Perp(seatMode: "concurrent", seats: 3, features: ""));
        Assert.Null(conc.Users); Assert.Equal(3, conc.Seats); Assert.Equal("concurrent", conc.SeatMode); Assert.Empty(conc.Features);
    }

    // ------------------------------------------------------------------ service
    [Fact]
    public void Without_a_stored_entitlement_the_state_is_trial_and_the_high_water_is_persisted()
    {
        var r = new Rig();
        var s = r.Svc().Current(U());
        Assert.Equal((LicenceStateKind.TrialActive, "license_absent"), (s.Kind, s.Code));
        Assert.Equal(Now, r.St.Value!.HighWater);
        Assert.Null(r.St.Value.EntitlementFile);
    }

    [Fact]
    public void Import_of_a_valid_perpetual_file_is_stored_and_yields_full_rights_then_stays_full_twenty_years_offline()
    {
        var r = new Rig();
        var svc = r.Svc();
        var f = r.S.File(Perp());
        var res = svc.Import(f + "\r\n");                              // file ending is trimmed exactly as for a file import
        Assert.Equal((true, "license_imported"), (res.Accepted, res.Code));
        Assert.Equal((f, Act, 5L), (r.St.Value!.EntitlementFile, r.St.Value.ActivationId, r.St.Value.HighestSerial));
        var s = svc.Current(U(companies: 3, users: 4, trial: 500));
        Assert.Equal((LicenceStateKind.PerpetualActive, Capability.Full, EntitlementBasis.Perpetual), (s.Kind, s.Capability, s.Basis));
        r.C.T = Now.AddYears(20); svc.Invalidate();                      // P-1/P-2: no expiry, no network, no capability loss over time
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);
        r.C.T = Now.AddYears(-5); svc.Invalidate();                      // P-3: a clock moved back changes nothing either
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);
        Assert.Equal(Now.AddYears(20), r.St.Value!.HighWater);           // S-1: the high-water never went back
    }

    [Fact]
    public void Unentitled_newer_major_is_read_only_not_trial()
    {
        var r = new Rig { Build = Build1 with { Major = 3, MajorGaDate = Now.AddDays(-1) } };   // updatesUntil = Now-30, owned major 1
        Assert.True(r.Svc().Import(r.S.File(Perp())).Accepted);
        var s = r.Svc().Current(U());
        Assert.Equal((LicenceStateKind.PerpetualVersionNotEntitled, Capability.ReadOnly, EntitlementBasis.Perpetual), (s.Kind, s.Capability, s.Basis));
    }

    [Fact]
    public void Refused_imports_never_change_stored_state()
    {
        var r = new Rig();
        var svc = r.Svc();
        Assert.True(svc.Import(r.S.File(Perp(serial: 5))).Accepted);
        var before = r.St.Value; var saves = r.St.Saves;
        (string File, string Code)[] cases =
        [
            (r.S.File(Perp(serial: 4)), "license_downgraded"),                       // anti-downgrade (verifier, stored serial)
            (r.S.File(Perp(serial: 5, companies: 9)), "license_downgraded"),         // the same serial with different bytes is never legitimate
            (r.S.File(Perp(serial: 6, act: "act-other-0001")), "license_wrong_activation"),
            (r.S.File(Perp(serial: 6, install: "HI-FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF")), "license_wrong_installation"),
            (new Signer().File(Perp(serial: 6)), "license_signature_invalid"),       // foreign key with the same id
            ("HLIC2.garbage", "license_malformed"),
            ("", "license_malformed"),
        ];
        foreach (var (file, code) in cases)
        {
            var res = svc.Import(file);
            Assert.False(res.Accepted, code); Assert.Equal(code, res.Code);
            Assert.Same(before, r.St.Value); Assert.Equal(saves, r.St.Saves);
        }
        Assert.Equal("license_malformed", svc.Import(null).Code);
        // re-importing the identical file is idempotent and accepted
        Assert.True(svc.Import(before!.EntitlementFile).Accepted);
        Assert.True(svc.Import(r.S.File(Perp(serial: 6))).Accepted);
        Assert.Equal(6, r.St.Value!.HighestSerial);
    }

    [Fact]
    public void A_copied_file_without_the_installation_key_is_refused_and_a_stored_file_loses_rights_when_the_key_is_gone()
    {
        var r = new Rig { B = { Holds = false } };
        Assert.Equal("license_wrong_installation", r.Svc().Import(r.S.File(Perp())).Code);
        Assert.Null(r.St.Value?.EntitlementFile);
        r.B.Holds = true;
        var svc = r.Svc();
        Assert.True(svc.Import(r.S.File(Perp())).Accepted);
        r.B.Holds = false; svc.Invalidate();
        var s = svc.Current(U());
        Assert.Equal((EntitlementBasis.Trial, "license_wrong_installation"), (s.Basis, s.Code));
        r.B.Throw = true; svc.Invalidate();
        Assert.Equal(EntitlementBasis.Trial, svc.Current(U()).Basis);
        Assert.Equal("license_wrong_installation", svc.Import(r.S.File(Perp(serial: 9))).Code);
        Assert.NotNull(r.St.Value!.EntitlementFile);                    // losing the key never deletes data or the stored file
    }

    [Fact]
    public void Store_and_binding_failures_fail_closed_and_are_not_cached()
    {
        var r = new Rig();
        var svc = r.Svc();
        Assert.True(svc.Import(r.S.File(Perp())).Accepted);
        svc.Invalidate();
        r.St.ThrowOnLoad = true;
        var s = svc.Current(U());
        Assert.Equal((EntitlementBasis.Trial, "license_state_unavailable"), (s.Basis, s.Code));
        Assert.Equal(LicenceStateKind.UnlicensedOverLimit, svc.Current(U(companies: 2)).Kind);   // over Trial limits: read-only, never more rights
        Assert.Equal("license_verification_error", svc.Import(r.S.File(Perp(serial: 7))).Code);
        r.St.ThrowOnLoad = false;
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);    // not cached: recovers at once
        r.St.ThrowOnSave = true; svc.Invalidate(); r.C.T = Now.AddSeconds(1);
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);    // a failed high-water save keeps the (already monotone) evaluation
        r.St.ThrowOnSave = false;
        r.St.RefuseSave = true;
        Assert.Equal("license_state_conflict", svc.Import(r.S.File(Perp(serial: 8))).Code);
        r.St.RefuseSave = false;
        r.B.InstallationId = null!; svc.Invalidate();
        Assert.Equal(EntitlementBasis.Trial, svc.Current(U()).Basis);
    }

    [Fact]
    public void Malformed_stored_state_is_trial_and_import_refuses()
    {
        foreach (var bad in new[]
        {
            new PersistedLicenceState("HLIC2.x", null, 1, Now), new PersistedLicenceState(null, Act, 0, Now), new PersistedLicenceState(null, null, -1, Now),
            new PersistedLicenceState("XLIC2.x", Act, 1, Now), new PersistedLicenceState("HLIC2.x", Act, 0, Now), new PersistedLicenceState("HLIC2." + new string('a', 8200), Act, 1, Now),
        })
        {
            var r = new Rig(); r.St.Value = bad;
            Assert.Equal("license_state_invalid", r.Svc().Current(U()).Code);
            Assert.Equal("license_state_invalid", r.Svc().Import(r.S.File(Perp())).Code);
        }
    }

    [Fact]
    public void The_cache_lasts_at_most_sixty_seconds_and_import_invalidates_it()
    {
        var r = new Rig();
        var svc = r.Svc(TimeSpan.FromHours(5));                         // clamped to 60 s
        svc.Current(U()); var loads = r.St.Loads;
        r.C.T = Now.AddSeconds(59); svc.Current(U());
        Assert.Equal(loads, r.St.Loads);
        r.C.T = Now.AddSeconds(60); svc.Current(U());
        Assert.Equal(loads + 1, r.St.Loads);
        r.C.T = Now.AddSeconds(30); svc.Current(U());                    // clock moved back: cache is not trusted
        Assert.Equal(loads + 2, r.St.Loads);
        Assert.True(svc.Import(r.S.File(Perp())).Accepted);
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);     // not the cached Trial
        var noCache = r.Svc(TimeSpan.FromSeconds(-1));
        var l2 = r.St.Loads; noCache.Current(U()); noCache.Current(U());
        Assert.Equal(l2 + 2, r.St.Loads);
        Assert.Equal(TimeSpan.FromSeconds(60), LicenceStateService.MaxCacheDuration);
    }

    [Fact]
    public void Subscription_clock_rollback_gains_nothing_and_a_renewal_restores_full()
    {
        var r = new Rig();
        var svc = r.Svc(TimeSpan.Zero);
        Assert.True(svc.Import(r.S.File(Sub(paid: Now.AddDays(20)))).Accepted);
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);
        r.C.T = Now.AddDays(100);                                       // past offlineUntil (issued -10 + 30 + 60 = 80 days) and expiry
        var ro = svc.Current(U());
        Assert.Equal((LicenceStateKind.SubscriptionReadOnly, Capability.ReadOnly), (ro.Kind, ro.Capability));
        r.C.T = Now;                                                    // clock moved back
        Assert.Equal(Capability.ReadOnly, svc.Current(U()).Capability);
        Assert.Equal(Now.AddDays(100), r.St.Value!.HighWater);
        // renewal: a newer entitlement of the same activation (CLS re-issue after payment)
        Assert.True(svc.Import(r.S.File(Sub(paid: Now.AddDays(500), serial: 6, issued: Now.AddDays(100)))).Accepted);
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);
        // read-only still allows export/backup and refuses posting (gate over the service)
        r.C.T = Now.AddDays(1000);
        var gate = new LicenceEnforcementGate(svc, () => U());
        Assert.True(gate.Check(new(LicensedOperation.Export)).Allowed);
        Assert.Equal("license_read_only", gate.Check(new(LicensedOperation.CountedPosting)).Code);
    }

    [Fact]
    public void Constructor_guards_and_term_defaults()
    {
        var r = new Rig();
        Assert.Throws<ArgumentNullException>(() => new LicenceStateService(null!, AppEditionCatalogue.Release1, r.S.Keys, r.B, r.St, r.C));
        Assert.Throws<ArgumentNullException>(() => new LicenceStateService(Build1, null!, r.S.Keys, r.B, r.St, r.C));
        Assert.Throws<ArgumentNullException>(() => new LicenceStateService(Build1, AppEditionCatalogue.Release1, null!, r.B, r.St, r.C));
        Assert.Throws<ArgumentNullException>(() => new LicenceStateService(Build1, AppEditionCatalogue.Release1, r.S.Keys, null!, r.St, r.C));
        Assert.Throws<ArgumentNullException>(() => new LicenceStateService(Build1, AppEditionCatalogue.Release1, r.S.Keys, r.B, null!, r.C));
        Assert.Throws<ArgumentNullException>(() => new LicenceStateService(Build1, AppEditionCatalogue.Release1, r.S.Keys, r.B, r.St, null!));
        var d = SubscriptionTermDefaults.Recommended;
        Assert.Equal((30, 60, 30, 30), (d.VerifyIntervalDays, d.OfflineGraceDays, d.ExpiryGraceDays, d.RenewalNoticeDays));
        Assert.True(d.IsValid);
        Assert.True(new SubscriptionTermDefaults(1, 0, 0, 0).IsValid);
        Assert.True(new SubscriptionTermDefaults(3650, 3650, 3650, 3650).IsValid);
        foreach (var bad in new[] { d with { VerifyIntervalDays = 0 }, d with { VerifyIntervalDays = 3651 }, d with { OfflineGraceDays = -1 }, d with { ExpiryGraceDays = 3651 }, d with { RenewalNoticeDays = -1 } })
            Assert.False(bad.IsValid);
    }

    // ------------------------------------------------------------------ persisted state monotonicity
    [Fact]
    public void Persisted_state_only_moves_forward()
    {
        var hws = new DateTimeOffset?[] { null, Now.AddDays(-1), Now, Now.AddDays(1) };
        foreach (var hw in hws)
            foreach (var t in new[] { Now.AddDays(-2), Now, Now.AddDays(2) })
            {
                var cur = new PersistedLicenceState(null, null, 0, hw);
                var r = PersistedLicenceState.RaiseHighWater(cur, t);
                Assert.True(r.HighWater >= t && (hw is null || r.HighWater >= hw));
                if (hw is { } h && h >= t) Assert.Same(cur, r);
            }
        var s0 = PersistedLicenceState.Empty;
        var s1 = PersistedLicenceState.Advance(s0, "HLIC2.a", Act, 3, Now)!;
        Assert.Equal((3L, Act, (DateTimeOffset?)Now), (s1.HighestSerial, s1.ActivationId, s1.HighWater));
        Assert.Null(PersistedLicenceState.Advance(s0, "HLIC2.a", Act, 0, Now));
        Assert.Null(PersistedLicenceState.Advance(s1, "HLIC2.b", Act, 2, Now));
        Assert.Null(PersistedLicenceState.Advance(s1, "HLIC2.b", Act, 3, Now));
        Assert.Null(PersistedLicenceState.Advance(s1, "HLIC2.b", "act-zzzzzzzz", 4, Now));
        Assert.Same(s1.EntitlementFile, PersistedLicenceState.Advance(s1, "HLIC2.a", Act, 3, Now)!.EntitlementFile);
        var s2 = PersistedLicenceState.Advance(s1, "HLIC2.c", Act, 4, Now.AddDays(-9))!;
        Assert.Equal(Now, s2.HighWater);                                // an earlier t_eff never lowers the stored high-water
        const string tok = "HSTS2.x";
        Assert.Same(tok, PersistedLicenceState.Advance(s1 with { SignedStatusToken = tok }, "HLIC2.c", Act, 4, Now)!.SignedStatusToken);
    }

    // ------------------------------------------------------------------ enforcement policy
    private static LicenceSnapshot TrialState(UsageSnapshot u) => LicenceStateDerivation.Trial("license_absent", u, Now);
    private static LicenceSnapshot PerpState(EntitlementPayload? e = null, bool entitled = true) =>
        LicenceStateDerivation.Derive(new(EntitlementBasis.Perpetual, "license_valid", e ?? Perp(), entitled, Now, entitled ? Capability.Full : Capability.ReadOnly), U(), Now);

    private static readonly LicensedOperation[] AlwaysAllowed = [LicensedOperation.SignIn, LicensedOperation.Read, LicensedOperation.Report, LicensedOperation.Export, LicensedOperation.Backup,
        LicensedOperation.RestoreOwnBackup, LicensedOperation.DraftRetain, LicensedOperation.LicenceManagement];

    private static readonly OwnBackupVerdict Own = OwnBackupRule.Evaluate(new(true, Install, null, 0, null), Install);
    /// <summary>A request as a wired call site would build it: a restore carries the own-backup verdict.</summary>
    private static EnforcementRequest Req(LicensedOperation op, string? feature = null) => new(op, feature, op == LicensedOperation.RestoreOwnBackup ? Own : null);

    [Fact]
    public void The_always_allowed_set_is_exactly_the_read_only_set()
    {
        Assert.Equal(AlwaysAllowed.OrderBy(x => x), Enum.GetValues<LicensedOperation>().Where(LicenceEnforcementPolicy.IsAlwaysAllowed).OrderBy(x => x));
    }

    [Fact]
    public void Read_only_states_allow_reading_reporting_export_backup_and_refuse_every_write()
    {
        var readOnly = new[]
        {
            TrialState(U(companies: 2)), PerpState(entitled: false),
            LicenceStateDerivation.Derive(new(EntitlementBasis.Subscription, "x", Sub(), null, Now, Capability.ReadOnly, SubscriptionState.ReadOnlyExpired), U(), Now),
            LicenceStateDerivation.Derive(new(EntitlementBasis.Subscription, "x", Sub(), null, Now, Capability.ReadOnly, SubscriptionState.Suspended), U(), Now),
        };
        foreach (var s in readOnly)
        {
            Assert.Equal(Capability.ReadOnly, s.Capability);
            foreach (var op in Enum.GetValues<LicensedOperation>())
            {
                var d = LicenceEnforcementPolicy.Decide(s, U(companies: 0, users: 0, branches: 0, warehouses: 0), Req(op, "reports"));
                if (AlwaysAllowed.Contains(op)) Assert.True(d.Allowed, op.ToString());
                else Assert.Equal((false, "license_read_only"), (d.Allowed, d.Code));
            }
        }
    }

    [Fact]
    public void Unknown_operations_null_inputs_and_inconsistent_snapshots_are_refused()
    {
        Assert.Equal("license_operation_unknown", LicenceEnforcementPolicy.Decide(PerpState(), U(), new((LicensedOperation)999)).Code);
        Assert.Equal("license_operation_unknown", LicenceEnforcementPolicy.Decide(PerpState(), U(), null).Code);
        Assert.True(LicenceEnforcementPolicy.Decide(null, null, new(LicensedOperation.Export)).Allowed);
        Assert.Equal("license_read_only", LicenceEnforcementPolicy.Decide(null, U(), new(LicensedOperation.MasterDataWrite)).Code);
        Assert.Equal("license_read_only", LicenceEnforcementPolicy.Decide(PerpState(), null, new(LicensedOperation.MasterDataWrite)).Code);
        var full = PerpState();
        foreach (var bad in new[] { full with { Basis = EntitlementBasis.Trial }, full with { Entitlement = null }, TrialState(U()) with { Entitlement = Perp() }, TrialState(U()) with { Basis = EntitlementBasis.Perpetual }, full with { Capability = (Capability)42 } })
            Assert.Equal("license_read_only", LicenceEnforcementPolicy.Decide(bad, U(), new(LicensedOperation.BusinessDataWrite)).Code);
    }

    [Fact]
    public void Trial_limits_companies_users_branches_warehouses_and_the_counter()
    {
        EnforcementDecision D(UsageSnapshot u, LicensedOperation op, string? f = null) => LicenceEnforcementPolicy.Decide(TrialState(u), u, new(op, f));
        Assert.True(D(U(companies: 0), LicensedOperation.CreateCompany).Allowed);
        Assert.Equal("company_limit_reached", D(U(companies: 1), LicensedOperation.CreateCompany).Code);
        Assert.True(D(U(users: 1), LicensedOperation.CreateOrEnableUser).Allowed);
        Assert.Equal("user_limit_reached", D(U(users: 2), LicensedOperation.CreateOrEnableUser).Code);
        Assert.True(D(U(branches: 0), LicensedOperation.CreateBranch).Allowed);
        Assert.Equal("branch_limit_reached", D(U(branches: 1), LicensedOperation.CreateBranch).Code);
        Assert.True(D(U(warehouses: 0), LicensedOperation.CreateWarehouse).Allowed);
        Assert.Equal("warehouse_limit_reached", D(U(warehouses: 1), LicensedOperation.CreateWarehouse).Code);
        Assert.True(D(U(trial: 99), LicensedOperation.CountedPosting).Allowed);
        Assert.Equal("trial_limit_reached", D(U(trial: 100), LicensedOperation.CountedPosting).Code);
        Assert.Equal("trial_limit_reached", D(U(trial: 3, consistent: false), LicensedOperation.CountedPosting).Code);
        // at the limit (strict reading, review M1): corrections, master data, master/opening imports and drafts stay allowed; approvals, other business data, settings and transaction imports are refused
        foreach (var op in new[] { LicensedOperation.CorrectionPosting, LicensedOperation.MasterDataWrite, LicensedOperation.MasterDataImport, LicensedOperation.DraftCreateOrEdit })
            Assert.True(D(U(trial: 100), op).Allowed, op.ToString());
        foreach (var op in new[] { LicensedOperation.DocumentApproval, LicensedOperation.BusinessDataWrite, LicensedOperation.SettingsWrite, LicensedOperation.TransactionImport })
        {
            Assert.True(D(U(trial: 99), op).Allowed, op.ToString());
            Assert.Equal("trial_limit_reached", D(U(trial: 100), op).Code);
        }
        // a snapshot that says TrialActive while usage says 100 still refuses (the usage pre-check, the counter is the atomic authority)
        Assert.Equal("trial_limit_reached", LicenceEnforcementPolicy.Decide(TrialState(U(trial: 10)), U(trial: 100), new(LicensedOperation.CountedPosting)).Code);
    }

    [Fact]
    public void Feature_gating_trial_never_licensed_only_with_signed_feature()
    {
        var trial = TrialState(U());
        foreach (var g in GatedFeatures.All) Assert.Equal("module_not_licensed", LicenceEnforcementPolicy.Decide(trial, U(), new(LicensedOperation.UseFeature, g)).Code);
        Assert.True(LicenceEnforcementPolicy.Decide(trial, U(), new(LicensedOperation.UseFeature, "reports")).Allowed);
        Assert.Equal(["cheques", "company_aggregation", "designers", "multi_currency"], GatedFeatures.All.OrderBy(x => x, StringComparer.Ordinal));
        var lic = PerpState(Perp(features: "multi_currency"));
        Assert.True(LicenceEnforcementPolicy.Decide(lic, U(), new(LicensedOperation.UseFeature, "multi_currency")).Allowed);
        Assert.Equal("module_not_licensed", LicenceEnforcementPolicy.Decide(lic, U(), new(LicensedOperation.UseFeature, "cheques")).Code);
        foreach (var bad in new[] { null, "", "Multi_currency", "multi-currency", new string('a', 33) })
            Assert.Equal("module_not_licensed", LicenceEnforcementPolicy.Decide(lic, U(), new(LicensedOperation.UseFeature, bad)).Code);
    }

    [Fact]
    public void Licensed_limits_companies_from_signed_field_named_seats_limit_users_concurrent_do_not()
    {
        var named = PerpState(Perp(companies: 3, seatMode: "named", seats: 4));
        Assert.True(LicenceEnforcementPolicy.Decide(named, U(companies: 2), new(LicensedOperation.CreateCompany)).Allowed);
        Assert.Equal("company_limit_reached", LicenceEnforcementPolicy.Decide(named, U(companies: 3), new(LicensedOperation.CreateCompany)).Code);
        Assert.True(LicenceEnforcementPolicy.Decide(named, U(users: 3), new(LicensedOperation.CreateOrEnableUser)).Allowed);
        Assert.Equal("user_limit_reached", LicenceEnforcementPolicy.Decide(named, U(users: 4), new(LicensedOperation.CreateOrEnableUser)).Code);
        var conc = PerpState(Perp(seatMode: "concurrent", seats: 2));
        Assert.True(LicenceEnforcementPolicy.Decide(conc, U(users: 500), new(LicensedOperation.CreateOrEnableUser)).Allowed);
        foreach (var op in new[] { LicensedOperation.CreateBranch, LicensedOperation.CreateWarehouse, LicensedOperation.CountedPosting })
            Assert.True(LicenceEnforcementPolicy.Decide(conc, U(branches: 50, warehouses: 50, trial: 10_000), new(op)).Allowed);
    }

    [Fact]
    public void The_gate_seam_never_throws_allows_reads_and_refuses_writes_on_failure()
    {
        var r = new Rig();
        var svc = r.Svc();
        var broken = new LicenceEnforcementGate(svc, () => throw new InvalidOperationException("usage"));
        Assert.True(broken.Check(new(LicensedOperation.Backup)).Allowed);
        Assert.Equal("license_read_only", broken.Check(new(LicensedOperation.CountedPosting)).Code);
        Assert.False(broken.Check(null!).Allowed);
        var ok = new LicenceEnforcementGate(svc, () => U(companies: 1));
        Assert.Equal("company_limit_reached", ok.Check(new(LicensedOperation.CreateCompany)).Code);
        Assert.Equal("license_operation_unknown", ok.Check(new((LicensedOperation)77)).Code);
        Assert.True(svc.Import(r.S.File(Perp(companies: 2))).Accepted);
        Assert.True(ok.Check(new(LicensedOperation.CreateCompany)).Allowed);
    }

    // ------------------------------------------------------------------ Trial counting rules
    private static readonly TrialEventKey K1 = E("journal_manual", "j-1");
    /// <summary>Server-derived key as the call sites will build it: catalogued kind, deterministic persisted document id from a test name, posting occurrence.</summary>
    private static TrialEventKey E(string kind, string name, int occ = 1) =>
        TrialEventKeys.ForPostedDocument(Enum.GetValues<TrialEventKind>().Single(k => TrialEventKeys.Code(k) == kind), G(name), occ);
    private static Guid G(string name) => new(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(name)));
    private static OpeningDataFacts Opening(bool adapter = true, bool type = true, int dateShift = 0, bool counted = false, bool first = true) =>
        new(adapter, type, new DateOnly(2026, 1, 1).AddDays(dateShift), new DateOnly(2026, 1, 1), counted, first);

    [Fact]
    public void Classification_follows_d215_and_is_channel_independent()
    {
        foreach (var ch in Enum.GetValues<PostingChannel>())
        {
            Assert.True(TrialCountingRules.Classify(new(K1, PostingNature.BusinessTransaction, ch)).Counts, ch.ToString());   // ordinary transactions imported by ANY path count
            Assert.False(TrialCountingRules.Classify(new(K1, PostingNature.MasterDataImport, ch)).Counts);
            Assert.False(TrialCountingRules.Classify(new(K1, PostingNature.SystemGenerated, ch)).Counts);
            Assert.False(TrialCountingRules.Classify(new(K1, PostingNature.Cancellation, ch)).Counts);
        }
        Assert.False(TrialCountingRules.Classify(new(E("journal_reversal", "r-1"), PostingNature.Correction, PostingChannel.UserInterface, K1)).Counts);
        Assert.True(TrialCountingRules.Classify(new(E("journal_reversal", "r-1"), PostingNature.Correction, PostingChannel.UserInterface)).Counts);       // no target: independent, counts
        Assert.True(TrialCountingRules.Classify(new(K1, PostingNature.Correction, PostingChannel.UserInterface, K1)).Counts);                                // targets itself: counts
        Assert.True(TrialCountingRules.Classify(new(new("x", "r"), PostingNature.Correction, PostingChannel.UserInterface, new("BAD", "r"))).Counts);       // malformed target: counts
        Assert.True(TrialCountingRules.Classify(new(K1, (PostingNature)99, PostingChannel.Api)).Counts);                                                   // unknown nature: counts
        Assert.Throws<ArgumentNullException>(() => TrialCountingRules.Classify(null!));
    }

    [Fact]
    public void Opening_data_is_excluded_only_when_every_criterion_holds()
    {
        Assert.False(TrialCountingRules.Classify(new(K1, PostingNature.OpeningData, PostingChannel.Import, null, Opening())).Counts);
        foreach (var o in new[] { Opening(adapter: false), Opening(type: false), Opening(dateShift: 1), Opening(dateShift: -1), Opening(counted: true), Opening(first: false) })
            Assert.True(TrialCountingRules.Classify(new(K1, PostingNature.OpeningData, PostingChannel.Import, null, o)).Counts);
        Assert.True(TrialCountingRules.Classify(new(K1, PostingNature.OpeningData, PostingChannel.Import)).Counts);
    }

    [Fact]
    public void Event_key_shape()
    {
        Assert.True(K1.IsWellFormed);
        foreach (var k in new TrialEventKey[] { new("", "a"), new("Journal", "a"), new("j1", "a"), new(new string('a', 41), "a"), new("j", ""), new("j", "a|b"), new("j", "a b"), new("j", "a\n"), new("j", new string('a', 101)), new("j", "ü"), new(null!, "a"), new("j", null!) })
            Assert.False(k.IsWellFormed, k.Kind + "/" + k.SourceId);
    }

    // ------------------------------------------------------------------ Trial counter model
    private static PostingFact Biz(int i, string kind = "journal_manual") => new(E(kind, "s-" + i), PostingNature.BusinessTransaction, PostingChannel.UserInterface);

    [Fact]
    public void Exactly_one_hundred_counted_then_refused_and_n_never_moves_on_refusal()
    {
        var m = new TrialCounterModel(Guid.NewGuid());
        for (var i = 1; i <= 100; i++) Assert.Equal((TrialCountOutcome.Counted, (long)i), (m.Apply(Biz(i), Now, 100).Outcome, m.Row.N));
        var r = m.Apply(Biz(101), Now, 100);
        Assert.Equal((TrialCountOutcome.LimitReached, "trial_limit_reached", false), (r.Outcome, r.Code, r.PostingAllowed));
        Assert.Equal((100L, 100L), (m.Row.N, m.Row.Events));
        Assert.True(TrialChain.Verify(m.Row, m.Events));
    }

    [Fact]
    public void Retries_corrections_cancellations_and_system_entries_never_count_and_never_refund()
    {
        var m = new TrialCounterModel(Guid.NewGuid());
        for (var i = 1; i <= 99; i++) m.Apply(Biz(i), Now, 100);
        Assert.Equal(TrialCountOutcome.AlreadyCounted, m.Apply(Biz(5), Now, 100).Outcome);                 // retry / double click at 99
        Assert.Equal(99, m.Row.N);
        Assert.Equal(TrialCountOutcome.Counted, m.Apply(Biz(100), Now, 100).Outcome);
        var rev = m.Apply(new(E("journal_reversal", "r-1"), PostingNature.Correction, PostingChannel.UserInterface, E("journal_manual", "s-1")), Now, 100);
        Assert.Equal((TrialCountOutcome.NotCounted, true), (rev.Outcome, rev.PostingAllowed));            // correction at the limit: allowed, not counted
        Assert.True(m.Apply(new(E("journal_manual", "s-1"), PostingNature.Cancellation, PostingChannel.UserInterface), Now, 100).PostingAllowed);
        Assert.True(m.Apply(new(E("system_entry", "c-1"), PostingNature.SystemGenerated, PostingChannel.System), Now, 100).PostingAllowed);
        Assert.Equal(TrialCountOutcome.AlreadyCounted, m.Apply(Biz(1), Now, 100).Outcome);                // the cancelled original re-applied: still counted once
        Assert.Equal(100, m.Row.N);                                                                        // no refund, no extra count
        Assert.Equal(TrialCountOutcome.LimitReached, m.Apply(Biz(1000), Now, 100).Outcome);                // reverse-and-repost: the repost is a NEW event
        Assert.Equal(TrialCountOutcome.LimitReached, m.Apply(new(E("journal_reversal", "r-2"), PostingNature.Correction, PostingChannel.Import), Now, 100).Outcome);   // untargeted "correction" counts
    }

    [Fact]
    public void A_commercial_chain_counts_once_and_imports_count()
    {
        var m = new TrialCounterModel(Guid.NewGuid());
        var root = E("commercial_document", "root-42");
        Assert.Equal(TrialCountOutcome.Counted, m.Apply(new(root, PostingNature.BusinessTransaction, PostingChannel.UserInterface), Now, 100).Outcome);   // delivery
        Assert.Equal(TrialCountOutcome.AlreadyCounted, m.Apply(new(root, PostingNature.BusinessTransaction, PostingChannel.UserInterface), Now, 100).Outcome);   // later invoice
        Assert.Equal(TrialCountOutcome.Counted, m.Apply(new(E("journal_manual", "imp-1"), PostingNature.BusinessTransaction, PostingChannel.Import), Now, 100).Outcome);
        Assert.Equal(TrialCountOutcome.NotCounted, m.Apply(new(E("master_data_import", "batch-1"), PostingNature.MasterDataImport, PostingChannel.Import), Now, 100).Outcome);
        Assert.Equal(2, m.Row.N);
    }

    [Fact]
    public void Parallel_postings_at_the_boundary_count_exactly_one_hundred()
    {
        var m = new TrialCounterModel(Guid.NewGuid());
        var results = new System.Collections.Concurrent.ConcurrentBag<TrialCountResult>();
        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results.Add(m.Apply(Biz(i % 250), Now, 100)));
        Assert.Equal(100, m.Row.N);
        Assert.Equal(100, results.Count(r => r.Outcome == TrialCountOutcome.Counted));
        Assert.Equal(100, m.Events.Select(e => e.Key).Distinct().Count());
        Assert.True(TrialChain.Verify(m.Row, m.Events));
    }

    [Fact]
    public void A_floor_from_a_restore_or_reinstall_is_never_lost()
    {
        var m = new TrialCounterModel(Guid.NewGuid());
        for (var i = 1; i <= 40; i++) m.Apply(Biz(i), Now, 100);           // an old backup restored: company N = 40
        var r = m.Apply(Biz(41), Now, 100, floor: 90);                     // system/local high-water says 90
        Assert.Equal((TrialCountOutcome.Counted, 91L), (r.Outcome, r.N));
        for (var i = 42; i <= 50; i++) m.Apply(Biz(i), Now, 100, floor: 90);
        Assert.Equal(100, m.Row.N);
        Assert.Equal(TrialCountOutcome.LimitReached, m.Apply(Biz(51), Now, 100, floor: 0).Outcome);
        Assert.Equal(100, m.Reconcile(5));                                // reconcile never lowers
        Assert.Equal(150, m.Reconcile(150));
        Assert.True(TrialChain.Verify(m.Row, m.Events));                   // N > events is consistent evidence after a raise
        var full = new TrialCounterModel(Guid.NewGuid());
        Assert.Equal(TrialCountOutcome.LimitReached, full.Apply(Biz(1), Now, 100, floor: 100).Outcome);
        Assert.Equal(0, full.Row.N);                                       // a refused posting rolls back the floor raise too
        Assert.Equal(TrialCountOutcome.AlreadyCounted, Seeded(1).Apply(Biz(1), Now, 100, floor: 7).Outcome);
    }

    private static TrialCounterModel Seeded(int n) { var m = new TrialCounterModel(Guid.NewGuid()); for (var i = 1; i <= n; i++) m.Apply(Biz(i), Now, 100); return m; }

    [Fact]
    public void A_licensed_installation_keeps_counting_without_limit_and_invalid_input_is_refused()
    {
        var m = new TrialCounterModel(Guid.NewGuid());
        for (var i = 1; i <= 150; i++) Assert.Equal(TrialCountOutcome.Counted, m.Apply(Biz(i), Now, null).Outcome);
        Assert.Equal(150, m.Row.N);
        foreach (var bad in new PostingFact?[] { null, new(new("Bad", "x"), PostingNature.BusinessTransaction, PostingChannel.Api), new(new("ok", "x"), PostingNature.Correction, PostingChannel.Api, new("ok", "a|b")), new(null!, PostingNature.BusinessTransaction, PostingChannel.Api) })
        {
            var r = m.Apply(bad!, Now, 100);
            Assert.Equal((TrialCountOutcome.Invalid, false), (r.Outcome, r.PostingAllowed));
        }
        Assert.Equal(TrialCountOutcome.Invalid, m.Apply(Biz(1), Now, -1).Outcome);
        Assert.Throws<ArgumentException>(() => new TrialCounterModel(Guid.Empty));
        Assert.Equal(150, m.Row.N);
    }

    [Fact]
    public void Effective_count_is_the_maximum_of_every_floor()
    {
        Assert.Equal(90, TrialEffectiveCount.Compute(40, 40, 90, null));
        Assert.Equal(95, TrialEffectiveCount.Compute(40, 40, 90, 95));
        Assert.Equal(60, TrialEffectiveCount.Compute(40, 60, null, null));
        Assert.Equal(70, TrialEffectiveCount.Compute(70, 0, 10, 20));
        Assert.Equal(0, TrialEffectiveCount.Compute(-5, -1, -9, null));
    }

    [Fact]
    public void The_chain_detects_deletion_editing_truncation_reordering_and_counter_rollback()
    {
        var m = Seeded(5);
        var row = m.Row; var ev = m.Events;
        Assert.True(TrialChain.Verify(row, ev));
        Assert.False(TrialChain.Verify(row, ev.Where(e => e.Seq != 3).ToList()));                                              // deleted middle row
        Assert.False(TrialChain.Verify(row, ev.Take(4).ToList()));                                                              // truncated tail, row unchanged
        Assert.False(TrialChain.Verify(row with { Events = 4 }, ev.Take(4).ToList()));                                          // truncated tail + count edited: head hash mismatch
        Assert.False(TrialChain.Verify(row, ev.Select(e => e.Seq == 2 ? e with { Key = E("journal_manual", "zz") } : e).ToList()));
        Assert.False(TrialChain.Verify(row, ev.Select(e => e.Seq == 2 ? e with { CountedAt = e.CountedAt.AddSeconds(1) } : e).ToList()));
        Assert.False(TrialChain.Verify(row, [ev[1], ev[0], .. ev.Skip(2)]));
        Assert.False(TrialChain.Verify(row with { N = 4 }, ev));                                                                 // counter lowered below its events
        Assert.False(TrialChain.Verify(row with { N = -1 }, ev));
        Assert.False(TrialChain.Verify(row with { LineageId = Guid.NewGuid() }, ev));                                           // events moved into another lineage
        Assert.False(TrialChain.Verify(row with { HeadHash = new byte[32] }, ev));
        Assert.False(TrialChain.Verify(row with { HeadHash = new byte[31] }, ev));
        Assert.False(TrialChain.Verify(row, ev.Select(e => e.Seq == 5 ? e with { Hash = new byte[32] } : e).ToList()));
        Assert.False(TrialChain.Verify(row, ev.Select(e => e.Seq == 1 ? e with { PrevHash = new byte[] { 1 } } : e).ToList()));
        Assert.False(TrialChain.Verify(null, ev)); Assert.False(TrialChain.Verify(row, null));
        Assert.False(TrialChain.Verify(row, [.. ev.Take(4), null!]));
        Assert.True(TrialChain.Verify(new(Guid.NewGuid(), 0, 0, TrialChain.Genesis), []));
        Assert.True(TrialChain.Verify(row with { N = 80 }, ev));                                                                 // raised by a floor: consistent
        // duplicate key, even with a recomputed chain, is refused
        var lin = Guid.NewGuid(); var k = E("journal_manual", "d");
        var h1 = TrialChain.Hash(TrialChain.Genesis, lin, 1, k, Now); var h2 = TrialChain.Hash(h1, lin, 2, k, Now);
        Assert.False(TrialChain.Verify(new(lin, 2, 2, h2), [new(1, k, Now, TrialChain.Genesis, h1), new(2, k, Now, h1, h2)]));
    }

    [Fact]
    public void Chain_hash_encoding_is_pinned()
    {
        // pinned so the draft SQL trigger (sha256(prev || convert_to(text, 'UTF8'))) can be checked against the same bytes
        var lin = Guid.Parse("00000000-0000-4000-8000-000000000001");
        var h = TrialChain.Hash(TrialChain.Genesis, lin, 1, new("journal_manual", "j-1"), new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var text = "HASM-TRIAL-EVENT-v1|00000000-0000-4000-8000-000000000001|1|journal_manual|j-1|2026-01-02T03:04:05Z";
        Assert.Equal(SHA256.HashData([.. new byte[32], .. System.Text.Encoding.UTF8.GetBytes(text)]), h);
    }

    // ------------------------------------------------------------------ owner decision D-577 (Q-4, Q-7) acceptance tests
    private static IEnumerable<LicenceSnapshot> ReadOnlyStates() =>
    [
        TrialState(U(companies: 2)),                                                                                                   // unlicensed over limit
        PerpState(entitled: false),                                                                                                     // unentitled version
        LicenceStateDerivation.Derive(new(EntitlementBasis.Subscription, "x", Sub(), null, Now, Capability.ReadOnly, SubscriptionState.ReadOnlyExpired), U(), Now),
        LicenceStateDerivation.Derive(new(EntitlementBasis.Subscription, "x", Sub(), null, Now, Capability.ReadOnly, SubscriptionState.ReadOnlyUnverified), U(), Now),
        LicenceStateDerivation.Derive(new(EntitlementBasis.Subscription, "x", Sub(), null, Now, Capability.ReadOnly, SubscriptionState.Suspended), U(), Now),
    ];

    [Fact, Trait("Acceptance", "AT-L4A-Q4-01")]
    public void Q4_mode1_trial_limit_reached_allows_exactly_corrections_drafts_and_master_data_within_limits()
    {
        var u = U(companies: 0, users: 0, branches: 0, warehouses: 0, trial: 100);
        var s = TrialState(u);
        Assert.Equal(LicenceStateKind.TrialLimitReached, s.Kind);
        // the complete catalogue at the limit, with room in every creation limit (strict reading, review M1)
        var expected = AlwaysAllowed.Concat([LicensedOperation.CorrectionPosting, LicensedOperation.DraftCreateOrEdit, LicensedOperation.MasterDataWrite, LicensedOperation.MasterDataImport,
            LicensedOperation.CreateCompany, LicensedOperation.CreateOrEnableUser, LicensedOperation.CreateBranch, LicensedOperation.CreateWarehouse, LicensedOperation.UseFeature]).OrderBy(x => x);
        Assert.Equal(expected, Enum.GetValues<LicensedOperation>().Where(op => LicenceEnforcementPolicy.Decide(s, u, Req(op, "reports")).Allowed).OrderBy(x => x));
        foreach (var op in new[] { LicensedOperation.CountedPosting, LicensedOperation.DocumentApproval, LicensedOperation.BusinessDataWrite, LicensedOperation.SettingsWrite, LicensedOperation.TransactionImport })
            Assert.Equal("trial_limit_reached", LicenceEnforcementPolicy.Decide(s, u, new(op)).Code);
        u = U(trial: 100); s = TrialState(u);
        // master-data management stays WITHIN the Trial limits
        Assert.Equal("warehouse_limit_reached", LicenceEnforcementPolicy.Decide(s, u, new(LicensedOperation.CreateWarehouse)).Code);
        Assert.Equal("branch_limit_reached", LicenceEnforcementPolicy.Decide(s, u, new(LicensedOperation.CreateBranch)).Code);
        Assert.Equal("module_not_licensed", LicenceEnforcementPolicy.Decide(s, u, new(LicensedOperation.UseFeature, GatedFeatures.Designers)).Code);
    }

    [Fact, Trait("Acceptance", "AT-L4A-Q4-02")]
    public void Q4_mode2_licence_read_only_allows_exactly_the_recovery_set()
    {
        var allowed = new[] { LicensedOperation.SignIn, LicensedOperation.Read, LicensedOperation.Report, LicensedOperation.Export, LicensedOperation.Backup, LicensedOperation.RestoreOwnBackup, LicensedOperation.DraftRetain, LicensedOperation.LicenceManagement };
        foreach (var s in ReadOnlyStates())
        {
            Assert.Equal(Capability.ReadOnly, s.Capability);
            var actual = Enum.GetValues<LicensedOperation>().Where(op => LicenceEnforcementPolicy.Decide(s, U(companies: 0, users: 0, branches: 0, warehouses: 0), Req(op, "reports")).Allowed).OrderBy(x => x);
            Assert.Equal(allowed.OrderBy(x => x), actual);
            foreach (var op in new[] { LicensedOperation.DraftCreateOrEdit, LicensedOperation.CountedPosting, LicensedOperation.CorrectionPosting, LicensedOperation.DocumentApproval, LicensedOperation.MasterDataImport, LicensedOperation.TransactionImport, LicensedOperation.MasterDataWrite, LicensedOperation.BusinessDataWrite })
                Assert.Equal("license_read_only", LicenceEnforcementPolicy.Decide(s, U(), new(op)).Code);
        }
    }

    [Fact, Trait("Acceptance", "AT-L4A-Q4-03")]
    public void Q4_an_existing_draft_is_preserved_across_a_state_change_but_not_edited_further()
    {
        var r = new Rig();
        var svc = r.Svc(TimeSpan.Zero);
        Assert.True(svc.Import(r.S.File(Sub(paid: Now.AddDays(20)))).Accepted);
        var gate = new LicenceEnforcementGate(svc, () => U());
        Assert.True(gate.Check(new(LicensedOperation.DraftCreateOrEdit)).Allowed);                                // FULL: the user works on a draft
        r.C.T = Now.AddDays(100);                                                                                 // the subscription expires while the draft exists
        Assert.Equal(Capability.ReadOnly, svc.Current(U()).Capability);
        Assert.True(gate.Check(new(LicensedOperation.DraftRetain)).Allowed);                                      // kept and readable
        Assert.True(gate.Check(new(LicensedOperation.Read)).Allowed);
        Assert.Equal("license_read_only", gate.Check(new(LicensedOperation.DraftCreateOrEdit)).Code);              // no new draft, no further edit
        Assert.Equal("license_read_only", gate.Check(new(LicensedOperation.CountedPosting)).Code);
        // retaining drafts never depends on the state, even when the state cannot be computed
        Assert.True(new LicenceEnforcementGate(svc, () => throw new InvalidOperationException()).Check(new(LicensedOperation.DraftRetain)).Allowed);
        foreach (var s in ReadOnlyStates().Append(TrialState(U(trial: 100))).Append(PerpState()))
            Assert.True(LicenceEnforcementPolicy.Decide(s, U(), new(LicensedOperation.DraftRetain)).Allowed);
        Assert.True(LicenceEnforcementPolicy.Decide(null, null, new(LicensedOperation.DraftRetain)).Allowed);
    }

    private static PostingFact Corr(string id, TrialEventKey target, PostingChannel ch = PostingChannel.UserInterface) => new(E("journal_reversal", id), PostingNature.Correction, ch, target);

    [Fact, Trait("Acceptance", "AT-L4A-Q7-01")]
    public void Q7_a_correction_linked_to_a_counted_transaction_never_consumes_through_any_channel_even_at_the_limit()
    {
        var m = Seeded(100);
        var i = 0;
        foreach (var ch in Enum.GetValues<PostingChannel>())
        {
            var r = m.Apply(Corr("r-" + i, E("journal_manual", "s-" + (++i)), ch), Now, 100);
            Assert.Equal((TrialCountOutcome.NotCounted, "correction_of_counted_event", true), (r.Outcome, r.Code, r.PostingAllowed));
        }
        Assert.Equal((100L, 100L), (m.Row.N, m.Row.Events));
    }

    [Fact, Trait("Acceptance", "AT-L4A-Q7-02")]
    public void Q7_a_new_posting_or_repost_consumes_a_new_transaction_through_any_channel()
    {
        var m = Seeded(90);
        var j = 0;
        foreach (var ch in Enum.GetValues<PostingChannel>())
        {
            Assert.Equal(TrialCountOutcome.NotCounted, m.Apply(Corr("rv-" + j, E("journal_manual", "s-" + (j + 1)), ch), Now, 100).Outcome);          // reverse the original
            Assert.Equal(TrialCountOutcome.Counted, m.Apply(new(E("journal_manual", "repost-" + j), PostingNature.BusinessTransaction, ch), Now, 100).Outcome);   // repost = new
            j++;
        }
        Assert.Equal(90 + Enum.GetValues<PostingChannel>().Length, m.Row.N);
        while (m.Row.N < 100) m.Apply(Biz(5000 + (int)m.Row.N), Now, 100);
        Assert.Equal(TrialCountOutcome.LimitReached, m.Apply(new(E("journal_manual", "repost-x"), PostingNature.BusinessTransaction, PostingChannel.Import), Now, 100).Outcome);
    }

    [Fact, Trait("Acceptance", "AT-L4A-Q7-03")]
    public void Q7_a_correction_linked_to_an_uncounted_or_unknown_event_counts_so_a_fabricated_link_is_no_bypass()
    {
        var m = Seeded(10);
        m.Apply(new(E("opening_balance", "ob-1"), PostingNature.OpeningData, PostingChannel.Import, null, Opening()), Now, 100);   // excluded, not in the ledger
        m.Apply(new(E("system_entry", "c-1"), PostingNature.SystemGenerated, PostingChannel.System), Now, 100);
        foreach (var ch in new[] { PostingChannel.Api, PostingChannel.Import, PostingChannel.RecurringRun })
        {
            var r = m.Apply(Corr("fake-" + ch, E("journal_manual", "never-posted-" + ch), ch), Now, 100);
            Assert.Equal((TrialCountOutcome.Counted, "correction_target_not_counted_counts"), (r.Outcome, r.Code));
        }
        // a reversal linked to an event of ANOTHER kind (an excluded opening entry, a system entry) is incoherent and refused (L9)
        foreach (var target in new[] { E("opening_balance", "ob-1"), E("system_entry", "c-1") })
            Assert.Equal("trial_event_nature_mismatch", m.Apply(Corr("x-" + target.Kind, target), Now, 100).Code);
        Assert.Equal(13, m.Row.N);
        var full = Seeded(100);
        Assert.Equal(TrialCountOutcome.LimitReached, full.Apply(Corr("fake", E("journal_manual", "never-posted"), PostingChannel.Api), Now, 100).Outcome);
    }

    [Fact, Trait("Acceptance", "AT-L4A-Q7-04")]
    public void Q7_retries_of_postings_and_of_corrections_are_idempotent_also_in_parallel()
    {
        var m = Seeded(50);
        var results = new System.Collections.Concurrent.ConcurrentBag<TrialCountResult>();
        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results.Add(i % 2 == 0
            ? m.Apply(new(E("journal_manual", "retry-1"), PostingNature.BusinessTransaction, (PostingChannel)(i % 5)), Now, 100)
            : m.Apply(Corr("rev-1", E("journal_manual", "s-7"), (PostingChannel)(i % 5)), Now, 100)));
        Assert.Equal(1, results.Count(x => x.Outcome == TrialCountOutcome.Counted));
        Assert.Equal(51, m.Row.N);
        Assert.True(TrialChain.Verify(m.Row, m.Events));
    }

    [Fact, Trait("Acceptance", "AT-L4A-Q7-05")]
    public void Q7_a_restored_older_database_keeps_the_floor_and_a_correction_of_a_lost_original_counts()
    {
        // installation counted 1..60; a backup taken at 40 is restored; the system/local high-water is 60
        var restored = Seeded(40);
        var r1 = restored.Apply(Corr("rev-55", E("journal_manual", "s-55"), PostingChannel.UserInterface), Now, 100, floor: 60);   // s-55 was lost by the restore
        Assert.Equal((TrialCountOutcome.Counted, 61L), (r1.Outcome, r1.N));
        var r2 = restored.Apply(Corr("rev-10", E("journal_manual", "s-10"), PostingChannel.Import), Now, 100, floor: 60);           // s-10 survived: genuine correction
        Assert.Equal((TrialCountOutcome.NotCounted, 61L), (r2.Outcome, restored.Row.N));
        Assert.Equal(61, restored.Reconcile(0));
    }

    [Fact, Trait("Acceptance", "AT-L4A-Q7-06")]
    public void Q7_cancellation_and_correction_never_refund_and_a_chain_correction_is_linked_to_its_root()
    {
        var m = Seeded(3);
        var root = E("commercial_document", "root-9");
        m.Apply(new(root, PostingNature.BusinessTransaction, PostingChannel.UserInterface), Now, 100);                   // delivery
        m.Apply(new(root, PostingNature.BusinessTransaction, PostingChannel.Api), Now, 100);                             // invoice of the same chain
        Assert.Equal(TrialCountOutcome.NotCounted, m.Apply(new(E("commercial_reversal", "rev-9"), PostingNature.Correction, PostingChannel.UserInterface, root), Now, 100).Outcome);
        Assert.Equal(TrialCountOutcome.NotCounted, m.Apply(new(root, PostingNature.Cancellation, PostingChannel.UserInterface), Now, 100).Outcome);
        Assert.Equal(4, m.Row.N);                                                                                         // 3 + one chain; nothing refunded
    }

    // ------------------------------------------------------------------ review round 1 (M2, M3, M4, L2, L5, L7)
    [Fact, Trait("Acceptance", "AT-L4A-R-M2")]
    public void M2_event_keys_are_server_derived_per_posting_and_a_repost_after_cancellation_is_a_new_event()
    {
        var doc = Guid.NewGuid();
        var k1 = TrialEventKeys.ForPostedDocument(TrialEventKind.CommercialDocument, doc, 1);
        Assert.Equal(("commercial_document", doc.ToString("D") + ":1"), (k1.Kind, k1.SourceId));
        Assert.True(TrialEventKeys.IsServerDerived(k1));
        var m = Seeded(10);
        Assert.Equal(TrialCountOutcome.Counted, m.Apply(new(k1, PostingNature.BusinessTransaction, PostingChannel.Api), Now, 100).Outcome);
        Assert.Equal(TrialCountOutcome.AlreadyCounted, m.Apply(new(k1, PostingNature.BusinessTransaction, PostingChannel.UserInterface), Now, 100).Outcome);   // retry of the same posting
        Assert.Equal(TrialCountOutcome.NotCounted, m.Apply(new(k1, PostingNature.Cancellation, PostingChannel.UserInterface), Now, 100).Outcome);
        var k2 = TrialEventKeys.ForPostedDocument(TrialEventKind.CommercialDocument, doc, 2);                                                                       // the same document re-posted
        Assert.Equal(TrialCountOutcome.Counted, m.Apply(new(k2, PostingNature.BusinessTransaction, PostingChannel.UserInterface), Now, 100).Outcome);
        // a delivery and its invoice are two documents: two events until the owner answers the chain reading (D-273 / O-4 OPEN)
        Assert.Equal(TrialCountOutcome.Counted, m.Apply(new(TrialEventKeys.ForPostedDocument(TrialEventKind.CommercialDocument, Guid.NewGuid(), 1), PostingNature.BusinessTransaction, PostingChannel.UserInterface), Now, 100).Outcome);
        Assert.Equal(13, m.Row.N);
        // anything not produced by the factory is refused: client/import ids, chain roots, upper case, leading zeros, uncatalogued kinds
        foreach (var bad in new TrialEventKey[] { new("journal_manual", "s-1"), new("commercial_chain", doc.ToString("D") + ":1"), new("journal_manual", doc.ToString("D").ToUpperInvariant() + ":1"),
            new("journal_manual", doc.ToString("D") + ":01"), new("journal_manual", doc.ToString("D") + ":0"), new("journal_manual", doc.ToString("D")), new("journal_manual", Guid.Empty.ToString("D") + ":1"),
            new("journal_manual", doc.ToString("N") + "xxxx:1"), new("journal_manual", doc.ToString("D") + ":1234567890") })
        {
            Assert.False(TrialEventKeys.IsServerDerived(bad), bad.SourceId);
            Assert.Equal("trial_event_key_not_server_derived", m.Apply(new(bad, PostingNature.BusinessTransaction, PostingChannel.Import), Now, 100).Code);
            Assert.Equal("trial_event_key_not_server_derived", m.Apply(Corr("c-" + bad.SourceId, bad), Now, 100).Code);
        }
        Assert.False(TrialEventKeys.IsServerDerived(null));
        Assert.Throws<ArgumentException>(() => TrialEventKeys.ForPostedDocument(TrialEventKind.JournalManual, Guid.Empty, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrialEventKeys.ForPostedDocument(TrialEventKind.JournalManual, doc, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrialEventKeys.ForPostedDocument((TrialEventKind)99, doc, 1));
        Assert.Equal(Enum.GetValues<TrialEventKind>().Length, Enum.GetValues<TrialEventKind>().Select(TrialEventKeys.Code).Distinct().Count());
        Assert.All(Enum.GetValues<TrialEventKind>(), k => Assert.True(TrialEventKeys.ForPostedDocument(k, doc, TrialEventKeys.MaxOccurrence).IsWellFormed));
    }

    [Fact, Trait("Acceptance", "AT-L4A-R-M3")]
    public void M3_feature_catalogue_is_closed_unknown_codes_are_refused()
    {
        var trial = TrialState(U());
        var lic = PerpState(Perp(features: "multi_currency"));
        foreach (var b in FeatureCatalogue.BaseModules) { Assert.True(LicenceEnforcementPolicy.IsFeatureAllowed(trial, b)); Assert.True(LicenceEnforcementPolicy.IsFeatureAllowed(lic, b)); }
        foreach (var unknown in new[] { "multicurrency", "multi_currencies", "payroll", "designer", "cheque" })
        {
            Assert.False(LicenceEnforcementPolicy.IsFeatureAllowed(trial, unknown), unknown);
            Assert.False(LicenceEnforcementPolicy.IsFeatureAllowed(lic, unknown), unknown);
        }
        Assert.False(LicenceEnforcementPolicy.IsFeatureAllowed(trial, "multi_currency"));
        Assert.True(LicenceEnforcementPolicy.IsFeatureAllowed(lic, "multi_currency"));
        Assert.Empty(FeatureCatalogue.BaseModules.Intersect(GatedFeatures.All));
    }

    [Fact, Trait("Acceptance", "AT-L4A-R-M4")]
    public void M4_licensed_usage_above_signed_limits_keeps_existing_data_usable_and_refuses_only_new_entities_pending_the_owner()
    {
        // current, deliberately conservative behaviour while the owner question is open: no new entity beyond the signed limits, nothing existing held hostage, perpetual rights never disabled
        var s = PerpState(Perp(companies: 2, seatMode: "named", seats: 3));
        var over = U(companies: 5, users: 9);
        Assert.Equal(Capability.Full, s.Capability);
        Assert.Equal("company_limit_reached", LicenceEnforcementPolicy.Decide(s, over, new(LicensedOperation.CreateCompany)).Code);
        Assert.Equal("user_limit_reached", LicenceEnforcementPolicy.Decide(s, over, new(LicensedOperation.CreateOrEnableUser)).Code);
        foreach (var op in new[] { LicensedOperation.CountedPosting, LicensedOperation.BusinessDataWrite, LicensedOperation.MasterDataWrite, LicensedOperation.Export })
            Assert.True(LicenceEnforcementPolicy.Decide(s, over, Req(op)).Allowed, op.ToString());
    }

    [Fact, Trait("Acceptance", "AT-L4A-R-L5")]
    public void L5_an_unpersisted_high_water_downgrades_a_full_subscription_but_never_a_perpetual()
    {
        var r = new Rig();
        var svc = r.Svc(TimeSpan.Zero);
        Assert.True(svc.Import(r.S.File(Sub())).Accepted);
        r.St.ThrowOnSave = true; r.C.T = Now.AddSeconds(5);
        var s = svc.Current(U());
        Assert.Equal((Capability.ReadOnly, "license_high_water_unpersisted", LicenceStateKind.SubscriptionReadOnly), (s.Capability, s.Code, s.Kind));
        r.St.ThrowOnSave = false; r.St.RefuseSave = true; r.C.T = Now.AddSeconds(6);                 // a compare-and-set conflict that leaves a lower stored value
        Assert.Equal("license_high_water_unpersisted", svc.Current(U()).Code);
        r.St.RefuseSave = false; r.C.T = Now.AddSeconds(7);
        Assert.Equal(Capability.Full, svc.Current(U()).Capability);                                  // recovers at once (never cached)
        var p = new Rig(); var ps = p.Svc(TimeSpan.Zero);
        Assert.True(ps.Import(p.S.File(Perp())).Accepted);
        p.St.ThrowOnSave = true; p.C.T = Now.AddSeconds(5);
        Assert.Equal(Capability.Full, ps.Current(U()).Capability);                                   // P-3: perpetual is clock-independent
    }

    [Fact, Trait("Acceptance", "AT-L4A-R-L2")]
    public void L2_concurrent_reads_and_invalidations_never_tear_the_cache()
    {
        var r = new Rig();
        var svc = r.Svc();
        Assert.True(svc.Import(r.S.File(Perp())).Accepted);
        var caps = new System.Collections.Concurrent.ConcurrentBag<Capability>();
        Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => { if (i % 7 == 0) svc.Invalidate(); caps.Add(svc.Current(U()).Capability); });
        Assert.All(caps, c => Assert.Equal(Capability.Full, c));
    }

    [Fact, Trait("Acceptance", "AT-L4A-R-L7")]
    public void L7_restore_requires_a_verified_own_backup_and_never_lowers_floors()
    {
        var ownP = new BackupProvenance(true, Install, Guid.NewGuid(), 40, Now.AddDays(-3));
        var verifier = new OwnBackupVerifier(Install);
        Assert.Equal((true, "backup_own"), (verifier.Verify(ownP).IsOwn, verifier.Verify(ownP).Code));
        Assert.Equal("backup_not_own", verifier.Verify(ownP with { InstallationId = "HI-FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF" }).Code);
        Assert.Equal("backup_not_own", verifier.Verify(ownP with { InstallationId = null }).Code);
        Assert.Equal("backup_provenance_invalid", verifier.Verify(ownP with { ManifestSignatureValid = false }).Code);
        Assert.Equal("backup_provenance_invalid", verifier.Verify(ownP with { TrialCountAtBackup = -1 }).Code);
        Assert.Equal("backup_provenance_invalid", verifier.Verify(null).Code);
        Assert.Equal("backup_not_own", OwnBackupRule.Evaluate(ownP, "").Code);
        foreach (var st in ReadOnlyStates().Append(TrialState(U(trial: 100))).Append(PerpState()).Append(null))
        {
            Assert.True(LicenceEnforcementPolicy.Decide(st, U(), new(LicensedOperation.RestoreOwnBackup, null, verifier.Verify(ownP))).Allowed);
            Assert.Equal("backup_not_verified", LicenceEnforcementPolicy.Decide(st, U(), new(LicensedOperation.RestoreOwnBackup)).Code);
            Assert.Equal("backup_not_own", LicenceEnforcementPolicy.Decide(st, U(), new(LicensedOperation.RestoreOwnBackup, null, verifier.Verify(ownP with { InstallationId = "other" }))).Code);
        }
        var gate = new LicenceEnforcementGate(new Rig().Svc(), () => throw new InvalidOperationException());
        Assert.Equal("backup_not_verified", gate.Check(new(LicensedOperation.RestoreOwnBackup)).Code);
        Assert.True(gate.Check(new(LicensedOperation.RestoreOwnBackup, null, verifier.Verify(ownP))).Allowed);
        Assert.Equal((90L, (DateTimeOffset?)Now), OwnBackupRule.FloorsAfterRestore(90, Now, ownP));                 // newer current floors win
        Assert.Equal((40L, (DateTimeOffset?)Now.AddDays(-3)), OwnBackupRule.FloorsAfterRestore(0, null, ownP));     // a fresh installation adopts the backup's floors
        Assert.Equal((40L, (DateTimeOffset?)Now.AddDays(-3)), OwnBackupRule.FloorsAfterRestore(-5, Now.AddDays(-9), ownP));
        Assert.Equal((90L, (DateTimeOffset?)Now), OwnBackupRule.FloorsAfterRestore(90, Now, ownP with { HighWaterAtBackup = null }));
    }

    [Fact, Trait("Acceptance", "AT-L4A-R-L9")]
    public void L9_kind_and_nature_must_be_coherent_the_reviewers_three_free_posting_probes_are_refused()
    {
        var m = Seeded(100);                                                                                         // at the limit: every probe would otherwise be a free posting
        var journal = E("journal_manual", "s-1");
        // probe 1: a business kind posted with nature Correction linked to a counted journal
        Assert.Equal("trial_event_nature_mismatch", m.Apply(new(E("journal_manual", "free-1"), PostingNature.Correction, PostingChannel.Api, journal), Now, 100).Code);
        // probe 2: a cash-voucher reversal linked to a counted JOURNAL
        Assert.Equal("trial_event_nature_mismatch", m.Apply(new(E("cash_voucher_reversal", "free-2"), PostingNature.Correction, PostingChannel.Import, journal), Now, 100).Code);
        // probe 3: a business kind posted with nature SystemGenerated
        Assert.Equal("trial_event_nature_mismatch", m.Apply(new(E("journal_manual", "free-3"), PostingNature.SystemGenerated, PostingChannel.System), Now, 100).Code);
        Assert.Equal((100L, 100L), (m.Row.N, m.Row.Events));
        Assert.False(m.Apply(new(E("journal_manual", "free-1"), PostingNature.Correction, PostingChannel.Api, journal), Now, 100).PostingAllowed);
        // every coherent pair is accepted; every reversal kind only against its own base kind
        var pairs = new (string Rev, string Base)[] { ("journal_reversal", "journal_manual"), ("stock_reversal", "stock_document"), ("stock_adjustment_reversal", "stock_adjustment"),
            ("cash_voucher_reversal", "cash_voucher"), ("cash_transfer_reversal", "cash_transfer"), ("commercial_reversal", "commercial_document") };
        foreach (var (rev, bas) in pairs)
        {
            Assert.True(TrialEventKeys.IsCoherent(new(E(rev, "r"), PostingNature.Correction, PostingChannel.Api, E(bas, "b"))), rev);
            Assert.True(TrialEventKeys.IsCoherent(new(E(rev, "r"), PostingNature.Correction, PostingChannel.Api)), rev);
            Assert.True(TrialEventKeys.IsCoherent(new(E(bas, "b"), PostingNature.BusinessTransaction, PostingChannel.Api)), bas);
            Assert.True(TrialEventKeys.IsCoherent(new(E(bas, "b"), PostingNature.Cancellation, PostingChannel.Api)), bas);
            Assert.False(TrialEventKeys.IsCoherent(new(E(rev, "r"), PostingNature.BusinessTransaction, PostingChannel.Api)), rev);
            foreach (var (_, other) in pairs.Where(p => p.Base != bas))
                Assert.False(TrialEventKeys.IsCoherent(new(E(rev, "r"), PostingNature.Correction, PostingChannel.Api, E(other, "b"))), rev + "->" + other);
        }
        Assert.True(TrialEventKeys.IsCoherent(new(E("system_entry", "x"), PostingNature.SystemGenerated, PostingChannel.System)));
        Assert.True(TrialEventKeys.IsCoherent(new(E("master_data_import", "x"), PostingNature.MasterDataImport, PostingChannel.Import)));
        Assert.True(TrialEventKeys.IsCoherent(new(E("opening_balance", "x"), PostingNature.OpeningData, PostingChannel.Import)));
        foreach (var k in new[] { "system_entry", "master_data_import", "opening_balance", "journal_reversal" })
            Assert.False(TrialEventKeys.IsCoherent(new(E(k, "x"), PostingNature.BusinessTransaction, PostingChannel.Api)), k);
        Assert.False(TrialEventKeys.IsCoherent(new(E("journal_manual", "x"), PostingNature.Correction, PostingChannel.Api)));                        // business kind as an unlinked "correction"
        Assert.False(TrialEventKeys.IsCoherent(new(E("journal_manual", "x"), PostingNature.MasterDataImport, PostingChannel.Import)));
        Assert.False(TrialEventKeys.IsCoherent(new(E("journal_manual", "x"), PostingNature.OpeningData, PostingChannel.Import)));
        Assert.False(TrialEventKeys.IsCoherent(new(E("system_entry", "x"), PostingNature.SystemGenerated, PostingChannel.System, journal)));
        Assert.False(TrialEventKeys.IsCoherent(new(E("journal_manual", "x"), PostingNature.BusinessTransaction, PostingChannel.Api, journal)));
        Assert.False(TrialEventKeys.IsCoherent(new(E("journal_manual", "x"), (PostingNature)99, PostingChannel.Api)));
        Assert.False(TrialEventKeys.IsCoherent(null!));
    }

    // ------------------------------------------------------------------ inert: wiring scans
    private static string SrcRoot()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        return Path.Combine(root!, "src");
    }

    private static IEnumerable<string> ProductionFiles() =>
        Directory.EnumerateFiles(SrcRoot(), "*.cs", SearchOption.AllDirectories).Where(f => { var n = f.Replace('\\', '/'); return !n.Contains("/obj/") && !n.Contains("/bin/"); });

    private static bool InStateFolder(string f) => f.Replace('\\', '/').Contains("/Hasm.Infrastructure/Licensing/State/");

    private static bool InGateFolder(string f) => f.Replace('\\', '/').Contains("/Hasm.Infrastructure/Licensing/Gate/");

    private static readonly Regex Registration = new(@"IServiceCollection|ServiceDescriptor|\bAdd(Keyed)?(Singleton|Scoped|Transient)\b|\bTryAdd\w*|AddHostedService|IHostedService|BackgroundService|Microsoft\.Extensions|\bMap(Get|Post|Put|Patch|Delete|Group)\b|WebApplication|Npgsql|\bFile\.|\bDirectory\.|HttpClient|\bProcess\.|Environment\.", RegexOptions.Compiled);
    private static readonly Regex Namespace = new(@"Licensing\.State\b|\bnamespace\s+Hasm\.Infrastructure\.Licensing\b[\s\S]*\bState\s*\.\s*[A-Z]", RegexOptions.Compiled);

    private static List<string> StateTypeNames() =>
        typeof(LicenceStateService).Assembly.GetTypes().Where(t => t.Namespace == "Hasm.Infrastructure.Licensing.State" && !t.IsNested && !t.Name.StartsWith('<')).Select(t => t.Name.Split('`')[0]).Distinct().ToList();

    [Fact]
    public void Nothing_outside_the_state_folder_references_its_namespace_or_types_and_the_folder_has_no_wiring_or_io()
    {
        var names = StateTypeNames();
        Assert.Contains("LicenceStateService", names); Assert.Contains("TrialCounterModel", names);
        var typeRx = new Regex(@"\b(" + string.Join("|", names.Select(Regex.Escape)) + @")\b");
        var outside = ProductionFiles().Where(f => !InStateFolder(f) && !InGateFolder(f)).Where(f => { var t = File.ReadAllText(f); return Namespace.IsMatch(t) || typeRx.IsMatch(t); }).Select(Path.GetFileName).ToList();
        Assert.Empty(outside);
        var inside = ProductionFiles().Where(InStateFolder).ToList();
        Assert.Equal(4, inside.Count);
        Assert.Empty(inside.Where(f => Registration.IsMatch(Regex.Replace(File.ReadAllText(f), @"//[^\n]*|///[^\n]*", ""))).Select(Path.GetFileName));
        // L4b/L4c (D-595): the Gate folder may consume State types (the only widening), but is held to the same no-wiring/no-IO rule and the exact 5-file count
        var gate = ProductionFiles().Where(InGateFolder).ToList();
        Assert.Equal(5, gate.Count);   // Q-L42: + CompanySelectionGateSource
        Assert.Empty(gate.Where(f => Registration.IsMatch(Regex.Replace(File.ReadAllText(f), @"//[^\n]*|///[^\n]*", ""))).Select(Path.GetFileName));
    }

    [Fact]
    public void Wiring_scan_catches_mutations()
    {
        Assert.Matches(Namespace, "using Hasm.Infrastructure.Licensing.State;");
        Assert.Matches(Namespace, "using S = Hasm.Infrastructure.Licensing.State;");
        Assert.Matches(Namespace, "namespace Hasm.Infrastructure.Licensing;\nclass X { State.LicenceStateService s; }");
        Assert.DoesNotMatch(Namespace, "namespace Hasm.Infrastructure.Licensing;\nclass X { }");
        var typeRx = new Regex(@"\b(" + string.Join("|", StateTypeNames().Select(Regex.Escape)) + @")\b");
        Assert.Matches(typeRx, "app.MapGet(\"/api/v1/license/status\", (LicenceStateService s) => s);");
        Assert.Matches(typeRx, "if (!gate.Check(new EnforcementRequest(LicensedOperation.CountedPosting)).Allowed) throw;");
        Assert.Matches(Registration, "services.AddSingleton<ILicenceStateStore, PgStore>();");
        Assert.Matches(Registration, "using var c = new NpgsqlConnection(cs);");
        Assert.Matches(Registration, "var s = File.ReadAllText(p);");
    }

    [Fact]
    public void Reflection_no_state_type_is_an_extension_or_takes_hosting_or_identity_types()
    {
        var types = typeof(LicenceStateService).Assembly.GetTypes().Where(t => t.Namespace == "Hasm.Infrastructure.Licensing.State").ToList();
        Assert.NotEmpty(types);
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var t in types)
        {
            Assert.DoesNotContain(t.GetInterfaces(), i => i.FullName?.StartsWith("Microsoft.Extensions") == true);
            foreach (var m in t.GetMethods(flags).Concat<MethodBase>(t.GetConstructors(flags)))
            {
                Assert.False(m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false), t.Name + "." + m.Name);
                Assert.DoesNotContain(m.GetParameters(), p => p.ParameterType.FullName?.StartsWith("Microsoft.Extensions") == true || p.ParameterType.Namespace?.StartsWith("Npgsql") == true
                    || p.ParameterType.Namespace == "Hasm.Infrastructure.Licensing.Identity");
            }
        }
    }
}
