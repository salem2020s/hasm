using System.Globalization;

namespace Hasm.Infrastructure.Alerts;

/// <summary>Advisory severity only: nothing here blocks, posts or changes any state.</summary>
public enum OperationalAlertSeverity { Warning = 1, Critical = 2 }

/// <summary>
/// One advisory alert. <see cref="Code"/> is a stable code, <see cref="Source"/> is replica, licence or disk, <see cref="Subject"/> is a short safe token (a destination id or a disk label, or "-"), and <see cref="Facts"/> holds
/// numbers and stable codes only (never a path, an identifier of a licence or an activation, a key or free text).
/// </summary>
public sealed record OperationalAlert(string Code, OperationalAlertSeverity Severity, string Source, string Subject, IReadOnlyDictionary<string, string> Facts);

/// <summary>One finding the replica status function already produced for a destination (its stable code and its exit code: 1 failure, 8 warning).</summary>
public sealed record ReplicaFindingSnapshot(string Code, int ExitCode);

public sealed record ReplicaDestinationSnapshot(string DestinationId, bool Reachable, DateTimeOffset? NewestCopyFinishedUtc, bool HoldsPrimaryNewest, IReadOnlyList<ReplicaFindingSnapshot> Findings);

/// <summary>The figures of the licence status projection that matter for an advisory: no identifier, no key, no token.</summary>
public sealed record LicenceAlertSnapshot(string State, string Mode, bool ReadOnly, bool PostingAllowed, long? TrialTransactionsLimit, long TrialTransactionsUsed, int? UsersLimit, int EnabledUsers,
    int CompaniesLimit, int Companies, IReadOnlyList<string> NoticeCodes);

/// <summary>Free space of one named volume. <see cref="Label"/> is a caller-chosen token, never the path; null free bytes means the volume could not be read.</summary>
public sealed record DiskSnapshot(string Label, long? FreeBytes);

public sealed record OperationalSnapshot(DateTimeOffset Now, IReadOnlyList<ReplicaDestinationSnapshot> Replicas, LicenceAlertSnapshot? Licence, IReadOnlyList<DiskSnapshot> Disks);

/// <summary>
/// The thresholds of the advisory rules. There is NO default instance and no default value: whoever evaluates must state every number. <see cref="Validate"/> refuses an unusable set and the evaluator then returns no alerts at all
/// (it never falls back to a number of its own).
/// </summary>
public sealed record AlertThresholds(TimeSpan ReplicaCopyMaxAge, int LicenceUsageWarnPercent, long DiskWarningFreeBytes, long DiskCriticalFreeBytes)
{
    public string? Validate()
    {
        if (ReplicaCopyMaxAge <= TimeSpan.Zero) return "replica_max_age_invalid";
        if (LicenceUsageWarnPercent is < 1 or > 100) return "licence_percent_invalid";
        if (DiskCriticalFreeBytes < 0 || DiskWarningFreeBytes < DiskCriticalFreeBytes) return "disk_thresholds_invalid";
        return null;
    }
}

public sealed record OperationalAlertResult(bool IsValid, string? Error, IReadOnlyList<OperationalAlert> Alerts)
{
    public static OperationalAlertResult Invalid(string error) => new(false, error, []);
}

/// <summary>
/// B-6: the PURE advisory evaluator (no I/O, no clock, no logging, no state, no wiring, no permission, no policy switch). It turns a snapshot and explicit thresholds into a deterministic list of advisory alerts.
/// Rules (boundaries stated): replica copy older than the maximum age (STRICTLY greater) warns; an unreachable destination, a destination with no verified copy and a finding with exit code 1 are critical; the primary's newest run missing and a
/// finding with any other exit code warn; a licence that is read-only or blocks posting or reports an unknown state is critical, every licence notice warns, and usage at or above the warning percentage (INCLUSIVE) of a limit warns;
/// free space STRICTLY below the warning threshold warns and STRICTLY below the critical threshold is critical; an unreadable volume warns. There is no rule about the age of the audit checkpoint (no reader exists).
/// Duplicates collapse: the same code, source, subject and finding give ONE alert with the worst severity. Subjects and codes that are not plain safe tokens are replaced by <c>redacted</c>. Bounded input: more than the stated counts is refused.
/// Order: severity (critical first), source, subject, code (ordinal), so equal input gives equal output.
/// </summary>
public static class OperationalAlertEvaluator
{
    public const int MaxReplicas = 200, MaxDisks = 50, MaxFindingsPerReplica = 50, MaxNotices = 50, MaxTokenLength = 48;
    public const string Redacted = "redacted";

