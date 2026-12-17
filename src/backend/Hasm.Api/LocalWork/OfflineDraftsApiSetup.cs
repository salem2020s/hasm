using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.OfflineDrafts;

namespace Hasm.Api.LocalWork;

/// <summary>
/// Q-L17: wiring of the offline-draft DRY-RUN endpoints (docs/api-contracts/offline-drafts.md, LB-3 REQUEST-001 items 1 and 2). The service reads and never writes (no document, audit, counter, stock or ledger row) and adds no permission code
/// (it reuses the commercial/purchasing/sales create and update permissions per type, branch scoped). The licence-expired rule (<c>OfflineDraftService.ApprovalLicenseGate</c>) belongs to the approve path only and is NOT called here (D-569 untouched).
/// </summary>
public static class OfflineDraftsApiSetup
{
    public static IServiceCollection AddHasmOfflineDrafts(this IServiceCollection services)
    {
        services.AddSingleton(sp => new OfflineDraftService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>()));
        return services;
    }

    public static void MapHasmOfflineDrafts(this WebApplication app) => app.MapOfflineDraftsEndpoints();
}
