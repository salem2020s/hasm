namespace Hasm.Infrastructure.Backup.Cutover;

/// <summary>The steps of the switch, journaled before (<c>intent</c>) and after (<c>done</c>) each runs (D-145).</summary>
public enum CutoverStep
{
    Claimed = 1, CompanyBlocked = 2, LiveChainVerified = 3, SafetyBackup = 4, QuiescedChecks = 5, InertAssignmentsRevoked = 6,
    DbLiveToRetained = 10, DbCopyToLive = 11, RetainedGrantsRevoked = 12, FolderLiveToRetained = 13, FolderStagingToLive = 14,
    RuntimeGranted = 20, PostChecks = 21, EpochStarted = 22, Ready = 23,
}

public enum CutoverOutcome { Completed, Reversed, Refused }

public sealed record CutoverResult(CutoverOutcome Outcome, string? Code, IReadOnlyList<CutoverStep> Done);

/// <summary>What the engine needs from the world; implemented later against the system database and the file system. Every method may refuse by returning a code (null = ok).</summary>
public interface ICutoverOperations
{
    Task<string?> ClaimApprovalAsync(CancellationToken ct);
    Task<string?> BlockCompanyAsync(CancellationToken ct);
    Task<string?> VerifyLiveChainAsync(CancellationToken ct);
    Task<string?> SafetyBackupAsync(CancellationToken ct);
    /// <summary>Lost-tail, numbering and fiscal comparisons against the QUIESCED live database (F4).</summary>
    Task<string?> QuiescedChecksAsync(CancellationToken ct);
    Task<string?> RevokeInertAssignmentsAsync(CancellationToken ct);
    Task<string?> SwitchAsync(CutoverStep step, CancellationToken ct);
    Task<string?> GrantRuntimeAsync(CancellationToken ct);
    Task<string?> PostChecksAsync(CancellationToken ct);
    Task<string?> StartEpochAsync(CancellationToken ct);
    /// <summary>Reverses the completed switch steps in reverse order and restores the original names, folders and state Ready.</summary>
    Task ReverseSwitchAsync(IReadOnlyList<CutoverStep> doneSwitchSteps, CancellationToken ct);
    /// <summary>Sets the company back to Ready and re-allows connections (used on every refusal or reversal).</summary>
    Task UnblockAsync(CancellationToken ct);
    Task MarkReadyAsync(CancellationToken ct);
}

public interface ICutoverJournal
{
    Task RecordAsync(CutoverStep step, bool done, CancellationToken ct);
}

/// <summary>What a resume can OBSERVE (never only the journal): which names, folders and flags exist now.</summary>
public sealed record CutoverObserved(bool DbRenamesComplete, bool AnyDbRenameDone, bool FoldersSwitched, bool AllowConnectionsOff, bool GrantsApplied);

public enum ResumeDirection { Nothing, Back, Forward }

public static class CutoverResume
{
    /// <summary>
    /// Review L1 of #143: up to and including the database renames the rule is BACK; from the completed renames on it is FORWARD. A half-done rename pair (one rename done) is BACK too: the
    /// restore of the original names is possible from either state. Decided from the observed state, never from the journal alone.
    /// </summary>
    public static ResumeDirection Decide(CutoverObserved o) => o.DbRenamesComplete ? ResumeDirection.Forward : o.AnyDbRenameDone || o.AllowConnectionsOff ? ResumeDirection.Back : ResumeDirection.Nothing;
}

/// <summary>
/// The cutover orchestration (D-081, slice 7 steps 3.1 to 3.11), INERT: every entry point first requires the gate (<see cref="CutoverGate"/>), which is closed until the owner-authorised activation
/// (CUTOVER-ACT). The order is fixed; a refusal before the switch changes nothing live and unblocks the company; a failure after the renames reverses the switch from the journal and does NOT rotate
/// the epoch; the approval stays consumed whatever happens after the claim (M1).
/// </summary>
public static class CutoverEngine
{
    private static readonly CutoverStep[] SwitchSteps =
        [CutoverStep.DbLiveToRetained, CutoverStep.DbCopyToLive, CutoverStep.RetainedGrantsRevoked, CutoverStep.FolderLiveToRetained, CutoverStep.FolderStagingToLive];

