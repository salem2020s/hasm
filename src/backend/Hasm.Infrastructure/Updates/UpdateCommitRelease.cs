using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Updates;

/// <summary>Installs the NEW trust list of a committed update (D-172 successor list). Must be idempotent (a crash between the hook and the commit record re-runs it) and atomic (the installed list is never half written). Cloud supplies the adapter (REQUEST-007).</summary>
public interface IUpdateTrustInstaller
{
    Task InstallAsync(UpdateTrust candidate, CancellationToken ct);
}

/// <summary>What <c>update-commit</c> needs: the installed trust, the candidate list carried by the committed package (null when the package carries none) and the installer.</summary>
public sealed record UpdateCommitPorts(UpdateTrust Installed, UpdateTrust? Candidate, IUpdateTrustInstaller TrustInstaller, IUpdateAuditWriter? Audit);

/// <summary>What <c>update-release</c> needs: the database operations (drop of the pre-update copies, ownership check) and the audit writer.</summary>
public sealed record UpdateReleasePorts(IUpdateDatabaseOps Ops, IUpdateAuditWriter? Audit);

/// <summary>
/// LB-1 (h), D-176: <c>update-commit</c> and <c>update-release</c> as components. COMMIT: only an Applied update; the named administrator is recorded; the trust-list hook (successor rule of <see cref="UpdateTrust.EnsureSuccessorIsNotRegression"/>, installed BEFORE the commit record,
/// idempotent) runs first, then the commit record, then the <c>UpdateCommitted</c> audit event (best effort, like the other outcome events). RELEASE: only a Committed update; drops the pre-update copies that carry this update's ownership mark (never another database),
/// removes the <c>update.open</c> marker when it is ours, then ARCHIVES the journal by renaming it (never deletes: retained evidence, Q-SEC-003 / D-637) and audits <c>UpdateReleased</c>. Both commands hold the state lock for their whole run and refuse a foreign marker.
/// Inert until Cloud dispatches them (REQUEST-007).
/// </summary>
public static class UpdateCommitRelease
{
    public const int Ok = 0, Failed = 1, Usage = 2;
    public const string CommitName = "update-commit", ReleaseName = "update-release";
    private static readonly Regex OperatorPattern = new("^[A-Za-z0-9][A-Za-z0-9._@-]{0,63}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public sealed record Arguments(string StateDir, string Operator);

    /// <summary><c>update-commit|update-release --state-dir &lt;abs&gt; --operator &lt;login&gt;</c>; null when malformed. The login is a bounded token (it goes into the audit detail).</summary>
    public static Arguments? Parse(string[] args)
    {
        if (args.Length != 5 || args[0] is not (CommitName or ReleaseName)) return null;
        string? state = null, op = null;
        for (var i = 1; i < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--state-dir": if (state is not null) return null; state = args[i + 1]; break;
                case "--operator": if (op is not null) return null; op = args[i + 1]; break;
                default: return null;
            }
        }
        if (state is null || op is null || !Path.IsPathFullyQualified(state) || !OperatorPattern.IsMatch(op)) return null;
        return new(state, op);
    }

    public static bool IsValid(string[] args) => Parse(args) is not null;

    public static int RunCommit(string[] args, TextWriter output, TextWriter error, UpdateCommitPorts? ports)
    {
        var p = Parse(args);
        if (p is null || args[0] != CommitName) { error.WriteLine("Usage: update-commit --state-dir <abs> --operator <administrator-login>"); return Usage; }
        if (ports is null) return Refuse(error, "update_apply_not_wired");
        return Guard(error, () => { CommitAsync(p.StateDir, p.Operator, ports, CancellationToken.None, error).GetAwaiter().GetResult(); output.WriteLine("The update was committed."); });
    }

    public static int RunRelease(string[] args, TextWriter output, TextWriter error, UpdateReleasePorts? ports)
    {
        var p = Parse(args);
        if (p is null || args[0] != ReleaseName) { error.WriteLine("Usage: update-release --state-dir <abs> --operator <administrator-login>"); return Usage; }
        if (ports is null) return Refuse(error, "update_apply_not_wired");
        return Guard(error, () => { ReleaseAsync(p.StateDir, p.Operator, ports, CancellationToken.None, error).GetAwaiter().GetResult(); output.WriteLine("The pre-update copies were released and the journal was archived."); });
    }

    private static int Guard(TextWriter error, Action act)
    {
        try { act(); return Ok; }
        catch (UpdateJournalException ex) { return Refuse(error, ex.Code); }
        catch (UpdatePackageException ex) { return Refuse(error, ex.Code); }
        catch (UpdateApplyException ex) { return Refuse(error, ex.Code); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Refuse(error, "file_unreadable"); }
        catch (Exception) { return Refuse(error, "update_failed"); }
    }

    private static int Refuse(TextWriter error, string code) { error.WriteLine($"Refused: {code}."); return Failed; }

    private static string IdOf(UpdateApplyJournal journal)
    {
        var first = journal.Read().Records.FirstOrDefault() ?? throw new UpdateApplyException("update_journal_empty");
        var id = first.Detail.Split(';')[0].Replace("id=", "", StringComparison.Ordinal);
        if (!UpdateWorkspace.IsSafeId(id)) throw new UpdateJournalException("journal_corrupt");
        return id;
    }

