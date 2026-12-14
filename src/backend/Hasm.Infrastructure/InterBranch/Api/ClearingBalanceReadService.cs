using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using AC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Infrastructure.InterBranch.Api;

/// <summary>One clearing account in one currency: the total across the branches the caller may see, whether it nets to zero (null when the scope is partial: the cross-branch total is not computable from a partial view) and the net by branch.</summary>
public sealed record ClearingBalanceAccountView(Guid AccountId, string Currency, decimal Total, bool? NetsToZero, IReadOnlyList<ClearingBalance> ByBranch);

/// <summary>The clearing balance report (Phase 3.22 slice, LW-M13 M-C). <see cref="NoActivityAccounts"/> are requested accounts with no posted line in the range (no currency can be named for them). Amounts are in the currency of the line.</summary>
public sealed record ClearingBalanceView(DateOnly From, DateOnly To, bool PartialScope, IReadOnlyList<ClearingBalanceAccountView> Accounts, IReadOnlyList<Guid> NoActivityAccounts);

/// <summary>Pure mapping of already-read lines to the view (unit tested with stub data); calls <see cref="ClearingBalanceReport.Compute"/> UNCHANGED.</summary>
public static class ClearingBalanceViews
{
    public static ClearingBalanceView Build(IEnumerable<ClearingLine> lines, IReadOnlyCollection<Guid> accountIds, bool partialScope, DateOnly from, DateOnly to)
    {
        var set = accountIds.ToHashSet();
        var nettings = ClearingBalanceReport.Compute(lines, set);
        var accounts = nettings.Select(n => new ClearingBalanceAccountView(n.AccountId, n.Currency, n.Total, partialScope ? null : n.NetsToZero, n.ByBranch)).ToList();
        var seen = nettings.Select(n => n.AccountId).ToHashSet();
        var none = accountIds.Distinct().Where(a => !seen.Contains(a)).OrderBy(a => a).ToList();
        return new ClearingBalanceView(from, to, partialScope, accounts, none);
    }
}

/// <summary>
/// READ-ONLY clearing balance report over POSTED journal lines of an EXPLICIT set of clearing accounts supplied by the caller (1 to 20 existing, active accounts of the company). Nothing here knows or stores which accounts are
/// the inter-branch clearing accounts (the AR-35 mapping and its approver are an OPEN owner item, P11): no default account, no mapping, no guess. The lines are selected by the EXACT query of the ledger reports
/// (<see cref="LedgerReportService.LinesSql"/>: posted and reversed entries with their reversals, year-end carry-forward entries excluded, the viewer's branch restriction applied inside the query), so reversals are never counted twice
/// and a branch the caller may not see never contributes. Needs <c>company.ledgerreports.view</c> (branch scoped): a caller whose grants cover only some branches (or cost centres) gets <c>PartialScope</c> = true and no
/// zero-netting assertion. The range is the MOVEMENT between the dates (inclusive entry dates), not an opening-balance carried figure. One repeatable-read, read-only transaction; nothing is written.
/// </summary>
public sealed class ClearingBalanceReadService(LedgerReportManagementService ledger, CompanyDatabaseResolver resolver)
{
    public const int MaxAccounts = 20;

    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");

    /// <summary>True when the caller holds the ledger report view permission anywhere (company, branch or cost-centre scope); the endpoint judges this before it looks at the query.</summary>
    public async Task<bool> CanViewAsync(Guid userId, Guid companyId, CancellationToken ct = default) =>
        (await ledger.ScopeAsync(userId, companyId, Hasm.Infrastructure.Access.PermissionCatalog.Codes.LedgerReportsView, ct)).Allowed;

    public async Task<ConfigResult<ClearingBalanceView>> ReportAsync(Guid userId, Guid companyId, DateOnly from, DateOnly to, IReadOnlyList<Guid>? accountIds, CancellationToken ct = default)
    {
        var (ok, allowed, ccs) = await ledger.ScopeAsync(userId, companyId, Hasm.Infrastructure.Access.PermissionCatalog.Codes.LedgerReportsView, ct);
        if (!ok) return Denied<ClearingBalanceView>();
        if (ledger.ValidateScope<ClearingBalanceView>(from, to, null, allowed, ccs) is { } bad) return bad;
        if (accountIds is null || accountIds.Count == 0) return ConfigResult<ClearingBalanceView>.Invalid([new("accountIds", "required")]);
        if (accountIds.Count > MaxAccounts) return ConfigResult<ClearingBalanceView>.Invalid([new("accountIds", "too_many")]);
        if (accountIds.Distinct().Count() != accountIds.Count) return ConfigResult<ClearingBalanceView>.Invalid([new("accountIds", "duplicate")]);
        if (accountIds.Any(a => a == Guid.Empty)) return ConfigResult<ClearingBalanceView>.Invalid([new("accountIds", "account_not_found")]);

        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);

        // every id must be an existing, ACTIVE account of this company (the company database holds only this company's accounts)
        var active = new HashSet<Guid>();
        await using (var cmd = new NpgsqlCommand($"SELECT {AC.Id} FROM {AC.Table} WHERE {AC.Id} = ANY(@ids) AND {AC.IsActive}", conn, tx))
        {
            cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = accountIds.ToArray() });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) active.Add(r.GetGuid(0));
        }
        if (accountIds.Any(a => !active.Contains(a))) return ConfigResult<ClearingBalanceView>.Invalid([new("accountIds", "account_not_found")]);

        var lines = new List<ClearingLine>();
        var scope = new ReportScope(from, to, null, null, allowed, ccs, false);
        await using (var cmd = new NpgsqlCommand(LedgerReportService.LinesSql + $@"
SELECT s.account, s.branch, l.{JL.Cur}, COALESCE(SUM(s.dr), 0), COALESCE(SUM(s.cr), 0)
FROM scoped s JOIN {JL.Table} l ON l.{JL.Id} = s.lid
WHERE s.account = ANY(@accts) AND s.d >= @from
GROUP BY s.account, s.branch, l.{JL.Cur}", conn, tx))
        {
            LedgerReportService.Bind(cmd.Parameters, scope);
            cmd.Parameters.Add(new NpgsqlParameter("accts", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = accountIds.ToArray() });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lines.Add(new ClearingLine(r.GetGuid(0), r.GetGuid(1), r.GetString(2).Trim(), r.GetDecimal(3), r.GetDecimal(4)));
        }
        await tx.RollbackAsync(ct);   // nothing was written
        var partial = allowed is not null || ccs is not null;
        return ConfigResult<ClearingBalanceView>.Ok(ClearingBalanceViews.Build(lines, accountIds, partial, from, to));
    }
}
