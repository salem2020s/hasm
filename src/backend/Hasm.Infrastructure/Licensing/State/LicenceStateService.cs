namespace Hasm.Infrastructure.Licensing.State;

/// <summary>
/// Pure derivation of the licence state from a verified evaluation (L1/L5) and current usage (design 3.1, 3.2, 3.3). Total and exception-free; every inconsistent input fails CLOSED (never to more rights).
/// The capability of a licensed state comes only from <see cref="EntitlementEvaluation.Capability"/>; the Trial states come only from the D-036 limits.
/// </summary>
public static class LicenceStateDerivation
{
    public static LicenceSnapshot Derive(EntitlementEvaluation? eval, UsageSnapshot? usage, DateTimeOffset tEff)
    {
        if (eval is null || usage is null) return Trial("license_verification_error", usage, tEff);
        if (eval.Basis == EntitlementBasis.Trial || eval.Entitlement is null) return Trial(eval.Basis == EntitlementBasis.Trial ? eval.Code : "license_verification_error", usage, eval.NewHighWater);
        var e = eval.Entitlement;
        var limits = LimitsOf(e);
        if (eval.Basis == EntitlementBasis.Perpetual && e.Model == "perpetual")
        {
            // Full ONLY when the evaluator said Full AND the build is entitled; any disagreement is read-only, never Trial and never Full (3.2).
            var full = eval.Capability == Capability.Full && eval.BuildEntitled == true;
            return new(full ? LicenceStateKind.PerpetualActive : LicenceStateKind.PerpetualVersionNotEntitled, full ? Capability.Full : Capability.ReadOnly,
                full ? "license_valid" : "license_version_not_entitled", EntitlementBasis.Perpetual, null, limits, e, eval.BuildEntitled, eval.NewHighWater);
        }
        if (eval.Basis == EntitlementBasis.Subscription && e.Model == "subscription" && eval.State is { } s)
        {
            // re-derive from the state (S-4: capability depends only on the state) and require agreement with the evaluator; disagreement fails closed to read-only
            var full = SubscriptionStateMachine.CapabilityOf(s) == Capability.Full && eval.Capability == Capability.Full;
            return new(full ? LicenceStateKind.SubscriptionFull : LicenceStateKind.SubscriptionReadOnly, full ? Capability.Full : Capability.ReadOnly,
                full ? "license_valid" : eval.Code == "license_high_water_unpersisted" ? eval.Code : "license_subscription_read_only", EntitlementBasis.Subscription, s, limits, e, null, eval.NewHighWater);
        }
        return Trial("license_verification_error", usage, eval.NewHighWater);
    }

    /// <summary>Trial states (3.1). Over any Trial limit: read-only (nothing hidden). At or above the counter limit, or with inconsistent counter evidence: counted postings refused.</summary>
    public static LicenceSnapshot Trial(string code, UsageSnapshot? usage, DateTimeOffset tEff)
    {
        var u = usage ?? new UsageSnapshot(0, 0, 0, 0, 0, false);
        var negative = u.Companies < 0 || u.EnabledUsers < 0 || u.BranchesEverCreated < 0 || u.WarehousesEverCreated < 0 || u.TrialCounted < 0;
        if (u.Companies > TrialLimits.Companies || u.EnabledUsers > TrialLimits.Users || u.BranchesEverCreated > TrialLimits.Branches || u.WarehousesEverCreated > TrialLimits.Warehouses
            || u.TrialCounted > TrialLimits.PostedBusinessTransactions)
            return new(LicenceStateKind.UnlicensedOverLimit, Capability.ReadOnly, "license_unlicensed_over_limit", EntitlementBasis.Trial, null, LicenceLimits.Trial, null, null, tEff);
        if (usage is null || negative || !u.TrialEvidenceConsistent)
            return new(LicenceStateKind.TrialLimitReached, Capability.TrialRules, "trial_counter_inconsistent", EntitlementBasis.Trial, null, LicenceLimits.Trial, null, null, tEff);
        if (u.TrialCounted >= TrialLimits.PostedBusinessTransactions)
            return new(LicenceStateKind.TrialLimitReached, Capability.TrialRules, "trial_limit_reached", EntitlementBasis.Trial, null, LicenceLimits.Trial, null, null, tEff);
        return new(LicenceStateKind.TrialActive, Capability.TrialRules, code, EntitlementBasis.Trial, null, LicenceLimits.Trial, null, null, tEff);
    }

