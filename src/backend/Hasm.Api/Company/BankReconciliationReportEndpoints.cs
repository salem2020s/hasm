using System.Globalization;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Api;
using Hasm.Infrastructure.BankReconciliation.Reports;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

public static class BankReconciliationReportSetup
{
    /// <summary>Functions only until Cloud wires it (after <c>AddHasmBankReconciliationApi()</c> and the cash accounts registration).</summary>
    public static IServiceCollection AddHasmBankReconciliationReport(this IServiceCollection services)
    {
        services.AddScoped(sp => new BankReconciliationReportService(sp.GetRequiredService<IReconciliationPort>(), sp.GetRequiredService<IReconciliationPrincipalSource>(), sp.GetRequiredService<CashAccountService>()));
        return services;
    }
}

/// <summary>
/// GET /api/v1/company/bank-reconciliation/accounts/{bankAccountId}/report (Phase 3.20, LW-M14/M-E; contract docs/api-contracts/bank-reconciliation-report.md). READ-ONLY presentation of the engine's own figures under <c>company.reconciliation.view</c>;
/// the same gate, principal and 501-until-enabled behaviour as <see cref="BankReconciliationEndpoints"/>; <c>no-store</c>. No close, no decide, no write. Functions only until wired.
/// </summary>
public static class BankReconciliationReportEndpoints
{
    private static readonly string[] Allowed = ["sessionId", "format", "columns", "lang"];

    public static void MapBankReconciliationReportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/bank-reconciliation").RequireAuthorization();
        g.MapGet("/accounts/{bankAccountId:guid}/report", Get);
    }

    private static async Task<IResult> Get(Guid bankAccountId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, BankReconciliationReportService svc, ReportExportService exporter)
    {
        var (p, failure) = await ReconGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (ReconGate.Require(p!, ReconciliationPermissions.View) is { } denied) return denied;
        var req = http.Request;
        if (ReconGate.Unknown(req, Allowed) is { } u) return ReconGate.Invalid(u);
        var session = Lw14Http.One(req, "sessionId", out var badSession);
        if (badSession || !Lw14Http.TryGuid(session, out var sessionId)) return ReconGate.Invalid("sessionId");
        var format = Lw14Http.One(req, "format", out var badFormat);
        if (badFormat) return ReconGate.Invalid("format");
        if (Lw14Http.ExportOptionsInvalid(req, format) is { } badOption) return ReconGate.Invalid(badOption);
        if (LedgerReportEndpoints.IsExport(format) && ReconGate.Require(p!, SessionReconciliationAccess.ReportExport) is { } noExport) return noExport;   // D-638: the export code, in addition to the view code
        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, p!.CompanyId, p.UserId, format!, req.Query["columns"], $"bank-reconciliation-{bankAccountId:N}",
                async () => { var r = await svc.ReadAsync(bankAccountId, sessionId, http.RequestAborted); return r.IsOk ? ConfigResult<ReportDocument>.Ok(BankReconciliationReportDocuments.Create(r.Value!)) : ConfigResult<ReportDocument>.Fail(r.Status, r.Code!, null); }, req.Query["lang"]);
        var result = await svc.ReadAsync(bankAccountId, sessionId, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(result, v => new
        {
            bankAccountId = v.BankAccountId, sessionId = v.SessionId, sessionState = v.SessionState, sessionIsOpen = v.SessionId is null ? (bool?)null : v.SessionIsOpen, matchesIncluded = v.MatchesIncluded,
            currencies = v.Differences.Select(d => new
            {
                currency = d.Currency, unmatchedStatementNet = Lw14Http.Dec(d.UnmatchedStatementNet), unmatchedLedgerNet = Lw14Http.Dec(d.UnmatchedLedgerNet), difference = Lw14Http.Dec(d.Difference),
                unmatchedStatementLines = d.UnmatchedStatementLines, unmatchedLedgerLines = d.UnmatchedLedgerLines, isFullyMatched = d.IsFullyMatched,
                statementLines = v.UnmatchedStatementLines.Where(l => l.Currency == d.Currency).Select(l => new { id = l.Id, date = l.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), amount = Lw14Http.Dec(l.Amount), remainingAmount = Lw14Http.Dec(l.Amount), reference = l.Reference }).ToList(),
                ledgerLines = v.UnmatchedLedgerLines.Where(l => l.Currency == d.Currency).Select(l => new { id = l.Id, date = l.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), remainingAmount = Lw14Http.Dec(l.RemainingAmount), reference = l.Reference }).ToList(),
            }).ToList(),
            openFlags = v.OpenFlags.Select(ReconciliationApiBodies.Flag).ToList(),
            matches = v.Matches?.Select(m =>
            {
                var info = v.MatchLines?.FirstOrDefault(x => x.MatchId == m.Id);   // R-2: date and reference of both lines from the persisted rows (null when the read found none)
                return new
                {
                    id = m.Id, statementLineId = m.StatementLineId, journalLineId = m.JournalLineId, matchedAmount = Lw14Http.Dec(m.MatchedAmount), matchedAtUtc = m.MatchedAtUtc,
                    statementLineDate = info?.StatementLineDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), statementLineReference = info?.StatementLineReference,
                    journalLineDate = info?.JournalLineDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), journalLineReference = info?.JournalLineReference,
                };
            }).ToList(),
        });
    }
}
