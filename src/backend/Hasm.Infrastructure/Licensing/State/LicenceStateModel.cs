namespace Hasm.Infrastructure.Licensing.State;

// Phase 4.2 slice L4a (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 3, 4.3, 7; docs/PHASE-4.2-L4A-NOTES.md). INERT: nothing here is registered, constructed or called by any host, endpoint or
// existing service (pinned by LicenceStateTests wiring scans). No I/O, no database access: persistence is an interface whose ONLY implementation lives in tests; the matching
// tables exist only as a DRAFT migration (docs/PHASE-4.2-L4A-MIGRATION-AUTHORIZATION-PACKAGE.md, NOT authorized). Activation stays blocked under D-569.

/// <summary>
/// The running build's TRUSTED configuration (signed release metadata compiled into the build, 4.4): never user input, never taken from an entitlement file or a request.
/// The expected edition comes ONLY from here through <see cref="AppEditionCatalogue"/>; the deployment is the installed mode.
/// </summary>
public sealed record TrustedBuild(string Product, string Edition, string Deployment, int Major, DateTimeOffset MajorGaDate)
{
    public BuildInfo Build => new(Major, MajorGaDate);
}

/// <summary>
/// App-side mirror of the central edition catalogue (<c>Hasm.Licensing.Contracts.EditionCatalogue</c>). The two code bases deliberately share no code (L3a decision); a convergence test in the
/// licensing suite pins that both lists are identical. An edition is never a free string: a build whose edition is not catalogued expects nothing, so every file is refused (fail closed).
/// </summary>
public sealed class AppEditionCatalogue
{
    public static readonly AppEditionCatalogue Release1 = new(["standard"]);

    private readonly HashSet<string> codes;
    public AppEditionCatalogue(IEnumerable<string> editions)
    {
        codes = new(StringComparer.Ordinal);
        foreach (var e in editions)
            if (e is null || !IsCode(e) || !codes.Add(e)) throw new ArgumentException("An edition code must be 1..32 characters of [a-z0-9_] and unique.");
    }

    public static bool IsCode(string s) => s.Length is >= 1 and <= 32 && s.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');
    public IReadOnlyCollection<string> Codes => codes;
    public bool IsKnown(string? code) => code is not null && codes.Contains(code);
    public string? ExpectedEdition(TrustedBuild build) => build is not null && IsKnown(build.Edition) ? build.Edition : null;
}

/// <summary>
/// The user-visible licence state (design 3.1, 3.2, 3.3). <see cref="Capability"/> of the snapshot, never this enum, grants rights.
/// </summary>
public enum LicenceStateKind
{
    /// <summary>No valid entitlement, usage within Trial limits, fewer than 100 counted transactions.</summary>
    TrialActive,
    /// <summary>No valid entitlement, the Trial counter reached its limit (or its evidence is inconsistent): new counted postings are refused; reads, exports, backup, drafts, master data within limits and corrections stay allowed.</summary>
    TrialLimitReached,
    /// <summary>No valid entitlement and the data already exceeds a Trial limit (for example a licence was lost): read-only, nothing hidden (3.1).</summary>
    UnlicensedOverLimit,
    PerpetualActive,
    /// <summary>Valid perpetual entitlement but the running build is not entitled (4.4): read-only, export and backup; never Trial.</summary>
    PerpetualVersionNotEntitled,
    /// <summary>Subscription in Active, RenewalNotice, VerifyDue or ExpiryGrace.</summary>
    SubscriptionFull,
    /// <summary>Subscription in ReadOnlyExpired, ReadOnlyUnverified or Suspended.</summary>
    SubscriptionReadOnly,
}

/// <summary>Feature codes that are gated by the licence (SRS 15: the Trial has basic modules and reports only, without designers, multi-currency, cheques and company aggregation). A code not listed here is a base module.</summary>
public static class GatedFeatures
{
    public const string Designers = "designers", MultiCurrency = "multi_currency", Cheques = "cheques", CompanyAggregation = "company_aggregation";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { CompanyAggregation, Cheques, Designers, MultiCurrency };
}

