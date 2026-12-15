using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>
/// INPUT-ONLY legacy kind (PHASE-3.18 slice c), kept solely so the existing input contract and its tests (Lw19/ClosingRateConfirmationTests.cs, outside the admitted paths) compile unchanged.
/// D-666 adoption: the stored record <see cref="SourcedRate"/> and every rule in this folder use <see cref="FxRateKind"/> (the single enum, numbering 1 spot / 2 closing / 3 estimated, the 0081 kind table codes); <see cref="FxRateKindMap"/> converts.
/// Removing this enum needs that test migrated (REQUEST in docs/evidence/lb-next/n4/REQUEST-cloud.md).
/// </summary>
public enum RateKind { Spot = 1, Closing = 2, Estimated = 3 }

/// <summary>The one-to-one map between the input kind and <see cref="FxRateKind"/> (numbers 1/2/3 unchanged); an undefined value stays undefined (never defaulted).</summary>
public static class FxRateKindMap
{
    public static FxRateKind ToFx(this RateKind k) => (FxRateKind)(int)k;
    public static RateKind ToInput(this FxRateKind k) => (RateKind)(int)k;
}

/// <summary>Mirrors the 0082 candidate status codes: 1 proposed, 2 confirmed, 3 superseded, 4 rejected. Superseding and rejecting are NOT implemented (0082 names no permission code for them): fail-closed gap, see FX-CLOSING-RATE-RECONCILIATION-2026-12-15.md.</summary>
public enum RateRecordStatus { Proposed = 1, Confirmed = 2, Superseded = 3, Rejected = 4 }

/// <summary>A rate record with its source id/reference and evidence, scoped to one company. Closing rates are immutable once confirmed.</summary>
public sealed record SourcedRate(
    Guid Id, Guid CompanyId, string CurrencyCode, FxRateKind Kind, decimal Rate, DateOnly AsOf,
    Guid? SourceId, string? SourceReference, string EvidenceReference, string? EstimateNote,
    Guid EnteredBy, DateTimeOffset EnteredAtUtc,
    RateRecordStatus Status, Guid? ConfirmedBy, DateTimeOffset? ConfirmedAtUtc);

public sealed record SourcedRateInput(string? CurrencyCode, RateKind Kind, decimal? Rate, DateOnly? AsOf, Guid? SourceId, string? SourceReference, string? EvidenceReference, string? EstimateNote);

public sealed record RateWorkflowResult(bool Ok, string? Code, SourcedRate? Rate)
{
    public static RateWorkflowResult Success(SourcedRate r) => new(true, null, r);
    public static RateWorkflowResult Fail(string code) => new(false, code, null);
}

/// <summary>
/// Persistence port. Every operation is company scoped (a row of another company is never visible: it answers "not found").
/// <see cref="TryConfirmAsync"/> is ONE atomic compare-and-set on the status (Proposed to Confirmed) that ALSO enforces the uniqueness
/// of one confirmed rate per (company, currency, kind, as-of); the production adapter needs the Class B company migration (see
/// the 0082 candidate, docs/strategy/mig/final/company/0082_company_fx_rate_sources.sql.candidate: a unique partial index on confirmed rows per currency, kind and effective date plus a conditional UPDATE); only the in-memory adapter exists.
/// </summary>
public interface ISourcedRateStore
{
    Task AddAsync(SourcedRate rate, CancellationToken ct);
    Task<SourcedRate?> GetAsync(Guid companyId, Guid id, CancellationToken ct);

    /// <summary>
    /// Atomically confirms a Proposed row. Outcomes: success with the confirmed row; <c>rate_not_found</c> (also for another company);
    /// <c>rate_already_confirmed</c>; <c>closing_rate_already_confirmed</c> (another confirmed rate of the same kind exists for the same company, currency and as-of).
    /// </summary>
    Task<RateWorkflowResult> TryConfirmAsync(Guid companyId, Guid id, Guid confirmer, DateTimeOffset atUtc, CancellationToken ct);
}

/// <summary>Test-only in-memory adapter: a single lock makes confirm atomic. Not for production composition.</summary>
public sealed class InMemorySourcedRateStore : ISourcedRateStore
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, SourcedRate> _rows = [];

    public Task AddAsync(SourcedRate rate, CancellationToken ct) { lock (_gate) _rows[rate.Id] = rate; return Task.CompletedTask; }

    public Task<SourcedRate?> GetAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        lock (_gate) return Task.FromResult(_rows.TryGetValue(id, out var r) && r.CompanyId == companyId ? r : null);
    }

    public Task<RateWorkflowResult> TryConfirmAsync(Guid companyId, Guid id, Guid confirmer, DateTimeOffset atUtc, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_rows.TryGetValue(id, out var row) || row.CompanyId != companyId) return Task.FromResult(RateWorkflowResult.Fail("rate_not_found"));
            if (row.Status == RateRecordStatus.Confirmed) return Task.FromResult(RateWorkflowResult.Fail("rate_already_confirmed"));
            if (_rows.Values.Any(o => o.Id != id && o.CompanyId == companyId && o.Kind == row.Kind && o.Status == RateRecordStatus.Confirmed
                    && o.CurrencyCode == row.CurrencyCode && o.AsOf == row.AsOf))
                return Task.FromResult(RateWorkflowResult.Fail("closing_rate_already_confirmed"));
            var confirmed = row with { Status = RateRecordStatus.Confirmed, ConfirmedBy = confirmer, ConfirmedAtUtc = atUtc };
            _rows[id] = confirmed;
            return Task.FromResult(RateWorkflowResult.Success(confirmed));
        }
    }
}

