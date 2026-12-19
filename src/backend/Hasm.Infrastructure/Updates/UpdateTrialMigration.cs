using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Configuration;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// The one new database operation of the trial migration: a STREAMED copy (<c>pg_dump | pg_restore</c>, no dump file at rest) of <paramref name="live"/> into the NEW database <paramref name="trialName"/>. The source is only read: no session is terminated,
/// no <c>ALLOW_CONNECTIONS</c> change, no downtime. <c>CREATE DATABASE ... TEMPLATE</c> is NOT used here (it needs a session-free source; D-628) and belongs to the D-175 apply window only. Refuses <c>copy_exists</c>. CONTRACT (D-5): on ANY failure the copier removes its OWN half copy (the real one does, including on cancellation); the caller drops only a copy the copier RETURNED or one carrying this update's mark, so a half copy whose own cleanup failed stays and is reported <c>trial_copy_not_owned</c> (never dropped by name).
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
/// H-1: the migration of a TRIAL copy. Deliberately a separate port from <see cref="IUpdateMigrator"/>: that one ignores <c>LiveName</c> (the production <c>UpdateToolMigrator</c> migrates the configured LIVE databases), so it must never be handed to a trial.
/// An implementation migrates exactly <paramref name="trialDatabase"/> and refuses any name that is not a <c>hupdt...</c> trial name.
/// </summary>
public interface IUpdateTrialMigrator
{
    Task MigrateTrialAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct);
}

/// <summary>M-5 (D-173 check 4): the proofs run on a migrated trial copy. Each returns null when it holds, otherwise a stable code; an exception counts as a failure.</summary>
public interface IUpdateTrialProofs
{
    /// <summary>Applied migration names of the copy equal the signed manifest's list of that kind.</summary>
    Task<string?> SchemaGateAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct);
    /// <summary>Audit-verify on the copy (every audit stream verifies). The adapter lives outside <c>Updates/</c> (Cloud, REQUEST-004).</summary>
    Task<string?> AuditVerifyAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct);
}

/// <summary>The schema gate of a trial copy over the existing journal reader (same comparison as <see cref="UpdateDatabaseHealthCheck"/>, applied to the copy).</summary>
public static class UpdateTrialSchemaGate
{
    public const string Code = "trial_schema_gate";

    public static async Task<string?> CheckAsync(IUpdateDatabaseOps ops, UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct)
    {
        var manifest = context.Staging?.Manifest ?? throw new UpdateApplyException("staging_missing");
        var kind = target.Kind == UpdateTargetKind.System ? "system" : "company";
        var expected = manifest.Database.Migrations.Where(m => m.Database == kind).Select(m => m.Name).ToList();
        var actual = await ops.ReadMigrationNamesAsync(target with { LiveName = trialDatabase }, ct);
        return actual is not null && actual.SequenceEqual(expected, StringComparer.Ordinal) ? null : Code;
    }
}

/// <summary>
/// LB-1 (a): preflight check 4 and the check-6 role comparison (D-173). For every target: a streamed disposable copy, the NEW trial migrator on the copy, the schema gate and audit-verify on the copy (M-5), and the drop of the copy (success, failure and cancellation).
/// The roles are read before the first copy and after the last drop and compared with <see cref="UpdateRoleSnapshotCheck"/>; a difference refuses with <c>role_changed_by_update</c>. H-1: the applied migration names of every LIVE target are read before the first copy and
/// after the last drop; any change refuses <c>trial_touched_live</c>. Only a copy this run created or that carries this update's ownership mark is ever dropped (M-1): a database that merely carries the trial NAME is never ours and is left alone.
/// The live databases are never altered, quiesced or terminated. SCOPE of the live-untouched proof (D-6): it sees only the applied-migration journal rows and detects AFTER the fact (it is not prevention); an unreadable live journal is refused <c>trial_live_unreadable</c>.
/// Prevention rests on the separate <see cref="IUpdateTrialMigrator"/> port and the Cloud adapter, which MUST refuse any database name that is not a <c>hupdt...</c> trial name (REQUEST-004). Inert until Cloud wires it.
/// </summary>
public static class UpdateTrialMigration
{
    public const string TrialFailedCode = "trial_migration_failed", TouchedLiveCode = "trial_touched_live", AuditVerifyCode = "trial_audit_verify", NotOwnedCode = "trial_copy_not_owned", LiveUnreadableCode = "trial_live_unreadable";

