using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>Rate kind (PHASE-3.18 slice c). Inert: nothing selects or invents a rate automatically.</summary>
public enum RateKind { Spot, Closing, Estimated }

public enum RateRecordStatus { Proposed, Confirmed }

/// <summary>A rate record with its source label/reference. Closing and estimated rates are immutable once confirmed.</summary>
public sealed record SourcedRate(
    Guid Id, string CurrencyCode, RateKind Kind, decimal Rate, DateOnly AsOf,
    string SourceLabel, string? SourceReference, string? EstimateNote,
    Guid EnteredBy, DateTimeOffset EnteredAtUtc,
    RateRecordStatus Status, Guid? ConfirmedBy, DateTimeOffset? ConfirmedAtUtc);

public sealed record SourcedRateInput(string? CurrencyCode, RateKind Kind, decimal? Rate, DateOnly? AsOf, string? SourceLabel, string? SourceReference, string? EstimateNote);

public sealed record RateWorkflowResult(bool Ok, string? Code, SourcedRate? Rate)
{
    public static RateWorkflowResult Success(SourcedRate r) => new(true, null, r);
    public static RateWorkflowResult Fail(string code) => new(false, code, null);
}

/// <summary>Persistence port. The production adapter needs the Class B company migration (see MIGRATION-REQUEST-1); only the in-memory adapter exists.</summary>
public interface ISourcedRateStore
{
    Task AddAsync(SourcedRate rate, CancellationToken ct);
    Task<SourcedRate?> GetAsync(Guid id, CancellationToken ct);
    Task ReplaceAsync(SourcedRate rate, CancellationToken ct);
}

public sealed class InMemorySourcedRateStore : ISourcedRateStore
{
    private readonly Dictionary<Guid, SourcedRate> _rows = [];
    public Task AddAsync(SourcedRate rate, CancellationToken ct) { _rows[rate.Id] = rate; return Task.CompletedTask; }
    public Task<SourcedRate?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(_rows.GetValueOrDefault(id));
    public Task ReplaceAsync(SourcedRate rate, CancellationToken ct) { _rows[rate.Id] = rate; return Task.CompletedTask; }
}

/// <summary>
/// Records a closing/spot/estimated rate with a mandatory source label and has it confirmed by an independent user (never the enterer).
/// An estimated rate (21.19A) needs a 57A note. Confirmed rows are immutable: re-confirmation is refused. Fails closed with stable codes.
/// </summary>
public sealed class ClosingRateConfirmationService(ISourcedRateStore store, TimeProvider clock)
{
    public const int MaxSourceLabel = 100, MaxReference = 200, MaxNote = 500;

    public async Task<RateWorkflowResult> ProposeAsync(SourcedRateInput? input, Guid actor, CancellationToken ct)
    {
        if (input is null) return RateWorkflowResult.Fail("body_required");
        var cur = input.CurrencyCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(cur) || cur.Length != 3 || !cur.All(c => c is >= 'A' and <= 'Z')) return RateWorkflowResult.Fail("currency_invalid");
        var check = ExchangeRateValidator.Check(input.Rate);
        if (check != ExchangeRateCheck.Ok) return RateWorkflowResult.Fail(ExchangeRateValidator.InvalidCode);
        if (input.AsOf is null) return RateWorkflowResult.Fail("as_of_required");
        var label = input.SourceLabel?.Trim();
        if (string.IsNullOrEmpty(label)) return RateWorkflowResult.Fail("source_label_required");
        if (label.Length > MaxSourceLabel) return RateWorkflowResult.Fail("source_label_too_long");
        var reference = input.SourceReference?.Trim();
        if (reference is { Length: > MaxReference }) return RateWorkflowResult.Fail("source_reference_too_long");
        var note = input.EstimateNote?.Trim();
        if (input.Kind == RateKind.Estimated && string.IsNullOrEmpty(note)) return RateWorkflowResult.Fail("estimate_note_required");
        if (note is { Length: > MaxNote }) return RateWorkflowResult.Fail("estimate_note_too_long");
        if (input.Kind != RateKind.Estimated) note = null;

        var row = new SourcedRate(Guid.NewGuid(), cur, input.Kind, ExchangeRateValidator.Normalize(input.Rate!.Value), input.AsOf.Value,
            label, string.IsNullOrEmpty(reference) ? null : reference, note, actor, clock.GetUtcNow(), RateRecordStatus.Proposed, null, null);
        await store.AddAsync(row, ct);
        return RateWorkflowResult.Success(row);
    }

    public async Task<RateWorkflowResult> ConfirmAsync(Guid rateId, Guid confirmer, CancellationToken ct)
    {
        var row = await store.GetAsync(rateId, ct);
        if (row is null) return RateWorkflowResult.Fail("rate_not_found");
        if (row.Status == RateRecordStatus.Confirmed) return RateWorkflowResult.Fail("rate_already_confirmed");
        if (row.EnteredBy == confirmer) return RateWorkflowResult.Fail("independent_confirmation_required");
        var confirmed = row with { Status = RateRecordStatus.Confirmed, ConfirmedBy = confirmer, ConfirmedAtUtc = clock.GetUtcNow() };
        await store.ReplaceAsync(confirmed, ct);
        return RateWorkflowResult.Success(confirmed);
    }

    /// <summary>The only rate usable for closing revaluation: confirmed, kind closing or estimated. Anything else is refused (never substituted).</summary>
    public async Task<RateWorkflowResult> RequireUsableForClosingAsync(Guid rateId, CancellationToken ct)
    {
        var row = await store.GetAsync(rateId, ct);
        if (row is null) return RateWorkflowResult.Fail("rate_not_found");
        if (row.Status != RateRecordStatus.Confirmed) return RateWorkflowResult.Fail("rate_not_confirmed");
        if (row.Kind == RateKind.Spot) return RateWorkflowResult.Fail("rate_kind_not_closing");
        return RateWorkflowResult.Success(row);
    }
}
