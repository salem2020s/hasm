namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>One monetary position of the period-end preflight with its scope facts.</summary>
public sealed record Master2FxPosition(FxRemeasurementInput Input, FxScopeFacts Scope);

/// <summary>The preflight outcome of ONE position. <see cref="Preparation"/> is null when the position was refused (then <see cref="Codes"/> says why). Inert value: no journal, no account mapping.</summary>
public sealed record Master2FxPositionOutcome(int Index, Guid AccountId, string CurrencyCode, string ItemOrParty, string? RunKey, FxRemeasurementPreparation? Preparation, IReadOnlyList<string> Codes)
{
    public bool Accepted => Preparation is not null;
    public bool AlreadyApplied => Preparation?.AlreadyApplied == true;
    public bool HasRoundingResidual => Preparation?.ResidualClass == FxRemainderClass.RoundingResidual;
}

/// <summary>
/// The inert result list. <see cref="PostingRefusalCode"/> is <c>fx_residual_treatment_not_decided</c> (D-671) when at least one accepted position carries a typed rounding residual (it cannot be posted anywhere), otherwise null.
/// Nothing is netted: every position keeps its own outcome and the report carries no total.
/// </summary>
public sealed record Master2FxPreflightReport(DateOnly PeriodEnd, IReadOnlyList<Master2FxPositionOutcome> Positions, string? PostingRefusalCode);

/// <summary>
/// M2-FXS-03: READ-ONLY, non-posting multi-position period-end preflight over <see cref="MasterFxRemeasurementPreparation.PrepareForActorAsync"/> (the actor-authorized entry; the un-actored overload is internal and never used).
/// Each (account, currency, item-or-party) position is prepared INDEPENDENTLY at the exact period-end date: a refused, unsupported or failing position never changes another position's outcome, nothing is netted, a run key already recorded as applied is
/// reported <see cref="Master2FxPositionOutcome.AlreadyApplied"/>, the typed <c>rounding_residual</c> stays separate from gain/loss, and estimated rates, hyperinflation and every unsupported scope refuse with their stable codes (from the guard and the rate read).
/// A position of another company or another period end is refused (never silently re-dated); two positions with the same run key are both refused as duplicates (never merged or double-counted). No journal, no store write, no account mapping. Unwired.
/// </summary>
public sealed class Master2FxPeriodEndPreflight(MasterFxRemeasurementPreparation preparation)
{
    public const string WrongCompany = "fx_preflight_position_company_mismatch";
    public const string WrongPeriodEnd = "fx_preflight_position_period_end_mismatch";
    public const string DuplicatePosition = "fx_preflight_duplicate_position";
    public const string PositionFailed = "fx_preflight_position_failed";
    public const string TooManyPositions = "fx_preflight_too_many_positions";
    public const int MaxPositions = 500;

    public async Task<Master2FxPreflightReport> RunAsync(Guid actor, Guid companyId, DateOnly periodEnd, IReadOnlyList<Master2FxPosition> positions, IReadOnlySet<string> appliedRunKeys, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(positions); ArgumentNullException.ThrowIfNull(appliedRunKeys);
        if (positions.Count > MaxPositions) return new(periodEnd, [new(0, Guid.Empty, "", "", null, null, [TooManyPositions])], null);

        var keys = positions.Select(p => KeyOf(p)).ToList();
        var duplicates = keys.Where(k => k is not null).GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var outcomes = new List<Master2FxPositionOutcome>(positions.Count);
        for (var n = 0; n < positions.Count; n++)
        {
            ct.ThrowIfCancellationRequested();
            var p = positions[n]; var i = p?.Input;
            if (p is null || i is null || p.Scope is null) { outcomes.Add(new(n, Guid.Empty, "", "", null, null, [FxRemeasurementPlanner.KeyInvalid])); continue; }
            Master2FxPositionOutcome Refuse(params string[] codes) => new(n, i.AccountId, i.CurrencyCode, i.ItemOrParty, keys[n], null, codes);
            if (i.CompanyId != companyId) { outcomes.Add(Refuse(WrongCompany)); continue; }
            if (i.PeriodEnd != periodEnd) { outcomes.Add(Refuse(WrongPeriodEnd)); continue; }
            if (keys[n] is { } k && duplicates.Contains(k)) { outcomes.Add(Refuse(DuplicatePosition)); continue; }
            try
            {
                var r = await preparation.PrepareForActorAsync(actor, i, p.Scope, appliedRunKeys, ct);
                outcomes.Add(r.Accepted ? new(n, i.AccountId, i.CurrencyCode, i.ItemOrParty, keys[n], r.Preparation, []) : Refuse([.. r.Codes]));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { outcomes.Add(Refuse(PositionFailed)); }   // never an exception text; the other positions are unaffected
        }
        var residual = outcomes.Any(o => o.HasRoundingResidual);
        return new(periodEnd, outcomes, residual ? FxRoundingResidualClassifier.TreatmentNotDecided : null);
    }

    private static string? KeyOf(Master2FxPosition? p)
    {
        if (p?.Input is not { } i) return null;
        try { return FxRemeasurementPlanner.Key(i.CompanyId, i.PeriodEnd, i.CurrencyCode, i.AccountId, i.ItemOrParty).Text; }
        catch (ArgumentException) { return null; }
    }
}
