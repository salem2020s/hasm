namespace Hasm.Infrastructure.Updates;

/// <summary>
/// LB-1 (f), D-176: the FORWARD resume of an update that failed or stopped AFTER the point of no return (a failure in reopen; the roles stay NOLOGIN and the previous version is not restorable by rollback). <c>update-rollback</c> never resumes forward;
/// this command does, and only forward. It acts ONLY when the journal records that the point of no return was passed (<c>Done</c> with <c>pnr</c>); every other state is refused with a stable code and nothing is changed:
/// before the point of no return the operator uses <c>update-rollback</c>; an ambiguous stop INSIDE the point-of-no-return step (intent without done) is refused <c>point_of_no_return_ambiguous</c> (owner question OQ-LB1-1, fail closed);
/// an Applied or Committed or RolledBack journal has nothing to resume. The foreign-marker rule of the other update commands applies. COMPONENT: the dispatch and the classification are Cloud's (REQUEST-006).
/// </summary>
public static class UpdateForwardResume
{
    public const string CommandName = "update-resume";
    public const int Ok = 0, Failed = 1, Usage = 2;

    public sealed record Arguments(string StateDir, string InstallDir);

    /// <summary><c>update-resume --state-dir &lt;abs&gt; --install-dir &lt;abs&gt;</c>, nothing else; null when malformed.</summary>
    public static Arguments? Parse(string[] args)
    {
        if (args.Length != 5 || args[0] != CommandName) return null;
        string? state = null, install = null;
        for (var i = 1; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length) return null;
            switch (args[i])
            {
                case "--state-dir": if (state is not null) return null; state = args[i + 1]; break;
                case "--install-dir": if (install is not null) return null; install = args[i + 1]; break;
                default: return null;
            }
        }
        if (string.IsNullOrWhiteSpace(state) || string.IsNullOrWhiteSpace(install) || !Path.IsPathFullyQualified(state) || !Path.IsPathFullyQualified(install)) return null;
        return new(state, install);
    }

    public static bool IsValid(string[] args) => Parse(args) is not null;

    /// <summary>Runs the command. <paramref name="ports"/> null (not wired) refuses before anything is read.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error, UpdateApplyPorts? ports)
    {
        var p = Parse(args);
        if (p is null) { error.WriteLine("Usage: update-resume --state-dir <abs> --install-dir <abs>"); return Usage; }
        if (ports is null) return Refuse(error, "update_apply_not_wired");
        try
        {
            var state = Path.GetFullPath(p.StateDir); var install = Path.GetFullPath(p.InstallDir);
            UpdateWorkspace.RequireAbsolute(state); UpdateWorkspace.RequireAbsolute(install);
            var journal = new UpdateApplyJournal(state, createDirectory: false);
            using var held = journal.AcquireLock();                    // refuses (update_in_progress) while another process works on this update
            var first = journal.Read().Records.FirstOrDefault() ?? throw new UpdateApplyException("update_journal_empty");
            var id = first.Detail.Split(';')[0].Replace("id=", "", StringComparison.Ordinal);
            if (!UpdateWorkspace.IsSafeId(id)) throw new UpdateJournalException("journal_corrupt");
            var marker = Path.Combine(state, UpdateFileSteps.MarkerName);
            if (File.Exists(marker) && File.ReadAllText(marker).Trim() != id) throw new UpdateApplyException("update_in_progress");
            var refusal = Decide(journal.Observe());
            if (refusal is not null) return Refuse(error, refusal);
            var ctx = new UpdateRunContext(id, state, install, "", new UpdateTrust(1, []), null, "", UpdateActivePointer.Read(install));
            UpdateRunResult result;
            try
            {
                if (ports.WindowLocks is not null) ports.WindowLocks.EnsureHeldForAsync(journal.Observe(), CancellationToken.None).GetAwaiter().GetResult();     // M-3: the window locks are held again before anything runs
                result = new UpdateApplyEngine(journal, ports.Plan()).ResumeAsync(ctx).GetAwaiter().GetResult();
            }
            finally { if (ports.WindowLocks is not null) { try { ports.WindowLocks.ReleaseAllAsync().GetAwaiter().GetResult(); } catch (UpdateApplyException) { /* the process ends; the locks die with their connections */ } } }
            switch (result)
            {
                case UpdateRunResult.Applied: output.WriteLine("The update was resumed forward and completed. Run the health checks, then commit."); return Ok;
                case UpdateRunResult.ForwardFailed: error.WriteLine("The forward resume failed again; the installation stays closed. See update-status."); return Failed;
                case UpdateRunResult.Stopped: error.WriteLine("The update journal could not be written; stopped without further changes."); return Failed;
                default: return Refuse(error, "resume_forward_not_offered");     // the engine chose another direction: never report success
            }
        }
        catch (UpdateJournalException ex) { return Refuse(error, ex.Code); }
        catch (UpdateApplyException ex) { return Refuse(error, ex.Code); }
        catch (UpdatePackageException ex) { return Refuse(error, ex.Code); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Refuse(error, "file_unreadable"); }
        catch (Exception) { return Refuse(error, "update_failed"); }
    }

    /// <summary>The refusal code for a journal state that must not be resumed forward; null when a forward resume is offered.</summary>
    public static string? Decide(UpdateJournalState s)
    {
        switch (s.Outcome)
        {
            case UpdateOutcome.None: return "update_journal_empty";
            case UpdateOutcome.Applied or UpdateOutcome.Committed: return "update_already_applied";
            case UpdateOutcome.RolledBack: return "update_rolled_back";
            case UpdateOutcome.RollingBack or UpdateOutcome.RollbackFailed: return "resume_forward_not_offered";      // a rollback began: it is finished by update-rollback
        }
        if (s.PastPointOfNoReturn) return null;
        // intent of the point-of-no-return step without its done: the effect (UpdateApplied audit) may exist, the engine cannot tell; the operator decides (D-176)
        return s.InFlight is not null && s.InFlight == PointOfNoReturnStepName ? "point_of_no_return_ambiguous" : "resume_forward_not_offered";
    }

    /// <summary>Name of the point-of-no-return step of <see cref="UpdateFileSteps.PointOfNoReturn"/>.</summary>
    internal static string PointOfNoReturnStepName => UpdateFileSteps.PointOfNoReturn(null).Name;

    private static int Refuse(TextWriter error, string code) { error.WriteLine($"Refused: {code}."); return Failed; }
}