/// <summary>CLOSED feature catalogue (review M3): base modules (always allowed) and gated modules (signed features only). A code in neither set is refused. Adding a module is a code review here.</summary>
public static class FeatureCatalogue
{
    public static readonly IReadOnlySet<string> BaseModules = new HashSet<string>(StringComparer.Ordinal) { "accounting", "cash", "inventory", "purchasing", "reports", "sales" };
    public static bool IsKnown(string code) => BaseModules.Contains(code) || GatedFeatures.All.Contains(code);
}

/// <summary>Limits in force. A null limit is NOT limited by the licence (other rules may still apply). Trial values are the D-036 numbers of <see cref="TrialLimits"/>.</summary>
public sealed record LicenceLimits(int Companies, int? Users, int? Branches, int? Warehouses, long? TrialTransactions, string? SeatMode, int? Seats, IReadOnlySet<string> Features)
{
    public static LicenceLimits Trial { get; } = new(TrialLimits.Companies, TrialLimits.Users, TrialLimits.Branches, TrialLimits.Warehouses, TrialLimits.PostedBusinessTransactions, null, null, new HashSet<string>(StringComparer.Ordinal));
}

/// <summary>
/// Current usage, read by the caller from existing data. <see cref="TrialCounted"/> is the EFFECTIVE Trial count (<see cref="TrialEffectiveCount"/>: the maximum of every floor) and <see cref="TrialEvidenceConsistent"/>
/// is false when the counter's tamper evidence failed (<see cref="TrialChain.Verify"/>).
/// </summary>
public sealed record UsageSnapshot(int Companies, int EnabledUsers, int BranchesEverCreated, int WarehousesEverCreated, long TrialCounted, bool TrialEvidenceConsistent = true);

/// <summary>The verified licence state. Only <see cref="Capability"/> (and the limits for limit checks) may grant rights.</summary>
public sealed record LicenceSnapshot(LicenceStateKind Kind, Capability Capability, string Code, EntitlementBasis Basis, SubscriptionState? SubscriptionState, LicenceLimits Limits,
    EntitlementPayload? Entitlement, bool? BuildEntitled, DateTimeOffset EffectiveTime);

/// <summary>
/// What the persistence slice stores (system database row of the DRAFT migration and the protected local state file of L2). Every field moves only forward (<see cref="Advance"/>):
/// the t_eff high-water and the highest accepted serial never decrease, and the activation id never changes once set (a transfer/release is a later, separately authorized flow).
/// <see cref="SignedStatusToken"/> is the EXACT signed HSTS2 string (review N1): parsed token fields are never stored, because a stored parsed token cannot be told from a hand-edited one; the service re-verifies the string
/// (signature, key set, compromised-key rule, binding) on every evaluation and treats a token that fails verification as absent. It may only be written from a token accepted by <see cref="StatusTokenVerifier"/> (see <see cref="WithToken"/>); its signed server time never decreases.
/// </summary>
public sealed record PersistedLicenceState(string? EntitlementFile, string? ActivationId, long HighestSerial, DateTimeOffset? HighWater, string? SignedStatusToken = null)
{
    public static PersistedLicenceState Empty { get; } = new(null, null, 0, null);

    /// <summary>Structural sanity: file and activation id present together, serial non-negative, file within the codec size cap.</summary>
    public bool IsWellFormed => (EntitlementFile is null) == (ActivationId is null) && HighestSerial >= 0
        && (EntitlementFile is null || (EntitlementFile.Length <= EntitlementCodec.MaxFileLength && EntitlementFile.StartsWith(EntitlementCodec.Prefix, StringComparison.Ordinal)))
        && (EntitlementFile is null || HighestSerial >= 1)
        && (SignedStatusToken is null || (EntitlementFile is not null && SignedStatusToken.Length <= StatusTokenVerifier.MaxLength && SignedStatusToken.StartsWith(StatusTokenVerifier.Prefix, StringComparison.Ordinal)));

