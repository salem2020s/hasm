using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Preferences;
using Microsoft.Extensions.Logging;

namespace Hasm.Infrastructure.Inbox;

/// <summary>A merged list of one category: the items, the sources that failed (excluded and marked, SR-NC-8) and the sources whose bounded scan stopped early.</summary>
public sealed record InboxList<T>(IReadOnlyList<T> Items, IReadOnlyList<string> Unavailable, IReadOnlyList<string> Truncated);

/// <summary>The caller's notification preferences for one company (FR-NC-7): the "seen up to" watermark, the alert digest seen last and the muted categories. All optional.</summary>
public sealed record InboxPreferences(DateTimeOffset? SeenAtUtc, string? AlertsDigest, IReadOnlyList<string> Muted)
{
    public static readonly InboxPreferences None = new(null, null, []);
}

/// <summary>Counts of one category: the total after permission filtering and the unread part (0 when the category is muted).</summary>
public sealed record InboxCount(int Total, int Unread);

/// <summary>The summary the client polls (FR-NC-5): counts only, never item data.</summary>
public sealed record InboxSummary(InboxCount Approvals, InboxCount MyRequests, InboxCount Alerts, string AlertsDigest, IReadOnlyList<string> Unavailable, IReadOnlyList<string> Truncated, InboxPreferences Preferences)
{
    public int Unread => Approvals.Unread + MyRequests.Unread + Alerts.Unread;
}

/// <summary>
/// The Notification Center inbox (D-576, slices S1-S3). Merges the registered approval and alert sources for ONE company: the user id always comes from the caller (the session; never a request parameter, SR-NC-7)
/// and the company is the session's selected company or, for the cross-company counts, one of the caller's own active memberships (SR-NC-1). Each source runs bounded by <see cref="InboxLimits.SourceTimeout"/>; a source
/// that fails or times out is EXCLUDED and reported by key (never a 500 for the whole inbox, never a guessed count, SR-NC-8). Nothing is written: reading lists is presentation state and is not audited (SR-NC-5).
/// </summary>
public sealed class InboxService(AccessService access, IEnumerable<IApprovalInboxSource> approvalSources, IEnumerable<IInboxAlertSource> alertSources, UserPreferenceService? preferences, TimeProvider clock, ILogger<InboxService>? logger = null)
{
    public const string SeenKey = "notificationsSeen";
    public const string MuteKey = "notificationsMute";

    private readonly IReadOnlyList<IApprovalInboxSource> approvals = [.. approvalSources];
    private readonly IReadOnlyList<IInboxAlertSource> alerts = [.. alertSources];

    public IReadOnlyList<string> ApprovalSourceKeys => [.. approvals.Select(s => s.Key)];

    private Task<InboxList<T>> FanOutAsync<TSource, T>(IReadOnlyList<TSource> sources, Func<TSource, string> key, Func<TSource, CancellationToken, Task<InboxSourceResult<T>>> run, CancellationToken ct) =>
        FanOutAsync(sources, key, run, InboxLimits.SourceTimeout, logger, ct);

