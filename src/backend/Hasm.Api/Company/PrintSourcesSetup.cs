using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.Company;

/// <summary>
/// LW-M14 M-C setup (INERT until Cloud calls <c>AddHasmPrintSources()</c> right after <c>AddHasmPrintApi()</c>): decorates the registered <see cref="IPrintDocumentSource"/> and <see cref="IPrintDataDictionaryProvider"/> so that
/// stock documents, stocktakes and cash transfers (and any other <see cref="IExtendedPrintSource"/>) print through the existing print route. No route is added. Idempotent.
/// </summary>
public static class PrintSourcesSetup
{
    private sealed class Marker;

    public static IServiceCollection AddHasmPrintSources(this IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(Marker))) return services;
        services.AddSingleton<Marker>();
        services.TryAddSingleton<IPrintLabelResolver, NullPrintLabelResolver>();
        services.AddSingleton<IExtendedPrintSource>(sp => new StockDocumentPrintSource(sp.GetRequiredService<StockDocumentManagementService>(), sp.GetRequiredService<IPrintLabelResolver>()));
        services.AddSingleton<IExtendedPrintSource>(sp => new StocktakePrintSource(sp.GetRequiredService<StocktakeManagementService>(), sp.GetRequiredService<IPrintLabelResolver>()));
        services.AddSingleton<IExtendedPrintSource>(sp => new CashTransferPrintSource(sp.GetRequiredService<CashTransferManagementService>(), sp.GetRequiredService<IPrintLabelResolver>()));
        services.AddSingleton<IExtendedPrintSource>(sp => new Hasm.Infrastructure.PrintTemplates.CommercialSources.ChequePrintSource(sp.GetRequiredService<Hasm.Infrastructure.Cheques.ChequeReadService>(), sp.GetRequiredService<IPrintLabelResolver>()));   // M3 wiring: read-only, IsFinal stays false
        Decorate<IPrintDocumentSource>(services, (inner, sp) => new CompositePrintDocumentSource(inner, sp.GetServices<IExtendedPrintSource>()));
        Decorate<IPrintDataDictionaryProvider>(services, (inner, sp) => new CompositePrintDataDictionaryProvider(inner, sp.GetServices<IExtendedPrintSource>()));
        return services;
    }

    /// <summary>Replaces the LAST registration of <typeparamref name="T"/> by a singleton that wraps the instance the replaced registration would have produced.</summary>
    public static void Decorate<T>(IServiceCollection services, Func<T, IServiceProvider, T> wrap) where T : class
    {
        var existing = services.LastOrDefault(d => d.ServiceType == typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " is not registered: call AddHasmPrintApi() first.");
        services.Remove(existing);
        services.AddSingleton<T>(sp =>
        {
            object inner = existing.ImplementationInstance
                ?? existing.ImplementationFactory?.Invoke(sp)
                ?? ActivatorUtilities.CreateInstance(sp, existing.ImplementationType ?? throw new InvalidOperationException("Unsupported registration."));
            return wrap((T)inner, sp);
        });
    }
}
