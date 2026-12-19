using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Alerts;

/// <summary>
/// B-6: READ-ONLY adapters that turn the outputs of two existing components into the snapshot types of <see cref="OperationalAlertEvaluator"/>: the replica status report and the disk free-space probe of the updater. Nothing is
/// written, cached or scheduled, nothing is registered, and no new permission or setting exists. The adapters copy stable codes and numbers only: no path, no console line. They never invent a figure: a value the source does not give stays
/// null and the evaluator reports it.
/// The licence adapter is NOT here: the pinned source scans of the licensing folder forbid any reference to the licence status layer from outside that folder, so the adapter over the licence status projection is a Cloud request
/// (NEEDS N-1). The evaluator accepts the licence figures as a plain <see cref="LicenceAlertSnapshot"/> that such an adapter will fill.
/// </summary>
public static class OperationalAlertSnapshots
{
    /// <summary>The destination reports (already evaluated by <see cref="ReplicaStatusReport.Evaluate"/>) as snapshots. The free-text console lines of the report are NOT copied.</summary>
    public static IReadOnlyList<ReplicaDestinationSnapshot> FromReplicaReports(IReadOnlyList<DestinationReport> reports)
    {
        ArgumentNullException.ThrowIfNull(reports);
        return [.. reports.Select(r => new ReplicaDestinationSnapshot(r.Destination.Destination.Id, r.State.Reachable, r.State.NewestCopyFinishedUtc, r.State.HoldsPrimaryNewest,
            [.. r.Findings.Select(f => new ReplicaFindingSnapshot(f.Code, f.ExitCode))]))];
    }

    /// <summary>Reads the replica status through the existing function (read-only access to the configured folders) and maps it. The max age passed on is the existing function's own, stated by the caller.</summary>
    public static IReadOnlyList<ReplicaDestinationSnapshot> ReadReplicas(IReadOnlyList<CheckedDestination> destinations, string primaryRoot, SigningTrust? trust, DateTimeOffset now, TimeSpan defaultMaxAge) =>
        FromReplicaReports(ReplicaStatusReport.Evaluate(destinations, primaryRoot, trust, now, defaultMaxAge));

    /// <summary>
    /// Free space of the volume that holds <paramref name="directory"/>, through <see cref="UpdateLivePreflightReader.FreeBytes"/> (or the given probe in tests). <paramref name="label"/> names the volume in the alert; the PATH is never kept.
    /// A volume the probe cannot read gives null free bytes (the evaluator warns), never a made-up figure.
    /// </summary>
    public static DiskSnapshot ReadDisk(string label, string directory, Func<string, long?>? probe = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        long? free;
        try { free = (probe ?? UpdateLivePreflightReader.FreeBytes)(directory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { free = null; }
        return new DiskSnapshot(label, free is < 0 ? null : free);
    }
}
