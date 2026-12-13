namespace Hasm.Infrastructure.Updates;

/// <summary>What every step may use. Plain data and directories only: no network, no credentials. <see cref="Staging"/> is set by the stage step.</summary>
public sealed class UpdateRunContext(string updateId, string stateDirectory, string installDirectory, string packagePath, UpdateTrust installedTrust, UpdateEnvironment? environment, string platform, string? previousVersion)
{
    public string UpdateId { get; } = updateId;
    public string StateDirectory { get; } = stateDirectory;
    public string InstallDirectory { get; } = installDirectory;
    public string PackagePath { get; } = packagePath;
    public UpdateTrust InstalledTrust { get; } = installedTrust;
    public UpdateEnvironment? Environment { get; } = environment;
    public string Platform { get; } = platform;
    public string? PreviousVersion { get; } = previousVersion;
    public UpdateStagingResult? Staging { get; set; }
    /// <summary>Set by the engine: the steps of the database phase read the intents of EARLIER steps (the role snapshot) from the journal, so a resumed process needs no memory.</summary>
    public UpdateApplyJournal? Journal { get; set; }
    public string StagingRoot => Path.Combine(StateDirectory, "staging");
}

/// <summary>
/// One ordered step of the apply procedure. <see cref="Intent"/> records, BEFORE the step acts, the facts needed to undo it (a previous pointer value, whether a folder pre-existed); <see cref="CompensateAsync"/> undoes it and must be
/// IDEMPOTENT and safe when <see cref="ExecuteAsync"/> never ran or stopped half way (the process can die anywhere). The database steps of D-175 (quiesce, backup, copies, migrate, health, reopen) are supplied by the installer phase
/// through this interface (abstraction only here: no database access in this file).
/// </summary>
public interface IUpdateStep
{
    string Name { get; }
    /// <summary>True for the step after which a failure no longer rolls back automatically (D-176: <c>UpdateApplied</c>; forward only, the operator decides).</summary>
    bool IsPointOfNoReturn { get; }
    string Intent(UpdateRunContext context);
    Task ExecuteAsync(UpdateRunContext context, CancellationToken ct);
    Task CompensateAsync(UpdateRunContext context, string intent, CancellationToken ct);
}

/// <summary>Delegate-built step, for the ports the installer phase wires (quiesce, pre-update backup, copies, migration, health check).</summary>
public sealed class UpdateDelegateStep(string name, Func<UpdateRunContext, string> intent, Func<UpdateRunContext, CancellationToken, Task> execute, Func<UpdateRunContext, string, CancellationToken, Task> compensate, bool pointOfNoReturn = false) : IUpdateStep
{
    public string Name { get; } = name;
    public bool IsPointOfNoReturn { get; } = pointOfNoReturn;
    public string Intent(UpdateRunContext c) => intent(c);
    public Task ExecuteAsync(UpdateRunContext c, CancellationToken ct) => execute(c, ct);
    public Task CompensateAsync(UpdateRunContext c, string i, CancellationToken ct) => compensate(c, i, ct);
}

/// <summary>Pre-update backup hook (4.3 interface seen from here as an abstraction; D-174): returns the run id recorded in the journal. A failure refuses the update before anything changed.</summary>
public interface IUpdatePreUpdateBackup { Task<string> RunAsync(CancellationToken ct); }

/// <summary>Post-update health check hook (D-175 step 8): false (or an exception) fails the update, which rolls back while it is before the point of no return.</summary>
public interface IUpdateHealthCheck { Task<bool> CheckAsync(UpdateRunContext context, CancellationToken ct); }

public enum UpdateRunResult { Applied, RolledBack, RollbackFailed, ForwardFailed, Stopped }