    /// <summary>Limits of a licensed state: companies from the signed maxCompanies; named seats limit enabled users (7.1); concurrent seats limit sessions, not users (7.2); branches, warehouses and the Trial counter are not limited by a licence.</summary>
    public static LicenceLimits LimitsOf(EntitlementPayload e) =>
        new(e.MaxCompanies, e.SeatMode == "named" ? e.Seats : null, null, null, null, e.SeatMode, e.Seats,
            new HashSet<string>(e.Features.Length == 0 ? [] : e.Features.Split(','), StringComparer.Ordinal));
}

/// <summary>Result of an import. A refusal never changes stored state.</summary>
public sealed record LicenceImportResult(bool Accepted, string Code);

/// <summary>
/// The client-side view of a central activation response (design 6.6 <c>ActivationResponse</c>). ONLY <see cref="Entitlement"/> and <see cref="StatusToken"/> are signed; the identifiers are cross-checks and the response's
/// <c>serverTime</c> is deliberately NOT modelled: it is unsigned and never trusted (a forged value must not move t_eff).
/// </summary>
public sealed record ActivationResponseData(string? ActivationId, string? LicenceId, string? Entitlement, string? StatusToken);

/// <summary>
/// The app-side licence state service (design 7 "one ILicenceState service"; slice L4a). Holds the VERIFIED entitlement state: every read re-verifies the stored file with the L1 verifier against the
/// trusted build (product, catalogued edition, deployment), the installation binding (id, key thumbprint, proof of possession) and the stored anti-downgrade serial and t_eff high-water.
/// INERT: no host registers or constructs it; activation is blocked under D-569. Thread-safe cache: one immutable <see cref="CacheEntry"/> published and read with Volatile (review L2: no torn reads).
/// </summary>
public sealed class LicenceStateService
{
    /// <summary>Design 3.3: request-time checks are cached at most 60 s.</summary>
    public static readonly TimeSpan MaxCacheDuration = TimeSpan.FromSeconds(60);

    private readonly TrustedBuild build;
    private readonly AppEditionCatalogue catalogue;
    private readonly IReadOnlyList<EntitlementPublicKey> keys;
    private readonly IInstallationBinding binding;
    private readonly ILicenceStateStore store;
    private readonly TimeProvider clock;
    private readonly IReadOnlySet<string>? allowList;
    private readonly IReadOnlyCollection<string>? reserved;
    private readonly TimeSpan cacheFor;
    private sealed record CacheEntry(EntitlementEvaluation Eval, DateTimeOffset At);
    private CacheEntry? cache;

    public LicenceStateService(TrustedBuild build, AppEditionCatalogue catalogue, IReadOnlyList<EntitlementPublicKey> keys, IInstallationBinding binding, ILicenceStateStore store, TimeProvider clock,
        IReadOnlySet<string>? allowList = null, IReadOnlyCollection<string>? reservedKeyFingerprints = null, TimeSpan? cacheFor = null)
    {
        this.build = build ?? throw new ArgumentNullException(nameof(build));
        this.catalogue = catalogue ?? throw new ArgumentNullException(nameof(catalogue));
        this.keys = keys ?? throw new ArgumentNullException(nameof(keys));
        this.binding = binding ?? throw new ArgumentNullException(nameof(binding));
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        this.allowList = allowList; reserved = reservedKeyFingerprints;
        var c = cacheFor ?? MaxCacheDuration;
        this.cacheFor = c < TimeSpan.Zero ? TimeSpan.Zero : c > MaxCacheDuration ? MaxCacheDuration : c;
    }

    public void Invalidate() => Volatile.Write(ref cache, null);

    /// <summary>The current state for the given usage. Never throws; any failure of the store or the binding is Trial rules (and read-only when the data exceeds Trial limits).</summary>
    public LicenceSnapshot Current(UsageSnapshot usage)
    {
        var now = clock.GetUtcNow();
        var c = Volatile.Read(ref cache);
        if (c is not null && now >= c.At && now - c.At < cacheFor) return LicenceStateDerivation.Derive(c.Eval, usage, c.Eval.NewHighWater);
        var (eval, cacheable) = EvaluateStored(now);
        Volatile.Write(ref cache, cacheable ? new CacheEntry(eval, now) : null);
        return LicenceStateDerivation.Derive(eval, usage, eval.NewHighWater);
    }

