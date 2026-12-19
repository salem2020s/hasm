using System.Globalization;
using System.Text.Json;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Api;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Api.Company;

/// <summary>
/// Phase 3.20 reconciliation management API (contract <c>docs/api-contracts/bank-reconciliation.md</c>): a thin HTTP layer over <see cref="ReconciliationSessionManager"/>. The manager's codes are mapped one to one.
/// Company and actor come ONLY from the server session; unknown query/body properties are refused; every response is <c>no-store</c>. There is NO close route, NO decide-line route and no MT940/CAMT upload.
/// </summary>
public static class BankReconciliationEndpoints
{
    private const string Base = "/api/v1/company/bank-reconciliation";
    private sealed class JsonBodyLimit : Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata { public long? MaxRequestBodySize => ReconGate.MaxJsonBytes; }
    private sealed class StatementBodyLimit : Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata { public long? MaxRequestBodySize => Hasm.Infrastructure.BankReconciliation.ReconciliationSessionManager.MaxSourceBytes; }
    private static readonly string[] NoQuery = [];
    private static readonly string[] SuggestQuery = ["dateWindowDays", "maxGroupSize", "allowPartial"];
    private static readonly string[] PageQuery = ["limit", "offset"];
    private static readonly string[] FlagQuery = ["bankAccountId", "onlyOpen"];
    private static readonly string[] CsvTypes = ["text/csv", "application/csv", "text/plain", "application/octet-stream"];

