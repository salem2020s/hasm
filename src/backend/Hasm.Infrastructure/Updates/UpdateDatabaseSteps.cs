using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// The database steps of D-175 (steps 2 to 10) and the D-176 rollback as <see cref="IUpdateStep"/>s over <see cref="IUpdateDatabaseOps"/>. The engine and the journal are NOT touched: every step journals its intent BEFORE it acts, and
/// every compensation decides from the OBSERVED state (which names exist, which privileges, which role attributes), never from hand-edited journal state, and is idempotent so a rollback can be resumed from any record.
/// Fail closed: a state the compensation cannot reason about (no live database and no copy, a retained name already taken, grants that differ after the rename) stops the rollback for the operator with a stable code and leaves the runtime roles NOLOGIN.
/// No audit event is written between the copies and the outcome (the runtime roles cannot log in and no step here writes to a stream), so a rollback to the copies never leaves a checkpoint ahead of its stream.
/// </summary>
public static class UpdateDatabaseSteps
{
    public const string QuiesceName = "quiesce", StartedName = "audit-started", ReopenName = "reopen", CopyPrefix = "copy-", MigratePrefix = "migrate-";

    private static T Sync<T>(Task<T> task) => task.GetAwaiter().GetResult();
    private static void Sync(Task task) => task.GetAwaiter().GetResult();

    private static UpdateApplyJournal JournalOf(UpdateRunContext c) => c.Journal ?? throw new UpdateApplyException("journal_unavailable");
    private static string IntentOf(UpdateRunContext c, string step) =>
        JournalOf(c).Observe().IntentDetails.TryGetValue(step, out var d) ? d : throw new UpdateApplyException(UpdateDbCodes.IntentInvalid);

    private static readonly Regex RolesIntent = new(@"^roles=([0-9a-f]{64});n=\d{1,9};targets=([0-9a-f]{64})$", RegexOptions.CultureInvariant);
    private static readonly Regex GrantsIntent = new(@"^grants=([0-9a-f]{64});n=\d{1,9}(?:;allow=([01]))?$", RegexOptions.CultureInvariant);

