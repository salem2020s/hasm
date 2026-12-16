using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>A resolved closing rate with the stored record it came from (identity, evidence and decision are on the record). Read-only: nothing here posts, revalues or remeasures.</summary>
public sealed record FxClosingRateRead(FxRateRecord Record, FxSourcedRate Resolved);

public sealed record FxClosingRateReadResult(bool Resolved, FxClosingRateRead? Read, string? Code);

/// <summary>
/// M-FX-03: the closing-rate READ path of one company. It reads the stored rate records of ONE company for the exact currency and period-end date (<see cref="IFxRateRecordStore.ListForDateAsync"/>: no earlier date, no fallback) and applies the B2
/// <see cref="FxClosingRateResolver"/> (confirmed only; superseded, rejected and proposed ignored; two confirmed rates refused; independent confirmer; an estimated rate needs its method note). Two further rules close the gap between that resolver and the
/// confirmation service: (1) the company's BASE currency has no rate (<c>currency_is_base</c> in <see cref="ClosingRateConfirmationService"/>), and (2) an ESTIMATED rate is refused unless the FXQ-6 estimated-confirmation code is registered
/// (<see cref="FxQ6Refusal"/>; the only registry is the unregistered one, so it is refused, Q-FX-006). No rate is seeded or fetched; a missing rate is reported, never replaced by an older one.
/// </summary>
public sealed class MasterFxClosingRateReadService(IFxRateRecordStore store, IFxQ6CodeRegistry? q6 = null)
{
    public const string BaseCurrency = "fx_currency_is_base";
    public const string CurrencyInvalid = FxRateCodes.CurrencyInvalid;
    private readonly IFxQ6CodeRegistry _q6 = q6 ?? UnregisteredFxQ6CodeRegistry.Instance;

    public async Task<FxClosingRateReadResult> ResolveAsync(Guid companyId, string baseCurrency, string? currencyCode, DateOnly periodEnd, CancellationToken ct)
    {
        static FxClosingRateReadResult No(string code) => new(false, null, code);
        if (companyId == Guid.Empty) return No(FxRateCodes.RateNotFound);
        var cur = currencyCode?.Trim().ToUpperInvariant();
        if (cur is null || cur.Length != 3 || !cur.All(c => c is >= 'A' and <= 'Z')) return No(CurrencyInvalid);
        if (string.Equals(cur, baseCurrency?.Trim(), StringComparison.OrdinalIgnoreCase)) return No(BaseCurrency);

        var stored = await store.ListForDateAsync(companyId, cur, periodEnd, ct);
        var byIndex = new Dictionary<long, FxRateRecord>(); var mapped = new List<FxSourcedRate>(); long n = 0;
        foreach (var r in stored.Where(r => r.CompanyId == companyId && r.AsOf == periodEnd))   // defence in depth: the port already scopes
        {
            byIndex[++n] = r;
            mapped.Add(new FxSourcedRate(n, r.CurrencyCode, r.Kind, r.Rate, r.AsOf, r.EnteredBy, r.Status, r.Status is FxRateStatus.Confirmed or FxRateStatus.Superseded ? r.DecidedBy : null, r.EvidenceReference, r.EstimateNote, null, r.DecisionNote));
        }
        var res = FxClosingRateResolver.Resolve(mapped, cur, periodEnd);
        if (!res.Resolved || res.Rate is null) return No(res.Code ?? FxClosingRateResolver.Missing);
        var record = byIndex[res.Rate.Id];
        if (string.IsNullOrWhiteSpace(record.EvidenceReference)) return No(FxRateCodes.EvidenceInvalid);   // evidence is mandatory for a rate that will drive a closing figure
        if (record.Kind == FxRateKind.Estimated && FxQ6Refusal.Check(_q6, FxQ6Action.EstimatedRateConfirm, true) is { } refused) return No(refused);
        return new(true, new FxClosingRateRead(record, res.Rate), null);
    }
}
