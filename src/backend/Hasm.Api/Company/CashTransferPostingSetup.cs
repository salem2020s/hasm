using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Api.Company;

public static class CashTransferPostingSetup
{
    /// <summary>Registers the S3b transfer posting service (Phase 3.14). It is INERT: every operation refuses with <c>cash_posting_not_enabled</c> until both D-214 reviews are recorded for the company.</summary>
    public static IServiceCollection AddHasmCashTransferPosting(this IServiceCollection services)
    {
        services.AddSingleton(sp => new CashTransferPostingService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<JournalService>(), sp.GetRequiredService<TimeProvider>()));
        return services;
    }
}