    /// <summary>The monotone successor of <paramref name="current"/>: only raises the high-water. Never lowers anything.</summary>
    public static PersistedLicenceState RaiseHighWater(PersistedLicenceState current, DateTimeOffset tEff) =>
        current.HighWater is { } h && h >= tEff ? current : current with { HighWater = tEff };

    /// <summary>
    /// The monotone successor after a VERIFIED status token (<paramref name="signed"/> is the exact string that <paramref name="token"/> was verified from): refused (null) when no entitlement is stored, or the token's signed
    /// server time is older than <paramref name="previous"/> (the stored token RE-VERIFIED by the caller, never a stored parsed value; replay). Raises the high-water to the token's signed server time.
    /// </summary>
    public static PersistedLicenceState? WithToken(PersistedLicenceState current, string signed, StatusTokenInfo token, StatusTokenInfo? previous)
    {
        if (token is null || string.IsNullOrEmpty(signed) || current.EntitlementFile is null) return null;
        if (previous is not null && !StatusTokenVerifier.PersistedOrderOk(previous, token)) return null;
        var hw = current.HighWater is { } h && h > token.ServerTime ? h : token.ServerTime;
        return current with { SignedStatusToken = signed, HighWater = hw };
    }

    /// <summary>
    /// The monotone successor after a VERIFIED import of <paramref name="file"/> (activation <paramref name="activationId"/>, serial <paramref name="serial"/>). Returns null when the import would move
    /// any field backwards or change the activation: a lower serial, a different activation id, or the same serial with different bytes (a reused serial is never legitimate).
    /// </summary>
    public static PersistedLicenceState? Advance(PersistedLicenceState current, string file, string activationId, long serial, DateTimeOffset tEff)
    {
        if (serial < 1 || serial < current.HighestSerial) return null;
        if (current.ActivationId is not null && !string.Equals(current.ActivationId, activationId, StringComparison.Ordinal)) return null;
        if (serial == current.HighestSerial && !string.Equals(current.EntitlementFile, file, StringComparison.Ordinal)) return null;
        var hw = current.HighWater is { } h && h > tEff ? h : tEff;
        return new PersistedLicenceState(file, activationId, serial, hw, current.SignedStatusToken);
    }
}

/// <summary>Persistence port. The only implementation in this slice is an in-memory test double. <see cref="TrySave"/> is compare-and-set: it writes only when the stored value still equals <paramref name="expected"/>.</summary>
public interface ILicenceStateStore
{
    PersistedLicenceState? Load();
    bool TrySave(PersistedLicenceState? expected, PersistedLicenceState next);
}

/// <summary>
/// The installation identity as seen by the licence state (L2 adapters supply it in a later slice; tests use a fake). <see cref="ProvesPossessionOf"/> = design 4.3 step 3: sign a fresh random nonce with the
/// installation key and verify it against the key whose SHA-256 SPKI thumbprint is <paramref name="installationKeyThumbprint"/>. A copied file without the key fails.
/// </summary>
public interface IInstallationBinding
{
    string InstallationId { get; }
    string KeyThumbprint { get; }
    bool ProvesPossessionOf(string installationKeyThumbprint);
}

/// <summary>
/// Configurable subscription plan defaults (owner-reserved Q-3, recommended 30 / 60 / 30 / 30 days). These are CATALOGUE defaults for the central plan (5.2): the product NEVER substitutes them for a
/// signed value (invariant S-6: grace values come only from signed fields). They are validated with the same bounds as the signed fields so a misconfigured catalogue cannot issue an unverifiable plan.
/// </summary>
public sealed record SubscriptionTermDefaults(int VerifyIntervalDays = 30, int OfflineGraceDays = 60, int ExpiryGraceDays = 30, int RenewalNoticeDays = 30)
{
    public static SubscriptionTermDefaults Recommended { get; } = new();
    public bool IsValid => VerifyIntervalDays is >= 1 and <= EntitlementCodec.MaxDays && OfflineGraceDays is >= 0 and <= EntitlementCodec.MaxDays
        && ExpiryGraceDays is >= 0 and <= EntitlementCodec.MaxDays && RenewalNoticeDays is >= 0 and <= EntitlementCodec.MaxDays;
}
