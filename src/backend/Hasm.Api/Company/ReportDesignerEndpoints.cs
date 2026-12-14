using System.Globalization;
using System.Text;
using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Api.Hosting;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Api.Company;

/// <summary>DI of the report designer (called from <see cref="Lw6ReportSetup"/>). The nine producer adapters wrap the EXISTING audited report producers. The service needs a real <see cref="IReportDesignStore"/> and <see cref="IReportDesignAudit"/>, which the company migration will bring (docs/evidence/lw-m6/P5/MIGRATION-REQUEST-1.md); until they are registered the endpoints answer 501.</summary>
public static class ReportDesignerSetup
{
    public static IServiceCollection AddHasmReportDesigner(this IServiceCollection services)
    {
        services.AddSingleton<IDesignerAccess>(sp => new AccessDesignerAccess(sp.GetRequiredService<AccessService>()));
        services.AddSingleton<IReportProducer>(sp => new TrialBalanceProducer(sp.GetRequiredService<LedgerReportManagementService>()));
        services.AddSingleton<IReportProducer>(sp => new GeneralLedgerProducer(sp.GetRequiredService<LedgerReportManagementService>()));
        services.AddSingleton<IReportProducer>(sp => new CashMovementProducer(sp.GetRequiredService<LedgerReportManagementService>(), sp.GetRequiredService<CashMovementReportService>()));
        services.AddSingleton<IReportProducer>(sp => new StatementProducer(ReportDefinitions.ProfitAndLoss, StatementKind.ProfitAndLoss, sp.GetRequiredService<FinancialStatementManagementService>()));
        services.AddSingleton<IReportProducer>(sp => new StatementProducer(ReportDefinitions.BalanceSheet, StatementKind.BalanceSheet, sp.GetRequiredService<FinancialStatementManagementService>()));
        services.AddSingleton<IReportProducer>(sp => new StatementProducer(ReportDefinitions.TradingAccount, StatementKind.TradingAccount, sp.GetRequiredService<FinancialStatementManagementService>()));
        services.AddSingleton<IReportProducer>(sp => new BranchSummaryProducer(sp.GetRequiredService<LedgerReportManagementService>()));
        services.AddSingleton<IReportProducer>(sp => new CostCenterSummaryProducer(sp.GetRequiredService<LedgerReportManagementService>()));
        services.AddSingleton<IReportProducer>(sp => new TaxReportProducer(sp.GetRequiredService<TaxReportManagementService>()));
        services.AddSingleton(sp => new ReportProducerRegistry(sp.GetServices<IReportProducer>()));
        services.AddSingleton(new ReportDesignerOptions());
        // resolved only when a real store and audit are registered (the endpoints check first)
        services.AddSingleton(sp => new ReportDesignService(sp.GetRequiredService<IReportDesignStore>(), sp.GetRequiredService<IDesignerAccess>(), sp.GetRequiredService<ReportProducerRegistry>(),
            sp.GetRequiredService<IReportDesignAudit>(), TimeProvider.System, sp.GetRequiredService<ReportDesignerOptions>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/report-designer (Phase 3.25; contract <c>docs/api-contracts/report-designer.md</c>). A design is DATA that post-processes the result of an existing base report for the RUNNING user: the base
/// report's producer authorizes every run, so a design never widens rights and sharing never shares data. No SQL, no free text expressions beyond the closed formula grammar. Every response is <c>no-store</c>; the company is
/// the session's; an unknown body property is refused; bodies are limited to 70,000 bytes. While no real design store is registered every route answers <c>501 report_designer_not_enabled</c>.
/// </summary>
public static class ReportDesignerEndpoints
{
    private const int MaxBody = 70_000;
    private sealed record RunBody(int? Version, Dictionary<string, string>? Filters);
    private sealed record ShareBody(bool Shared);
    private sealed record DisableBody(bool Disabled);

    private static readonly JsonSerializerOptions Strict = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, MaxDepth = 8 };

    public static void MapReportDesignerEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/report-designer").RequireAuthorization();
        g.MapGet("/definitions", Definitions);
        g.MapGet("/designs", List);
        g.MapGet("/designs/{id:guid}", Get);
        // The design itself (a document: up to 64 KiB) has its own limit; every other body is a small action body (16 KiB). All bodies are JSON documents read and parsed strictly by the handler, declared with Accepts.
        g.MapPost("/designs", Save).WithMetadata(new BodyLimit()).Accepts<JsonElement>("application/json");
        g.MapPost("/designs/{id:guid}/versions", NewVersion).WithMetadata(new BodyLimit()).Accepts<JsonElement>("application/json");
        g.MapPost("/designs/{id:guid}/share", Share).WithMetadata(RequestLimits.Action).Accepts<JsonElement>("application/json");
        g.MapPost("/designs/{id:guid}/disable", Disable).WithMetadata(RequestLimits.Action).Accepts<JsonElement>("application/json");
        g.MapPost("/designs/{id:guid}/run", Run).WithMetadata(RequestLimits.Action).Accepts<JsonElement>(true, "application/json");
        g.MapPost("/designs/{id:guid}/export", Export).WithMetadata(RequestLimits.Action).Accepts<JsonElement>(true, "application/json");
    }

    /// <summary>The server-enforced limit of a design body (a request above it is refused by the server before the handler); the handler's own check answers the documented 413.</summary>
    private sealed class BodyLimit : Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata { public long? MaxRequestBodySize => MaxBody + 4096; }

    private static string D(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static bool Enabled(HttpContext http) => http.RequestServices.GetService<IReportDesignStore>() is not null && http.RequestServices.GetService<IReportDesignAudit>() is not null;

    private static async Task<(string? Body, IResult? Failure)> ReadBody(HttpContext http)
    {
        if (http.Request.ContentLength is > MaxBody) return (null, CompanyConfigurationEndpoints.Error(413, "payload_too_large"));
        using var reader = new StreamReader(http.Request.Body, new UTF8Encoding(false, true), false, 4096, true);
        var buffer = new char[MaxBody + 1];
        var read = 0;
        try
        {
            int n;
            while (read < buffer.Length && (n = await reader.ReadAsync(buffer.AsMemory(read), http.RequestAborted)) > 0) read += n;
        }
        catch (DecoderFallbackException) { return (null, CompanyConfigurationEndpoints.Error(400, "design_invalid_json")); }
        return read > MaxBody ? (null, CompanyConfigurationEndpoints.Error(413, "payload_too_large")) : (new string(buffer, 0, read), null);
    }

    private static T? Parse<T>(string? text) where T : class
    {
        try { return string.IsNullOrWhiteSpace(text) ? null : JsonSerializer.Deserialize<T>(text, Strict); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
    }

    private static object Header(ReportDesignHeader h, ReportDesignVersion? v = null) => new
    {
        id = h.Id, nameAr = h.NameAr, nameEn = h.NameEn, baseDefinitionId = h.BaseDefinitionId, visibility = h.Visibility == ReportDesignVisibility.Company ? "company" : "private", disabled = h.Disabled,
        currentVersion = h.CurrentVersion, revision = h.Revision, ownerUserId = h.OwnerUserId,
        version = v is null ? null : new { number = v.Number, schemaVersion = v.SchemaVersion, sha256 = v.Sha256, authorUserId = v.AuthorUserId, createdAtUtc = D(v.CreatedAt), body = JsonSerializer.Deserialize<JsonElement>(v.BodyJson) },
    };

    private static IResult Out(ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)> r) => CompanyConfigurationEndpoints.Map(r, v => Header(v.Header, v.Version), v => v.Header.Revision);

    /// <summary>The ONE entry of every designer handler: session, designer permission (403) BEFORE the 501 "not enabled" answer and before any query, body or format validation.</summary>
    private static async Task<(Guid UserId, Guid CompanyId, IResult? Failure)> Authorize(HttpContext http, AccessService access)
    {
        http.Response.Headers.CacheControl = "no-store";
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return (default, default, failure);
        // permission BEFORE the "not enabled" answer (LW-M6 integration, 403 before 501): a member holding none of the designer codes is refused the same way whether or not the store exists, so the
        // 501 never reveals the feature state to an unauthorized caller; while the codes are not registered in the catalog nobody holds them (an unknown code is denied), so every caller gets 403.
        var designerAccess = http.RequestServices.GetRequiredService<IDesignerAccess>();
        var holdsAny = false;
        foreach (var code in ReportDesignerPermissions.All)
            if (await designerAccess.HoldsAsync(actor!.UserId, actor.CompanyId, code, http.RequestAborted)) { holdsAny = true; break; }
        if (!holdsAny) return (default, default, CompanyConfigurationEndpoints.Error(403, "forbidden"));
        if (!Enabled(http)) return (default, default, CompanyConfigurationEndpoints.Error(501, "report_designer_not_enabled"));
        return (actor!.UserId, actor.CompanyId, null);
    }

    private static async Task<IResult> Gate(HttpContext http, AccessService access, Func<ReportDesignService, Guid, Guid, Task<IResult>> run)
    {
        var (user, company, failure) = await Authorize(http, access);
        if (failure is not null) return failure;
        return await run(http.RequestServices.GetRequiredService<ReportDesignService>(), user, company);
    }

    private static Task<IResult> Definitions(HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
    {
        if (http.Request.Query.Count > 0) return Invalid("query");
        var r = await svc.DiscoverAsync(user, company, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, list => new
        {
            reports = list.Select(d => new
            {
                id = d.Id, titleAr = d.TitleAr, titleEn = d.TitleEn, formats = d.Formats,
                parameters = d.Parameters.Select(p => new { name = p.Name, kind = p.Kind, required = p.Required, titleAr = p.TitleAr, titleEn = p.TitleEn }),
                columns = d.Columns.Select(c => new { key = c.Key, titleAr = c.TitleAr, titleEn = c.TitleEn, type = c.Type.ToString().ToLowerInvariant(), @default = c.Default }),
            }),
            limits = new { maxBodyBytes = ReportDesignCodec.MaxBytes, maxColumns = ReportDesignValidator.MaxColumns, maxFormulas = ReportDesignValidator.MaxFormulas, maxGroupBy = ReportDesignValidator.MaxGroupBy, maxRows = ReportDesignEngine.DefaultMaxRows,
                maxFormulaLength = FormulaLimits.MaxLength, functions = new[] { "round", "abs", "min", "max", "sum", "avg", "count", "if" }, chartTypes = new[] { "bar", "line", "pie" } },
        });
    });

    private static Task<IResult> List(HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
        http.Request.Query.Count > 0 ? Invalid("query")
        : CompanyConfigurationEndpoints.Map(await svc.ListAsync(user, company, http.RequestAborted), l => new { designs = l.Select(h => Header(h)) }));

    private static Task<IResult> Get(Guid id, HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
    {
        // the version is read from the query HERE, after the permission (L-12: a bound `int?` made `?version=abc` a framework 400 before the 403)
        if (http.Request.Query.Keys.Any(k => k != "version")) return Invalid("query");
        int? version = null;
        if (http.Request.Query["version"].ToString() is { Length: > 0 } vs)
        {
            if (!int.TryParse(vs, NumberStyles.None, CultureInfo.InvariantCulture, out var vn) || vn < 1) return Invalid("version");
            version = vn;
        }
        return Out(await svc.GetAsync(user, company, id, version, http.RequestAborted));
    });

    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    private static Task<IResult> Save(HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
    {
        var (body, bad) = await ReadBody(http);
        if (bad is not null) return bad;
        var r = await svc.SaveAsync(user, company, body, http.RequestAborted);
        return r.IsOk ? new Created(Out(r)) : Out(r);
    });

    /// <summary>201 carrying the same body and ETag as the inner result.</summary>
    private sealed class Created(IResult inner) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext) { httpContext.Response.StatusCode = 201; return inner.ExecuteAsync(httpContext); }
    }

    private static Task<IResult> NewVersion(Guid id, HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
    {
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        if (expected is null) return CompanyConfigurationEndpoints.Error(428, "precondition_required");
        var (body, bad) = await ReadBody(http);
        if (bad is not null) return bad;
        return Out(await svc.NewVersionAsync(user, company, id, (int)Math.Min(expected.Value, int.MaxValue), body, http.RequestAborted));
    });

    private static Task<IResult> Share(Guid id, HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
    {
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        if (expected is null) return CompanyConfigurationEndpoints.Error(428, "precondition_required");
        var (text, bad) = await ReadBody(http);
        if (bad is not null) return bad;
        if (Parse<ShareBody>(text) is not { } b) return CompanyConfigurationEndpoints.Error(400, "design_invalid_json");
        var r = await svc.SetSharedAsync(user, company, id, (int)Math.Min(expected.Value, int.MaxValue), b.Shared, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, h => Header(h), h => h.Revision);
    });

    private static Task<IResult> Disable(Guid id, HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
    {
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        if (expected is null) return CompanyConfigurationEndpoints.Error(428, "precondition_required");
        var (text, bad) = await ReadBody(http);
        if (bad is not null) return bad;
        if (Parse<DisableBody>(text) is not { } b) return CompanyConfigurationEndpoints.Error(400, "design_invalid_json");
        var r = await svc.SetDisabledAsync(user, company, id, (int)Math.Min(expected.Value, int.MaxValue), b.Disabled, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, h => Header(h), h => h.Revision);
    });

    private static string Cell(object? v, ReportColumnType type) => CsvReportRenderer.Text(v, type);

    private static object? JsonCell(object? v, ReportColumnType type) => v switch
    {
        null => null,
        bool b => b,
        LocalizedText t => new { ar = t.Ar, en = t.En },
        _ => Cell(v, type),
    };

    private static Task<IResult> Run(Guid id, HttpContext http, AccessService access) => Gate(http, access, async (svc, user, company) =>
    {
        if (http.Request.Query.Count > 0) return Invalid("query");
        var (text, bad) = await ReadBody(http);
        if (bad is not null) return bad;
        var b = string.IsNullOrWhiteSpace(text) ? new RunBody(null, null) : Parse<RunBody>(text);
        if (b is null) return CompanyConfigurationEndpoints.Error(400, "design_invalid_json");
        // Review M-1: the run delivers the COMPLETE base result (up to the row cap), so it passes the same admission control as a file export (SA-06) and is audited BEFORE any data is returned.
        var (admission, slot, retryAfter) = http.RequestServices.GetRequiredService<ExportGate>().TryEnter(user);
        if (slot is null)
        {
            http.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
            return CompanyConfigurationEndpoints.Error(429, admission == ExportAdmission.RateLimited ? "export_rate_limited" : "export_busy");
        }
        using var _ = slot;
        var r = await svc.RunAsync(user, company, id, b.Version, b.Filters, http.RequestAborted);
        if (!r.IsOk) return CompanyConfigurationEndpoints.Map(r, _ => new { });
        await using var source = r.Value!.Source;
        var res = r.Value.Result;
        // the audit document only carries identity, filters and row count; the base document is disposed once, through `source` above
        await http.RequestServices.GetRequiredService<ReportExportService>().AuditInlineDeliveryAsync(company, user, ReportDesignExport.ToDocument(r.Value!), http.RequestAborted);
        var types = res.Columns.Select(c => c.Type).ToArray();
        return Results.Json(new
        {
            design = Header(r.Value.Header), versionNumber = r.Value.Version.Number, baseReport = new { id = r.Value.Body.BaseDefinitionId, titleAr = source.TitleAr, titleEn = source.TitleEn }, sourceRows = res.SourceRows,
            columns = res.Columns.Select(c => new { key = c.Key, titleAr = c.TitleAr, titleEn = c.TitleEn, type = c.Type.ToString().ToLowerInvariant() }),
            rows = res.Rows.Select(row => new { kind = row.Kind.ToString().ToLowerInvariant(), level = row.Level, cells = row.Cells.Select((v, i) => JsonCell(v, types[i])) }),
            notices = source.Notices.Select(n => new { code = n.Code, textAr = n.TextAr, textEn = n.TextEn }),
            chart = res.Chart is null ? null : new
            {
                type = res.Chart.Type, titleAr = res.Chart.TitleAr, titleEn = res.Chart.TitleEn, categoryKey = res.Chart.CategoryKey, categories = res.Chart.Categories,
                series = res.Chart.Series.Select(s => new { key = s.Key, titleAr = s.TitleAr, titleEn = s.TitleEn, values = s.Values.Select(v => v is null ? null : Cell(v, res.Columns.First(c => c.Key == s.Key).Type)) }),
            },
        });
    });

    private static async Task<IResult> Export(Guid id, string? format, string? columns, string? lang, HttpContext http, AccessService access, ReportExportService exporter)
    {
        var (user, company, failure) = await Authorize(http, access);
        if (failure is not null) return failure;
        if (http.Request.Query.Keys.Any(k => k is not ("format" or "columns" or "lang"))) return Invalid("query");
        if (string.IsNullOrWhiteSpace(format)) return CompanyConfigurationEndpoints.Error(400, "format_required");
        if (lang is not null and not ("ar" or "en")) return Invalid("lang");
        var (text, bad) = await ReadBody(http);
        if (bad is not null) return bad;
        var b = string.IsNullOrWhiteSpace(text) ? new RunBody(null, null) : Parse<RunBody>(text);
        if (b is null) return CompanyConfigurationEndpoints.Error(400, "design_invalid_json");
        var svc = http.RequestServices.GetRequiredService<ReportDesignService>();
        return await LedgerReportEndpoints.ExportAsync(http, exporter, company, user, format, columns, "report-design-" + id.ToString("N")[..8], async () =>
        {
            var r = await svc.RunAsync(user, company, id, b.Version, b.Filters, http.RequestAborted);
            return r.IsOk ? ConfigResult<ReportDocument>.Ok(ReportDesignExport.ToDocument(r.Value!)) : new ConfigResult<ReportDocument>(r.Status, r.Code, null, r.Fields, r.CurrentRevision);
        }, lang);
    }
}