    public static async Task<UpdatePreflightReport> RunAsync(IUpdateDatabaseOps ops, IUpdateTrialCopier copier, IUpdateTrialMigrator migrator, IUpdateTrialProofs proofs, UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ops); ArgumentNullException.ThrowIfNull(copier); ArgumentNullException.ThrowIfNull(migrator); ArgumentNullException.ThrowIfNull(proofs); ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(targets);
        var findings = new List<UpdatePreflightFinding>();
        var before = await ops.ReadRolesAsync(targets, ct);
        var liveBefore = await ReadLiveNamesAsync(ops, targets, ct);
        foreach (var target in targets)
        {
            var trial = UpdateDbNaming.TrialName(context.UpdateId, target.LiveName);
            var attempted = false; var copierReturned = false;
            try
            {
                if (await ops.DatabaseExistsAsync(trial, ct)) { findings.Add(new(UpdateDbCodes.CopyExists, target.Tag)); continue; }   // never touched, never dropped
                attempted = true;
                await copier.CopyStreamedAsync(target, trial, ct);                                                                       // the copier removes its own half copy on failure
                copierReturned = true;
                await ops.MarkOwnedByUpdateAsync(trial, context.UpdateId, ct);
                await migrator.MigrateTrialAsync(context, target, trial, ct);
                var gate = await RunProofAsync(() => proofs.SchemaGateAsync(context, target, trial, ct), UpdateTrialSchemaGate.Code);
                if (gate is not null) { findings.Add(new(gate, target.Tag)); continue; }
                var audit = await RunProofAsync(() => proofs.AuditVerifyAsync(context, target, trial, ct), AuditVerifyCode);
                if (audit is not null) findings.Add(new(audit, target.Tag));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                findings.Add(new(ex is UpdateApplyException a && a.Code is UpdateDbCodes.CopyFailed or UpdateDbCodes.CopyExists ? a.Code : TrialFailedCode, target.Tag));
            }
            finally
            {
                if (attempted)
                {
                    try
                    {
                        // M-1: drop ONLY what is ours: a copy the copier completed (it returned), or a database carrying THIS update's ownership mark. A database that appeared between the check and the copy (the copier refused) is foreign and left alone.
                        if (await ops.DatabaseExistsAsync(trial, CancellationToken.None))
                        {
                            if (copierReturned || await ops.IsOwnedByUpdateAsync(trial, context.UpdateId, CancellationToken.None)) await ops.DropDatabaseAsync(trial, CancellationToken.None);
                            else findings.Add(new(NotOwnedCode, target.Tag));
                        }
                    }
                    catch (Exception) { findings.Add(new("trial_copy_not_dropped", target.Tag)); }
                }
            }
        }
        IReadOnlyList<RoleFacts> after;
        try { after = await ops.ReadRolesAsync(targets, ct); }
        catch (UpdateApplyException) { findings.Add(new(UpdateDbCodes.RoleSnapshotUnreadable, "roles")); return new(false, findings); }
        findings.AddRange(UpdateRoleSnapshotCheck.Compare(before, after).Findings);
        var liveAfter = await ReadLiveNamesAsync(ops, targets, ct);
        for (var i = 0; i < targets.Count; i++)
        {
            if (liveBefore[i] is null || liveAfter[i] is null) findings.Add(new(LiveUnreadableCode, targets[i].Tag));      // D-6: an unreadable live journal proves nothing, never "unchanged"
            else if (!SameNames(liveBefore[i], liveAfter[i])) findings.Add(new(TouchedLiveCode, targets[i].Tag));
        }
        return new(findings.Count == 0, findings);
    }

    private static async Task<string?> RunProofAsync(Func<Task<string?>> proof, string failureCode)
    {
        try { var code = await proof(); return code is null ? null : (string.IsNullOrWhiteSpace(code) ? failureCode : code); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return failureCode; }
    }

    private static async Task<IReadOnlyList<string>?[]> ReadLiveNamesAsync(IUpdateDatabaseOps ops, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        var r = new IReadOnlyList<string>?[targets.Count];
        for (var i = 0; i < targets.Count; i++) r[i] = await ops.ReadMigrationNamesAsync(targets[i], ct);
        return r;
    }

    private static bool SameNames(IReadOnlyList<string>? a, IReadOnlyList<string>? b) => a is not null && b is not null && a.SequenceEqual(b, StringComparer.Ordinal);

    /// <summary>M-2: drops every trial copy of the targets that carries THIS update's ownership mark (rollback compensation and the release sweep); never a database that merely has the name. Returns the number dropped.</summary>
    public static async Task<int> SweepOwnedTrialCopiesAsync(IUpdateDatabaseOps ops, string updateId, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        var dropped = 0;
        foreach (var t in targets)
        {
            var trial = UpdateDbNaming.TrialName(updateId, t.LiveName);
            if (await ops.DatabaseExistsAsync(trial, ct) && await ops.IsOwnedByUpdateAsync(trial, updateId, ct)) { await ops.DropDatabaseAsync(trial, ct); dropped++; }
        }
        return dropped;
    }
}

/// <summary>
/// The trial-migration preflight step (check 4). Per D-173 the AUTHORITATIVE repeat of the checks runs AFTER quiesce in the apply (M-6, lead decision): a trial before quiesce is advisory and never replaces it. The live databases are only read.
/// The trial copies are dropped by the check itself on every normal path; after a crash (M-2) the compensation of this step and the release sweep drop every copy that carries this update's ownership mark.
/// RESIDUALS (documented): (1) a copier whose own cleanup failed after a failed copy leaves an unmarked half copy, reported <c>trial_copy_not_owned</c> and left alone; (2) a crash between the end of the streamed copy and the ownership mark leaves an UNMARKED <c>hupdt...</c> copy that no automatic sweep may touch (a database that merely carries the name is never ours); a re-run of the same update id is then refused <c>copy_exists</c> and the operator drops that one named copy.
/// </summary>
public static class UpdateTrialSteps
{
    public const string Name = "trial-migration";

    public static IUpdateStep Trial(IUpdateDatabaseOps ops, IUpdateTrialCopier copier, IUpdateTrialMigrator migrator, IUpdateTrialProofs proofs) => new UpdateDelegateStep(Name, _ => "",
        async (c, ct) =>
        {
            var targets = await ops.ListTargetsAsync(ct);
            var r = await UpdateTrialMigration.RunAsync(ops, copier, migrator, proofs, c, targets, ct);
            if (!r.Ok) throw new UpdateApplyException(r.Findings[0].Code);
        },
        async (c, _, _) => await UpdateTrialMigration.SweepOwnedTrialCopiesAsync(ops, c.UpdateId, await ops.ListTargetsAsync(CancellationToken.None), CancellationToken.None));
}
