namespace Hasm.Infrastructure.Updates;

/// <summary>The ports the installer phase (4.5) supplies; until then nothing creates this, so <c>update-apply</c> and <c>update-rollback</c> refuse (<c>update_apply_not_wired</c>). Every list is optional and ordered as in D-175.</summary>
public sealed record UpdateApplyPorts(IUpdatePreUpdateBackup Backup, IUpdateHealthCheck Health, IReadOnlyList<IUpdateStep> Quiesce, IReadOnlyList<IUpdateStep> Copies, IReadOnlyList<IUpdateStep> Migrate, Func<UpdateRunContext, CancellationToken, Task>? OnApplied = null,
    IReadOnlyList<IUpdateStep>? Reopen = null, IUpdateApprovalGate? Approval = null, IUpdateAuditWriter? Audit = null, UpdateWindowLockHolder? WindowLocks = null,
    IUpdatePreflightFacts? PreflightFacts = null, string? DatabaseSpaceAcknowledgement = null, IReadOnlyList<IUpdateStep>? Trial = null)
{
    /// <summary>D-175 order: marker, stage (verify and extract), quiesce, pre-update backup, copies, install, switch, migrate, health, applied, reopen (forward only).</summary>
    public IReadOnlyList<IUpdateStep> Plan() => WindowLocks is null ? CorePlan() :
    [
        UpdateWindowLockSteps.Acquire(WindowLocks), .. CorePlan(), UpdateWindowLockSteps.Release(WindowLocks),      // D-2: a holder in the ports puts the window steps in the plan (acquire first, release last), so the two cannot disagree
    ];

    private IReadOnlyList<IUpdateStep> CorePlan() =>
    [
        UpdateFileSteps.OpenMarker(), UpdateFileSteps.Stage(), .. (PreflightFacts is null ? Array.Empty<IUpdateStep>() : [UpdatePreflightSteps.Rerun(PreflightFacts, DatabaseSpaceAcknowledgement)]), .. Quiesce, .. (Trial ?? []), UpdateFileSteps.PreUpdateBackup(Backup), .. Copies,
        UpdateFileSteps.InstallSideBySide(), UpdateFileSteps.SwitchPointer(), .. Migrate, UpdateFileSteps.HealthCheck(Health), UpdateFileSteps.PointOfNoReturn(OnApplied), .. (Reopen ?? []),
    ];
}

/// <summary>
/// Admin command logic for <c>update-status</c>, <c>update-apply</c> and <c>update-rollback</c> (Phase 4.4). INERT: the three commands are classified in <c>ApprovalRouting.AdminCommands</c> and hooked in <c>Hasm.Admin/Program.cs</c> with ports <c>null</c>, so the two mutating commands refuse
/// (<c>update_apply_not_wired</c>) before any change until the installer phase (4.5) supplies <see cref="UpdateApplyPorts"/>. The single-writer lock relies on the .NET <c>FileShare.None</c> file lock (an advisory flock on Unix, mandatory on Windows):
/// the 4.5 wiring must refuse to run when <c>DOTNET_SYSTEM_IO_DISABLEFILELOCKING</c> is set (see <see cref="UpdateApplyJournal.AcquireLock"/>). Prints stable codes only: never a path, a secret or exception text.
/// </summary>
public static class UpdateApplyCommands
{
    public const int Ok = 0, Failed = 1, Usage = 2;
    public static readonly IReadOnlySet<string> Commands = new HashSet<string> { "update-status", "update-apply", "update-rollback" };

    private sealed record Parsed(string? Package, string? Trust, string? StateDir, string? InstallDir, string? Platform, string? InstalledVersion, string? Operator = null, Guid? Approval = null, string? BackupRoot = null, string? DbSpaceAck = null);

    /// <summary>A platform is ONE path segment (L-7): it is joined into <c>payload/&lt;platform&gt;</c>, so separators, dots-only and long values are refused.</summary>
    public static bool IsSafePlatform(string? p) => p is { Length: > 0 and <= 32 } && p.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') && p.Trim('.').Length > 0;

