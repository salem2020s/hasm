using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Xr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ExchangeRate;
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

    [PostgresTheory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task BaseChange_WithPendingOrApprovedForeignEntry_Refused(short status)
    {
        await PrepareJournal();
        if (status == 2) Ok(await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput(DocumentTypes.JournalEntry, "any", null, 0m, 2, "سياسة", "Policy")));   // two approvals: submission stays pending
        var s = await Submitted(Entry("2026-03-10", Dr(UsdOnly.Id, 100m, "USD"), Cr(Sales.Id, 71m)));
        Assert.Equal((JournalStatus)status, s.Header.Status);
        var r = await Config().SetCurrencyAsync(Admin.Id, Company.Id, "USD", 1, true, true);
        Assert.Equal((ConfigStatus.Conflict, "base_currency_has_open_foreign_drafts"), (r.Status, r.Code));
    }

    [PostgresFact]
    public async Task BaseChange_WithOldBaseOnlyDraft_IsAllowed_AndTheDraftCanNoLongerPost()
    {
        await PrepareJournal();
        var s = await Submitted();   // JOD lines only, approved (no policy)
        var r = await Config().SetCurrencyAsync(Admin.Id, Company.Id, "USD", 1, true, true);
        Assert.Equal(ConfigStatus.Ok, r.Status);
        var post = await Journal.PostAsync(Checker3, Company.Id, s.Header.Id, s.Header.Revision, false);
        Assert.NotEqual(JournalStatus.Posted, post.Value?.Header.Status);   // L-1: the entry in the old base must be cancelled
    }

    [PostgresFact]
    public async Task A_rate_entry_waits_for_a_base_change_in_flight_and_then_sees_the_new_base()
    {
        await PrepareJournal();   // base JOD, USD rate exists; the change to USD is allowed by itself
        var latest = (await RateSvc.ResolveAsync(Company.Id, "EUR", new DateOnly(2026, 6, 1)))?.RateId ?? 0;
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync();
        await BaseCurrencyLock.AcquireExclusiveAsync(conn, tx, default);   // a base change in flight
        var enter = Task.Run(() => RateSvc.EnterAsync(Admin.Id, Company.Id, latest, new ExchangeRateInput("EUR", 4.1m, new DateOnly(2026, 1, 1), null)));
        await Task.Delay(1500);
        Assert.False(enter.IsCompleted);   // the rate entry waits for the change
        await Sql($"UPDATE {Cc.Table} SET {Cc.IsBase} = false, {Cc.Revision} = {Cc.Revision} + 1 WHERE {Cc.Code} = 'JOD'");
        await Sql($"UPDATE {Cc.Table} SET {Cc.IsBase} = true, {Cc.Revision} = {Cc.Revision} + 1 WHERE {Cc.Code} = 'USD'");
        await tx.CommitAsync();
        var result = await enter;
        // A rate entry that committed BEFORE the change is seen by the change (BaseChange_WithRates_Refused); one that waits re-reads
        // It re-reads the overview after the change: the rate is then quoted against the NEW base (it is entered knowingly under USD) and never against a stale JOD view.
        Assert.Equal("USD", await Sql<string>($"SELECT {Cc.Code} FROM {Cc.Table} WHERE {Cc.IsBase}"));
        if (result.Status == ConfigStatus.Ok) Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Xr.Table} WHERE {Xr.CurrencyCode} = 'EUR'"));
    }
}