/// <summary>
/// The apply and rollback engine (Phase 4.4, D-175/D-176): ordered steps with a durable journal (<c>intent</c> then <c>done</c>, fsync'd), automatic rollback of every started step in reverse order on a failure BEFORE the point of no return,
/// forward resume after it, and resume of an interrupted run or rollback from the journal (a rollback is itself journaled step by step, so a rollback can be interrupted and resumed any number of times).
/// A journal failure STOPS the engine at once (<see cref="UpdateRunResult.Stopped"/>): it never acts without having recorded. Inert: nothing instantiates this until the installer phase wires it.
/// </summary>
public sealed class UpdateApplyEngine(UpdateApplyJournal journal, IReadOnlyList<IUpdateStep> steps)
{
    public UpdateApplyJournal Journal { get; } = journal;

    private IUpdateStep Find(string name) => steps.FirstOrDefault(s => s.Name == name) ?? throw new UpdateApplyException("journal_step_unknown");

    private void Validate()
    {
        if (steps.Count == 0 || steps.Select(s => s.Name).Distinct().Count() != steps.Count || steps.Any(s => string.IsNullOrWhiteSpace(s.Name) || s.Name.Contains('\n'))) throw new UpdateApplyException("steps_invalid");
        if (steps.Count(s => s.IsPointOfNoReturn) > 1) throw new UpdateApplyException("steps_invalid");
    }

    public async Task<UpdateRunResult> RunAsync(UpdateRunContext ctx, CancellationToken ct = default)
    {
        Validate();
        ctx.Journal = Journal;
        using var held = Journal.AcquireLock();       // single writer for the whole run; the empty-journal check below is made INSIDE the lock (no TOCTOU)
        try
        {
            if (Journal.Observe().Records != 0) throw new UpdateApplyException("update_journal_exists");   // a finished or interrupted update is resumed or archived by the operator, never overwritten
            Journal.Append("begin", UpdateJournalPhase.Begin, $"id={ctx.UpdateId};from={ctx.PreviousVersion ?? "-"}");
            return await ForwardAsync(ctx, 0, ct);
        }
        catch (UpdateJournalException) { return UpdateRunResult.Stopped; }
    }

    /// <summary>Continues from the journal after a stop or a crash: BACK before the point of no return (the in-flight step and every started step are compensated), FORWARD after it, and an interrupted rollback continues.</summary>
    public async Task<UpdateRunResult> ResumeAsync(UpdateRunContext ctx, CancellationToken ct = default)
    {
        Validate();
        ctx.Journal = Journal;
        using var held = Journal.AcquireLock();
        try
        {
            var s = Journal.Observe();
            switch (s.Outcome)
            {
                case UpdateOutcome.None: throw new UpdateApplyException("update_journal_empty");
                case UpdateOutcome.Applied or UpdateOutcome.Committed: return UpdateRunResult.Applied;
                case UpdateOutcome.RolledBack: return UpdateRunResult.RolledBack;
                case UpdateOutcome.RollingBack or UpdateOutcome.RollbackFailed: return await RollbackAsync(ctx, ct);
            }
            if (s.PastPointOfNoReturn)
            {
                var next = steps.ToList().FindIndex(x => !s.DoneSteps.Contains(x.Name));
                return await ForwardAsync(ctx, next < 0 ? steps.Count : next, ct, resumeInFlight: s.InFlight);
            }
            return await RollbackAsync(ctx, ct);
        }
        catch (UpdateJournalException) { return UpdateRunResult.Stopped; }
    }

    private async Task<UpdateRunResult> ForwardAsync(UpdateRunContext ctx, int from, CancellationToken ct, string? resumeInFlight = null)
    {
        var pastPnr = from > 0 && steps.Take(from).Any(x => x.IsPointOfNoReturn);
        for (var i = from; i < steps.Count; i++)
        {
            var step = steps[i];
            string intent;
            if (resumeInFlight == step.Name) intent = Journal.Observe().IntentDetails[step.Name];   // an interrupted forward step is re-run (idempotent) under its recorded intent
            else
            {
                try { intent = step.Intent(ctx); }
                catch (Exception ex) when (ex is not UpdateJournalException) { return await FailAsync(ctx, step.Name, CodeOf(ex), pastPnr, ct); }
                Journal.Append(step.Name, UpdateJournalPhase.Intent, intent);
            }
            try { await step.ExecuteAsync(ctx, ct); }
            catch (Exception ex) when (ex is not UpdateJournalException) { return await FailAsync(ctx, step.Name, CodeOf(ex), pastPnr, ct); }
            Journal.Append(step.Name, UpdateJournalPhase.Done, step.IsPointOfNoReturn ? "pnr" : "");
            if (step.IsPointOfNoReturn) pastPnr = true;
        }
        Journal.Append("applied", UpdateJournalPhase.Applied);
        return UpdateRunResult.Applied;
    }

