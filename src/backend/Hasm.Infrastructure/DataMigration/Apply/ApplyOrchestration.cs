namespace Hasm.Infrastructure.DataMigration.Apply;

public enum CounterDecision { Unavailable = 0, Allowed = 1, LimitReached = 2 }

/// <summary>Port: the Trial transaction counter (D-569 / LIC-003). NO production implementation is authorized or installed, so a composed host registers none and every counted content kind is refused (no counter bypass).</summary>
/// <summary>The answer of a reservation: <see cref="Token"/> identifies THIS call's hold (null unless Allowed).</summary>
public sealed record CounterReservation(CounterDecision Decision, Guid? Token = null);

/// <summary>CONTRACT (review M-1, M-2): <see cref="ReserveAsync"/> is called only AFTER the plan-hash check and the stage-machine decision, inside the apply unit. It is IDEMPOTENT PER STAGE in COUNT (a resume or a racing second apply never counts the stage's transactions twice) but every
/// call that is Allowed gets its OWN hold token. <see cref="ReleaseAsync"/> drops ONLY the hold of that token (idempotent); the stage's counted transactions are given back only when NO hold of the stage remains and the stage was not applied, so a racing apply that lost the stage compare-and-set can never release the
/// winner's reservation. A refused or failed apply therefore never consumes Trial transactions. <c>countedTransactions</c> is the number of counted TRANSACTIONS (one entry per transaction).</summary>
public interface ITrialCounterGate
{
    Task<CounterReservation> ReserveAsync(Guid companyId, Guid stageId, int countedTransactions, CancellationToken ct = default);
    Task ReleaseAsync(Guid companyId, Guid stageId, Guid token, CancellationToken ct = default);
}

/// <summary>Port: the ONE atomic unit that writes the prepared opening plan. <paramref name="commitStage"/> is the stage compare-and-set; an implementation MUST write the plan and call it inside one database transaction and commit only when it returned
/// true (any failure, or false, rolls everything back). Needs company SQL (M5/M6/M10): NOT authorized, NOT installed; fakes only.</summary>
public interface IOpeningApplyUnit { Task<bool> ExecuteAsync(Guid companyId, Guid stageId, OpeningPlan plan, Func<CancellationToken, Task<bool>> commitStage, CancellationToken ct = default); }

/// <summary>
/// DATA-15 (T-MIG-007/008/009 seams): the apply orchestration, ENABLED ONLY BY POLICY. Order (fail closed): the opening kinds are derived from the PLAN itself, but the counted transactions of other content come from the caller-supplied <c>extraKinds</c> today (follow-up, review L-4: derive them from the plan/analysis once a counted-content plan exists, never trust the caller) and the plan content hash must be intact and bound to the stage's frozen plan hash
/// (<c>plan_changed_since_approval</c>); the stage machine then decides (default policy: <c>apply_not_authorized</c>, duty separation, fresh reconciliation and evidence digest, verified backup, rehearsed recovery, open cutover period); only when it
/// allows, every kind that counts toward the Trial limit needs <see cref="ITrialCounterGate"/> to answer Allowed INSIDE the unit (Unavailable gives <c>counter_authorization_missing</c>: no bypass, D-569/LIC-003 open; the reservation is released when the unit does not commit), and the plan is written and the stage advanced in ONE unit. A failure inside the unit leaves the stage Approved and nothing written (resume = the same call again); an applied stage is immutable and never applied twice.
/// </summary>
public sealed class MigrationApplyOrchestrator(MigrationStageService stages, IMigrationStageStore store, IOpeningApplyUnit unit, ITrialCounterGate? counter = null)
{
    public static IReadOnlyList<MigrationContentKind> KindsOf(OpeningPlan plan)
    {
        var kinds = new List<MigrationContentKind>();
        if (plan.OpenItems.Count > 0) kinds.Add(MigrationContentKind.OpeningOpenItems);
        if (plan.StockLayers.Count > 0) kinds.Add(MigrationContentKind.OpeningStock);
        return kinds;
    }

    public async Task<MigrationStageResult> ApplyAsync(Guid companyId, Guid stageId, Guid actor, long expectedRevision, OpeningPlan plan, MigrationTransitionEvidence evidence, IReadOnlyList<MigrationContentKind>? extraKinds = null, CancellationToken ct = default)
    {
        var stage = await store.GetAsync(companyId, stageId, ct);
        if (stage is null || stage.CompanyId != companyId) return MigrationStageResult.Refused("stage_not_found");
        if (stage.State is MigrationStageState.Applied or MigrationStageState.Accepted) return MigrationStageResult.Refused("opening_data_immutable");

        // the plan must be intact and bound to the stage BEFORE anything is reserved (a refused apply consumes nothing)
        if (!string.Equals(OpeningPlanBuilder.Rehash(plan), plan.ContentHash, StringComparison.Ordinal) || !string.Equals(plan.AnalysisPlanHash, stage.FrozenPlanHash, StringComparison.Ordinal))
            return MigrationStageResult.Refused("plan_changed_since_approval");
        // one entry per counted transaction (opening kinds never count): the number passed to the counter is the real transaction count
        var counted = KindsOf(plan).Concat(extraKinds ?? []).Where(MigrationTrialCounting.CountsTowardTransactionLimit).ToList();

        MigrationStageResult? failure = null;
        var result = await stages.TransitionAsync(companyId, stageId, actor, MigrationAction.Apply, expectedRevision, evidence, async (commit, c) =>
        {
            // the stage machine has allowed the apply: only now are Trial transactions reserved, inside the unit, and given back unless the unit committed
            Guid? token = null;
            if (counted.Count > 0)
            {
                var reservation = counter is null ? new CounterReservation(CounterDecision.Unavailable) : await counter.ReserveAsync(companyId, stageId, counted.Count, c);
                var decision = reservation.Decision;
                if (decision == CounterDecision.Allowed && reservation.Token is null) decision = CounterDecision.Unavailable;   // fail closed: an Allowed answer without a token cannot be released safely
                if (decision == CounterDecision.Unavailable) { failure = MigrationStageResult.Refused("counter_authorization_missing"); return false; }
                if (decision == CounterDecision.LimitReached) { failure = MigrationStageResult.Refused("trial_limit_reached"); return false; }
                token = reservation.Token;
            }
            var committed = false;
            try { committed = await unit.ExecuteAsync(companyId, stageId, plan, commit, c); return committed; }
            catch (Exception ex) when (ex is not OperationCanceledException) { failure = MigrationStageResult.Refused("apply_unit_failed"); return false; }
            finally { if (token is { } t && !committed) await counter!.ReleaseAsync(companyId, stageId, t, CancellationToken.None); }
        }, ct);
        return failure ?? result;
    }
}
