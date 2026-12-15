using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>Rate kind (PHASE-3.18 slice c). Inert: nothing selects or invents a rate automatically.</summary>
public enum RateKind { Spot, Closing, Estimated }

public enum RateRecordStatus { Proposed, Confirmed }

/// <summary>A rate record with its source label/reference, scoped to one company. Closing rates are immutable once confirmed.</summary>
public sealed record SourcedRate(
    Guid Id, Guid CompanyId, string CurrencyCode, RateKind Kind, decimal Rate, DateOnly AsOf,
    string SourceLabel, string? SourceReference, string? EstimateNote,
    Guid EnteredBy, DateTimeOffset EnteredAtUtc,
    RateRecordStatus Status, Guid? ConfirmedBy, DateTimeOffset? ConfirmedAtUtc);

public sealed record SourcedRateInput(string? CurrencyCode, RateKind Kind, decimal? Rate, DateOnly? AsOf, string? SourceLabel, string? SourceReference, string? EstimateNote);

public sealed record RateWorkflowResult(bool Ok, string? Code, SourcedRate? Rate)
{
    public static RateWorkflowResult Success(SourcedRate r) => new(true, null, r);
    public static RateWorkflowResult Fail(string code) => new(false, code, null);
}

/// <summary>
/// Persistence port. Every operation is company scoped (a row of another company is never visible: it answers "not found").
/// <see cref="TryConfirmAsync"/> is ONE atomic compare-and-set on the status (Proposed to Confirmed) that ALSO enforces the uniqueness
/// of one confirmed closing rate per (company, currency, as-of); the production adapter needs the Class B company migration (see
/// MIGRATION-REQUEST-1: a unique partial index on confirmed closing rows plus a conditional UPDATE); only the in-memory adapter exists.
/// </summary>
public interface ISourcedRateStore
{
    Task AddAsync(SourcedRate rate, CancellationToken ct);
    Task<SourcedRate?> GetAsync(Guid companyId, Guid id, CancellationToken ct);

    /// <summary>
    /// Atomically confirms a Proposed row. Outcomes: success with the confirmed row; <c>rate_not_found</c> (also for another company);
    /// <c>rate_already_confirmed</c>; <c>closing_rate_already_confirmed</c> (another confirmed closing rate exists for the same company, currency and as-of).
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
            if (row.Kind == RateKind.Closing && _rows.Values.Any(o => o.Id != id && o.CompanyId == companyId && o.Kind == RateKind.Closing && o.Status == RateRecordStatus.Confirmed
                    && o.CurrencyCode == row.CurrencyCode && o.AsOf == row.AsOf))
                return Task.FromResult(RateWorkflowResult.Fail("closing_rate_already_confirmed"));
            var confirmed = row with { Status = RateRecordStatus.Confirmed, ConfirmedBy = confirmer, ConfirmedAtUtc = atUtc };
            _rows[id] = confirmed;
            return Task.FromResult(RateWorkflowResult.Success(confirmed));
        }
    }
}

/// <summary>
/// Records a closing/spot/estimated rate with a mandatory source label and has it confirmed by an independent user (never the enterer).
/// Boundary codes (inert, not enforced): entering = <c>company.exchangerates.create</c>, confirming a closing rate = <c>company.exchangerates.closing.approve</c>.
/// Rules (intake review M-2): the currency must differ from the company's base currency; the as-of may not be in the future; an Estimated rate (21.19A) needs a 57A note
/// and can NOT be confirmed and is never usable for closing until the owner decides Q-FX-006 (fail closed); one confirmed closing rate per (company, currency, as-of);
/// confirm is an atomic compare-and-set in the store and is company scoped. Confirmed rows are immutable. Stable codes.
/// </summary>
public sealed class ClosingRateConfirmationService(ISourcedRateStore store, TimeProvider clock)
{
    public const int MaxSourceLabel = 100, MaxReference = 200, MaxNote = 500;

    public async Task<RateWorkflowResult> ProposeAsync(Guid companyId, string baseCurrency, SourcedRateInput? input, Guid actor, CancellationToken ct)
    {
        if (input is null) return RateWorkflowResult.Fail("body_required");
        var cur = input.CurrencyCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(cur) || cur.Length != 3 || !cur.All(c => c is >= 'A' and <= 'Z')) return RateWorkflowResult.Fail("currency_invalid");
        if (string.Equals(cur, baseCurrency?.Trim(), StringComparison.OrdinalIgnoreCase)) return RateWorkflowResult.Fail("currency_is_base");
        var check = ExchangeRateValidator.Check(input.Rate);
        if (check != ExchangeRateCheck.Ok) return RateWorkflowResult.Fail(ExchangeRateValidator.InvalidCode);
        if (input.AsOf is null) return RateWorkflowResult.Fail("as_of_required");
        var now = clock.GetUtcNow();
        if (input.AsOf.Value > DateOnly.FromDateTime(now.UtcDateTime)) return RateWorkflowResult.Fail("as_of_in_future");
        var label = input.SourceLabel?.Trim();
        if (string.IsNullOrEmpty(label)) return RateWorkflowResult.Fail("source_label_required");
        if (label.Length > MaxSourceLabel) return RateWorkflowResult.Fail("source_label_too_long");
        var reference = input.SourceReference?.Trim();
        if (reference is { Length: > MaxReference }) return RateWorkflowResult.Fail("source_reference_too_long");
        var note = input.EstimateNote?.Trim();
        if (input.Kind == RateKind.Estimated && string.IsNullOrEmpty(note)) return RateWorkflowResult.Fail("estimate_note_required");
        if (note is { Length: > MaxNote }) return RateWorkflowResult.Fail("estimate_note_too_long");
        if (input.Kind != RateKind.Estimated) note = null;

        var row = new SourcedRate(Guid.NewGuid(), companyId, cur, input.Kind, ExchangeRateValidator.Normalize(input.Rate!.Value), input.AsOf.Value,
            label, string.IsNullOrEmpty(reference) ? null : reference, note, actor, now, RateRecordStatus.Proposed, null, null);
        await store.AddAsync(row, ct);
        return RateWorkflowResult.Success(row);
    }

    public async Task<RateWorkflowResult> ConfirmAsync(Guid companyId, Guid rateId, Guid confirmer, CancellationToken ct)
    {
        var row = await store.GetAsync(companyId, rateId, ct);
        if (row is null) return RateWorkflowResult.Fail("rate_not_found");
        if (row.Status == RateRecordStatus.Confirmed) return RateWorkflowResult.Fail("rate_already_confirmed");
        if (row.EnteredBy == confirmer) return RateWorkflowResult.Fail("independent_confirmation_required");
        if (row.Kind == RateKind.Estimated) return RateWorkflowResult.Fail("estimated_rate_not_confirmable");
        return await store.TryConfirmAsync(companyId, rateId, confirmer, clock.GetUtcNow(), ct);
    }

    /// <summary>The only rate usable for closing revaluation: confirmed and of kind closing. Spot and estimated are refused (never substituted).</summary>
    public async Task<RateWorkflowResult> RequireUsableForClosingAsync(Guid companyId, Guid rateId, CancellationToken ct)
    {
        var row = await store.GetAsync(companyId, rateId, ct);
        if (row is null) return RateWorkflowResult.Fail("rate_not_found");
        if (row.Status != RateRecordStatus.Confirmed) return RateWorkflowResult.Fail("rate_not_confirmed");
        if (row.Kind != RateKind.Closing) return RateWorkflowResult.Fail("rate_kind_not_closing");
        return RateWorkflowResult.Success(row);
    }
}
