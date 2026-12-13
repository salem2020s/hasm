using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;

namespace Hasm.Api.Company;

/// <summary>The principal of the CURRENT request for the print lifecycle: user and company from the server-side session, permissions read from the database. Scoped; empty until <see cref="PrintGate"/> fills it.</summary>
public sealed class HttpPrintPrincipalSource : IPrintTemplatePrincipalSource
{
    public PrintTemplatePrincipal? Current { get; internal set; }
}

/// <summary>
/// Phase 3.26 P3 setup (<c>AddHasmPrintApi</c>, <c>MapHasmPrintApi</c>). INERT until Cloud calls both from Program.cs (see WIRING-REQUEST.md). Even when wired, every endpoint answers <c>501 print_not_enabled</c> while one of the four
/// <c>company.printtemplates.*</c> permissions is not registered in the <see cref="PermissionCatalog"/> (it is registered by the activation slice, in no preset): nothing can be granted before that.
/// </summary>
public static class PrintSetup
{
    public static IServiceCollection AddHasmPrintApi(this IServiceCollection services)
    {
        services.AddSingleton(sp => new PrintTemplateService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IPrintDataDictionaryProvider>(new PrintDocumentDictionaries());
        services.AddSingleton<IPrintTemplatePort>(sp => new PrintTemplateServicePort(sp.GetRequiredService<PrintTemplateService>()));
        services.AddSingleton<IPrintTemplateCatalog>(sp => new PrintTemplateServiceCatalog(sp.GetRequiredService<PrintTemplateService>()));
        services.AddSingleton<IPrintDocumentSource>(sp => new ServicePrintDocumentSource(sp.GetRequiredService<JournalService>(), sp.GetRequiredService<CashVoucherService>()));
        services.AddScoped<HttpPrintPrincipalSource>();
        services.AddScoped<IPrintTemplatePrincipalSource>(sp => sp.GetRequiredService<HttpPrintPrincipalSource>());
        services.AddScoped(sp => new PrintTemplateLifecycle(sp.GetRequiredService<IPrintTemplatePort>(), sp.GetRequiredService<IPrintTemplatePrincipalSource>(), sp.GetRequiredService<IPrintDataDictionaryProvider>()));
        services.AddScoped(sp => new DocumentPrintService(sp.GetRequiredService<IPrintTemplatePort>(), sp.GetRequiredService<IPrintTemplateCatalog>(), sp.GetRequiredService<IPrintDocumentSource>(),
            sp.GetRequiredService<PrintTemplateLifecycle>(), sp.GetRequiredService<IPrintTemplatePrincipalSource>(), sp.GetRequiredService<IPrintDataDictionaryProvider>()));
        return services;
    }

    public static void MapHasmPrintApi(this WebApplication app)
    {
        app.MapPrintTemplateEndpoints();
        app.MapPrintEndpoints();
    }
}

/// <summary>Request-level helpers shared by the print endpoints: the enablement gate, the principal and strict body reading.</summary>
internal static class PrintGate
{
    internal static readonly string[] AllPermissions = [PrintTemplatePermissions.Design, PrintTemplatePermissions.Publish, PrintTemplatePermissions.Retire, PrintTemplatePermissions.Print];

    internal static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    /// <summary>True when all four permissions exist in the catalog (the activation slice registered them).</summary>
    internal static bool Enabled(PermissionCatalog? catalog = null)
    {
        catalog ??= PermissionCatalog.Default;
        return AllPermissions.All(p => catalog.TryGet(p, out _));
    }

    /// <summary>501 while not enabled; 401/409 from the session; otherwise fills the scoped principal source and returns the actor.</summary>
    internal static async Task<(AccessEndpoints.Actor? Actor, IResult? Failure)> Begin(HttpContext http, AccessService access, HttpPrintPrincipalSource principals)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!Enabled()) return (null, Error(501, "print_not_enabled"));
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return (null, failure);
        var effective = await access.GetEffectivePermissionsAsync(actor!.UserId, actor.CompanyId, http.RequestAborted);
        var held = AllPermissions.Where(p => effective.Has(p, ScopeTarget.Company)).ToHashSet(StringComparer.Ordinal);
        principals.Current = new PrintTemplatePrincipal(actor.UserId, actor.CompanyId, held);
        return (actor, null);
    }

    internal static string? Unknown(HttpRequest r, string[] allowed) => r.Query.Keys.FirstOrDefault(k => !allowed.Contains(k, StringComparer.Ordinal));

    internal static IResult Invalid(string field, string code = "invalid") => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code } } }, statusCode: 400);

    /// <summary>Reads a JSON object body that may carry ONLY the listed properties (anything else, duplicates, a non-object or malformed JSON is 400).</summary>
    internal static async Task<(JsonDocument? Doc, IResult? Failure)> ReadObject(HttpContext http, string[] allowed)
    {
        JsonDocument doc;
        try { doc = await JsonDocument.ParseAsync(http.Request.Body, new JsonDocumentOptions { MaxDepth = 40, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow }, http.RequestAborted); }
        catch (JsonException) { return (null, Invalid("body", "malformed")); }
        if (doc.RootElement.ValueKind != JsonValueKind.Object) { doc.Dispose(); return (null, Invalid("body", "not_object")); }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            if (!seen.Add(p.Name)) { doc.Dispose(); return (null, Invalid(p.Name, "duplicate")); }
            if (!allowed.Contains(p.Name, StringComparer.Ordinal)) { doc.Dispose(); return (null, Invalid(p.Name, "unknown_property")); }
        }
        return (doc, null);
    }

    internal static string PaperName(PaperSize p) => p switch { PaperSize.A4 => "a4", PaperSize.A5 => "a5", _ => "thermal" };
    internal static bool TryPaper(string? s, out PaperSize? p) { p = s switch { "a4" => PaperSize.A4, "a5" => PaperSize.A5, "thermal" => PaperSize.Thermal, _ => null }; return s is null || p is not null; }
}