    private (EntitlementEvaluation Eval, bool Cacheable) EvaluateStored(DateTimeOffset now)
    {
        PersistedLicenceState stored;
        try { stored = store.Load() ?? PersistedLicenceState.Empty; }
        catch (Exception) { return (TrialEval("license_state_unavailable", now), false); }
        if (!stored.IsWellFormed) return (TrialEval("license_state_invalid", EffectiveTime.Compute(now, stored.HighWater)), true);

        EntitlementEvaluation eval;
        if (stored.EntitlementFile is null) eval = TrialEval("license_absent", EffectiveTime.Compute(now, stored.HighWater));
        else
        {
            try
            {
                eval = EvaluateWithStoredToken(stored, stored.EntitlementFile, now);
                if (eval.Basis != EntitlementBasis.Trial && !Possesses(eval.Entitlement!)) eval = TrialEval("license_wrong_installation", eval.NewHighWater);
            }
            catch (Exception) { return (TrialEval("license_verification_error", EffectiveTime.Compute(now, stored.HighWater)), false); }
        }
        // S-1: the high-water only rises and MUST be persisted (review L5). If it cannot be persisted (the save throws, or a compare-and-set conflict leaves a lower stored value), a time-dependent
        // FULL subscription is downgraded to read-only with a visible code (a clock rollback across restarts could otherwise extend it); a perpetual state is clock-independent (P-3) and Trial gains nothing
        // from time, so both are kept. The result is not cached, so the next request retries.
        var persisted = true;
        try
        {
            var raised = PersistedLicenceState.RaiseHighWater(stored, eval.NewHighWater);
            if (!ReferenceEquals(raised, stored) && !store.TrySave(stored, raised))
                persisted = (store.Load()?.HighWater is { } h) && h >= eval.NewHighWater;
        }
        catch (Exception) { persisted = false; }
        if (persisted) return (eval, true);
        if (eval.Basis == EntitlementBasis.Subscription && eval.Capability == Capability.Full)
            eval = eval with { Code = "license_high_water_unpersisted", Capability = Capability.ReadOnly };
        return (eval, false);
    }

    /// <summary>
    /// Import an <c>HLIC2</c> file (offline response or refreshed entitlement). Accepted only when it verifies against the trusted expectation (first import: no activation known yet; later imports: the SAME
    /// activation, serial at least the stored one), the installation proves possession of the bound key, and the persisted state can advance monotonically. Refusals never change stored state.
    /// </summary>
    public LicenceImportResult Import(string? file)
    {
        try
        {
            if (file is null) return new(false, "license_malformed");
            file = EntitlementCodec.TrimFileEnding(file);
            var now = clock.GetUtcNow();
            var stored = store.Load() ?? PersistedLicenceState.Empty;
            if (!stored.IsWellFormed) return new(false, "license_state_invalid");
            var eval = EvaluateWithStoredToken(stored, file, now);
            if (eval.Basis == EntitlementBasis.Trial || eval.Entitlement is null) return new(false, eval.Code);
            var e = eval.Entitlement;
            if (!Possesses(e)) return new(false, "license_wrong_installation");
            var next = PersistedLicenceState.Advance(stored, file, e.ActivationId, e.Serial, eval.NewHighWater);
            if (next is null) return new(false, "license_downgraded");
            if (!store.TrySave(stored, next)) return new(false, "license_state_conflict");
            cache = null;
            return new(true, "license_imported");
        }
        catch (Exception) { return new(false, "license_verification_error"); }
    }

    /// <summary>
    /// Import an <c>HSTS2</c> status token for the stored subscription entitlement (design 6.3). Accepted only when the stored entitlement still verifies and the installation proves possession, the token verifies against the embedded
    /// key set and is bound to that entitlement (licence, activation, key), its signed server time is not older than the stored token's (replay), and the state can advance monotonically. Refusals never change stored state.
    /// </summary>
    public LicenceImportResult ImportStatusToken(string? token)
    {
        try
        {
            if (token is null) return new(false, "status_token_malformed");
            token = EntitlementCodec.TrimFileEnding(token);
            var now = clock.GetUtcNow();
            var stored = store.Load() ?? PersistedLicenceState.Empty;
            if (!stored.IsWellFormed) return new(false, "license_state_invalid");
            if (stored.EntitlementFile is null) return new(false, "license_absent");
            var v = EntitlementVerifier.Verify(stored.EntitlementFile, Expectation(stored.ActivationId, stored.HighestSerial, stored.HighWater), keys, now, allowList, reserved);
            if (!v.Valid || v.Entitlement is null) return new(false, v.Code);
            if (!Possesses(v.Entitlement)) return new(false, "license_wrong_installation");
            var previous = StoredToken(stored, v.Entitlement, now);
            var t = StatusTokenVerifier.Verify(token, v.Entitlement, keys, now, previous, stored.HighWater, reserved);
            if (!t.Valid || t.Info is null) return new(false, t.Code);
            var next = PersistedLicenceState.WithToken(stored, token, t.Info, previous);
            if (next is null) return new(false, "status_token_stale");
            if (!store.TrySave(stored, next)) return new(false, "license_state_conflict");
            cache = null;
            return new(true, "status_token_imported");
        }
        catch (Exception) { return new(false, "license_verification_error"); }
    }

