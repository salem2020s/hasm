using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Api.Company;

public static class CashVoucherPostingSetup
{
    /// <summary>Registers the S2b voucher posting service (Phase 3.14, D-522). It is INERT: every operation refuses with <c>cash_posting_not_enabled</c> until both D-214 reviews are recorded for the company.</summary>
    public static IServiceCollection AddHasmCashVoucherPosting(this IServiceCollection services)
    {
        services.AddSingleton(sp => new CashVoucherPostingService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<JournalService>(), sp.GetRequiredService<TimeProvider>()));
        return services;
    }
}