    private static void RequireOwnMarkerOrNone(string state, string id)
    {
        var m = Path.Combine(state, UpdateFileSteps.MarkerName);
        if (File.Exists(m) && File.ReadAllText(m).Trim() != id) throw new UpdateApplyException("update_in_progress");
    }

    private static async Task AuditAsync(IUpdateAuditWriter? audit, short code, string detail, TextWriter error)
    {
        if (audit is null) return;
        try { await audit.WriteAsync(code, detail, CancellationToken.None); }
        catch (Exception) { error.WriteLine("Warning: audit_write_failed (the outcome is in the update journal)."); }
    }

    public static async Task CommitAsync(string stateDirectory, string operatorLogin, UpdateCommitPorts ports, CancellationToken ct, TextWriter error)
    {
        var state = Path.GetFullPath(stateDirectory); UpdateWorkspace.RequireAbsolute(state);
        var journal = new UpdateApplyJournal(state, createDirectory: false);
        using var held = journal.AcquireLock();
        var id = IdOf(journal);
        RequireOwnMarkerOrNone(state, id);
        var s = journal.Observe();
        if (s.Outcome != UpdateOutcome.Applied) throw new UpdateApplyException(s.Outcome == UpdateOutcome.Committed ? "update_already_committed" : "update_not_applied");
        // trust-list hook BEFORE the commit record (D-176): successor rule, then atomic and idempotent install; a refusal leaves the update Applied (nothing committed)
        if (ports.Candidate is { } candidate && candidate.Version != ports.Installed.Version)
        {
            ports.Installed.EnsureSuccessorIsNotRegression(candidate);            // lower, equal-with-change or regressive: trust_list_regression
            await ports.TrustInstaller.InstallAsync(candidate, ct);
        }
        else if (ports.Candidate is { } same && !SameKeys(ports.Installed, same)) throw new UpdatePackageException("trust_list_regression");   // same version, different keys: never accepted
        new UpdateApplyEngine(journal, []).Commit();
        await AuditAsync(ports.Audit, UpdateAuditEvents.UpdateCommitted, $"id={id};by={operatorLogin};trust={ports.Candidate?.Version ?? ports.Installed.Version}", error);
    }

    private static bool SameKeys(UpdateTrust a, UpdateTrust b) =>
        a.Entries.Count == b.Entries.Count && a.Entries.OrderBy(k => k.KeyId, StringComparer.Ordinal).Zip(b.Entries.OrderBy(k => k.KeyId, StringComparer.Ordinal))
            .All(z => z.First.KeyId == z.Second.KeyId && z.First.Status == z.Second.Status && z.First.PublicKeyPem.Trim() == z.Second.PublicKeyPem.Trim() && z.First.RetiredUtc == z.Second.RetiredUtc);

    public static async Task ReleaseAsync(string stateDirectory, string operatorLogin, UpdateReleasePorts ports, CancellationToken ct, TextWriter error)
    {
        var state = Path.GetFullPath(stateDirectory); UpdateWorkspace.RequireAbsolute(state);
        var journal = new UpdateApplyJournal(state, createDirectory: false);
        using var held = journal.AcquireLock();
        var id = IdOf(journal);
        RequireOwnMarkerOrNone(state, id);
        if (journal.Observe().Outcome != UpdateOutcome.Committed) throw new UpdateApplyException("update_not_committed");
        // L-5: the archive name is checked FIRST, before anything is dropped or the marker removed (a refusal changes nothing)
        var archive = Path.Combine(state, $"update-journal-{id}.archived.jsonl");
        if (File.Exists(archive)) throw new UpdateApplyException("journal_archive_exists");
        var targets = UpdateDatabasePorts.JournaledTargets(state);
        // 1. the pre-update copies (only those carrying THIS update's ownership mark; a database that merely has the name is never dropped)
        foreach (var t in targets)
        {
            var copy = UpdateDbNaming.CopyName(id, t.LiveName);
            if (!await ports.Ops.DatabaseExistsAsync(copy, ct)) continue;                                  // already released (idempotent re-run)
            if (!await ports.Ops.IsOwnedByUpdateAsync(copy, id, ct)) throw new UpdateApplyException("copy_not_owned");
            await ports.Ops.DropDatabaseAsync(copy, ct);
        }
        // 1b. M-2: leftover trial copies (hupdt...) of a crashed trial, marked as this update's, are swept too; never an unmarked database
        await UpdateTrialMigration.SweepOwnedTrialCopiesAsync(ports.Ops, id, targets, ct);
        // 2. the marker (ours only)
        var marker = Path.Combine(state, UpdateFileSteps.MarkerName);
        if (File.Exists(marker) && File.ReadAllText(marker).Trim() == id) File.Delete(marker);
        // 3. the audit event BEFORE the archive rename (L-5): a crash between the two leaves the journal in place, so a re-run writes the event again (a duplicate with the same id is acceptable; a LOST event after the journal vanished is not)
        await AuditAsync(ports.Audit, UpdateAuditEvents.UpdateReleased, $"id={id};by={operatorLogin}", error);
        // 4. archive the journal: a RENAME to a new name (never overwrites, never deletes retained evidence), so the next update can begin
        File.Move(journal.FilePath, archive);
        UpdateRoleSnapshotFile.FlushDirectory(state);
    }
}
