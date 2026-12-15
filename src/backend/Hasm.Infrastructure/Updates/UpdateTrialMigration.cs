using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Configuration;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// The one new database operation of the trial migration: a STREAMED copy (<c>pg_dump | pg_restore</c>, no dump file at rest) of <paramref name="live"/> into the NEW database <paramref name="trialName"/>. The source is only read: no session is terminated,
/// no <c>ALLOW_CONNECTIONS</c> change, no downtime. <c>CREATE DATABASE ... TEMPLATE</c> is NOT used here (it needs a session-free source; D-628) and belongs to the D-175 apply window only. Refuses <c>copy_exists</c>; a failure leaves nothing behind that the caller does not drop.
/// </summary>
public interface IUpdateTrialCopier
{
    Task CopyStreamedAsync(UpdateDbTarget live, string trialName, CancellationToken ct);
}

/// <summary>Production copier over <see cref="PgBackupTool"/> (the system database keeps its object privileges, as the pre-update copy does; a company database follows the backup path).</summary>
public sealed class StreamedUpdateTrialCopier(PgBackupTool tool, IUpdateDatabaseOps ops) : IUpdateTrialCopier
{
    public async Task CopyStreamedAsync(UpdateDbTarget live, string trialName, CancellationToken ct)
    {
        if (await ops.DatabaseExistsAsync(trialName, ct)) throw new UpdateApplyException(UpdateDbCodes.CopyExists);
        try
        {
            if (live.Kind == UpdateTargetKind.System) await tool.CopySystemWithPrivilegesAsync(trialName, ct);
            else await tool.RestoreIntoNewDatabaseFromStreamAsync((stdin, c) => tool.DumpCompanyToStreamAsync(live.LiveName, (stdout, c2) => stdout.CopyToAsync(stdin, c2), c), trialName, live.LiveName, null, ct);
        }
        catch (BackupException) { throw new UpdateApplyException(UpdateDbCodes.CopyFailed); }
    }
}

/// <summary>
/// LB-1 (a): preflight check 4 and the check-6 role comparison (D-173). For every target: a streamed disposable copy, the NEW migrator on the copy, and ALWAYS the drop of the copy (success, failure and cancellation). The roles are read before the first copy and after the last
/// drop and compared with <see cref="UpdateRoleSnapshotCheck"/>; a difference refuses with <c>role_changed_by_update</c>. Only a copy marked as created by this update is ever dropped (a database that merely carries the trial NAME is never ours: refused <c>copy_exists</c>).
/// The live databases are never altered, quiesced or terminated. Inert until Cloud wires it (REQUEST-004).
/// </summary>
public static class UpdateTrialMigration
{
    public const string TrialFailedCode = "trial_migration_failed";

    public static async Task<UpdatePreflightReport> RunAsync(IUpdateDatabaseOps ops, IUpdateTrialCopier copier, IUpdateMigrator migrator, UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ops); ArgumentNullException.ThrowIfNull(copier); ArgumentNullException.ThrowIfNull(migrator); ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(targets);
        var findings = new List<UpdatePreflightFinding>();
        var before = await ops.ReadRolesAsync(targets, ct);
        foreach (var target in targets)
        {
            var trial = UpdateDbNaming.TrialName(context.UpdateId, target.LiveName);
            var created = false;
            try
            {
                if (await ops.DatabaseExistsAsync(trial, ct)) { findings.Add(new(UpdateDbCodes.CopyExists, target.Tag)); continue; }   // never touched, never dropped
                created = true;                                                                                                          // from here a copy may exist: the finally decides
                await copier.CopyStreamedAsync(target, trial, ct);                                                                       // the copier removes its own half copy on failure
                await ops.MarkOwnedByUpdateAsync(trial, context.UpdateId, ct);
                await migrator.MigrateAsync(context, target with { LiveName = trial }, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                findings.Add(new(ex is UpdateApplyException a && a.Code is UpdateDbCodes.CopyFailed or UpdateDbCodes.CopyExists ? a.Code : TrialFailedCode, target.Tag));
            }
            finally
            {
                if (created)
                {
                    try
                    {
                        // `created` means the name was seen ABSENT just before our copy (the name derives from the random update id), so a database of that name now exists because of us (even a half copy before the mark);
                        // a database that was already there is never reached here (copy_exists above)
                        if (await ops.DatabaseExistsAsync(trial, CancellationToken.None) && (created || await ops.IsOwnedByUpdateAsync(trial, context.UpdateId, CancellationToken.None)))
                            await ops.DropDatabaseAsync(trial, CancellationToken.None);
                    }
                    catch (Exception) { findings.Add(new("trial_copy_not_dropped", target.Tag)); }
                }
            }
        }
        IReadOnlyList<RoleFacts> after;
        try { after = await ops.ReadRolesAsync(targets, ct); }
        catch (UpdateApplyException) { findings.Add(new(UpdateDbCodes.RoleSnapshotUnreadable, "roles")); return new(false, findings); }
        findings.AddRange(UpdateRoleSnapshotCheck.Compare(before, after).Findings);
        return new(findings.Count == 0, findings);
    }
}

/// <summary>The trial-migration preflight as an apply-window-independent step is NOT offered: check 4 runs in the standalone preflight and again at apply BEFORE quiesce, through this step (read-only for the live databases).</summary>
public static class UpdateTrialSteps
{
    public const string Name = "trial-migration";

    public static IUpdateStep Trial(IUpdateDatabaseOps ops, IUpdateTrialCopier copier, IUpdateMigrator migrator) => new UpdateDelegateStep(Name, _ => "",
        async (c, ct) =>
        {
            var targets = await ops.ListTargetsAsync(ct);
            var r = await UpdateTrialMigration.RunAsync(ops, copier, migrator, c, targets, ct);
            if (!r.Ok) throw new UpdateApplyException(r.Findings[0].Code);
        },
        (_, _, _) => Task.CompletedTask);       // the trial copies are dropped by the check itself on every path; nothing durable to undo
}
