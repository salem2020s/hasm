using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Reporting;

// Phase 3.24 slice (a) (docs/PHASE-3.23.md section 3.24): AGGREGATION, not consolidation (D-217). READ-ONLY: one trial-balance TOTALS row per authorized company plus their sum. Accounts are NOT merged across companies (charts differ and no mapping is
// approved), no elimination or translation is done, and companies whose base currencies differ are refused fail-closed (translation is 3.18, unbuilt). Each company is read through the caller's own per-company authorization. A company the caller may see only for some branches or cost centres is flagged IsPartialScope and the view's HasPartialScope is set: such a total is NOT a full group total and a caller must not present it as one.

public sealed record AggregationCompanyRow(Guid CompanyId, string BaseCurrency, decimal TotalOpening, decimal TotalDebit, decimal TotalCredit, decimal TotalClosing, bool IsPartialScope);

/// <summary>Only the companies the caller may report on appear; a company the caller may not see is silently absent (its existence is never revealed).</summary>
public sealed record AggregationView(string BaseCurrency, DateOnly From, DateOnly To, IReadOnlyList<AggregationCompanyRow> Companies, decimal TotalOpening, decimal TotalDebit, decimal TotalCredit, decimal TotalClosing, bool HasPartialScope);

public sealed class AggregationReportService(Func<Guid, Guid, DateOnly, DateOnly, CancellationToken, Task<ConfigResult<TrialBalanceView>>> trialBalance,
    Func<Guid, Guid, CancellationToken, Task<bool>> isPartialScope)
{
    public const int MaxCompanies = 50;

    public AggregationReportService(LedgerReportManagementService ledger) : this((user, company, from, to, ct) => ledger.TrialBalanceAsync(user, company, from, to, null, null, false, false, ct), ledger.IsPartialScopeAsync) { }

    public async Task<ConfigResult<AggregationView>> TrialBalanceAsync(Guid userId, IReadOnlyList<Guid> companyIds, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var ids = companyIds?.Distinct().ToList() ?? [];
        // a reversed range is NOT refused here: each company judges it AFTER its own permission check, so a caller who may see nothing gets 403 before any 400 (no oracle)
        if (ids.Count == 0 || ids.Count > MaxCompanies) return ConfigResult<AggregationView>.Invalid([new("companyIds", "invalid_selection")]);
        var rows = new List<AggregationCompanyRow>();
        foreach (var id in ids)
        {
            var r = await trialBalance(userId, id, from, to, ct);
            if (r.Status == ConfigStatus.Forbidden || r.Status == ConfigStatus.NotFound) continue;   // excluded without a trace
            if (!r.IsOk) return new ConfigResult<AggregationView>(r.Status, r.Code, default, r.Fields);
            var v = r.Value!;
            rows.Add(new AggregationCompanyRow(id, v.BaseCurrency, v.TotalOpening, v.TotalDebit, v.TotalCredit, v.TotalClosing, await isPartialScope(userId, id, ct)));
        }
        if (rows.Count == 0) return ConfigResult<AggregationView>.Fail(ConfigStatus.Forbidden, "forbidden");
        var currency = rows[0].BaseCurrency;
        if (rows.Any(x => !string.Equals(x.BaseCurrency, currency, StringComparison.Ordinal))) return ConfigResult<AggregationView>.Fail(ConfigStatus.Conflict, "mixed_base_currency");
        return ConfigResult<AggregationView>.Ok(new AggregationView(currency, from, to, rows, rows.Sum(x => x.TotalOpening), rows.Sum(x => x.TotalDebit), rows.Sum(x => x.TotalCredit), rows.Sum(x => x.TotalClosing), rows.Any(x => x.IsPartialScope)));
    }
}