    /// <summary>
    /// Accept an online activation or refresh response (design 6.2/6.6) ATOMICALLY: the entitlement is verified exactly like <see cref="Import"/>, the response identifiers must equal the SIGNED ones, a subscription may carry a status
    /// token (verified and bound as in <see cref="ImportStatusToken"/>) and a perpetual entitlement never may; both are saved in ONE compare-and-set. Any refusal changes nothing (a good entitlement with a bad token is refused whole).
    /// </summary>
    public LicenceImportResult AcceptActivationResponse(ActivationResponseData? response)
    {
        try
        {
            if (response is null || response.Entitlement is null) return new(false, "license_malformed");
            var file = EntitlementCodec.TrimFileEnding(response.Entitlement);
            var now = clock.GetUtcNow();
            var stored = store.Load() ?? PersistedLicenceState.Empty;
            if (!stored.IsWellFormed) return new(false, "license_state_invalid");
            var eval = EvaluateWithStoredToken(stored, file, now);
            if (eval.Basis == EntitlementBasis.Trial || eval.Entitlement is null) return new(false, eval.Code);
            var e = eval.Entitlement;
            if (!Possesses(e)) return new(false, "license_wrong_installation");
            if (!string.Equals(response.ActivationId, e.ActivationId, StringComparison.Ordinal) || !string.Equals(response.LicenceId, e.LicenceId, StringComparison.Ordinal)) return new(false, "activation_response_mismatch");
            var next = PersistedLicenceState.Advance(stored, file, e.ActivationId, e.Serial, eval.NewHighWater);
            if (next is null) return new(false, "license_downgraded");
            if (response.StatusToken is not null)
            {
                var signedToken = EntitlementCodec.TrimFileEnding(response.StatusToken);
                var previous = StoredToken(stored, e, now);
                var t = StatusTokenVerifier.Verify(signedToken, e, keys, now, previous, next.HighWater, reserved);
                if (!t.Valid || t.Info is null) return new(false, t.Code);
                next = PersistedLicenceState.WithToken(next, signedToken, t.Info, previous);
                if (next is null) return new(false, "status_token_stale");
            }
            if (!store.TrySave(stored, next)) return new(false, "license_state_conflict");
            cache = null;
            return new(true, "activation_response_accepted");
        }
        catch (Exception) { return new(false, "license_verification_error"); }
    }

    /// <summary>
    /// The stored status token RE-VERIFIED against <paramref name="e"/> (review N1): null when none is stored or it fails verification (signature, key set, compromised key, binding, window); a failing token is treated as absent, so a
    /// hand-edited row can never extend a subscription. The replay argument is deliberately not passed: ordering is the import's job, evaluation only needs authenticity.
    /// </summary>
    private StatusTokenInfo? StoredToken(PersistedLicenceState stored, EntitlementPayload e, DateTimeOffset now)
    {
        if (stored.SignedStatusToken is null || e.Model != "subscription") return null;
        var v = StatusTokenVerifier.Verify(stored.SignedStatusToken, e, keys, now, null, stored.HighWater, reserved);
        return v.Valid ? v.Info : null;
    }

    /// <summary>Evaluate <paramref name="file"/> first without a token to learn the entitlement, then again with the stored token if (and only if) it re-verifies for that entitlement.</summary>
    private EntitlementEvaluation EvaluateWithStoredToken(PersistedLicenceState stored, string file, DateTimeOffset now)
    {
        var exp = Expectation(stored.ActivationId, stored.HighestSerial, stored.HighWater);
        var eval = EntitlementEvaluator.Evaluate(file, exp, build.Build, keys, now, allowList, reserved, null, null);
        if (eval.Entitlement is null || eval.Basis != EntitlementBasis.Subscription || StoredToken(stored, eval.Entitlement, now) is not { } token) return eval;
        return EntitlementEvaluator.Evaluate(file, exp, build.Build, keys, now, allowList, reserved, null, token);
    }

    private EntitlementExpectation Expectation(string? activationId, long minSerial, DateTimeOffset? highWater) =>
        // the edition comes ONLY from the trusted build through the catalogue; an uncatalogued edition expects "" and the verifier refuses every file (license_expectation_invalid)
        new(build.Product ?? "", catalogue.ExpectedEdition(build) ?? "", build.Deployment ?? "", binding.InstallationId ?? "", binding.KeyThumbprint ?? "", activationId, minSerial, highWater);

    private bool Possesses(EntitlementPayload e)
    {
        try { return binding.ProvesPossessionOf(e.InstallationKey); }
        catch (Exception) { return false; }
    }

    private static EntitlementEvaluation TrialEval(string code, DateTimeOffset tEff) => new(EntitlementBasis.Trial, code, null, null, tEff);
}