    private static string CodeOf(Exception ex) => ex switch
    {
        UpdateApplyException a => a.Code, UpdatePackageException p => p.Code, OperationCanceledException => "cancelled", _ => "step_failed",
    };

    private async Task<UpdateRunResult> FailAsync(UpdateRunContext ctx, string step, string code, bool pastPnr, CancellationToken ct)
    {
        Journal.Append(step, UpdateJournalPhase.Failed, code);
        // after the point of no return the update is NOT rolled back automatically (business may have been written): it stays for the operator
        if (pastPnr) return UpdateRunResult.ForwardFailed;
        return await RollbackAsync(ctx, ct);
    }

    /// <summary>Compensates every step that has an intent (the failed or in-flight one included, because it may be half done) in reverse order of the step list, skipping the steps whose compensation is already journaled.</summary>
    public async Task<UpdateRunResult> RollbackAsync(UpdateRunContext ctx, CancellationToken ct = default)
    {
        ctx.Journal = Journal;
        using var held = Journal.AcquireLock();
        try
        {
            var s = Journal.Observe();
            if (s.Outcome is UpdateOutcome.Applied or UpdateOutcome.Committed || s.PastPointOfNoReturn) throw new UpdateApplyException("rollback_not_offered");    // D-176: after UpdateApplied only the restore procedures
            if (s.Outcome == UpdateOutcome.RolledBack) return UpdateRunResult.RolledBack;
            // M-A (D-176, fail closed): the point-of-no-return step is journaled Done only AFTER its effect (the UpdateApplied audit write). A stop inside it (intent, no done, no recorded failure, no rollback started) is AMBIGUOUS:
            // the effect may already exist, so no automatic compensation is offered; the operator decides (restore procedures). A step that REPORTED a failure (a Failed record) is a known failure and still rolls back.
            var pnr = steps.FirstOrDefault(x => x.IsPointOfNoReturn);
            if (pnr is not null && s.Outcome == UpdateOutcome.InProgress && s.InFlight == pnr.Name) throw new UpdateApplyException("point_of_no_return_ambiguous");
            var todo = s.IntentSteps.Select(Find).OrderByDescending(x => steps.ToList().IndexOf(x)).Where(x => !s.RolledBackSteps.Contains(x.Name)).ToList();
            foreach (var step in todo)
            {
                Journal.Append(step.Name, UpdateJournalPhase.RollbackIntent);
                try { await step.CompensateAsync(ctx, s.IntentDetails[step.Name], CancellationToken.None); }   // a rollback is never cancelled half way
                catch (Exception ex) when (ex is not UpdateJournalException)
                {
                    Journal.Append(step.Name, UpdateJournalPhase.RollbackFailed, CodeOf(ex));
                    return UpdateRunResult.RollbackFailed;
                }
                Journal.Append(step.Name, UpdateJournalPhase.RollbackDone);
            }
            Journal.Append("rolled_back", UpdateJournalPhase.RolledBack);
            return UpdateRunResult.RolledBack;
        }
        catch (UpdateJournalException) { return UpdateRunResult.Stopped; }
    }

    /// <summary>The operator's commit (D-176): only in state Applied. It writes the commit record; installing the package's trust list is the caller's hook BEFORE this call and is never done by verification or rollback.</summary>
    public void Commit()
    {
        using var held = Journal.AcquireLock();
        var s = Journal.Observe();
        if (s.Outcome != UpdateOutcome.Applied) throw new UpdateApplyException("update_not_applied");
        Journal.Append("committed", UpdateJournalPhase.Committed);
    }
}
