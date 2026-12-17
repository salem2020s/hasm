using Hasm.Infrastructure.Alerts;

namespace Hasm.Infrastructure.Tests;

/// <summary>B-6: the pure advisory evaluator: thresholds are explicit, boundaries are exact, duplicates collapse, nothing unsafe is echoed.</summary>
public sealed class OperationalAlertEvaluatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly AlertThresholds T = new(TimeSpan.FromHours(30), 80, 10_000, 1_000);

    private static LicenceAlertSnapshot Licence(bool ro = false, bool posting = true, string state = "PerpetualActive", long? trialLimit = null, long trialUsed = 0, int? usersLimit = null, int users = 0, int companiesLimit = 5, int companies = 1, params string[] notices) =>
        new(state, ro ? "ReadOnly" : "Full", ro, posting, trialLimit, trialUsed, usersLimit, users, companiesLimit, companies, notices);

    private static ReplicaDestinationSnapshot Replica(string id = "nas1", bool reachable = true, double ageHours = 1, bool holds = true, params (string Code, int Exit)[] findings) =>
        new(id, reachable, reachable ? Now - TimeSpan.FromHours(ageHours) : null, holds, [.. findings.Select(f => new ReplicaFindingSnapshot(f.Code, f.Exit))]);

    private static OperationalSnapshot Snap(IReadOnlyList<ReplicaDestinationSnapshot>? replicas = null, LicenceAlertSnapshot? licence = null, IReadOnlyList<DiskSnapshot>? disks = null) =>
        new(Now, replicas ?? [], licence ?? Licence(), disks ?? []);

    private static IReadOnlyList<OperationalAlert> Run(OperationalSnapshot s, AlertThresholds? t = null)
    {
        var r = OperationalAlertEvaluator.Evaluate(s, t ?? T);
        Assert.True(r.IsValid, r.Error);
        return r.Alerts;
    }

    [Fact]
    public void A_healthy_snapshot_gives_no_alert()
    {
        Assert.Empty(Run(Snap([Replica()], Licence(trialLimit: 100, trialUsed: 10, usersLimit: 10, users: 2), [new DiskSnapshot("install", 50_000)])));
    }

    [Fact]
    public void Thresholds_have_no_defaults_and_unusable_sets_refuse_instead_of_falling_back()
    {
        Assert.Empty(typeof(AlertThresholds).GetConstructors().Where(c => c.GetParameters().Length == 0));
        foreach (var (t, code) in new (AlertThresholds, string)[]
        {
            (T with { ReplicaCopyMaxAge = TimeSpan.Zero }, "replica_max_age_invalid"), (T with { ReplicaCopyMaxAge = TimeSpan.FromHours(-1) }, "replica_max_age_invalid"),
            (T with { LicenceUsageWarnPercent = 0 }, "licence_percent_invalid"), (T with { LicenceUsageWarnPercent = 101 }, "licence_percent_invalid"),
            (T with { DiskCriticalFreeBytes = -1 }, "disk_thresholds_invalid"), (T with { DiskWarningFreeBytes = 999 }, "disk_thresholds_invalid"),
        })
        {
            var r = OperationalAlertEvaluator.Evaluate(Snap([Replica(reachable: false)]), t);
            Assert.False(r.IsValid);
            Assert.Equal(code, r.Error);
            Assert.Empty(r.Alerts);
        }
        Assert.Equal("thresholds_missing", OperationalAlertEvaluator.Evaluate(Snap(), null).Error);
        Assert.Equal("snapshot_missing", OperationalAlertEvaluator.Evaluate(null, T).Error);
        Assert.Null((T with { DiskWarningFreeBytes = 1_000 }).Validate());   // equal warning and critical is allowed
    }

    [Fact]
    public void Replica_copy_age_boundary_is_strictly_greater_than_the_maximum()
    {
        Assert.Empty(Run(Snap([Replica(ageHours: 30)])));
        var stale = Run(Snap([Replica(ageHours: 30.01)])).Single();
        Assert.Equal(("replica_copy_stale", OperationalAlertSeverity.Warning, "replica", "nas1"), (stale.Code, stale.Severity, stale.Source, stale.Subject));
        Assert.Equal("30", stale.Facts["ageHours"]); Assert.Equal("30", stale.Facts["maxHours"]);
    }

    [Fact]
    public void Replica_unreachable_missing_copy_and_missing_primary_newest()
    {
        var a = Run(Snap([Replica("down", reachable: false)])).Single();
        Assert.Equal(("replica_unreachable", OperationalAlertSeverity.Critical), (a.Code, a.Severity));
        var none = new ReplicaDestinationSnapshot("empty", true, null, true, []);
        Assert.Equal(("replica_copy_missing", OperationalAlertSeverity.Critical), (Run(Snap([none])).Single().Code, Run(Snap([none])).Single().Severity));
        var behind = Run(Snap([Replica(holds: false)])).Single();
        Assert.Equal(("replica_primary_newest_missing", OperationalAlertSeverity.Warning), (behind.Code, behind.Severity));
        // an unreachable destination reports only that (no stale or missing-newest noise)
        Assert.Single(Run(Snap([new ReplicaDestinationSnapshot("down", false, null, false, [])])));
    }

    [Fact]
    public void Replica_findings_map_exit_code_one_to_critical_and_the_rest_to_warning()
    {
        var r = Run(Snap([Replica(findings: [("replica_corrupt", 1), ("stale_incoming", 8), ("odd", 5)])]));
        Assert.Equal(new[] { ("replica_finding:replica_corrupt", OperationalAlertSeverity.Critical), ("replica_finding:odd", OperationalAlertSeverity.Warning), ("replica_finding:stale_incoming", OperationalAlertSeverity.Warning) },
            r.Select(a => (a.Code, a.Severity)).ToArray());
    }

    [Fact]
    public void Licence_state_read_only_posting_blocked_unknown_and_missing()
    {
        Assert.Equal(["licence_read_only"], Run(Snap(licence: Licence(ro: true, posting: false))).Select(a => a.Code));
        Assert.Equal(["licence_posting_blocked"], Run(Snap(licence: Licence(posting: false))).Select(a => a.Code));
        var unknown = Run(Snap(licence: Licence(ro: true, posting: false, state: "unknown"))).Select(a => (a.Code, a.Severity)).OrderBy(x => x.Code, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { ("licence_read_only", OperationalAlertSeverity.Critical), ("licence_status_unavailable", OperationalAlertSeverity.Critical) }, unknown);
        var s = new OperationalSnapshot(Now, [], null, []);
        Assert.Equal(("licence_status_unavailable", OperationalAlertSeverity.Warning), (Run(s).Single().Code, Run(s).Single().Severity));
    }

    [Fact]
    public void Licence_usage_boundary_is_inclusive_and_exact_in_integers()
    {
        Assert.Empty(Run(Snap(licence: Licence(trialLimit: 100, trialUsed: 79))));
        var at = Run(Snap(licence: Licence(trialLimit: 100, trialUsed: 80))).Single();
        Assert.Equal(("licence_usage_high:trial_transactions", OperationalAlertSeverity.Warning), (at.Code, at.Severity));
        Assert.Equal(("80", "100", "80"), (at.Facts["used"], at.Facts["limit"], at.Facts["warnPercent"]));
        Assert.Empty(Run(Snap(licence: Licence(usersLimit: 3, users: 2))));                 // 66 percent
        Assert.Single(Run(Snap(licence: Licence(usersLimit: 5, users: 4))));                // exactly 80 percent
        Assert.Single(Run(Snap(licence: Licence(companiesLimit: 1, companies: 1))));        // 100 percent
        Assert.Empty(Run(Snap(licence: Licence(trialLimit: 0, trialUsed: 5))));             // a limit of zero or none is not a ratio
        Assert.Empty(Run(Snap(licence: Licence(trialLimit: null, trialUsed: 5000))));
    }

    [Fact]
    public void Licence_notices_warn_once_each()
    {
        var r = Run(Snap(licence: Licence(notices: ["trial_evidence_inconsistent", "trial_evidence_inconsistent", "seats_over_limit"])));
        Assert.Equal(["licence_notice:seats_over_limit", "licence_notice:trial_evidence_inconsistent"], r.Select(a => a.Code));
        Assert.All(r, a => Assert.Equal(OperationalAlertSeverity.Warning, a.Severity));
    }

    [Fact]
    public void Disk_boundaries_are_strictly_below_the_thresholds()
    {
        Assert.Empty(Run(Snap(disks: [new DiskSnapshot("v", 10_000)])));
        Assert.Equal(("disk_free_low", OperationalAlertSeverity.Warning), (Run(Snap(disks: [new DiskSnapshot("v", 9_999)])).Single().Code, Run(Snap(disks: [new DiskSnapshot("v", 9_999)])).Single().Severity));
        Assert.Equal("disk_free_low", Run(Snap(disks: [new DiskSnapshot("v", 1_000)])).Single().Code);
        var critical = Run(Snap(disks: [new DiskSnapshot("v", 999)])).Single();
        Assert.Equal(("disk_free_critical", OperationalAlertSeverity.Critical), (critical.Code, critical.Severity));
        Assert.Equal("999", critical.Facts["freeBytes"]);
        Assert.Equal(("disk_free_unreadable", OperationalAlertSeverity.Warning), (Run(Snap(disks: [new DiskSnapshot("v", null)])).Single().Code, Run(Snap(disks: [new DiskSnapshot("v", null)])).Single().Severity));
        Assert.Equal("disk_free_unreadable", Run(Snap(disks: [new DiskSnapshot("v", -5)])).Single().Code);
        Assert.Equal("disk_free_critical", Run(Snap(disks: [new DiskSnapshot("v", 0)])).Single().Code);
    }

    [Fact]
    public void Duplicates_collapse_to_one_alert_with_the_worst_severity()
    {
        var r = Run(Snap([Replica("a", reachable: false), Replica("a", reachable: false)], null, [new DiskSnapshot("v", 500), new DiskSnapshot("v", 500)]));
        Assert.Equal(["disk_free_critical", "replica_unreachable"], r.Select(a => a.Code).Order(StringComparer.Ordinal));
        Assert.Equal(2, r.Count);
        // two findings with the same code on one destination, different exit codes: one alert, the critical one
        var f = Run(Snap([Replica(findings: [("x", 8), ("x", 1)])])).Single();
        Assert.Equal(OperationalAlertSeverity.Critical, f.Severity);
    }

    [Fact]
    public void Unsafe_subjects_and_codes_are_replaced_and_never_echoed()
    {
        var hostile = new[] { "C:/secret/path", "pass=Sup3rSecret", "a b", "", new string('x', 49), "line\nbreak" };
        var snap = Snap(hostile.Select(h => Replica(h, reachable: false)).ToList(), Licence(notices: ["token=abc123 secret"]), hostile.Select(h => new DiskSnapshot(h, 1)).ToList());
        var alerts = Run(snap);
        var text = string.Join("|", alerts.Select(a => $"{a.Code}|{a.Subject}|{string.Join(",", a.Facts.Values)}"));
        foreach (var bad in new[] { "secret", "Sup3rSecret", "C:", "token", "abc123", "line" }) Assert.DoesNotContain(bad, text, StringComparison.Ordinal);
        Assert.All(alerts, a => Assert.True(a.Subject == "-" || a.Subject == OperationalAlertEvaluator.Redacted));
        Assert.Contains(alerts, a => a.Code == "licence_notice:redacted");
        Assert.Equal(1, alerts.Count(a => a is { Code: "replica_unreachable" }));   // all six hostile ids collapse into one redacted subject
    }

    [Fact]
    public void Alerts_of_several_unsafe_subjects_merge_into_one_redacted_alert_that_states_how_many_were_merged()
    {
        var hostile = new[] { "C:/a", "C:/b", "x y" };
        var merged = Run(Snap(hostile.Select(h => Replica(h, reachable: false)).ToList())).Single(a => a.Code == "replica_unreachable");
        Assert.Equal(OperationalAlertEvaluator.Redacted, merged.Subject);
        Assert.Equal("3", merged.Facts[OperationalAlertEvaluator.CollapsedFact]);
        // a single unsafe subject and a safe subject carry no merge count
        Assert.DoesNotContain(OperationalAlertEvaluator.CollapsedFact, Run(Snap([Replica("C:/a", reachable: false)])).Single().Facts.Keys);
        Assert.DoesNotContain(OperationalAlertEvaluator.CollapsedFact, Run(Snap([Replica("nas1", reachable: false), Replica("nas1", reachable: false)])).Single().Facts.Keys);
    }

    [Fact]
    public void Output_is_ordered_critical_first_and_deterministic()
    {
        var snap = Snap([Replica("b", ageHours: 99), Replica("a", reachable: false)], Licence(notices: ["n1"]), [new DiskSnapshot("d", 1)]);
        var r1 = Run(snap); var r2 = Run(snap);
        Assert.Equal(r1.Select(a => a.Code + a.Subject), r2.Select(a => a.Code + a.Subject));
        Assert.Equal([OperationalAlertSeverity.Critical, OperationalAlertSeverity.Critical, OperationalAlertSeverity.Warning, OperationalAlertSeverity.Warning], r1.Select(a => a.Severity));
        Assert.Equal(["disk", "replica", "licence", "replica"], r1.Select(a => a.Source));
    }

    [Fact]
    public void Oversized_snapshots_are_refused()
    {
        var many = Enumerable.Range(0, OperationalAlertEvaluator.MaxReplicas + 1).Select(i => Replica($"r{i}")).ToList();
        Assert.Equal("snapshot_too_large", OperationalAlertEvaluator.Evaluate(Snap(many), T).Error);
        var disks = Enumerable.Range(0, OperationalAlertEvaluator.MaxDisks + 1).Select(i => new DiskSnapshot($"d{i}", 1)).ToList();
        Assert.Equal("snapshot_too_large", OperationalAlertEvaluator.Evaluate(Snap(disks: disks), T).Error);
        var findings = Enumerable.Range(0, OperationalAlertEvaluator.MaxFindingsPerReplica + 1).Select(i => ($"f{i}", 8)).ToArray();
        Assert.Equal("snapshot_too_large", OperationalAlertEvaluator.Evaluate(Snap([Replica(findings: findings)]), T).Error);
        var notices = Enumerable.Range(0, OperationalAlertEvaluator.MaxNotices + 1).Select(i => $"n{i}").ToArray();
        Assert.Equal("snapshot_too_large", OperationalAlertEvaluator.Evaluate(Snap(licence: Licence(notices: notices)), T).Error);
    }
}
