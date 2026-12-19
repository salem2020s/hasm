using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

public sealed record FxDecisionResult(bool Ok, string? Code, FxRateRecord? Rate)
{
    public static FxDecisionResult Success(FxRateRecord r) => new(true, null, r);
    public static FxDecisionResult Fail(string code) => new(false, code, null);
}

/// <summary>
/// Persistence port of the 0081 rate sources and sourced rates (company scoped: a row of another company is simply not found). INERT: the SQL store is PENDING-CLOUD (N4-T3, schema 0081 not installed). <see cref="NowUtc"/> is the store (database) clock: decisions are stamped by it, never by a caller.
/// <see cref="InTransactionAsync{T}"/> is all-or-nothing and runs the DEFERRED constraint at commit (a superseded rate needs a confirmed superseding rate of the same currency, kind and date).
/// </summary>
public interface IFxRateRecordStore
{
    DateTimeOffset NowUtc { get; }
    Task<bool> AddSourceAsync(FxRateSource source, CancellationToken ct);
    Task<FxRateSource?> GetSourceAsync(Guid id, CancellationToken ct);
    Task AddAsync(FxRateRecord rate, CancellationToken ct);
    Task<FxRateRecord?> GetAsync(Guid companyId, Guid id, CancellationToken ct);
    /// <summary>M-FX-03 read path: every stored rate of ONE company for a currency whose effective date is exactly <paramref name="asOf"/> (any status; the caller decides what is usable). Ordered by entry time then id. Another company's rows are never returned.</summary>
    Task<IReadOnlyList<FxRateRecord>> ListForDateAsync(Guid companyId, string currencyCode, DateOnly asOf, CancellationToken ct);
    /// <summary>The UPDATE guard of 0081 (content never changes, revision + 1, transitions 1 to 2 / 1 to 4 / 2 to 3 only, decision shape, link rule, one confirmed rate per currency, kind and date).</summary>
    Task UpdateAsync(FxRateRecord next, CancellationToken ct);
    Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct);
}

/// <summary>
/// In-memory store mirroring the 0081 candidate (sources: code pattern and uniqueness, names, never deleted, revision rules; sourced rates: insert and update guards and the deferred supersede constraint; the posting-rate table of 0008 is a test-fed set).
/// Violations throw <see cref="FxRuleViolationException"/> (the database raises an exception). One transaction at a time (a semaphore stands for the unique-index and row locks).
/// </summary>
public sealed class InMemoryFxRateRecordStore(Func<DateTimeOffset>? clock = null) : IFxRateRecordStore
{
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly object _gate = new();
    private readonly SemaphoreSlim _tx = new(1, 1);
    private readonly AsyncLocal<bool> _inTx = new();
    private Dictionary<Guid, FxRateSource> _sources = new();
    private Dictionary<Guid, FxRateRecord> _rates = new();
    private readonly Dictionary<long, (string Currency, decimal Rate, DateOnly Date)> _postingRates = new();
    private readonly HashSet<Guid> _becameSuperseded = new();

    public DateTimeOffset NowUtc => _clock();
    public int RateCount { get { lock (_gate) return _rates.Count; } }
    public int SourceCount { get { lock (_gate) return _sources.Count; } }
    public IReadOnlyList<FxRateRecord> AllRates { get { lock (_gate) return _rates.Values.ToList(); } }

    /// <summary>Test feed standing for the append-only posting rate table (0008). Nothing here posts.</summary>
    public void AddPostingRate(long id, string currency, decimal rate, DateOnly date) { lock (_gate) _postingRates[id] = (currency, rate, date); }

    /// <summary>Mirrors the 0081 delete triggers: sources and sourced rates are never deleted.</summary>
    public void Delete(Guid id) => throw new FxRuleViolationException("never_deleted");

