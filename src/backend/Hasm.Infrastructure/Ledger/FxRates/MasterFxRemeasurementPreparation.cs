namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>One monetary position to remeasure. <see cref="CarryingBase"/> is the EXPLICIT current base carrying (original plus every earlier remeasurement, supplied by the caller from the ledger; never derived here).</summary>
public sealed record FxRemeasurementInput(Guid CompanyId, string BaseCurrency, DateOnly PeriodEnd, string CurrencyCode, Guid AccountId, string ItemOrParty, FxItemSide Side, decimal ForeignOutstanding, decimal CarryingBase, int BaseMinorUnits);

public sealed record FxRemeasurementPreparation(FxRemeasurementDelta Delta, FxRemainderClass ResidualClass, decimal RoundingResidual, FxClosingRateRead Rate, bool AlreadyApplied);

public sealed record FxRemeasurementPreparationResult(FxRemeasurementPreparation? Preparation, IReadOnlyList<string> Codes)
{
    public bool Accepted => Preparation is not null;
    public static FxRemeasurementPreparationResult Refuse(params string[] codes) => new(null, codes);
}

/// <summary>
/// M-FX-06 (D-N4-2, D-N4-3): READ-ONLY, non-posting period-end remeasurement preparation. The closing rate is obtained ONLY through <see cref="MasterFxClosingRateReadService"/> (exact period-end date, confirmed, evidenced; a missing, estimated-unregistered or
/// unconfirmed rate refuses; nothing is manufactured). The delta is target (foreign x closing rate) minus the explicitly supplied carrying (B2 <see cref="FxRemeasurementPlanner"/>), so a re-run over a carrying that already includes the earlier remeasurement is a zero
/// delta, and a run key already recorded as applied is reported <c>AlreadyApplied</c> (idempotent). Year-end foreign positions, unsupported scopes and unclassified accounts refuse; there is no carry-forward. A remainder with NO foreign balance left is typed a
/// <c>RoundingResidual</c> and is never emitted as gain or loss (its posting stays refused, <c>fx_residual_treatment_not_decided</c>). INERT, unregistered; no store write, no journal.
/// </summary>
public sealed class MasterFxRemeasurementPreparation(MasterFxClosingRateReadService rates)
{
    /// <summary>
    /// The PUBLIC entry point (review N3): the actor must pass the independent <see cref="IFxClosingRateReadAuthority"/> configured on the closing-rate read service (none configured = not authorized) before any rate is read.
    /// Cloud wiring supplies the authority adapter (dependency request n6/REQUEST-sales-pg-seal-test.md, N-8).
    /// </summary>
    public Task<FxRemeasurementPreparationResult> PrepareForActorAsync(Guid actor, FxRemeasurementInput i, FxScopeFacts scope, IReadOnlySet<string> appliedRunKeys, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(i); ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(appliedRunKeys);
        return PrepareCoreAsync(i, scope, appliedRunKeys, () => rates.ResolveForActorAsync(actor, i.CompanyId, i.BaseCurrency, i.CurrencyCode, i.PeriodEnd, ct), ct);
    }

    /// <summary>INTERNAL, un-actored: composed only inside the module and by tests, after the caller's own authorization boundary. It is not part of the public surface, so the actor-authorized closing-rate boundary cannot be bypassed from outside.</summary>
    internal Task<FxRemeasurementPreparationResult> PrepareAsync(FxRemeasurementInput i, FxScopeFacts scope, IReadOnlySet<string> appliedRunKeys, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(i); ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(appliedRunKeys);
        return PrepareCoreAsync(i, scope, appliedRunKeys, () => rates.ResolveAsync(i.CompanyId, i.BaseCurrency, i.CurrencyCode, i.PeriodEnd, ct), ct);
    }

    private static async Task<FxRemeasurementPreparationResult> PrepareCoreAsync(FxRemeasurementInput i, FxScopeFacts scope, IReadOnlySet<string> appliedRunKeys, Func<Task<FxClosingRateReadResult>> resolve, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(i); ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(appliedRunKeys);
        var verdict = FxUnsupportedScopeGuard.Evaluate(scope);
        if (!verdict.Supported) return new(null, verdict.Codes);
        FxRemeasurementRunKey key;
        try { key = FxRemeasurementPlanner.Key(i.CompanyId, i.PeriodEnd, i.CurrencyCode, i.AccountId, i.ItemOrParty); }
        catch (ArgumentException) { return FxRemeasurementPreparationResult.Refuse(FxRemeasurementPlanner.KeyInvalid); }
        if (i.ForeignOutstanding < 0m || i.CarryingBase < 0m) return FxRemeasurementPreparationResult.Refuse(MasterFxSettlementPreparationCalculator.InputInvalid);

        var read = await resolve();
        if (!read.Resolved || read.Read is null) return FxRemeasurementPreparationResult.Refuse(read.Code ?? FxClosingRateResolver.Missing);

        var rate = read.Read.Resolved.Rate;
        FxRemeasurementDelta delta;
        try { delta = FxRemeasurementPlanner.Plan(key, i.Side, i.ForeignOutstanding, i.CarryingBase, rate, i.BaseMinorUnits); }
        catch (ArgumentOutOfRangeException) { return FxRemeasurementPreparationResult.Refuse(MasterFxSettlementPreparationCalculator.InputInvalid); }

        if (i.ForeignOutstanding == 0m && i.CarryingBase != 0m)
        {
            var residual = -i.CarryingBase;   // base remainder to clear; typed, never a gain or loss
            return new(new(delta with { Gain = 0m }, FxRemainderClass.RoundingResidual, residual, read.Read, appliedRunKeys.Contains(key.Text)), []);
        }
        return new(new(delta, delta.IsZero ? FxRemainderClass.None : FxRemainderClass.ExchangeDifference, 0m, read.Read, appliedRunKeys.Contains(key.Text)), []);
    }
}
