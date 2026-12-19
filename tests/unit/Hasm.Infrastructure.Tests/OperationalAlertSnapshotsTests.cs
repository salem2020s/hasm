using Hasm.Infrastructure.Alerts;
using Hasm.Infrastructure.Backup;

namespace Hasm.Infrastructure.Tests;

/// <summary>B-6: the read-only adapters over the replica status report and the disk probe. The licence adapter is not part of this delivery (NEEDS N-1: the pinned scans forbid the reference), so no test exists for it.</summary>
public sealed class OperationalAlertSnapshotsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static DestinationReport Report(string id, bool reachable, DateTimeOffset? finished, bool holds, params ReplicaFinding[] findings)
    {
        var dest = new BackupDestination(id, "/never/kept/" + id, BackupDestinationKind.Local, null, null, null);
        var state = new ReplicaState(dest, reachable, finished is null ? null : "run-1", finished, holds, [], [], 0, 0, false);
        return new DestinationReport(new CheckedDestination(dest, "/never/kept/" + id, reachable, false), state, findings, [$"console line with path /never/kept/{id} and a secret"]);
    }

    [Fact]
    public void Replica_reports_map_to_snapshots_without_paths_or_console_lines()
    {
        var snaps = OperationalAlertSnapshots.FromReplicaReports([
            Report("nas1", true, Now.AddHours(-3), true, new ReplicaFinding("replica_corrupt", 1), new ReplicaFinding("stale_incoming", 8)),
            Report("usb", false, null, false)]);
        Assert.Equal(["nas1", "usb"], snaps.Select(s => s.DestinationId));
        Assert.Equal((true, Now.AddHours(-3), true), (snaps[0].Reachable, snaps[0].NewestCopyFinishedUtc, snaps[0].HoldsPrimaryNewest));
        Assert.Equal([("replica_corrupt", 1), ("stale_incoming", 8)], snaps[0].Findings.Select(f => (f.Code, f.ExitCode)));
        Assert.Equal((false, null, false), (snaps[1].Reachable, snaps[1].NewestCopyFinishedUtc, snaps[1].HoldsPrimaryNewest));
        Assert.DoesNotContain("never/kept", string.Join("|", snaps.Select(s => s.ToString())), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => OperationalAlertSnapshots.FromReplicaReports(null!));
        Assert.Empty(OperationalAlertSnapshots.FromReplicaReports([]));
    }

    [Fact]
    public void Replica_snapshots_feed_the_evaluator_end_to_end()
    {
        var snaps = OperationalAlertSnapshots.FromReplicaReports([Report("nas1", true, Now.AddHours(-40), true, new ReplicaFinding("replica_corrupt", 1))]);
        var licence = new LicenceAlertSnapshot("PerpetualActive", "Full", false, true, null, 0, null, 0, 5, 1, []);
        var r = OperationalAlertEvaluator.Evaluate(new OperationalSnapshot(Now, snaps, licence, []), new AlertThresholds(TimeSpan.FromHours(30), 80, 10, 1));
        Assert.True(r.IsValid);
        Assert.Contains(r.Alerts, a => a.Code == "replica_copy_stale");
        Assert.Contains(r.Alerts, a => a.Code == "replica_finding:replica_corrupt" && a.Severity == OperationalAlertSeverity.Critical);
        Assert.Equal(2, r.Alerts.Count);
    }

    [Fact]
    public void The_read_wrapper_runs_the_existing_status_function_on_unreachable_destinations()
    {
        var root = Directory.CreateTempSubdirectory("hasm-b6-primary-").FullName;
        var missing = Path.Combine(root, "no-such-destination");
        try
        {
            var dest = new BackupDestination("nas1", missing, BackupDestinationKind.Local, null, null, null);
            var snaps = OperationalAlertSnapshots.ReadReplicas([new CheckedDestination(dest, missing, false, false)], root, null, Now, TimeSpan.FromHours(30));
            var s = Assert.Single(snaps);
            Assert.Equal(("nas1", false), (s.DestinationId, s.Reachable));
            Assert.Empty(OperationalAlertSnapshots.ReadReplicas([], root, null, Now, TimeSpan.FromHours(30)));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Disk_reads_use_the_probe_keep_the_label_not_the_path_and_never_invent_a_figure()
    {
        string? seen = null;
        var d = OperationalAlertSnapshots.ReadDisk("install", "/some/dir", p => { seen = p; return 1234; });
        Assert.Equal(("/some/dir", "install", 1234L), (seen, d.Label, d.FreeBytes));
        Assert.DoesNotContain("/some/dir", d.ToString(), StringComparison.Ordinal);
        Assert.Null(OperationalAlertSnapshots.ReadDisk("v", "x", _ => null).FreeBytes);
        Assert.Null(OperationalAlertSnapshots.ReadDisk("v", "x", _ => -1).FreeBytes);
        Assert.Null(OperationalAlertSnapshots.ReadDisk("v", "x", _ => throw new IOException("boom /secret/path")).FreeBytes);
        Assert.Null(OperationalAlertSnapshots.ReadDisk("v", "x", _ => throw new UnauthorizedAccessException()).FreeBytes);
        Assert.Throws<ArgumentException>(() => OperationalAlertSnapshots.ReadDisk(" ", "x"));
        Assert.Throws<InvalidOperationException>(() => OperationalAlertSnapshots.ReadDisk("v", "x", _ => throw new InvalidOperationException()));   // a defect is not swallowed
    }

    [Fact]
    public void The_real_probe_reads_a_volume_and_refuses_a_relative_path()
    {
        var real = OperationalAlertSnapshots.ReadDisk("tmp", Path.GetTempPath());
        Assert.True(real.FreeBytes > 0);
        Assert.Null(OperationalAlertSnapshots.ReadDisk("rel", "relative/dir").FreeBytes);
    }

    [Fact]
    public void An_unreadable_volume_becomes_an_advisory_warning_through_the_evaluator()
    {
        var disk = OperationalAlertSnapshots.ReadDisk("install", "relative/dir");
        var licence = new LicenceAlertSnapshot("PerpetualActive", "Full", false, true, null, 0, null, 0, 5, 1, []);
        var r = OperationalAlertEvaluator.Evaluate(new OperationalSnapshot(Now, [], licence, [disk]), new AlertThresholds(TimeSpan.FromHours(30), 80, 10, 1));
        var a = Assert.Single(r.Alerts);
        Assert.Equal(("disk_free_unreadable", OperationalAlertSeverity.Warning, "install"), (a.Code, a.Severity, a.Subject));
    }
}