    /// <summary>The named administrator and the approval request of an <c>update-apply</c> command line (D-232); null when absent or malformed.</summary>
    public static (string Operator, Guid Approval)? ApprovalArguments(string[] args) => args.Length > 0 && args[0] == "update-apply" && Parse(args) is { Operator: { } o, Approval: { } a } ? (o, a) : null;

    private static Parsed? Parse(string[] args)
    {
        string? package = null, trust = null, state = null, install = null, platform = null, version = null, operatorLogin = null, backupRoot = null, spaceAck = null; Guid? approval = null;
        var i = 1;
        if (args[0] == "update-apply") { if (args.Length < 2 || args[1].StartsWith("--", StringComparison.Ordinal)) return null; package = args[1]; i = 2; }
        for (; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length) return null;
            switch (args[i])
            {
                case "--trust": if (trust is not null) return null; trust = args[i + 1]; break;
                case "--state-dir": if (state is not null) return null; state = args[i + 1]; break;
                case "--install-dir": if (install is not null) return null; install = args[i + 1]; break;
                case "--platform": if (platform is not null) return null; platform = args[i + 1]; break;
                case "--installed-version": if (version is not null) return null; version = args[i + 1]; break;
                case "--operator": if (operatorLogin is not null || args[0] != "update-apply" || string.IsNullOrWhiteSpace(args[i + 1])) return null; operatorLogin = args[i + 1]; break;
                case "--backup-root": if (backupRoot is not null || args[0] != "update-apply" || !Path.IsPathFullyQualified(args[i + 1])) return null; backupRoot = args[i + 1]; break;
                case "--db-space-ack": if (spaceAck is not null || args[0] != "update-apply" || string.IsNullOrWhiteSpace(args[i + 1])) return null; spaceAck = args[i + 1]; break;
                case "--approval": if (approval is not null || args[0] != "update-apply" || !Guid.TryParse(args[i + 1], out var g) || g == Guid.Empty) return null; approval = g; break;
                default: return null;
            }
        }
        if (string.IsNullOrWhiteSpace(state) || !Path.IsPathFullyQualified(state)) return null;
        switch (args[0])
        {
            case "update-status": if (package is not null || trust is not null || install is not null || platform is not null || version is not null) return null; break;
            case "update-rollback": if (package is not null || trust is not null || platform is not null || version is not null || install is null || !Path.IsPathFullyQualified(install)) return null; break;
            case "update-apply":
                if (package is null || trust is null || install is null || platform is null || !IsSafePlatform(platform) || !Path.IsPathFullyQualified(package) || !Path.IsPathFullyQualified(trust) || !Path.IsPathFullyQualified(install)) return null;
                break;
            default: return null;
        }
        return new Parsed(package, trust, state, install, platform, version, operatorLogin, approval, backupRoot, spaceAck);
    }

    /// <summary>The absolute backup root of the pre-update backup run (D-174) named on an <c>update-apply</c> command line; null when absent.</summary>
    /// <summary>The state directory named on any of the three command lines; null when the arguments are not valid.</summary>
    public static string? StateDirOf(string[] args) => args.Length > 0 && Commands.Contains(args[0]) ? Parse(args)?.StateDir : null;

    /// <summary>The typed acknowledgement of the database host free space (D-173 check 7) named on an <c>update-apply</c> command line; null when absent.</summary>
    public static string? DbSpaceAckOf(string[] args) => args.Length > 0 && args[0] == "update-apply" ? Parse(args)?.DbSpaceAck : null;

    public static string? BackupRootOf(string[] args) => args.Length > 0 && args[0] == "update-apply" ? Parse(args)?.BackupRoot : null;

    public static bool IsValid(string[] args) => args.Length > 0 && Commands.Contains(args[0]) && Parse(args) is not null;

    public static int Run(string[] args, TextWriter output, TextWriter error, UpdateApplyPorts? ports = null)
    {
        if (!IsValid(args)) { error.WriteLine("Usage: update-status --state-dir <abs> | update-apply <package> --trust <file> --state-dir <abs> --install-dir <abs> --platform <p> [--installed-version V] [--db-space-ack <text>] [--operator <administrator-login> --approval <request-id> --backup-root <abs>] | update-rollback --state-dir <abs> --install-dir <abs>   (all paths absolute)"); return Usage; }
        var p = Parse(args)!;
        try
        {
            return args[0] switch
            {
                "update-status" => Status(p, output),
                "update-apply" => ports is null ? Refuse(error, "update_apply_not_wired") : Apply(p, ports, output, error),
                _ => ports is null ? Refuse(error, "update_apply_not_wired") : Rollback(p, ports, output, error),
            };
        }
        catch (UpdateJournalException ex) { return Refuse(error, ex.Code); }
        catch (UpdatePackageException ex) { return Refuse(error, ex.Code); }
        catch (UpdateApplyException ex) { return Refuse(error, ex.Code); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Refuse(error, "file_unreadable"); }
        catch (Exception) { return Refuse(error, "update_failed"); }      // fail closed, no stack trace
    }

    /// <summary>The steps before the copies changed nothing durable: such a failure is <c>UpdateRefused</c>; any later one is <c>UpdateRolledBack</c> (D-176). Written AFTER the state is settled, so no audit write sits between the copies and the outcome.</summary>
    internal static readonly HashSet<string> BeforeCopies = [UpdateWindowLockSteps.AcquireName, "open-marker", "stage", UpdatePreflightSteps.Name, UpdateTrialSteps.Name, UpdateDatabaseSteps.QuiesceName, UpdateDatabaseSteps.StartedName, "pre-update-backup"];

    private static void AuditRolledBack(UpdateApplyPorts ports, UpdateApplyJournal journal, string id, TextWriter e)
    {
        var s = journal.Observe();
        var step = s.FailedStep ?? "-"; var code = s.FailureCode ?? "-";
        var refused = s.FailedStep is not null && BeforeCopies.Contains(s.FailedStep);
        TryAudit(ports, refused ? UpdateAuditEvents.UpdateRefused : UpdateAuditEvents.UpdateRolledBack, $"id={id};step={step};code={code}", e);
    }

    /// <summary>LB-1 (g): audits a rollback that itself failed (step and stable code of the LAST RollbackFailed journal record). Best effort like the other outcome events: the journal already holds the settled state.</summary>
    private static void AuditRollbackFailed(UpdateApplyPorts ports, UpdateApplyJournal journal, string id, TextWriter e)
    {
        var rec = journal.Read().Records.LastOrDefault(r => r.Phase == UpdateJournalPhase.RollbackFailed);
        TryAudit(ports, UpdateAuditEvents.UpdateRollbackFailed, $"id={id};step={rec?.Step ?? "-"};code={rec?.Detail ?? "-"}", e);
    }

    private static void AuditRollbackOutcome(UpdateRunResult result, UpdateApplyPorts ports, UpdateApplyJournal journal, string id, TextWriter e)
    {
        if (result == UpdateRunResult.RolledBack) AuditRolledBack(ports, journal, id, e);
        else if (result == UpdateRunResult.RollbackFailed) AuditRollbackFailed(ports, journal, id, e);
    }

    private static void TryAudit(UpdateApplyPorts ports, short eventType, string detail, TextWriter e)
    {
        if (ports.Audit is null) return;
        try { ports.Audit.WriteAsync(eventType, detail, CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception) { e.WriteLine("Warning: audit_write_failed (the outcome is in the update journal)."); }     // never a message or a name; the outcome itself is already settled
    }

    private static int Refuse(TextWriter error, string code) { error.WriteLine($"Refused: {code}."); return Failed; }

    private static int Status(Parsed p, TextWriter o)
    {
        var s = new UpdateApplyJournal(p.StateDir!, createDirectory: false).Observe();
        o.WriteLine($"Update state: {s.Outcome}. Records: {s.Records}. Steps done: {s.DoneSteps.Count}/{s.IntentSteps.Count} started.");
        if (s.InFlight is not null) o.WriteLine($"Interrupted in step: {s.InFlight}.");
        if (s.FailedStep is not null) o.WriteLine($"Failed step: {s.FailedStep} ({s.FailureCode}).");
        if (s.TornTail) o.WriteLine("The last journal record was incomplete and is ignored.");
        if (s.Outcome == UpdateOutcome.RollbackFailed) o.WriteLine("Rollback failed: an operator must act (update-rollback to retry).");
        if (s.PastPointOfNoReturn && s.Outcome is UpdateOutcome.InProgress or UpdateOutcome.Applied) o.WriteLine("Past the point of no return: forward only.");
        return Ok;
    }

    private static int Apply(Parsed p, UpdateApplyPorts ports, TextWriter o, TextWriter e)
    {
        // L-2: database steps without an approval gate are never run (a composition that bypasses UpdateDatabasePorts.CreateAsync would otherwise skip D-232)
        if (ports.Approval is null && ports.Quiesce.Count > 0) return Refuse(e, "approval_required");
        var trust = UpdateTrust.Parse(File.ReadAllBytes(p.Trust!));
        var id = Guid.NewGuid().ToString("N");
        var state = Path.GetFullPath(p.StateDir!); var install = Path.GetFullPath(p.InstallDir!);
        UpdateWorkspace.RequireAbsolute(state); UpdateWorkspace.RequireAbsolute(install);
        var previous = UpdateActivePointer.Read(install) ?? p.InstalledVersion;
        var env = new UpdateEnvironment(InstalledVersion: previous, Platform: p.Platform);
        var journal = new UpdateApplyJournal(state);
        using var held = journal.AcquireLock();       // held for the whole command
        if (journal.Observe().Records == 0) RequireNoForeignMarker(state, null);   // PHASE-4.4: update-apply and update-rollback check the update.open marker (an existing journal is refused by the engine as update_journal_exists); the OTHER mutating commands do NOT check it yet (docs/PHASE-4.4.md, not built)
        string package = p.Package!;
        string? privateCopy = null;
        try
        {
            if (ports.Approval is not null)
            {
                // D-232: the cheap refusals come first (a finished or interrupted journal, a package that does not verify), so an approval is never burned by them; then the single-use claim, BEFORE any change
                if (journal.Observe().Records != 0) throw new UpdateApplyException("update_journal_exists");
                // M-2: the package is copied ONCE into the private state directory while its digest is computed over the copied bytes; verification, the approval digest and the staging all use that copy (a swap of the original after the claim cannot change what is applied)
                privateCopy = Path.Combine(state, $"update-package-{id}.hup");
                var sha = CopyAndHash(p.Package!, privateCopy);
                package = privateCopy;
                using (var fs = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read)) UpdatePackageVerifier.Verify(fs, trust, env);
                var refused = ports.Approval.ClaimAsync(new UpdateApprovalContext(id, sha, p.Platform!, previous), CancellationToken.None).GetAwaiter().GetResult();
                if (refused is not null)
                {
                    TryAudit(ports, UpdateAuditEvents.UpdateRefused, $"id={id};code={refused}", e);
                    return Refuse(e, refused);
                }
            }
            var ctx = new UpdateRunContext(id, state, install, package, trust, env, p.Platform!, previous);
            var result = new UpdateApplyEngine(journal, ports.Plan()).RunAsync(ctx).GetAwaiter().GetResult();
            AuditRollbackOutcome(result, ports, journal, id, e);
            return Report(result, o, e);
        }
        finally { if (privateCopy is not null) { try { File.Delete(privateCopy); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* private directory; removed with the state */ } } }
    }

    /// <summary>Copies <paramref name="from"/> to the NEW private file <paramref name="to"/> (never overwritten) and returns the SHA-256 of the copied bytes.</summary>
    internal static string CopyAndHash(string from, string to)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        using var src = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var dst = new FileStream(to, UpdateWorkspace.PrivateFile(FileMode.CreateNew, FileAccess.Write, FileShare.None));
        var buffer = new byte[81920]; int n;
        while ((n = src.Read(buffer, 0, buffer.Length)) > 0) { hash.AppendData(buffer, 0, n); dst.Write(buffer, 0, n); }
        dst.Flush(true);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static int Rollback(Parsed p, UpdateApplyPorts ports, TextWriter o, TextWriter e)
    {
        var state = Path.GetFullPath(p.StateDir!); var install = Path.GetFullPath(p.InstallDir!);
        var journal = new UpdateApplyJournal(state);
        using var held = journal.AcquireLock();       // refuses (update_in_progress) while another process runs or rolls back; held for the whole command
        var first = journal.Read().Records.FirstOrDefault() ?? throw new UpdateApplyException("update_journal_empty");
        var id = first.Detail.Split(';')[0].Replace("id=", "", StringComparison.Ordinal);
        if (!UpdateWorkspace.IsSafeId(id)) throw new UpdateJournalException("journal_corrupt");
        RequireNoForeignMarker(state, id);
        // D-176: after UpdateApplied only the restore procedures are offered; "rollback" never resumes forward (an Applied or Committed journal, or one past the point of no return, is refused with a non-zero exit)
        var st = journal.Observe();
        if (st.Outcome is UpdateOutcome.Applied or UpdateOutcome.Committed || st.PastPointOfNoReturn) throw new UpdateApplyException("rollback_not_offered");
        var ctx = new UpdateRunContext(id, state, install, "", new UpdateTrust(1, [])   /* rollback verifies nothing: it only compensates from the journal */, null, "", UpdateActivePointer.Read(install));
        UpdateRunResult result;
        try
        {
            UpdateWindowLockHolder.EnsureForResumeAsync(ports.WindowLocks, st, CancellationToken.None).GetAwaiter().GetResult();     // M-3/D-2 (fail closed without a holder): compensate under the window locks, also in a new process
            result = new UpdateApplyEngine(journal, ports.Plan()).RollbackAsync(ctx).GetAwaiter().GetResult();
        }
        finally { if (ports.WindowLocks is not null) { try { ports.WindowLocks.ReleaseAllAsync().GetAwaiter().GetResult(); } catch (UpdateApplyException) { /* the process ends; the locks die with their connections */ } } }
        AuditRollbackOutcome(result, ports, journal, id, e);
        return Report(result, o, e);
    }

    /// <summary>The <c>update.open</c> marker of ANOTHER update (not <paramref name="ownId"/>) refuses the command: it is never taken over or deleted.</summary>
    private static void RequireNoForeignMarker(string state, string? ownId)
    {
        var m = Path.Combine(state, UpdateFileSteps.MarkerName);
        if (!File.Exists(m)) return;
        if (ownId is null || File.ReadAllText(m).Trim() != ownId) throw new UpdateApplyException("update_in_progress");
    }

    private static int Report(UpdateRunResult r, TextWriter o, TextWriter e)
    {
        switch (r)
        {
            case UpdateRunResult.Applied: o.WriteLine("Update applied. Run the health checks, then commit."); return Ok;
            case UpdateRunResult.RolledBack: e.WriteLine("The update was rolled back; the previous version is active."); return Failed;
            case UpdateRunResult.RollbackFailed: e.WriteLine("Rollback failed: an operator must act. See update-status."); return Failed;
            case UpdateRunResult.ForwardFailed: e.WriteLine("The update failed after the point of no return; it was NOT rolled back automatically. See update-status."); return Failed;
            default: e.WriteLine("The update journal could not be written; stopped without further changes. Resume with update-rollback."); return Failed;
        }
    }
}
