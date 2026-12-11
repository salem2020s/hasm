using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Preferences;

/// <summary>
/// One whitelisted preference key (D-297): where it may live (global, per company, per screen) and the schema and byte limit of its value.
/// <see cref="RequiresCompany"/> / <see cref="RequiresScreen"/> make the scope part mandatory; <see cref="AllowsCompany"/> / <see cref="AllowsScreen"/> make it possible.
/// </summary>
public sealed record PreferenceKeyDefinition(string Key, bool AllowsCompany, bool RequiresCompany, bool AllowsScreen, bool RequiresScreen, int MaxBytes, PrefSchema Schema);

/// <summary>
/// The key registry of the per-user preferences (owner decision of 2026-11-30, D-297). A key that is not listed is refused: the server stores nothing the registry did not name. Preferences are presentation state
/// only: never authorization, accounting, inventory or security data, and never secrets or free-text personal notes (every string is a short identifier or a bounded clean string).
/// The favorites and widget FEATURES are later slices; their keys and schemas are registered here only so the storage and validation are ready.
/// </summary>
public static class UserPreferenceRegistry
{
    /// <summary>Hard cap of stored rows per user (all keys and scopes together).</summary>
    public const int MaxRowsPerUser = 300;
    public const string IdentifierPattern = "[A-Za-z][A-Za-z0-9_.-]{0,63}";
    public static readonly Regex ScreenPattern = new("^[a-z][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly PString ColumnId = new(64, IdentifierPattern);
    private static IReadOnlyDictionary<string, PrefSchema> Props(params (string Name, PrefSchema Schema)[] p) => p.ToDictionary(x => x.Name, x => x.Schema);
    private static IReadOnlySet<string> Req(params string[] names) => new HashSet<string>(names, StringComparer.Ordinal);

    private static readonly IReadOnlyList<PreferenceKeyDefinition> Definitions =
    [
        // global
        new("language", false, false, false, false, 16, new PEnum("ar", "en")),
        new("focusMode", false, false, false, false, 16, new PBool()),
        new("statusBar", false, false, false, false, 256, new PObject(Props(("visible", new PBool())), Req("visible"))),
        // rows per page of paged lists (UI slice 4c, D-365): a string from the closed allow-list; the server maximum (500) stays a separate, unchanged request clamp
        new("pageSize", false, false, false, false, 16, new PEnum("25", "50", "100", "200")),
        // the four independent learning choices (UI slice 6a, D-368): one versioned boolean each, global, never implied by another; an absent row means "never chosen" (default OFF). The key names are
        // camelCase because the table CHECK of migration 0043 allows letters and digits only (no dot). Presentation consent only: never authorization, never progress or telemetry.
        new("learningMode", false, false, false, false, 16, new PBool()),
        new("learningGuided", false, false, false, false, 16, new PBool()),
        new("learningFieldHelp", false, false, false, false, 16, new PBool()),
        new("learningFirstVisit", false, false, false, false, 16, new PBool()),
        // per screen, optionally per company
        new("columns", true, false, true, true, 16384, new PObject(
            Props(("visible", new PArray(ColumnId, 100, Unique: true)), ("order", new PArray(ColumnId, 100, Unique: true)), ("widths", new PMap(IdentifierPattern, new PInt(24, 2000), 100))), Req())),
        new("filters", true, false, true, true, 8192, new PObject(
            Props(("values", new PMap(IdentifierPattern, new PScalar(64), 32)), ("sortBy", ColumnId), ("sortDir", new PEnum("asc", "desc"))), Req())),
        // walkthroughs the user dismissed (W4-S1, D-324): tour ids only, never progress, steps, counts or times
        new("tours", false, false, false, false, 2048, new PObject(Props(("dismissed", new PArray(new PString(64, IdentifierPattern), 20, Unique: true))), Req("dismissed"))),
        // Notification Center (D-576, FR-NC-7): per user AND per company (the company is mandatory). camelCase like the learning keys (the table CHECK of migration 0043 allows no dot), so the plan's
        // "notifications.seen" / "notifications.mute" are stored as notificationsSeen / notificationsMute. Presentation state only: the "seen up to" watermark (a UTC instant) and the digest of the alert set
        // the user last saw; and the categories whose unread indicator is muted (mute never hides an inbox item). Never authorization data.
        new("notificationsSeen", true, true, false, false, 256, new PObject(
            Props(("seenAtUtc", new PString(20, "[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z")), ("alertsDigest", new PString(32, "[0-9a-f]{32}"))), Req("seenAtUtc"))),
        new("notificationsMute", true, true, false, false, 256, new PObject(
            Props(("categories", new PArray(new PEnum("approvals", "myRequests", "alerts"), 3, Unique: true))), Req("categories"))),
        // later slices (register only): favorites and dashboard widgets, optionally per company
        new("favorites", true, false, false, false, 16384, new PObject(
            Props(("items", new PArray(new PObject(Props(("kind", new PString(32, IdentifierPattern)), ("id", new PString(64, "[A-Za-z0-9_.:-]{1,64}"))), Req("kind", "id")), 100))), Req("items"))),
        new("widgets", true, false, false, false, 8192, new PObject(
            Props(("items", new PArray(new PObject(Props(("id", new PString(64, IdentifierPattern)), ("visible", new PBool()), ("order", new PInt(0, 999))), Req("id", "visible", "order")), 50))), Req("items"))),
    ];

    private static readonly IReadOnlyDictionary<string, PreferenceKeyDefinition> ByKey = Definitions.ToDictionary(d => d.Key, StringComparer.Ordinal);

    public static IReadOnlyCollection<PreferenceKeyDefinition> All => Definitions;

    public static bool TryGet(string? key, out PreferenceKeyDefinition definition)
    {
        definition = null!;
        return key is not null && ByKey.TryGetValue(key, out definition!);
    }

    /// <summary>Does the scope fit the key's rules? <paramref name="screen"/> is the empty string when the preference is not tied to a screen.</summary>
    public static bool ScopeFits(PreferenceKeyDefinition d, Guid? companyId, string screen)
    {
        if (companyId == Guid.Empty) return false;
        if (companyId is null ? d.RequiresCompany : !d.AllowsCompany) return false;
        if (screen.Length == 0) return !d.RequiresScreen;
        return d.AllowsScreen && ScreenPattern.IsMatch(screen);
    }
}