    private async Task<T> Run<T>(Func<Task<T>> work, CancellationToken ct)
    {
        if (_inTx.Value) return await work();
        return await InTransactionAsync(work, ct);
    }

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        if (_inTx.Value) return await work();
        await _tx.WaitAsync(ct);
        _inTx.Value = true;
        Dictionary<Guid, FxRateSource> sources; Dictionary<Guid, FxRateRecord> rates;
        lock (_gate) { sources = new(_sources); rates = new(_rates); _becameSuperseded.Clear(); }
        try
        {
            var result = await work();
            lock (_gate) CheckDeferred();   // at commit
            return result;
        }
        catch { lock (_gate) { _sources = sources; _rates = rates; _becameSuperseded.Clear(); } throw; }
        finally { _inTx.Value = false; _tx.Release(); }
    }

    private void CheckDeferred()
    {
        foreach (var id in _becameSuperseded)
        {
            var r = _rates[id];
            if (r.Status != FxRateStatus.Superseded) continue;
            if (r.SupersededBy is not { } by || !_rates.TryGetValue(by, out var n) || n.Status != FxRateStatus.Confirmed || n.CompanyId != r.CompanyId || n.CurrencyCode != r.CurrencyCode || n.Kind != r.Kind || n.AsOf != r.AsOf)
                throw new FxRuleViolationException("superseded_needs_confirmed_superseding_rate_same_currency_kind_date");
        }
        _becameSuperseded.Clear();
    }

    public Task<bool> AddSourceAsync(FxRateSource s, CancellationToken ct) => Run(() =>
    {
        if (FxRateSourceRules.ValidateSource(new FxRateSourceInput(s.Code, s.NameAr, s.NameEn, s.Description)) is { } code) throw new FxRuleViolationException(code);
        if (s.Revision != 1) throw new FxRuleViolationException("source_starts_at_revision_1");
        lock (_gate)
        {
            if (_sources.Values.Any(x => x.Code == s.Code) || _sources.ContainsKey(s.Id)) return Task.FromResult(false);
            _sources[s.Id] = s; return Task.FromResult(true);
        }
    }, ct);

    public Task<FxRateSource?> GetSourceAsync(Guid id, CancellationToken ct) { lock (_gate) return Task.FromResult(_sources.GetValueOrDefault(id)); }

    public Task AddAsync(FxRateRecord r, CancellationToken ct) => Run(() =>
    {
        if (FxRateSourceRules.ValidateProposal(r) is { } code) throw new FxRuleViolationException(code);
        lock (_gate)
        {
            if (r.SourceId is { } sid && !_sources.ContainsKey(sid)) throw new FxRuleViolationException(FxRateCodes.SourceNotFound);   // foreign key
            if (_rates.ContainsKey(r.Id)) throw new FxRuleViolationException("duplicate_id");
            _rates[r.Id] = r;
        }
        return Task.FromResult(0);
    }, ct);

    public Task<FxRateRecord?> GetAsync(Guid companyId, Guid id, CancellationToken ct) { lock (_gate) return Task.FromResult(_rates.TryGetValue(id, out var r) && r.CompanyId == companyId ? r : null); }

    public Task<IReadOnlyList<FxRateRecord>> ListForDateAsync(Guid companyId, string currencyCode, DateOnly asOf, CancellationToken ct)
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<FxRateRecord>>([.. _rates.Values.Where(r => r.CompanyId == companyId && r.AsOf == asOf && string.Equals(r.CurrencyCode, currencyCode, StringComparison.OrdinalIgnoreCase)).OrderBy(r => r.EnteredAtUtc).ThenBy(r => r.Id)]);
    }

    public Task UpdateAsync(FxRateRecord next, CancellationToken ct) => Run(() =>
    {
        lock (_gate)
        {
            if (!_rates.TryGetValue(next.Id, out var old)) throw new FxRuleViolationException(FxRateCodes.RateNotFound);
            Guard(old, next);
            _rates[next.Id] = next;
            if (next.Status == FxRateStatus.Superseded && old.Status != FxRateStatus.Superseded) _becameSuperseded.Add(next.Id);
        }
        return Task.FromResult(0);
    }, ct);

    private void Guard(FxRateRecord old, FxRateRecord next)
    {
        var now = _clock();
        static FxRuleViolationException V(string r) => new(r);
        // CHECK k_6fb637c4 / k_81b79199 / k_574e0029: shape of the decision columns per status
        if (next.Status is < FxRateStatus.Proposed or > FxRateStatus.Rejected) throw V("status_in_1_to_4");
        if (next.PostingRateLink is not null && next.Status is not (FxRateStatus.Confirmed or FxRateStatus.Superseded)) throw V("link_only_for_confirmed_or_superseded");
        bool decided = next.DecidedBy is not null && next.DecidedBy != next.EnteredBy && next.DecidedAtUtc is not null;
        var shapeOk = next.Status switch
        {
            FxRateStatus.Proposed => next.DecidedBy is null && next.DecidedAtUtc is null && next.SupersededBy is null,
            FxRateStatus.Confirmed => decided && next.SupersededBy is null,
            FxRateStatus.Superseded => decided && next.SupersededBy is not null,
            FxRateStatus.Rejected => decided && next.DecisionNote is not null && next.SupersededBy is null,
            _ => false,
        };
        if (!shapeOk) throw V("decision_shape_check");
        if (next.DecisionNote is not null && (next.DecisionNote.Length < 1 || next.DecisionNote.Length > FxRateSourceRules.MaxDecisionNote)) throw V("decision_note_1_500");
        // trigger f_6332ac72 UPDATE branch
        if (next.Id != old.Id || next.CompanyId != old.CompanyId || next.CurrencyCode != old.CurrencyCode || next.Kind != old.Kind || next.Rate != old.Rate || next.AsOf != old.AsOf || next.SourceId != old.SourceId
            || next.SourceReference != old.SourceReference || next.EvidenceReference != old.EvidenceReference || next.EstimateNote != old.EstimateNote || next.EnteredBy != old.EnteredBy || next.EnteredAtUtc != old.EnteredAtUtc)
            throw V("content_never_changes");
        if (next.Revision != old.Revision + 1) throw V("revision_advances_by_one");
        if (old.Status != FxRateStatus.Proposed && (next.DecidedBy != old.DecidedBy || next.DecidedAtUtc != old.DecidedAtUtc || next.DecisionNote != old.DecisionNote)) throw V("decided_evidence_never_changes");
        var allowed = (old.Status == FxRateStatus.Proposed && next.Status is FxRateStatus.Confirmed or FxRateStatus.Rejected) || (old.Status == FxRateStatus.Confirmed && next.Status == FxRateStatus.Superseded);
        if (!allowed) throw V("status_change_not_allowed");
        if (next.DecidedAtUtc != old.DecidedAtUtc && (next.DecidedAtUtc > now || next.DecidedAtUtc < next.EnteredAtUtc)) throw V("decision_time_not_future_not_before_entry");
        var confirming = old.Status == FxRateStatus.Proposed && next.Status == FxRateStatus.Confirmed;
        if (confirming && (next.PostingRateLink is not null) != FxRateKindTable.Find(next.Kind)!.FeedsPostingRate) throw V(FxRateCodes.LinkRule);
        if (next.PostingRateLink != old.PostingRateLink && !confirming) throw V("link_set_at_confirmation_only");
        if (confirming && next.PostingRateLink is { } link && !(_postingRates.TryGetValue(link, out var p) && p.Currency == next.CurrencyCode && p.Rate == next.Rate && p.Date == next.AsOf)) throw V("linked_posting_rate_must_match");
        if (old.Status == FxRateStatus.Confirmed && next.Status == FxRateStatus.Superseded && next.SupersededBy == next.Id) throw V(FxRateCodes.SupersedeSelf);
        // unique partial index: at most one confirmed rate per currency, kind and effective date
        if (confirming && _rates.Values.Any(o => o.Id != next.Id && o.CompanyId == next.CompanyId && o.Status == FxRateStatus.Confirmed && o.CurrencyCode == next.CurrencyCode && o.Kind == next.Kind && o.AsOf == next.AsOf))
            throw V(FxRateCodes.DuplicateConfirmed);
        // unique index on the link: one sourced rate per posting rate
        if (next.PostingRateLink is { } l2 && _rates.Values.Any(o => o.Id != next.Id && o.PostingRateLink == l2)) throw V("posting_rate_link_unique");
    }
}