    public static void MapBankReconciliationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Base).RequireAuthorization();
        g.MapPost("/accounts/{bankAccountId:guid}/sessions", OpenSession).WithMetadata(new JsonBodyLimit());
        g.MapGet("/sessions/{sessionId:guid}", GetSession);
        g.MapPost("/accounts/{bankAccountId:guid}/statements", ImportStatement).WithMetadata(new StatementBodyLimit());
        g.MapGet("/accounts/{bankAccountId:guid}/statement-lines/unmatched", UnmatchedLines);
        g.MapGet("/accounts/{bankAccountId:guid}/suggestions", Suggestions);
        g.MapGet("/accounts/{bankAccountId:guid}/difference", Difference);
        g.MapPost("/sessions/{sessionId:guid}/matches", Match).WithMetadata(new JsonBodyLimit());
        g.MapPost("/matches/{matchId:guid}/void", VoidMatch).WithMetadata(new JsonBodyLimit());
        g.MapPost("/sessions/{sessionId:guid}/review", Review).WithMetadata(new JsonBodyLimit());
        g.MapGet("/flags", Flags);
        g.MapPost("/flags/{flagId:guid}/acknowledge", Acknowledge).WithMetadata(new JsonBodyLimit());
    }

    private static async Task<IResult?> Prologue(HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, string permission, string[] allowedQuery, bool noBody)
    {
        var (p, failure) = await ReconGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (ReconGate.Require(p!, permission) is { } denied) return denied;
        if (ReconGate.Unknown(http.Request, allowedQuery) is { } u) return ReconGate.Invalid(u);
        if (noBody && await ReconGate.HasBody(http)) return ReconGate.Invalid("body", "not_allowed");
        return null;
    }

    private static async Task<IResult> OpenSession(Guid bankAccountId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr, IReconciliationPort port)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.Match, NoQuery, true) is { } stop) return stop;
        var r = await mgr.OpenSessionAsync(bankAccountId, http.RequestAborted);
        if (!r.IsOk && r.Status == ConfigStatus.Conflict && r.Code == "session_already_open")
        {
            // C2 R-1: name the open session of THIS account (company and account scoped read; the caller already holds the Match permission)
            var existing = await port.FindOpenSessionIdAsync(principals.Current!.CompanyId, bankAccountId, http.RequestAborted);
            return Results.Json(new { error = "session_already_open", existingSessionId = existing }, statusCode: 409);
        }
        if (!r.IsOk) return CompanyConfigurationEndpoints.Map(r, _ => new { });
        http.Response.Headers.Location = $"{Base}/sessions/{r.Value!.Id:D}";
        http.Response.Headers.ETag = $"\"{r.Value.Revision}\"";
        return Results.Json(ReconciliationApiBodies.Session(r.Value), statusCode: 201);
    }

    private static async Task<IResult> GetSession(Guid sessionId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, IReconciliationPort port)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.View, NoQuery, false) is { } stop) return stop;
        var s = await port.GetSessionAsync(principals.Current!.CompanyId, sessionId, http.RequestAborted);
        if (s is null) return ReconGate.Error(404, "session_not_found");
        return new CompanyConfigurationEndpoints.EtagResult(s.Revision, ReconciliationApiBodies.Session(s));
    }

    private static async Task<IResult> ImportStatement(Guid bankAccountId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr, IReconciliationPort port)
    {
        var (p, failure) = await ReconGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (ReconGate.Require(p!, ReconciliationPermissions.Import) is { } denied) return denied;
        if (ReconGate.Unknown(http.Request, NoQuery) is { } u) return ReconGate.Invalid(u);
        if (!StatementSourceStoreProbe.IsConfigured(http.RequestServices.GetService<IStatementSourceStore>())) return ReconGate.Error(501, "statement_source_store_not_configured");
        var type = (http.Request.ContentType ?? "").Split(';')[0].Trim().ToLowerInvariant();
        if (!CsvTypes.Contains(type)) return ReconGate.Error(415, "unsupported_media_type");
        var bytes = await ReconGate.ReadBounded(http, (int)ReconciliationSessionManager.MaxSourceBytes);
        if (bytes is null) return ReconGate.Error(413, "payload_too_large");
        var r = await mgr.ImportStatementAsync(bankAccountId, bytes, http.RequestAborted);
        if (!r.IsOk && r.Status == ConfigStatus.Conflict && r.Code == "statement_file_already_imported")
        {
            // C2 R-4: name the ORIGINAL import (id and time) found by the hash the server computes from the same bytes; company and account scoped
            var original = await port.FindImportByFileAsync(p!.CompanyId, bankAccountId, BankReconciliationService.FileHash(bytes), http.RequestAborted);
            return Results.Json(new { error = "statement_file_already_imported", importId = original?.ImportId, importedAtUtc = original?.ImportedAtUtc }, statusCode: 409);
        }
        if (!r.IsOk) return CompanyConfigurationEndpoints.Map(r, _ => new { });
        return Results.Json(ReconciliationApiBodies.Import(r.Value!), statusCode: r.Value!.Created > 0 ? 201 : 200);
    }

    private static bool TryPage(HttpRequest q, out int limit, out int offset)
    {
        limit = 200; offset = 0;
        if (q.Query.ContainsKey("limit") && (!int.TryParse(q.Query["limit"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > 1000)) return false;
        if (q.Query.ContainsKey("offset") && (!int.TryParse(q.Query["offset"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0)) return false;
        return true;
    }

    private static async Task<IResult> UnmatchedLines(Guid bankAccountId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, IReconciliationPort port)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.View, PageQuery, false) is { } stop) return stop;
        if (!TryPage(http.Request, out var limit, out var offset)) return ReconGate.Invalid("limit");
        var all = await port.UnmatchedStatementLinesAsync(principals.Current!.CompanyId, bankAccountId, http.RequestAborted);
        var page = all.OrderBy(l => l.Date).ThenBy(l => l.Id).Skip(offset).Take(limit).Select(ReconciliationApiBodies.StatementLine);
        return Results.Json(new { items = page, total = all.Count, limit, offset });
    }

    private static async Task<IResult> Suggestions(Guid bankAccountId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.View, SuggestQuery, false) is { } stop) return stop;
        var q = http.Request.Query;
        int window = 3, group = 2; var partial = false;
        if (q.ContainsKey("dateWindowDays") && (!int.TryParse(q["dateWindowDays"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out window) || window > 31)) return ReconGate.Invalid("dateWindowDays");
        if (q.ContainsKey("maxGroupSize") && (!int.TryParse(q["maxGroupSize"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out group) || group is < 1 or > 6)) return ReconGate.Invalid("maxGroupSize");
        if (q.ContainsKey("allowPartial") && !bool.TryParse(q["allowPartial"].ToString(), out partial)) return ReconGate.Invalid("allowPartial");
        var r = await mgr.SuggestAsync(bankAccountId, new MatchParameters(window, group, partial), http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, v => new { items = v.Select(ReconciliationApiBodies.Suggestion) });
    }

    private static async Task<IResult> Difference(Guid bankAccountId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.View, NoQuery, false) is { } stop) return stop;
        var r = await mgr.DifferenceAsync(bankAccountId, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, v => new { items = v.Select(ReconciliationApiBodies.Difference) });
    }

    private static async Task<IResult> Match(Guid sessionId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr)
    {
        var (p, failure) = await ReconGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (ReconGate.Require(p!, ReconciliationPermissions.Match) is { } denied) return denied;
        if (ReconGate.Unknown(http.Request, NoQuery) is { } u) return ReconGate.Invalid(u);
        var (doc, bad) = await ReconGate.ReadObject(http, ["statementLineId", "journalLineId", "amount"]);
        if (bad is not null) return bad;
        using (doc)
        {
            var o = doc!.RootElement;
            if (!ReconGate.TryGuid(o, "statementLineId", out var line)) return ReconGate.Invalid("statementLineId");
            if (!ReconGate.TryGuid(o, "journalLineId", out var journal)) return ReconGate.Invalid("journalLineId");
            if (!o.TryGetProperty("amount", out var a) || a.ValueKind != JsonValueKind.Number || !a.TryGetDecimal(out var amount)) return ReconGate.Invalid("amount");
            var r = await mgr.MatchAsync(sessionId, line, journal, amount, http.RequestAborted);
            if (!r.IsOk) return CompanyConfigurationEndpoints.Map(r, _ => new { });
            return Results.Json(ReconciliationApiBodies.Match(r.Value!), statusCode: 201);
        }
    }

    private static async Task<IResult> VoidMatch(Guid matchId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.Match, NoQuery, true) is { } stop) return stop;
        var r = await mgr.UnmatchAsync(matchId, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, ReconciliationApiBodies.Match);
    }

    private static async Task<IResult> Review(Guid sessionId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.Review, NoQuery, true) is { } stop) return stop;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var revision)) return ReconGate.Invalid("If-Match");
        if (revision is null) return ReconGate.Error(428, "precondition_required");
        var r = await mgr.ReviewAsync(sessionId, revision.Value, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, ReconciliationApiBodies.Review, v => v.Session.Revision);
    }

    private static async Task<IResult> Flags(HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, IReconciliationPort port)
    {
        if (await Prologue(http, access, principals, ReconciliationPermissions.View, FlagQuery, false) is { } stop) return stop;
        var q = http.Request.Query;
        Guid? account = null; var onlyOpen = true;
        if (q.ContainsKey("bankAccountId")) { if (!Guid.TryParse(q["bankAccountId"].ToString(), out var a) || a == Guid.Empty) return ReconGate.Invalid("bankAccountId"); account = a; }
        if (q.ContainsKey("onlyOpen") && !bool.TryParse(q["onlyOpen"].ToString(), out onlyOpen)) return ReconGate.Invalid("onlyOpen");
        var flags = await port.ListFlagsAsync(principals.Current!.CompanyId, account, onlyOpen, http.RequestAborted);
        return Results.Json(new { items = flags.Take(500).Select(ReconciliationApiBodies.Flag), total = flags.Count });
    }

    private static async Task<IResult> Acknowledge(Guid flagId, HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals, ReconciliationSessionManager mgr)
    {
        var (p, failure) = await ReconGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (ReconGate.Require(p!, ReconciliationPermissions.AcknowledgeFlag) is { } denied) return denied;
        if (ReconGate.Unknown(http.Request, NoQuery) is { } u) return ReconGate.Invalid(u);
        var (doc, bad) = await ReconGate.ReadObject(http, ["note"]);
        if (bad is not null) return bad;
        using (doc)
        {
            if (!doc!.RootElement.TryGetProperty("note", out var n) || n.ValueKind != JsonValueKind.String) return ReconGate.Invalid("note");
            var note = n.GetString()!.Trim();
            if (note.Length is < 1 or > 500) return ReconGate.Invalid("note", "length");
            var r = await mgr.AcknowledgeReversalAsync(flagId, note, http.RequestAborted);
            return CompanyConfigurationEndpoints.Map(r, ReconciliationApiBodies.Flag);
        }
    }
}