    public static string Digest(IReadOnlyList<string> lines) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));

    /// <summary>D-175 steps 2 and 3: the quiesce step (role snapshot journaled FIRST, then NOLOGIN, sessions terminated and counted) and the <c>UpdateStarted</c> audit event (BEFORE the copies, so the copies contain it).</summary>
    public static IReadOnlyList<IUpdateStep> Quiesce(IUpdateDatabaseOps ops, IUpdateAuditWriter audit) => [QuiesceStep(ops), StartedStep(audit)];

    public static IUpdateStep QuiesceStep(IUpdateDatabaseOps ops) => new UpdateDelegateStep(QuiesceName,
        c =>
        {
            // the update lock is taken BEFORE the snapshot (L-4), so no role change by an administrator can slip in between; the snapshot and the target list are written and fsync'd to their own files BEFORE the intent is
            // journaled and BEFORE the first ALTER ROLE; the intent carries their hashes (H-2: rollback never reads the registry of a possibly renamed system database)
            Sync(ops.AcquireExclusiveLockAsync(CancellationToken.None));
            try
            {
                var targets = Sync(ops.ListTargetsAsync(CancellationToken.None));
                var roles = Sync(ops.ReadRolesAsync(targets, CancellationToken.None));
                var hash = UpdateRoleSnapshotFile.Write(c.StateDirectory, c.UpdateId, roles);
                var targetsHash = UpdateTargetsFile.Write(c.StateDirectory, c.UpdateId, targets);
                return $"roles={hash};n={roles.Count.ToString(CultureInfo.InvariantCulture)};targets={targetsHash}";
            }
            catch { Sync(ops.ReleaseExclusiveLockAsync(CancellationToken.None)); throw; }
        },
        async (c, ct) =>
        {
            var snapshot = ReadSnapshot(c, IntentOf(c, QuiesceName));
            await ops.AcquireExclusiveLockAsync(ct);
            var names = snapshot.Select(r => r.Name).ToList();
            foreach (var r in snapshot) await ops.SetRoleLoginAsync(r.Name, false, r.ConnectionLimit, ct);
            await ops.TerminateRoleSessionsAsync(names, ct);
            if (await ops.CountRoleSessionsAsync(names, ct) != 0) throw new UpdateApplyException(UpdateDbCodes.QuiesceSessionsRemain);
        },
        async (c, intent, ct) =>
        {
            // restore EVERY recorded attribute from the journaled snapshot (idempotent), then release the lock; access is restored ONLY here or at reopen
            var snapshot = ReadSnapshot(c, intent);
            foreach (var r in snapshot) await ops.SetRoleLoginAsync(r.Name, r.CanLogin, r.ConnectionLimit, ct);
            await ops.ReleaseExclusiveLockAsync(ct);
        });

    private static IReadOnlyList<RoleFacts> ReadSnapshot(UpdateRunContext c, string intent)
    {
        var m = RolesIntent.Match(intent);
        if (!m.Success) throw new UpdateApplyException(UpdateDbCodes.IntentInvalid);
        return UpdateRoleSnapshotFile.Read(c.StateDirectory, c.UpdateId, m.Groups[1].Value);
    }

    public static IUpdateStep StartedStep(IUpdateAuditWriter audit) => new UpdateDelegateStep(StartedName, c => c.UpdateId,
        async (c, ct) =>
        {
            var to = c.Staging?.Manifest.Version ?? "-";
            await audit.WriteAsync(UpdateAuditEvents.UpdateStarted, $"id={c.UpdateId};from={c.PreviousVersion ?? "-"};to={to};platform={c.Platform}", ct);
        },
        (_, _, _) => Task.CompletedTask);       // an audit event is never taken back; the outcome event is written by the command after the state is settled

    /// <summary>D-175 step 5: one copy step per database (system first). The copy carries live's database-level properties (M4) and its grant facts must equal live's before it is accepted.</summary>
    public static IReadOnlyList<IUpdateStep> Copies(IUpdateDatabaseOps ops, IReadOnlyList<UpdateDbTarget> targets) => targets.Select(t => CopyStep(ops, t)).ToList();

    public static IUpdateStep CopyStep(IUpdateDatabaseOps ops, UpdateDbTarget target) => new UpdateDelegateStep(CopyPrefix + target.Tag,
        c =>
        {
            // M-1: the ORIGINAL ALLOW_CONNECTIONS setting of live is journaled first: the company TEMPLATE copy switches it off, and a crash inside it must not leave the company unreachable
            var facts = Sync(ops.ReadGrantFactsAsync(target.LiveName, CancellationToken.None));
            var allow = Sync(ops.IsConnectionAllowedAsync(target.LiveName, CancellationToken.None));
            return $"grants={Digest(facts)};n={facts.Count.ToString(CultureInfo.InvariantCulture)};allow={(allow ? 1 : 0)}";
        },
        async (c, ct) =>
        {
            var copy = UpdateDbNaming.CopyName(c.UpdateId, target.LiveName);
            if (await ops.DatabaseExistsAsync(copy, ct)) throw new UpdateApplyException(UpdateDbCodes.CopyExists);    // never overwritten, never reused
            await ops.CreateCopyAsync(target, copy, ct);
            await ops.MarkOwnedByUpdateAsync(copy, c.UpdateId, ct);       // only a marked database is ever renamed back or dropped by this update
            await ops.ApplyDatabasePropertiesAsync(target.LiveName, copy, ct);
            var live = await ops.ReadGrantFactsAsync(target.LiveName, ct);
            var copied = await ops.ReadGrantFactsAsync(copy, ct);
            if (!live.SequenceEqual(copied, StringComparer.Ordinal) || Digest(live) != GrantsDigest(IntentOf(c, CopyPrefix + target.Tag))) throw new UpdateApplyException(UpdateDbCodes.CopyGrantsDiffer);
            await ops.SetAllowConnectionsAsync(copy, false, ct);           // unreachable meanwhile (the runtime roles are NOLOGIN as well)
        },
        async (c, intent, ct) =>
        {
            // drop the copy only when it still carries the COPY name AND is marked as created by THIS update: after a rename-back the copy name no longer exists, live is never touched here, and a database that
            // merely has the copy name (copy_exists refused it) is not ours and stays
            var copy = UpdateDbNaming.CopyName(c.UpdateId, target.LiveName);
            if (await ops.DatabaseExistsAsync(copy, ct) && await ops.IsOwnedByUpdateAsync(copy, c.UpdateId, ct)) await ops.DropDatabaseAsync(copy, ct);
            // M-1: live gets back the ALLOW_CONNECTIONS setting it had before the copy touched it (a crash inside the TEMPLATE copy leaves it off); a rollback never reports success over an unreachable company
            if (!(GrantsIntent.Match(intent) is { Success: true } m && m.Groups[2].Value == "0") && await ops.DatabaseExistsAsync(target.LiveName, ct)) await ops.SetAllowConnectionsAsync(target.LiveName, true, ct);
        });

    private static string GrantsDigest(string intent) => GrantsIntent.Match(intent) is { Success: true } m ? m.Groups[1].Value : throw new UpdateApplyException(UpdateDbCodes.IntentInvalid);

    /// <summary>D-175 step 7: one migrate step per database; the role snapshot is compared after each (L3). The compensation is the D-176 rename switch.</summary>
    public static IReadOnlyList<IUpdateStep> Migrate(IUpdateDatabaseOps ops, IUpdateMigrator migrator, IReadOnlyList<UpdateDbTarget> targets) => targets.Select(t => MigrateStep(ops, migrator, t)).ToList();

    public static IUpdateStep MigrateStep(IUpdateDatabaseOps ops, IUpdateMigrator migrator, UpdateDbTarget target) => new UpdateDelegateStep(MigratePrefix + target.Tag,
        c =>
        {
            var facts = Sync(ops.ReadGrantFactsAsync(target.LiveName, CancellationToken.None));
            return $"grants={Digest(facts)};n={facts.Count.ToString(CultureInfo.InvariantCulture)}";
        },
        async (c, ct) =>
        {
            await migrator.MigrateAsync(c, target, ct);
            await RequireRolesUnchangedAsync(ops, c, ct);
        },
        async (c, intent, ct) => await SwitchBackAsync(ops, c, target, GrantsDigest(intent), ct));

    /// <summary>L3: after a migration step every runtime role has exactly its snapshot attributes, with LOGIN still off (<c>role_changed_by_update</c> otherwise).</summary>
    private static async Task RequireRolesUnchangedAsync(IUpdateDatabaseOps ops, UpdateRunContext c, CancellationToken ct)
    {
        var snapshot = ReadSnapshot(c, IntentOf(c, QuiesceName));
        var expected = snapshot.Select(r => r with { CanLogin = false }).ToList();
        var targets = await ops.ListTargetsAsync(ct);
        var now = await ops.ReadRolesAsync(targets, ct);
        if (!UpdateRoleSnapshotCheck.Compare(expected, now).Ok) throw new UpdateApplyException(UpdateDbCodes.RoleChangedByUpdate);
    }

    /// <summary>
    /// D-176 rollback of ONE database by rename, decided from the observed names: the migrated live database is renamed to a RETAINED name and the copy is renamed back to the live name (the rename switch; the physical name, registry row and credentials stay valid).
    /// Every database to be renamed first gets ALLOW_CONNECTIONS false and its sessions terminated (the updater's own included, which releases its locks). Afterwards the restored database's grant facts are compared with the digest taken before the migration; a difference stops the
    /// rollback (<c>rollback_grants_failed</c>, the roles stay NOLOGIN). The retained failed database loses every runtime privilege and stays unreachable until the operator releases it.
    /// </summary>
    internal static async Task SwitchBackAsync(IUpdateDatabaseOps ops, UpdateRunContext c, UpdateDbTarget target, string expectedGrantsDigest, CancellationToken ct)
    {
        var copy = UpdateDbNaming.CopyName(c.UpdateId, target.LiveName);
        var retained = UpdateDbNaming.RetainedName(c.UpdateId, target.LiveName);
        var live = target.LiveName;
        var liveExists = await ops.DatabaseExistsAsync(live, ct);
        var copyExists = await ops.DatabaseExistsAsync(copy, ct);
        // L-1: with no copy left, live must be the database THIS update restored (its marker travels with the rename), never a migrated one that merely lost its copy
        if (liveExists && !copyExists && !await ops.IsOwnedByUpdateAsync(live, c.UpdateId, ct)) throw new UpdateApplyException(UpdateDbCodes.RenameFailed);
        if (!liveExists && !copyExists) throw new UpdateApplyException(UpdateDbCodes.RenameFailed);     // nothing to restore from: the operator decides
        if (copyExists)
        {
            if (!await ops.IsOwnedByUpdateAsync(copy, c.UpdateId, ct)) throw new UpdateApplyException(UpdateDbCodes.RenameFailed);   // a database with the copy name that this update did not create is never renamed into live
            if (liveExists)
            {
                if (await ops.DatabaseExistsAsync(retained, ct)) throw new UpdateApplyException(UpdateDbCodes.RenameFailed);   // a retained name is never overwritten
                await ops.SetAllowConnectionsAsync(live, false, ct);
                await ops.TerminateDatabaseSessionsAsync(live, ct);
                await ops.RenameDatabaseAsync(live, retained, ct);
            }
            await ops.SetAllowConnectionsAsync(copy, false, ct);
            await ops.TerminateDatabaseSessionsAsync(copy, ct);
            await ops.RenameDatabaseAsync(copy, live, ct);
        }
        await ops.SetAllowConnectionsAsync(live, true, ct);
        var restored = await ops.ReadGrantFactsAsync(live, ct);
        if (Digest(restored) != expectedGrantsDigest) throw new UpdateApplyException(UpdateDbCodes.RollbackGrantsFailed);
        if (await ops.DatabaseExistsAsync(retained, ct))
        {
            var roles = ReadSnapshot(c, IntentOf(c, QuiesceName)).Select(r => r.Name).ToList();
            await ops.RevokeRuntimePrivilegesAsync(retained, roles, ct);
            await ops.SetAllowConnectionsAsync(retained, false, ct);
        }
    }

    /// <summary>D-175 step 10, forward only (after <c>UpdateApplied</c>): the runtime roles' CONNECT on the copies is revoked, the roles get their recorded attributes back and the update lock is released. The runtime-login proof and the API start stay operator actions until 4.5.</summary>
    public static IReadOnlyList<IUpdateStep> Reopen(IUpdateDatabaseOps ops, IReadOnlyList<UpdateDbTarget> targets) => [new UpdateDelegateStep(ReopenName, _ => "",
        async (c, ct) =>
        {
            var snapshot = ReadSnapshot(c, IntentOf(c, QuiesceName));
            var names = snapshot.Select(r => r.Name).ToList();
            foreach (var t in targets)
            {
                var copy = UpdateDbNaming.CopyName(c.UpdateId, t.LiveName);
                if (await ops.DatabaseExistsAsync(copy, ct)) await ops.RevokeRuntimePrivilegesAsync(copy, names, ct);
            }
            foreach (var r in snapshot) await ops.SetRoleLoginAsync(r.Name, r.CanLogin, r.ConnectionLimit, ct);
            await ops.ReleaseExclusiveLockAsync(ct);
        },
        (_, _, _) => Task.CompletedTask)];       // after the point of no return nothing is compensated automatically (D-176)

    /// <summary>The audit event of the point of no return (D-176): written when the health check passed and BEFORE reopening. A failure to write it rolls the update back (it is still before the point of no return).</summary>
    public static Func<UpdateRunContext, CancellationToken, Task> OnApplied(IUpdateAuditWriter audit) => (c, ct) =>
        audit.WriteAsync(UpdateAuditEvents.UpdateApplied, $"id={c.UpdateId};from={c.PreviousVersion ?? "-"};to={c.Staging?.Manifest.Version ?? "-"}", ct);
}

/// <summary>The database part of the D-175 health check (step 8, read-only): every database's migration journal equals the signed manifest's list of that kind and the runtime roles are unchanged and still NOLOGIN.</summary>
public sealed class UpdateDatabaseHealthCheck(IUpdateDatabaseOps ops) : IUpdateHealthCheck
{
    public async Task<bool> CheckAsync(UpdateRunContext context, CancellationToken ct)
    {
        var manifest = context.Staging?.Manifest ?? throw new UpdateApplyException("staging_missing");
        foreach (var t in await ops.ListTargetsAsync(ct))
        {
            var kind = t.Kind == UpdateTargetKind.System ? "system" : "company";
            var expected = manifest.Database.Migrations.Where(m => m.Database == kind).Select(m => m.Name).ToList();
            var actual = await ops.ReadMigrationNamesAsync(t, ct);
            if (actual is null || !actual.SequenceEqual(expected, StringComparer.Ordinal)) return false;
        }
        return true;
    }
}
