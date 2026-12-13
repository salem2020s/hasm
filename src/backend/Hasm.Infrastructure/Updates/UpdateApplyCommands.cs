namespace Hasm.Infrastructure.Updates;

/// <summary>The ports the installer phase (4.5) supplies; until then nothing creates this, so <c>update-apply</c> and <c>update-rollback</c> refuse (<c>update_apply_not_wired</c>). Every list is optional and ordered as in D-175.</summary>
public sealed record UpdateApplyPorts(IUpdatePreUpdateBackup Backup, IUpdateHealthCheck Health, IReadOnlyList<IUpdateStep> Quiesce, IReadOnlyList<IUpdateStep> Copies, IReadOnlyList<IUpdateStep> Migrate, Func<UpdateRunContext, CancellationToken, Task>? OnApplied = null)
{
    /// <summary>D-175 order: marker, stage (verify and extract), quiesce, pre-update backup, copies, install, switch, migrate, health, applied.</summary>
    public IReadOnlyList<IUpdateStep> Plan() =>
    [
        UpdateFileSteps.OpenMarker(), UpdateFileSteps.Stage(), .. Quiesce, UpdateFileSteps.PreUpdateBackup(Backup), .. Copies,
        UpdateFileSteps.InstallSideBySide(), UpdateFileSteps.SwitchPointer(), .. Migrate, UpdateFileSteps.HealthCheck(Health), UpdateFileSteps.PointOfNoReturn(OnApplied),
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

    private sealed record Parsed(string? Package, string? Trust, string? StateDir, string? InstallDir, string? Platform, string? InstalledVersion);

    private static Parsed? Parse(string[] args)
    {
        string? package = null, trust = null, state = null, install = null, platform = null, version = null;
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
                default: return null;
            }
        }
        if (string.IsNullOrWhiteSpace(state) || !Path.IsPathFullyQualified(state)) return null;
        switch (args[0])
        {
            case "update-status": if (package is not null || trust is not null || install is not null || platform is not null || version is not null) return null; break;
            case "update-rollback": if (package is not null || trust is not null || platform is not null || version is not null || install is null || !Path.IsPathFullyQualified(install)) return null; break;
            case "update-apply":
                if (package is null || trust is null || install is null || platform is null || !Path.IsPathFullyQualified(package) || !Path.IsPathFullyQualified(trust) || !Path.IsPathFullyQualified(install)) return null;
                break;
            default: return null;
        }
        return new Parsed(package, trust, state, install, platform, version);
    }

    public static bool IsValid(string[] args) => args.Length > 0 && Commands.Contains(args[0]) && Parse(args) is not null;

    public static int Run(string[] args, TextWriter output, TextWriter error, UpdateApplyPorts? ports = null)
    {
        if (!IsValid(args)) { error.WriteLine("Usage: update-status --state-dir <abs> | update-apply <package> --trust <file> --state-dir <abs> --install-dir <abs> --platform <p> [--installed-version V] | update-rollback --state-dir <abs> --install-dir <abs>   (all paths absolute)"); return Usage; }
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
        var trust = UpdateTrust.Parse(File.ReadAllBytes(p.Trust!));
        var id = Guid.NewGuid().ToString("N");
        var state = Path.GetFullPath(p.StateDir!); var install = Path.GetFullPath(p.InstallDir!);
        UpdateWorkspace.RequireAbsolute(state); UpdateWorkspace.RequireAbsolute(install);
        var previous = UpdateActivePointer.Read(install) ?? p.InstalledVersion;
        var env = new UpdateEnvironment(InstalledVersion: previous, Platform: p.Platform);
        var ctx = new UpdateRunContext(id, state, install, p.Package!, trust, env, p.Platform!, previous);
        var journal = new UpdateApplyJournal(state);
        using var held = journal.AcquireLock();       // held for the whole command
        if (journal.Observe().Records == 0) RequireNoForeignMarker(state, null);   // PHASE-4.4: every mutating command checks the update.open marker (an existing journal is refused by the engine as update_journal_exists)
        var result = new UpdateApplyEngine(journal, ports.Plan()).RunAsync(ctx).GetAwaiter().GetResult();
        return Report(result, o, e);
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
        var result = new UpdateApplyEngine(journal, ports.Plan()).RollbackAsync(ctx).GetAwaiter().GetResult();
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
