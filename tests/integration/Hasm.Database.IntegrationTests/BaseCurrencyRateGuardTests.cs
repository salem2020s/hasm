using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;

namespace Hasm.Database.IntegrationTests;

/// <summary>PKG-FIN-05a (F-333): a base-currency change is refused while exchange rates quoted against the old base (or open foreign-currency drafts) exist.</summary>
public class BaseCurrencyRateGuardTests : JournalTestBase
{
    private CompanyConfigurationService Config() => MakeService(Company, new ThreeCurrencyTestPolicy(), new FinancialHistoryGuard([new JournalFinancialHistoryProbe()]));

    [PostgresFact]
    public async Task BaseChange_WithRates_Refused()
    {
        await PrepareJournal();   // base JOD, a USD rate (quoted in JOD) exists
        var r = await Config().SetCurrencyAsync(Admin.Id, Company.Id, "EUR", 1, true, true);
        Assert.Equal((ConfigStatus.Conflict, "base_currency_has_rates"), (r.Status, r.Code));
        Assert.Equal("JOD", await Sql<string>($"SELECT {Cc.Code} FROM {Cc.Table} WHERE {Cc.IsBase}"));
    }

    [PostgresFact]
    public async Task BaseChange_OnlyRatesOfTheNewBase_NoDrafts_Allowed()
    {
        await PrepareJournal();   // the only rate row is for USD, which becomes the base (the base has the implicit rate 1)
        var r = await Config().SetCurrencyAsync(Admin.Id, Company.Id, "USD", 1, true, true);
        Assert.Equal(ConfigStatus.Ok, r.Status);
        Assert.Equal("USD", await Sql<string>($"SELECT {Cc.Code} FROM {Cc.Table} WHERE {Cc.IsBase}"));
    }

    [PostgresFact]
    public async Task BaseChange_WithForeignDraft_Refused()
    {
        await PrepareJournal();
        await Draft(Entry("2026-03-10", Dr(UsdOnly.Id, 100m, "USD"), Cr(Sales.Id, 71m)));
        var r = await Config().SetCurrencyAsync(Admin.Id, Company.Id, "USD", 1, true, true);
        Assert.Equal((ConfigStatus.Conflict, "base_currency_has_open_foreign_drafts"), (r.Status, r.Code));
        Assert.Equal("JOD", await Sql<string>($"SELECT {Cc.Code} FROM {Cc.Table} WHERE {Cc.IsBase}"));
    }
}
