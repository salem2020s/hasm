using System.Globalization;
using System.Text.RegularExpressions;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Reporting;
using StatementBuilder = Hasm.Infrastructure.Receivables.StatementBuilder;   // Reporting also has a StatementBuilder (financial statements)

namespace Hasm.Api.Company;

/// <summary>
/// /api/v1/company/receivables/statement and /receivables/ageing/export (Phase 3.17 R2 / 3.23 d; contract <c>docs/api-contracts/receivables-statement.md</c>). READ-ONLY, non-posting, no-store, company only from the session, unknown
/// query parameter = <c>400 invalid_request</c>, permission BEFORE parameters (403 before 400). The ageing export reuses the already wired <see cref="ReceivablesReadService"/> (branch-scoped <c>company.receivables.view</c>, authorized inside
/// the service); the statement is built by <see cref="StatementBuilder"/> from the entries of an <see cref="IStatementEntrySource"/>. Production registers NO source (the sign convention and the receivable/payable classification belong to the
/// 3.15/3.16 type registrations, Q-PT-4), so the statement answers <c>501 statement_source_not_registered</c> after permission and parameters are validated. One statement is always ONE currency; currencies are never added.
/// </summary>
public static class ReceivablesStatementEndpoints
{
    private static readonly string[] StatementParams = ["kind", "partyId", "currency", "from", "to", "format", "columns", "lang"];
    private static readonly string[] AgeingExportParams = ["kind", "asOf", "buckets", "partyId", "branchId", "format", "columns", "lang"];
    private static readonly Regex CurrencyPattern = new("^[A-Za-z]{3}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static void MapReceivablesStatementEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/receivables").RequireAuthorization();
        g.MapGet("/statement", Statement);
        g.MapGet("/ageing/export", AgeingExport);
    }

    private static string Dec(decimal d) => d.ToString("0.######", CultureInfo.InvariantCulture);
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    private static string? Opt(IQueryCollection q, string name) => q[name].ToString() is { Length: > 0 } v ? v : null;

    /// <summary>Validates the output parameters shared by both routes; returns the refusal or null.</summary>
    private static IResult? Output(IQueryCollection q, bool formatRequired, out string? format, out string? columns, out string? lang)
    {
        format = Opt(q, "format"); columns = Opt(q, "columns"); lang = Opt(q, "lang");
        if (format is { Length: > 8 }) return Invalid("format");
        if (columns is { Length: > 500 }) return Invalid("columns");
        if (lang is not null && lang is not ("ar" or "en")) return Invalid("lang");
        if (formatRequired && !LedgerReportEndpoints.IsExport(format)) return CompanyConfigurationEndpoints.Error(400, "format_required");
        return null;
    }

    private static ConfigResult<ReportDocument> Failed<T>(ConfigResult<T> r) => new(r.Status, r.Code, null, r.Fields, r.CurrentRevision);

    private static async Task<IResult> AgeingExport(HttpContext http, AccessService access, ReceivablesReadService svc, ReportExportService exporter, TimeProvider clock)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (ChequeReadEndpoints.Unknown(http.Request, AgeingExportParams) is { } u) return Invalid(u);
        var q = http.Request.Query;
        var kind = Opt(q, "kind");
        if (kind is not (ReceivablesReadService.Receivable or ReceivablesReadService.Payable)) return Invalid("kind");
        if (!ChequeReadEndpoints.TryDate(Opt(q, "asOf"), out var asOf)) return Invalid("asOf");
        if (!ChequeReadEndpoints.TryGuid(Opt(q, "partyId"), out var party)) return Invalid("partyId");
        if (!ChequeReadEndpoints.TryGuid(Opt(q, "branchId"), out var branch)) return Invalid("branchId");
        List<int>? bounds = null;
        if (Opt(q, "buckets") is { } b)
        {
            bounds = [];
            foreach (var part in b.Split(','))
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return Invalid("buckets");
                bounds.Add(n);
                if (bounds.Count > AgeingBuckets.MaxBounds) return Invalid("buckets");
            }
        }
        if (Output(q, true, out var format, out var columns, out var lang) is { } bad) return bad;
        var day = asOf ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, columns, $"{kind}-ageing-{Day(day)}", async () =>
        {
            var r = await svc.AgeingAsync(actor.UserId, actor.CompanyId, kind, day, bounds, party, branch, http.RequestAborted);
            return r.IsOk ? ConfigResult<ReportDocument>.Ok(ReceivablesReportDocuments.Ageing(r.Value!, party, branch)) : Failed(r);
        }, lang);
    }

    private static async Task<IResult> Statement(HttpContext http, AccessService access, ReceivablesReadService svc, IStatementEntrySource source, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (ChequeReadEndpoints.Unknown(http.Request, StatementParams) is { } u) return Invalid(u);
        var q = http.Request.Query;
        var kind = Opt(q, "kind");
        if (kind is not (ReceivablesReadService.Receivable or ReceivablesReadService.Payable)) return Invalid("kind");
        if (!ChequeReadEndpoints.TryGuid(Opt(q, "partyId"), out var party) || party is null || party == Guid.Empty) return Invalid("partyId");
        if (Opt(q, "currency") is not { } cur || !CurrencyPattern.IsMatch(cur)) return Invalid("currency");
        if (!ChequeReadEndpoints.TryDate(Opt(q, "from"), out var from) || from is null) return Invalid("from");
        if (!ChequeReadEndpoints.TryDate(Opt(q, "to"), out var to) || to is null) return Invalid("to");
        if (to < from) return CompanyConfigurationEndpoints.Error(400, StatementBuilder.PeriodInvalid);
        if (Output(q, false, out var format, out var columns, out var lang) is { } bad) return bad;
        if (!source.Available) return Results.Json(new { error = "statement_source_not_registered" }, statusCode: 501);

        async Task<ConfigResult<PartyStatement>> BuildAsync()
        {
            var e = await source.EntriesAsync(actor.UserId, actor.CompanyId, kind, party.Value, cur, to.Value, http.RequestAborted);
            if (!e.IsOk) return new ConfigResult<PartyStatement>(e.Status, e.Code, null, e.Fields, e.CurrentRevision);
            try { return ConfigResult<PartyStatement>.Ok(StatementBuilder.Build(party.Value, cur, e.Value!, from.Value, to.Value)); }
            catch (ArgumentException ex) when (ex.Message is StatementBuilder.MixedCurrency or StatementBuilder.PeriodInvalid) { return ConfigResult<PartyStatement>.Fail(ConfigStatus.Conflict, ex.Message); }
        }

        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, columns, $"{kind}-statement-{Day(from.Value)}-{Day(to.Value)}", async () =>
            {
                var s = await BuildAsync();
                return s.IsOk ? ConfigResult<ReportDocument>.Ok(ReceivablesReportDocuments.Statement(s.Value!, kind)) : Failed(s);
            }, lang);
        var r = await BuildAsync();
        return CompanyConfigurationEndpoints.Map(r, s => new
        {
            kind, partyId = s.PartyId, currency = s.Currency, from = Day(s.From), to = Day(s.To), opening = Dec(s.Opening), closing = Dec(s.Closing),
            lines = s.Lines.Select(l => new { date = Day(l.Entry.Date), documentId = l.Entry.DocumentId, reference = l.Entry.Reference, amount = Dec(l.Entry.SignedAmount), balance = Dec(l.RunningBalance) }),
        });
    }
}