    /// <summary>Runs every source in parallel, each bounded by <paramref name="timeout"/>; a source that throws or times out is excluded and named in <see cref="InboxList{T}.Unavailable"/> (the caller's own cancellation propagates).</summary>
    internal static async Task<InboxList<T>> FanOutAsync<TSource, T>(IReadOnlyList<TSource> sources, Func<TSource, string> key, Func<TSource, CancellationToken, Task<InboxSourceResult<T>>> run, TimeSpan timeout, ILogger? logger, CancellationToken ct)
    {
        var tasks = sources.Select(async s =>
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            try
            {
                // bounded even if a source ignores its token: the slower source is abandoned (its token is cancelled) and reported unavailable
                var work = Task.Run(() => run(s, cts.Token), CancellationToken.None);
                using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var delay = Task.Delay(timeout, delayCts.Token);
                var first = await Task.WhenAny(work, delay);
                if (first == work) await delayCts.CancelAsync();   // review L-2: the timer is released as soon as the source answers
                if (first != work)
                {
                    ct.ThrowIfCancellationRequested();
                    await cts.CancelAsync();
                    _ = work.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);   // observed, never unobserved
                    throw new TimeoutException($"inbox source {key(s)} exceeded {timeout}");
                }
                return (Key: key(s), Result: (InboxSourceResult<T>?)await work);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // fail closed for this source only: excluded and named, never guessed (SR-NC-8); the reason stays in the server log
                logger?.LogWarning("inbox source {Source} unavailable ({Error})", key(s), ex.GetType().Name);   // type only (S2 P2): exception text may carry values
                return (Key: key(s), Result: (InboxSourceResult<T>?)null);
            }
        }).ToList();
        var done = await Task.WhenAll(tasks);
        return new([.. done.Where(d => d.Result is not null).SelectMany(d => d.Result!.Items)], [.. done.Where(d => d.Result is null).Select(d => d.Key)], [.. done.Where(d => d.Result is { Truncated: true }).Select(d => d.Key)]);
    }

    private static IReadOnlyList<InboxItem> Ordered(IEnumerable<InboxItem> items) => [.. items.OrderByDescending(i => i.AtUtc).ThenBy(i => i.Source, StringComparer.Ordinal).ThenBy(i => i.Id)];

    /// <summary>Items waiting for the caller's decision (FR-NC-1): pending items the caller may decide right now according to each source's own decide-path checks.</summary>
    public async Task<InboxList<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, CancellationToken ct = default) =>
        await WaitingForAsync(userId, companyId, await access.GetEffectivePermissionsAsync(userId, companyId, ct), ct);

    private async Task<InboxList<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        var r = await FanOutAsync(approvals, s => s.Key, (s, t) => s.WaitingForAsync(userId, companyId, eff, t), ct);
        return r with { Items = Ordered(r.Items) };
    }

    /// <summary>The caller's own requests (FR-NC-4): pending ones, and those decided in the last <see cref="InboxLimits.MyRequestsDays"/> days with their outcome and the source's rejection note.</summary>
    public async Task<InboxList<InboxItem>> MyRequestsAsync(Guid userId, Guid companyId, CancellationToken ct = default) =>
        await MyRequestsAsync(userId, companyId, await access.GetEffectivePermissionsAsync(userId, companyId, ct), ct);

    private async Task<InboxList<InboxItem>> MyRequestsAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        var since = clock.GetUtcNow().AddDays(-InboxLimits.MyRequestsDays);
        var r = await FanOutAsync(approvals, s => s.Key, (s, t) => s.RequestedByAsync(userId, companyId, eff, since, t), ct);
        return r with { Items = Ordered(r.Items) };
    }

    /// <summary>Operational alerts (FR-NC-9) for the caller in this company.</summary>
    public async Task<InboxList<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, CancellationToken ct = default) =>
        await AlertsAsync(userId, companyId, await access.GetEffectivePermissionsAsync(userId, companyId, ct), ct);

    internal async Task<InboxList<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        var r = await FanOutAsync(alerts, s => s.Key, (s, t) => s.AlertsAsync(userId, companyId, eff, t), ct);
        return r with { Items = [.. r.Items.OrderBy(a => a.Source, StringComparer.Ordinal).ThenBy(a => a.Source is InboxSources.Cheque or InboxSources.ReceivableDue ? string.Empty : a.Key, StringComparer.Ordinal)] };   // sources order by source; a cheque alert keeps the due-soon route's own (stable) order: earliest due first, then number, then id; the other sources sort by key
    }

    /// <summary>A stable digest of the current alert set (sources and keys): the client stores it in <see cref="SeenKey"/> when the user has seen the alerts; a changed set makes them unread again.</summary>
    public static string DigestOf(IEnumerable<InboxAlert> alerts)
    {
        var text = string.Join("\n", alerts.Select(a => a.Source + ":" + a.Key).Order(StringComparer.Ordinal));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32].ToLowerInvariant();
    }

    /// <summary>Reads the caller's two notification preferences for the company; a missing, unreadable or foreign row is "no preference" (the user id is the caller's, SR-NC-7).</summary>
    public async Task<InboxPreferences> PreferencesAsync(Guid userId, Guid companyId, CancellationToken ct = default)
    {
        if (preferences is null) return InboxPreferences.None;
        DateTimeOffset? seen = null; string? digest = null; IReadOnlyList<string> muted = [];
        var s = await preferences.GetAsync(userId, SeenKey, companyId, null, ct);
        if (s.Status == AccessStatus.Ok && s.Value!.Value.ValueKind == JsonValueKind.Object)
        {
            if (s.Value.Value.TryGetProperty("seenAtUtc", out var at) && at.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParseExact(at.GetString(), "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)) seen = parsed;
            if (s.Value.Value.TryGetProperty("alertsDigest", out var d) && d.ValueKind == JsonValueKind.String) digest = d.GetString();
        }
        var m = await preferences.GetAsync(userId, MuteKey, companyId, null, ct);
        if (m.Status == AccessStatus.Ok && m.Value!.Value.ValueKind == JsonValueKind.Object && m.Value.Value.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
            muted = [.. cats.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!).Where(InboxCategories.All.Contains).Distinct()];
        return new(seen, digest, muted);
    }

    /// <summary>The unread rule (FR-NC-7), pure: an approval item is unread when its time is after the watermark; a request when it was DECIDED after it; the alerts when their set differs from the one seen; a muted category is never unread.</summary>
    public static InboxSummary Summarize(IReadOnlyList<InboxItem> waiting, IReadOnlyList<InboxItem> mine, IReadOnlyList<InboxAlert> alertList, IReadOnlyList<string> unavailable, IReadOnlyList<string> truncated, InboxPreferences prefs)
    {
        bool After(InboxItem i) => prefs.SeenAtUtc is not { } seen || i.AtUtc > seen;
        int Unread(string category, int count) => prefs.Muted.Contains(category) ? 0 : count;
        var digest = DigestOf(alertList);
        return new(
            new(waiting.Count, Unread(InboxCategories.Approvals, waiting.Count(After))),
            new(mine.Count, Unread(InboxCategories.MyRequests, mine.Count(i => i.State != "pending" && After(i)))),
            new(alertList.Count, Unread(InboxCategories.Alerts, alertList.Count > 0 && digest != prefs.AlertsDigest ? alertList.Count : 0)),
            digest, [.. unavailable.Distinct().Order(StringComparer.Ordinal)], [.. truncated.Distinct().Order(StringComparer.Ordinal)], prefs);
    }

    /// <summary>The counts of every category for one company (FR-NC-5); computed after permission filtering (SR-NC-3).</summary>
    public async Task<InboxSummary> SummaryAsync(Guid userId, Guid companyId, CancellationToken ct = default)
    {
        // review M-2: the permissions are read once and the three categories and the preferences run in PARALLEL, so a summary takes about one source bound, not three
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        var waitingTask = WaitingForAsync(userId, companyId, eff, ct);
        var mineTask = MyRequestsAsync(userId, companyId, eff, ct);
        var alertTask = AlertsAsync(userId, companyId, eff, ct);
        var prefsTask = PreferencesAsync(userId, companyId, ct);
        await Task.WhenAll(waitingTask, mineTask, alertTask, prefsTask);
        var (waiting, mine, alertList, prefs) = (waitingTask.Result, mineTask.Result, alertTask.Result, prefsTask.Result);
        return Summarize(waiting.Items, mine.Items, alertList.Items, [.. waiting.Unavailable, .. mine.Unavailable, .. alertList.Unavailable], [.. waiting.Truncated, .. mine.Truncated, .. alertList.Truncated], prefs);
    }
}