/// <summary>
/// Supersede of a CONFIRMED rate by a PROPOSED rate of the same currency, kind and effective date (0081 review M-4). The order is fixed and is the only one the unique index allows: the old rate 2 to 3 first (naming the new one), then the new rate 1 to 2, in ONE transaction;
/// the deferred constraint then proves at commit that the superseding rate is confirmed. Any failure rolls both back. The confirmation of the new rate passes the same gates as a plain confirmation (FXQ-6 for spot/estimated, existing closing code for closing).
/// </summary>
public sealed class FxRateSupersedeService(IFxRateRecordStore store, IFxQ6CodeRegistry? q6 = null)
{
    private readonly IFxQ6CodeRegistry _q6 = q6 ?? UnregisteredFxQ6CodeRegistry.Instance;

    public async Task<FxDecisionResult> SupersedeAsync(Guid companyId, Guid oldId, Guid newId, Guid decider, bool holdsConfirmPermission, long? postingRateLink, CancellationToken ct)
    {
        if (oldId == newId) return FxDecisionResult.Fail(FxRateCodes.SupersedeSelf);
        var old = await store.GetAsync(companyId, oldId, ct);
        var nw = await store.GetAsync(companyId, newId, ct);
        if (old is null || nw is null) return FxDecisionResult.Fail(FxRateCodes.RateNotFound);
        if (old.Status != FxRateStatus.Confirmed || nw.Status != FxRateStatus.Proposed || old.CurrencyCode != nw.CurrencyCode || old.Kind != nw.Kind || old.AsOf != nw.AsOf) return FxDecisionResult.Fail(FxRateCodes.SupersedeInvalid);
        if (FxQ6Refusal.ActionForConfirm(nw.Kind) is { } action) { if (FxQ6Refusal.Check(_q6, action, holdsConfirmPermission) is { } refused) return FxDecisionResult.Fail(refused); }
        else if (!holdsConfirmPermission) return FxDecisionResult.Fail(FxRateCodes.NotPermitted);
        if (decider == Guid.Empty || decider == nw.EnteredBy) return FxDecisionResult.Fail(FxRateCodes.SelfDecision);
        try
        {
            return await store.InTransactionAsync(async () =>
            {
                var now = store.NowUtc;
                await store.UpdateAsync(old with { Status = FxRateStatus.Superseded, SupersededBy = nw.Id, Revision = old.Revision + 1 }, ct);   // 1) old 2 to 3
                var confirmed = nw with { Status = FxRateStatus.Confirmed, DecidedBy = decider, DecidedAtUtc = now, PostingRateLink = postingRateLink, Revision = nw.Revision + 1 };
                await store.UpdateAsync(confirmed, ct);                                                                                           // 2) new 1 to 2
                return FxDecisionResult.Success(confirmed);
            }, ct);
        }
        catch (FxRuleViolationException e) { return FxDecisionResult.Fail(e.Rule); }
    }
}
