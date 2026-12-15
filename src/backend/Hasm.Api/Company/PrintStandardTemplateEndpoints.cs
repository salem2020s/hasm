using System.Text.Json;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.Company;

/// <summary>
/// LW-M14 M-D: /api/v1/company/print/standard-templates (functions only until Cloud wires them): a read-only catalogue of ready layouts and their bodies, permission <c>company.printtemplates.design</c>.
/// Nothing is created, saved or published by these routes: the body is saved through the EXISTING template create and publish endpoints. 501 <c>print_not_enabled</c> until the print permissions are registered.
/// </summary>
public static class PrintStandardTemplateEndpoints
{
    private sealed class CommercialPrintSourceMarker;

    /// <summary>Registers the permission-aware label resolver and the commercial print source. Call after <c>AddHasmPrintSources()</c>; the label resolver REPLACES the default id-only one.</summary>
    public static IServiceCollection AddHasmCommercialPrintSource(this IServiceCollection services)
    {
        // Idempotent (like AddHasmPrintSources): Program.cs registers it and a host that composes it again must not register a second commercial source, which the composite refuses.
        if (services.Any(d => d.ServiceType == typeof(CommercialPrintSourceMarker))) return services;
        services.AddSingleton<CommercialPrintSourceMarker>();
        services.Replace(ServiceDescriptor.Singleton<IPrintLabelResolver>(sp => new PermissionAwarePrintLabelResolver(
            sp.GetRequiredService<Hasm.Infrastructure.Access.AccessService>(), sp.GetRequiredService<Hasm.Infrastructure.CompanyConfiguration.ChartOfAccountsManagementService>(),
            sp.GetRequiredService<Hasm.Infrastructure.Parties.PartyManagementService>(), sp.GetRequiredService<Hasm.Infrastructure.Inventory.InventoryManagementService>(),
            sp.GetRequiredService<Hasm.Infrastructure.Inventory.CompanyInventoryService>(), sp.GetRequiredService<Hasm.Infrastructure.CompanyConfiguration.WarehouseManagementService>(),
            sp.GetRequiredService<Hasm.Infrastructure.CompanyConfiguration.BranchManagementService>())));
        services.AddSingleton<IExtendedPrintSource>(sp => new CommercialDocumentPrintSource(sp.GetRequiredService<Hasm.Infrastructure.Commercial.CommercialDocumentManagementService>(), sp.GetRequiredService<IPrintLabelResolver>()));
        return services;
    }

    public static void MapPrintStandardTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/print/standard-templates").RequireAuthorization();
        g.MapGet("", List);
        g.MapGet("/{documentType}/{paper}/{language}", Get);
    }

    private static async Task<IResult?> Gate(HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals)
    {
        var (_, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (principals.Current is null || !principals.Current.Permissions.Contains(PrintTemplatePermissions.Design)) return PrintGate.Error(403, "forbidden");
        if (http.Request.Query.Count > 0) return PrintGate.Invalid(http.Request.Query.Keys.First(), "unknown_parameter");
        return null;
    }

    private static async Task<IResult> List(HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals)
    {
        if (await Gate(http, access, principals) is { } refused) return refused;
        return Results.Json(new { items = StandardPrintTemplates.List().Select(t => new { documentType = t.DocumentType, paper = t.Paper, language = t.Language, version = t.Version }) });
    }

    private static async Task<IResult> Get(string documentType, string paper, string language, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals)
    {
        if (await Gate(http, access, principals) is { } refused) return refused;
        if (!PrintDataDictionary.IsPath(documentType)) return PrintGate.Invalid("documentType");
        if (StandardPrintTemplates.Body(documentType, paper, language) is not { } body) return PrintGate.Error(404, "standard_template_not_found");
        using var doc = JsonDocument.Parse(body);
        return Results.Json(new { documentType, paper, language, version = StandardPrintTemplates.Version, body = doc.RootElement.Clone() });
    }
}