    internal static async Task<CutoverResult> ExecuteAsync(ICutoverOperations ops, ICutoverJournal journal, CutoverTestSeam? seam, CancellationToken ct)
    {
        CutoverGate.Require(seam);                                          // first statement of every entry point: nothing is claimed, blocked or touched while the gate is closed
        var done = new List<CutoverStep>();
        var epochDone = false;

        async Task<CutoverResult?> Run(CutoverStep step, Func<Task<string?>> action, bool reverseSwitchOnFailure = false)
        {
            await journal.RecordAsync(step, false, ct);
            var code = await action();
            if (code is not null)
            {
                if (reverseSwitchOnFailure) await ops.ReverseSwitchAsync([.. done.Where(s => SwitchSteps.Contains(s))], ct);
                await ops.UnblockAsync(ct);
                return new(reverseSwitchOnFailure ? CutoverOutcome.Reversed : CutoverOutcome.Refused, code, done);
            }
            await journal.RecordAsync(step, true, ct);
            done.Add(step);
            if (step == CutoverStep.EpochStarted) epochDone = true;
            return null;
        }

        // 3.1: claim (approval consumed; from here the cutover FINISHES or REVERSES). Nothing to unblock if the claim itself fails.
        await journal.RecordAsync(CutoverStep.Claimed, false, ct);
        var claim = await ops.ClaimApprovalAsync(ct);
        if (claim is not null) return new(CutoverOutcome.Refused, claim, done);
        await journal.RecordAsync(CutoverStep.Claimed, true, ct); done.Add(CutoverStep.Claimed);

        try
        {
            if (await Run(CutoverStep.CompanyBlocked, () => ops.BlockCompanyAsync(ct)) is { } r1) return r1;
            if (await Run(CutoverStep.LiveChainVerified, () => ops.VerifyLiveChainAsync(ct)) is { } r2) return r2;
            if (await Run(CutoverStep.SafetyBackup, () => ops.SafetyBackupAsync(ct)) is { } r3) return r3;              // cannot be taken: stop before anything is switched
            if (await Run(CutoverStep.QuiescedChecks, () => ops.QuiescedChecksAsync(ct)) is { } r4) return r4;
            if (await Run(CutoverStep.InertAssignmentsRevoked, () => ops.RevokeInertAssignmentsAsync(ct)) is { } r5) return r5;

            foreach (var step in SwitchSteps)
                if (await Run(step, () => ops.SwitchAsync(step, ct), reverseSwitchOnFailure: true) is { } rs) return rs;
            if (await Run(CutoverStep.RuntimeGranted, () => ops.GrantRuntimeAsync(ct), reverseSwitchOnFailure: true) is { } r6) return r6;
            if (await Run(CutoverStep.PostChecks, () => ops.PostChecksAsync(ct), reverseSwitchOnFailure: true) is { } r7) return r7;
            if (await Run(CutoverStep.EpochStarted, () => ops.StartEpochAsync(ct), reverseSwitchOnFailure: true) is { } r8) return r8;

            await journal.RecordAsync(CutoverStep.Ready, false, ct);
            await ops.MarkReadyAsync(ct);
            await journal.RecordAsync(CutoverStep.Ready, true, ct); done.Add(CutoverStep.Ready);
            return new(CutoverOutcome.Completed, null, done);
        }
        catch (Exception) when (!epochDone)
        {
            // an operation or journal call THREW before the epoch rotation: best-effort reversal of the switch steps done so far and unblock (never cancelled), then the exception propagates; resume decides from
            // the observed state if even this cleanup fails. After the epoch the cutover is FORWARD-only and is left to resume.
            try
            {
                var switched = done.Where(s => SwitchSteps.Contains(s)).ToList();
                if (switched.Count > 0) await ops.ReverseSwitchAsync(switched, CancellationToken.None);
                await ops.UnblockAsync(CancellationToken.None);
            }
            catch (Exception) { /* resume handles what could not be cleaned here */ }
            throw;
        }
    }

    /// <summary>Resume (<c>restore-cutover-resume</c>): decides BACK or FORWARD from the observed state. Gate first, like every entry point.</summary>
    internal static ResumeDirection Resume(CutoverObserved observed, CutoverTestSeam? seam)
    {
        CutoverGate.Require(seam);
        return CutoverResume.Decide(observed);
    }
}