/// <summary>
/// Records a closing/spot/estimated rate with a mandatory documented source (id of a 0082 rate source) and evidence reference and has it confirmed by an independent user (never the enterer).
/// Boundary codes (inert, not enforced): entering = <c>company.exchangerates.create</c>, confirming a closing rate = <c>company.exchangerates.closing.approve</c>.
/// Rules aligned to the 0082 candidate (observed rate: source and evidence, no estimate note; estimated rate: note and evidence; only a confirmed closing rate is usable; spot confirmation needs the posting-rate link of 0008, not modelled, so it is refused fail closed; one confirmed rate per currency, kind and as-of; superseding and rejecting are a documented gap). Rules (intake review M-2): the currency must differ from the company's base currency; the as-of may not be in the future; an Estimated rate (21.19A) needs a 57A note
/// and can NOT be confirmed and is never usable for closing until the owner decides Q-FX-006 (fail closed); one confirmed rate per (company, currency, kind, as-of);
/// confirm is an atomic compare-and-set in the store and is company scoped. Confirmed rows are immutable. Stable codes.
/// </summary>
public sealed class ClosingRateConfirmationService(ISourcedRateStore store, TimeProvider clock)
{
    public const int MaxReference = 200, MaxEvidence = 200, MaxNote = 2000;

    public async Task<RateWorkflowResult> ProposeAsync(Guid companyId, string baseCurrency, SourcedRateInput? input, Guid actor, CancellationToken ct)
    {
        if (input is null) return RateWorkflowResult.Fail("body_required");
        if (!Enum.IsDefined(input.Kind)) return RateWorkflowResult.Fail("rate_kind_invalid");
        var cur = input.CurrencyCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(cur) || cur.Length != 3 || !cur.All(c => c is >= 'A' and <= 'Z')) return RateWorkflowResult.Fail("currency_invalid");
        if (string.Equals(cur, baseCurrency?.Trim(), StringComparison.OrdinalIgnoreCase)) return RateWorkflowResult.Fail("currency_is_base");
        var check = ExchangeRateValidator.Check(input.Rate);
        if (check != ExchangeRateCheck.Ok) return RateWorkflowResult.Fail(ExchangeRateValidator.InvalidCode);
        if (input.AsOf is null) return RateWorkflowResult.Fail("as_of_required");
        var now = clock.GetUtcNow();
        if (input.AsOf.Value > DateOnly.FromDateTime(now.UtcDateTime)) return RateWorkflowResult.Fail("as_of_in_future");
        var reference = input.SourceReference?.Trim();
        if (reference is { Length: > MaxReference }) return RateWorkflowResult.Fail("source_reference_too_long");
        var evidence = input.EvidenceReference?.Trim();
        if (string.IsNullOrEmpty(evidence)) return RateWorkflowResult.Fail("evidence_required");
        if (evidence.Length > MaxEvidence) return RateWorkflowResult.Fail("evidence_too_long");
        var note = input.EstimateNote?.Trim();
        if (note is { Length: > MaxNote }) return RateWorkflowResult.Fail("estimate_note_too_long");
        if (input.Kind.ToFx() == FxRateKind.Estimated)
        {
            if (string.IsNullOrEmpty(note)) return RateWorkflowResult.Fail("estimate_note_required");
        }
        else
        {
            if (input.SourceId is null || input.SourceId == Guid.Empty) return RateWorkflowResult.Fail("source_required");
            if (!string.IsNullOrEmpty(note)) return RateWorkflowResult.Fail("estimate_note_not_allowed");
            note = null;
        }

        var row = new SourcedRate(Guid.NewGuid(), companyId, cur, input.Kind.ToFx(), ExchangeRateValidator.Normalize(input.Rate!.Value), input.AsOf.Value,
            input.SourceId, string.IsNullOrEmpty(reference) ? null : reference, evidence, note, actor, now, RateRecordStatus.Proposed, null, null);
        await store.AddAsync(row, ct);
        return RateWorkflowResult.Success(row);
    }

    public async Task<RateWorkflowResult> ConfirmAsync(Guid companyId, Guid rateId, Guid confirmer, CancellationToken ct)
    {
        var row = await store.GetAsync(companyId, rateId, ct);
        if (row is null) return RateWorkflowResult.Fail("rate_not_found");
        if (row.Status == RateRecordStatus.Confirmed) return RateWorkflowResult.Fail("rate_already_confirmed");
        if (row.EnteredBy == confirmer) return RateWorkflowResult.Fail("independent_confirmation_required");
        if (row.Kind == FxRateKind.Estimated) return RateWorkflowResult.Fail("estimated_rate_not_confirmable");
        if (row.Kind == FxRateKind.Spot) return RateWorkflowResult.Fail("spot_rate_confirmation_not_supported");
        if (row.Kind != FxRateKind.Closing) return RateWorkflowResult.Fail("rate_kind_not_confirmable"); // only Closing is confirmable; an undefined kind never reaches here (refused at proposal)
        return await store.TryConfirmAsync(companyId, rateId, confirmer, clock.GetUtcNow(), ct);
    }

    /// <summary>The only rate usable for closing revaluation: confirmed and of kind closing. Spot and estimated are refused (never substituted).</summary>
    public async Task<RateWorkflowResult> RequireUsableForClosingAsync(Guid companyId, Guid rateId, CancellationToken ct)
    {
        var row = await store.GetAsync(companyId, rateId, ct);
        if (row is null) return RateWorkflowResult.Fail("rate_not_found");
        if (row.Status != RateRecordStatus.Confirmed) return RateWorkflowResult.Fail("rate_not_confirmed");
        if (row.Kind != FxRateKind.Closing) return RateWorkflowResult.Fail("rate_kind_not_closing");
        return RateWorkflowResult.Success(row);
    }
}