    private static string Safe(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > MaxTokenLength) return Redacted;
        foreach (var c in s) if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')) return Redacted;
        return s;
    }

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static OperationalAlert A(string code, OperationalAlertSeverity sev, string source, string subject, params (string Key, string Value)[] facts) =>
        new(code, sev, source, subject, facts.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal));

    public static OperationalAlertResult Evaluate(OperationalSnapshot? snapshot, AlertThresholds? thresholds)
    {
        if (snapshot is null) return OperationalAlertResult.Invalid("snapshot_missing");
        if (thresholds is null) return OperationalAlertResult.Invalid("thresholds_missing");
        if (thresholds.Validate() is { } bad) return OperationalAlertResult.Invalid(bad);
        if (snapshot.Replicas is null || snapshot.Disks is null) return OperationalAlertResult.Invalid("snapshot_invalid");
        if (snapshot.Replicas.Count > MaxReplicas || snapshot.Disks.Count > MaxDisks || snapshot.Replicas.Any(r => r is null || r.Findings is null || r.Findings.Count > MaxFindingsPerReplica)
            || snapshot.Disks.Any(d => d is null) || snapshot.Licence?.NoticeCodes is { Count: > MaxNotices }) return OperationalAlertResult.Invalid("snapshot_too_large");

        var all = new List<OperationalAlert>();
        foreach (var r in snapshot.Replicas) Replica(r, snapshot.Now, thresholds, all);
        Licence(snapshot.Licence, thresholds, all);
        foreach (var d in snapshot.Disks) Disk(d, thresholds, all);

        // one alert per (code, source, subject), the worst severity wins
        // L-5 (delivery review): alerts of DIFFERENT hostile subjects all become the subject "redacted"; the merge keeps the worst alert and states how many were merged (numbers only), so the count is not lost
        var merged = all.GroupBy(a => (a.Code, a.Source, a.Subject)).Select(g => Merge(g.OrderByDescending(a => a.Severity).First(), g.Count()));
        var ordered = merged.OrderByDescending(a => a.Severity).ThenBy(a => a.Source, StringComparer.Ordinal).ThenBy(a => a.Subject, StringComparer.Ordinal).ThenBy(a => a.Code, StringComparer.Ordinal).ToList();
        return new OperationalAlertResult(true, null, ordered);
    }

    /// <summary>Name of the fact that states how many alerts collapsed into one alert of the redacted subject.</summary>
    public const string CollapsedFact = "collapsed";

    private static OperationalAlert Merge(OperationalAlert worst, int count) =>
        count > 1 && worst.Subject == Redacted
            ? worst with { Facts = new Dictionary<string, string>(worst.Facts, StringComparer.Ordinal) { [CollapsedFact] = N(count) } }
            : worst;

    private static void Replica(ReplicaDestinationSnapshot r, DateTimeOffset now, AlertThresholds t, List<OperationalAlert> into)
    {
        var id = Safe(r.DestinationId);
        if (!r.Reachable) { into.Add(A("replica_unreachable", OperationalAlertSeverity.Critical, "replica", id)); }
        else
        {
            if (r.NewestCopyFinishedUtc is not { } finished) into.Add(A("replica_copy_missing", OperationalAlertSeverity.Critical, "replica", id));
            else
            {
                var age = now - finished;
                if (age > t.ReplicaCopyMaxAge)
                    into.Add(A("replica_copy_stale", OperationalAlertSeverity.Warning, "replica", id, ("ageHours", N((long)age.TotalHours)), ("maxHours", N((long)t.ReplicaCopyMaxAge.TotalHours))));
            }
            if (!r.HoldsPrimaryNewest) into.Add(A("replica_primary_newest_missing", OperationalAlertSeverity.Warning, "replica", id));
        }
        foreach (var f in r.Findings)
        {
            var code = Safe(f.Code);
            into.Add(A("replica_finding:" + code, f.ExitCode == 1 ? OperationalAlertSeverity.Critical : OperationalAlertSeverity.Warning, "replica", id, ("finding", code)));
        }
    }

    private static void Licence(LicenceAlertSnapshot? l, AlertThresholds t, List<OperationalAlert> into)
    {
        if (l is null) { into.Add(A("licence_status_unavailable", OperationalAlertSeverity.Warning, "licence", "-")); return; }
        var state = Safe(l.State);
        if (string.Equals(l.State, "unknown", StringComparison.Ordinal)) into.Add(A("licence_status_unavailable", OperationalAlertSeverity.Critical, "licence", "-", ("state", state)));
        if (l.ReadOnly) into.Add(A("licence_read_only", OperationalAlertSeverity.Critical, "licence", "-", ("state", state), ("mode", Safe(l.Mode))));
        else if (!l.PostingAllowed) into.Add(A("licence_posting_blocked", OperationalAlertSeverity.Critical, "licence", "-", ("state", state), ("mode", Safe(l.Mode))));
        foreach (var n in (l.NoticeCodes ?? []).Select(Safe).Distinct(StringComparer.Ordinal))
            into.Add(A("licence_notice:" + n, OperationalAlertSeverity.Warning, "licence", "-", ("notice", n)));
        Usage("trial_transactions", l.TrialTransactionsUsed, l.TrialTransactionsLimit, t, into);
        Usage("users", l.EnabledUsers, l.UsersLimit, t, into);
        Usage("companies", l.Companies, l.CompaniesLimit, t, into);
    }

    private static void Usage(string resource, long used, long? limit, AlertThresholds t, List<OperationalAlert> into)
    {
        if (limit is not { } lim || lim <= 0 || used < 0) return;
        // used / limit >= percent / 100, in integers (no rounding, no overflow for realistic values)
        if (used * 100 >= lim * t.LicenceUsageWarnPercent)
            into.Add(A("licence_usage_high:" + resource, OperationalAlertSeverity.Warning, "licence", "-", ("resource", resource), ("used", N(used)), ("limit", N(lim)), ("warnPercent", N(t.LicenceUsageWarnPercent))));
    }

    private static void Disk(DiskSnapshot d, AlertThresholds t, List<OperationalAlert> into)
    {
        var label = Safe(d.Label);
        if (d.FreeBytes is not { } free || free < 0) { into.Add(A("disk_free_unreadable", OperationalAlertSeverity.Warning, "disk", label)); return; }
        if (free < t.DiskCriticalFreeBytes) into.Add(A("disk_free_critical", OperationalAlertSeverity.Critical, "disk", label, ("freeBytes", N(free)), ("criticalBytes", N(t.DiskCriticalFreeBytes))));
        else if (free < t.DiskWarningFreeBytes) into.Add(A("disk_free_low", OperationalAlertSeverity.Warning, "disk", label, ("freeBytes", N(free)), ("warningBytes", N(t.DiskWarningFreeBytes))));
    }
}
