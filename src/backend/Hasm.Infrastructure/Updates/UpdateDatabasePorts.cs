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
    public static async Task<UpdateApplyPorts> CreateAsync(IUpdateDatabaseOps ops, IUpdateMigrator migrator, IUpdatePreUpdateBackup backup, IUpdateAuditWriter audit, IUpdateApprovalGate approval, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ops); ArgumentNullException.ThrowIfNull(migrator); ArgumentNullException.ThrowIfNull(backup); ArgumentNullException.ThrowIfNull(audit); ArgumentNullException.ThrowIfNull(approval);
        var targets = await ops.ListTargetsAsync(ct);
        return new UpdateApplyPorts(backup, new UpdateDatabaseHealthCheck(ops), UpdateDatabaseSteps.Quiesce(ops, audit), UpdateDatabaseSteps.Copies(ops, targets), UpdateDatabaseSteps.Migrate(ops, migrator, targets),
            UpdateDatabaseSteps.OnApplied(audit), UpdateDatabaseSteps.Reopen(ops, targets), approval, audit);
    }
}
