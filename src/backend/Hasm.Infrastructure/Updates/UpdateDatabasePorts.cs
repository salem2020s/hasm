namespace Hasm.Infrastructure.Updates;

/// <summary>Pre-update backup through the backup run of 4.3 (D-174): the delegate runs one backup run and returns its run id, or null when the verdict is not a complete success (the update is then refused before anything changed).</summary>
public sealed class DelegateUpdatePreUpdateBackup(Func<CancellationToken, Task<string?>> run) : IUpdatePreUpdateBackup
{
    public async Task<string> RunAsync(CancellationToken ct) => await run(ct) ?? "";
}

/// <summary>
/// Builds the REAL <see cref="UpdateApplyPorts"/> of D-175: quiesce, backup, copies, migration, health, applied and reopen over the database operations, with the D-232 approval gate and the audit writer. The approval gate and the audit writer are
/// REQUIRED here: a production composition can never be built without them (a test pins it). Nothing calls this unless the administrative tool is wired for an update (<c>Hasm.Admin</c> after its configuration is loaded); the installer phase 4.5 still decides whether the
/// command is offered at all.
/// </summary>
public static class UpdateDatabasePorts
{
    public static async Task<UpdateApplyPorts> CreateAsync(IUpdateDatabaseOps ops, IUpdateMigrator migrator, IUpdatePreUpdateBackup backup, IUpdateAuditWriter audit, IUpdateApprovalGate approval, UpdateWindowLockHolder windowLocks, IUpdatePreflightFacts preflightFacts, UpdateTrialPorts trial, IUpdateHealthProofs healthProofs, CancellationToken ct = default, string? rollbackStateDirectory = null, string? databaseSpaceAcknowledgement = null)
    {
        ArgumentNullException.ThrowIfNull(ops); ArgumentNullException.ThrowIfNull(migrator); ArgumentNullException.ThrowIfNull(backup); ArgumentNullException.ThrowIfNull(audit); ArgumentNullException.ThrowIfNull(approval); ArgumentNullException.ThrowIfNull(windowLocks); ArgumentNullException.ThrowIfNull(preflightFacts); ArgumentNullException.ThrowIfNull(trial); ArgumentNullException.ThrowIfNull(healthProofs);
        // apply reads the registry once; a ROLLBACK builds its steps from the target list journaled at quiesce, never from the live system database (it can be missing under its name between the two renames)
        var targets = rollbackStateDirectory is null ? await ops.ListTargetsAsync(ct) : JournaledTargets(rollbackStateDirectory);
        return new UpdateApplyPorts(backup, new UpdateFullHealthCheck(ops, healthProofs), UpdateDatabaseSteps.Quiesce(ops, audit), UpdateDatabaseSteps.Copies(ops, targets), UpdateDatabaseSteps.Migrate(ops, migrator, targets),
            UpdateDatabaseSteps.OnApplied(audit), UpdateDatabaseSteps.Reopen(ops, targets), approval, audit, windowLocks, preflightFacts, databaseSpaceAcknowledgement, [UpdateTrialSteps.Trial(ops, trial.Copier, trial.Migrator, trial.Proofs)]);
    }

    /// <summary>The target list of the update in <paramref name="stateDirectory"/> as journaled at quiesce; empty when the update never reached quiesce (then no database step has an intent either).</summary>
    public static IReadOnlyList<UpdateDbTarget> JournaledTargets(string stateDirectory)
    {
        var journal = new UpdateApplyJournal(stateDirectory, createDirectory: false);
        var (records, _, _) = journal.Read();
        if (records.Count == 0) return [];
        var state = journal.Observe();
        if (!state.IntentDetails.TryGetValue(UpdateDatabaseSteps.QuiesceName, out var intent)) return [];
        var m = System.Text.RegularExpressions.Regex.Match(intent, @"^roles=[0-9a-f]{64};n=\d{1,9};targets=([0-9a-f]{64})$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var first = records[0].Detail.Split(';')[0].Replace("id=", "", StringComparison.Ordinal);
        if (!m.Success || !UpdateWorkspace.IsSafeId(first)) throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable);
        return UpdateTargetsFile.Read(stateDirectory, first, m.Groups[1].Value);
    }
}
