using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Microsoft.Extensions.Logging;
using Npgsql;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Reporting;

// Phase 3.24 slice (a) (docs/PHASE-3.23.md section 3.24): AGGREGATION, not consolidation (D-217). READ-ONLY: one trial-balance TOTALS row per authorized company plus their sum. Accounts are NOT merged across companies (charts differ and no mapping is
// approved), no elimination or translation is done, and companies whose base currencies differ are refused fail-closed (translation is 3.18, unbuilt). Each company is read through the caller's own per-company authorization. A company the caller may see only for some branches or cost centres is flagged IsPartialScope and the view's HasPartialScope is set: such a total is NOT a full group total and a caller must not present it as one.

/// <summary>A company's trial balance with the partial-scope flag taken from the SAME permission read that produced the amounts.</summary>
public sealed record ScopedTrialBalance(TrialBalanceView View, bool IsPartialScope);

public sealed record AggregationCompanyRow(Guid CompanyId, string BaseCurrency, decimal TotalOpening, decimal TotalDebit, decimal TotalCredit, decimal TotalClosing, bool IsPartialScope);

/// <summary>Only the companies the caller may report on appear; a company the caller may not see is silently absent (its existence is never revealed).</summary>
public sealed record AggregationView(string BaseCurrency, DateOnly From, DateOnly To, IReadOnlyList<AggregationCompanyRow> Companies, decimal TotalOpening, decimal TotalDebit, decimal TotalCredit, decimal TotalClosing, bool HasPartialScope);

public sealed class AggregationReportService(Func<Guid, Guid, DateOnly, DateOnly, CancellationToken, Task<ConfigResult<ScopedTrialBalance>>> trialBalance, ILogger? logger = null)
{
    public const int MaxCompanies = 50;
    /// <summary>Upper bound on candidate companies examined per call (V-26): the cap of <see cref="MaxCompanies"/> applies to the companies the caller may REPORT on, so a member of many companies is not refused for those it cannot report on; the permission probe itself stays bounded.</summary>
    public const int MaxCandidates = 500;
    public const string UnavailableCode = "company_database_unavailable";

    public AggregationReportService(LedgerReportManagementService ledger, ILogger<AggregationReportService>? logger = null) : this((user, company, from, to, ct) => ledger.TrialBalanceScopedAsync(user, company, from, to, ct), logger) { }

    /// <summary>Only connectivity-class failures are an "unavailable database" (V-26 L5); a programming defect, a cancellation or any other exception is NOT relabelled and propagates to the global handler (logged as a 500).</summary>
    internal static bool IsDatabaseUnavailable(Exception ex) => ex switch
    {
        // a server-reported SQL error is an outage ONLY for connection-type SQLSTATEs: class 08 (connection), 3D000 (database missing), 57P01-57P03 (admin shutdown, crash, cannot connect now), class 53 (insufficient resources); any other PostgresException is a defect and propagates
        PostgresException pg => pg.SqlState is { } st && (st.StartsWith("08", StringComparison.Ordinal) || st.StartsWith("53", StringComparison.Ordinal) || st is "3D000" or "57P01" or "57P02" or "57P03"),
        NpgsqlException => true,   // transport-level (not a server SQL error): connection refused, broken pipe, timeout
        CompanyDatabaseException or CompanyCredentialException or TimeoutException or System.IO.IOException => true,
        _ => false,
    };

    public async Task<ConfigResult<AggregationView>> TrialBalanceAsync(Guid userId, IReadOnlyList<Guid> companyIds, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var ids = companyIds?.Distinct().ToList() ?? [];
        // a reversed range is NOT refused here: each company judges it AFTER its own permission check, so a caller who may see nothing gets 403 before any 400 (no oracle)
        if (ids.Count == 0) return ConfigResult<AggregationView>.Invalid([new("companyIds", "invalid_selection")]);
        if (ids.Count > MaxCandidates) return ConfigResult<AggregationView>.Fail(ConfigStatus.Invalid, "invalid_selection");
        var rows = new List<AggregationCompanyRow>();
        foreach (var id in ids)
        {
            ConfigResult<ScopedTrialBalance> r;
            // an unavailable company database is a translated 503 for the whole request (nothing is summed from a partial set), never an unhandled 500 (V-26 L5)
            try { r = await trialBalance(userId, id, from, to, ct); }
            catch (Exception ex) when (IsDatabaseUnavailable(ex))
            {
                logger?.LogWarning("Aggregation: a company database could not be read ({ExceptionType}).", ex.GetType().Name);
                return ConfigResult<AggregationView>.Fail(ConfigStatus.Conflict, UnavailableCode);
            }
            if (r.Status == ConfigStatus.Forbidden || r.Status == ConfigStatus.NotFound) continue;   // excluded without a trace
            if (!r.IsOk) return new ConfigResult<AggregationView>(r.Status, r.Code, default, r.Fields);
            // the cap counts only companies the caller may report on (V-26 L2): filter by permission first, then cap
            if (rows.Count >= MaxCompanies) return ConfigResult<AggregationView>.Fail(ConfigStatus.Invalid, "invalid_selection");   // plain code like the pre-V-26 wire shape (400 {"error":"invalid_selection"})
            var v = r.Value!.View;
            rows.Add(new AggregationCompanyRow(id, v.BaseCurrency, v.TotalOpening, v.TotalDebit, v.TotalCredit, v.TotalClosing, r.Value.IsPartialScope));
        }
        if (rows.Count == 0) return ConfigResult<AggregationView>.Fail(ConfigStatus.Forbidden, "forbidden");
        // a company without a base currency is never summed (fail closed, like mixed currencies; the code is the existing translated "base currency not set")
        // QA-026: the refusal names the affected companies. Only companies the caller may report on are in <c>rows</c> (an unauthorized company was dropped above without a trace), so naming them reveals nothing new;
        // the caller needs the id to fix the right company. Nothing is converted, summed or omitted.
        var unset = rows.Where(x => string.IsNullOrWhiteSpace(x.BaseCurrency)).ToList();
        if (unset.Count > 0) return new ConfigResult<AggregationView>(ConfigStatus.Conflict, "base_currency_not_set", default, [.. unset.Select(x => new FieldError("company:" + x.CompanyId.ToString("D"), "base_currency_not_set"))]);
        var currency = rows[0].BaseCurrency;
        if (rows.Any(x => !string.Equals(x.BaseCurrency, currency, StringComparison.Ordinal)))
            return new ConfigResult<AggregationView>(ConfigStatus.Conflict, "mixed_base_currency", default, [.. rows.Select(x => new FieldError("company:" + x.CompanyId.ToString("D"), "base_currency:" + x.BaseCurrency))]);
        return ConfigResult<AggregationView>.Ok(new AggregationView(currency, from, to, rows, rows.Sum(x => x.TotalOpening), rows.Sum(x => x.TotalDebit), rows.Sum(x => x.TotalCredit), rows.Sum(x => x.TotalClosing), rows.Any(x => x.IsPartialScope)));
    }
}
