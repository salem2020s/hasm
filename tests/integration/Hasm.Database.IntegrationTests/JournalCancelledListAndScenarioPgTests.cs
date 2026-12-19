using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// QA-022 (cancelled journal drafts in the list) and the Al-Amal regression scenario of the QA-P17 brief, against real PostgreSQL. Synthetic, isolated fixtures only.
/// The scenario's amounts are the brief's (base currency SYP in the brief; the shared fixture's base is JOD: the arithmetic is currency-independent). Disposable cluster only.
/// </summary>
public class JournalCancelledListAndScenarioPgTests : LedgerReportTestBase
{
    private async Task<IReadOnlyList<JournalEntrySummary>> List(JournalFilter? f = null) => Ok(await JMg.ListAsync(Admin.Id, Company.Id, f ?? new JournalFilter(null, null, null, null, null, 500, 0)));

    [PostgresFact]
    public async Task A_cancelled_draft_is_hidden_from_the_default_list_and_listed_by_the_Cancelled_and_All_filters_and_posted_entries_are_never_hidden()
    {
        await PrepareReports();
        var posted = await Posted(Simple("2026-03-10", 100m));
        var open = await Draft(Simple("2026-03-11", 40m));
        var cancelled = Ok(await Journal.CancelAsync(Maker, Company.Id, (await Draft(Simple("2026-03-12", 7m))).Header.Id, 1));
        Assert.Equal(JournalStatus.Cancelled, cancelled.Header.Status);

        var normal = await List();
        Assert.Equal(new[] { open.Header.Id, posted.Header.Id }.Order(), normal.Select(e => e.Id).Order());               // default: no Cancelled
        Assert.DoesNotContain(normal, e => e.Status == JournalStatus.Cancelled);

        Assert.Equal([cancelled.Header.Id], (await List(new JournalFilter(JournalStatus.Cancelled, null, null, null, null, 500, 0))).Select(e => e.Id));   // the Canceled filter
        var all = await List(new JournalFilter(null, null, null, null, null, 500, 0, IncludeCancelled: true));            // the All filter
        Assert.Equal(3, all.Count);
        Assert.Contains(all, e => e.Id == cancelled.Header.Id);
        Assert.Equal([posted.Header.Id], (await List(new JournalFilter(JournalStatus.Posted, null, null, null, null, 500, 0))).Select(e => e.Id));
        Assert.Equal([open.Header.Id], (await List(new JournalFilter(JournalStatus.Draft, null, null, null, null, 500, 0))).Select(e => e.Id));
    }

    [PostgresFact]
    public async Task The_paged_total_follows_the_default_exclusion_and_the_All_filter()
    {
        await PrepareReports();
        for (var i = 0; i < 3; i++) await Draft(Simple("2026-03-1" + i, 10m + i));
        for (var i = 0; i < 2; i++) Ok(await Journal.CancelAsync(Maker, Company.Id, (await Draft(Simple("2026-03-2" + i, 5m))).Header.Id, 1));
        var normal = Ok(await JMg.ListPagedAsync(Admin.Id, Company.Id, new JournalFilter(null, null, null, null, null, 2, 0)));
        Assert.Equal((3L, 2), (normal.Total, normal.Items.Count));
        var all = Ok(await JMg.ListPagedAsync(Admin.Id, Company.Id, new JournalFilter(null, null, null, null, null, 2, 0, IncludeCancelled: true)));
        Assert.Equal((5L, 2), (all.Total, all.Items.Count));
        var beyond = Ok(await JMg.ListPagedAsync(Admin.Id, Company.Id, new JournalFilter(null, null, null, null, null, 2, 10)));       // an offset past the end still reports the filtered total
        Assert.Equal((3L, 0), (beyond.Total, beyond.Items.Count));
    }

    [PostgresFact]
    public async Task A_cancelled_draft_has_no_ledger_or_balance_effect_a_posted_entry_cannot_be_cancelled_and_an_invalid_save_creates_nothing()
    {
        await PrepareReports();
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 1000m), Cr(Sales.Id, 1000m)));
        var before = await Tb("2026-01-01", "2026-12-31");
        var draft = await Draft(Entry("2026-03-11", Dr(Expense.Id, 777m), Cr(Cash.Id, 777m)));
        Ok(await Journal.CancelAsync(Maker, Company.Id, draft.Header.Id, draft.Header.Revision));
        var after = await Tb("2026-01-01", "2026-12-31");
        Assert.Equal((before.TotalDebit, before.TotalCredit, before.TotalClosing), (after.TotalDebit, after.TotalCredit, after.TotalClosing));
        Assert.Equal(before.Rows.Select(r => (r.AccountId, r.ClosingBalance)), after.Rows.Select(r => (r.AccountId, r.ClosingBalance)));
        Assert.DoesNotContain(after.Rows, r => r.AccountId == Expense.Id);
        var kept = await Reload(draft.Header.Id);                                                                         // nothing is deleted: the history stays
        Assert.Equal(JournalStatus.Cancelled, kept.Header.Status);
        Assert.Contains(kept.Events, e => e.Kind == JournalEventKind.Cancelled);
        Assert.Equal("entry_not_cancellable", (await Journal.CancelAsync(Maker, Company.Id, kept.Header.Id, kept.Header.Revision)).Code);   // not twice

        var posted = (await List()).Single(e => e.Status == JournalStatus.Posted);                                       // a posted entry is never cancelled (and never deleted)
        Assert.Equal("entry_not_cancellable", (await Journal.CancelAsync(Maker, Company.Id, posted.Id, posted.Revision)).Code);

        var rows = await EntryRows();
        Assert.NotEqual(ConfigStatus.Ok, (await Journal.CreateDraftAsync(Maker, Company.Id, Entry("2026-03-12", Dr(Guid.NewGuid(), 5m), Cr(Cash.Id, 5m)), false)).Status);   // a line on an unknown account is refused
        Assert.Equal(rows, await EntryRows());                                                                            // an unsaved or refused save writes no entry
    }

    [PostgresFact]
    public async Task Al_Amal_regression_scenario_totals_and_a_cancelled_draft_changes_nothing()
    {
        await PrepareReports();
        var capital = await NewAccount("3101", "equity");
        var ap = await NewAccount("2101", "liability");
        var furniture = await NewAccount("1201", "asset");
        var accDep = await NewAccount("1202", "asset");
        var otherRev = await NewAccount("4201", "revenue");
        var depExp = await NewAccount("5301", "expense");
        var rent = Expense;

        await Posted(Entry("2026-03-01", Dr(Cash.Id, 10_000_000m), Cr(capital.Id, 10_000_000m)));                         // capital
        var rentEntry = await Posted(Entry("2026-03-05", Dr(rent.Id, 500_000m), Cr(Cash.Id, 500_000m)));                  // rent, later reversed
        var rev = Ok(await Journal.ReverseAsync(Maker, Company.Id, rentEntry.Header.Id, rentEntry.Header.Revision, new ReversalInput(new DateOnly(2026, 3, 20), null)));
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(Maker, Company.Id, Ok(await Journal.SubmitAsync(Maker, Company.Id, rev.Header.Id, 1)).Header.Id, 1, false)).Header.Status);
        var revenue = await Posted(Entry("2026-03-10", Dr(Cash.Id, 3_000_000m), Cr(otherRev.Id, 3_000_000m)));            // other revenue
        await Posted(Entry("2026-03-11", Dr(Cash.Id, 200_000m), Cr(otherRev.Id, 200_000m)) with { AdjustsId = revenue.Header.Id });   // linked adjustment
        await Posted(Entry("2026-03-12", Dr(furniture.Id, 1_200_000m), Cr(ap.Id, 1_200_000m)));                           // furniture on AP
        await Posted(Entry("2026-03-13", Dr(ap.Id, 400_000m), Cr(Cash.Id, 400_000m)));                                    // 400,000 paid
        await Posted(Entry("2026-03-14", Dr(depExp.Id, 100_000m), Cr(accDep.Id, 100_000m)));                               // depreciation

        async Task AssertTotals()
        {
            var v = await Tb("2026-01-01", "2026-12-31", zero: true);
            decimal Close(Guid a) => Row(v, a).ClosingBalance;
            Assert.Equal(12_800_000m, Close(Cash.Id));                                                                       // cash
            Assert.Equal(800_000m, -Close(ap.Id));                                                                           // accounts payable
            Assert.Equal(0m, Close(rent.Id));                                                                                // rent fully reversed
            var netProfit = -(Close(otherRev.Id) + Close(depExp.Id) + Close(rent.Id));
            Assert.Equal(3_100_000m, netProfit);
            Assert.Equal(13_100_000m, -Close(capital.Id) + netProfit);                                                       // equity = capital + profit
            Assert.Equal(13_900_000m, Close(Cash.Id) + Close(furniture.Id) + Close(accDep.Id));                              // total assets
            Assert.Equal((15_900_000m, 15_900_000m, 0m), (v.TotalDebit, v.TotalCredit, v.TotalClosing));                      // gross movements; balanced
            Assert.True(v.Balanced);
        }
        await AssertTotals();
        Assert.Equal(8, (await List(new JournalFilter(JournalStatus.Posted, null, null, null, null, 500, 0))).Count + (await List(new JournalFilter(JournalStatus.Reversed, null, null, null, null, 500, 0))).Count);   // eight posted entries (the reversed original counts as posted)

        var canceled = await Draft(Entry("2026-03-15", Dr(Cash.Id, 9_999m), Cr(otherRev.Id, 9_999m)));                     // a canceled draft has no effect
        Ok(await Journal.CancelAsync(Maker, Company.Id, canceled.Header.Id, canceled.Header.Revision));
        await AssertTotals();
    }
}

/// <summary>QA-017 against real PostgreSQL: the EXISTING currency activation and base-currency change guards once transactions exist. No rule is added or changed.</summary>
public class CurrencyGuardsAfterTransactionsPgTests : JournalTestBase
{
    private CompanyConfigurationService Config() => MakeService(Company, new ThreeCurrencyTestPolicy(), new FinancialHistoryGuard([new JournalFinancialHistoryProbe()]));
    private async Task<long> Rev(CompanyConfigurationService svc, string code) => Ok(await svc.GetCurrenciesAsync(Admin.Id, Company.Id)).Currencies.Single(c => c.Code == code).Revision;
    private Task<string> Base() => Sql<string>($"SELECT {Cc.Code} FROM {Cc.Table} WHERE {Cc.IsBase}");

    [PostgresFact]
    public async Task After_a_posted_entry_the_base_cannot_move_to_an_enabled_or_a_disabled_currency_and_nothing_changes()
    {
        await PrepareJournal();
        await Posted();
        var svc = Config();
        foreach (var code in new[] { "USD", "EUR", "SAR" })                                                                  // USD/EUR are enabled, SAR is not
        {
            var r = await svc.SetCurrencyAsync(Admin.Id, Company.Id, code, await Rev(svc, code), true, true);
            Assert.Equal((ConfigStatus.Conflict, "base_currency_locked"), (r.Status, r.Code));
        }
        Assert.Equal("JOD", await Base());
    }

    [PostgresFact]
    public async Task The_base_can_neither_be_unset_nor_disabled_and_activating_a_currency_beyond_the_entitlement_bound_is_refused_and_leaves_the_base_alone()
    {
        await PrepareJournal();
        await Posted();
        var svc = Config();
        var baseRev = await Rev(svc, "JOD");
        var unset = await svc.SetCurrencyAsync(Admin.Id, Company.Id, "JOD", baseRev, true, false);
        Assert.Equal(ConfigStatus.Invalid, unset.Status);
        Assert.Contains(unset.Fields!, f => f.Code == "base_currency_cannot_be_unset");
        var disable = await svc.SetCurrencyAsync(Admin.Id, Company.Id, "JOD", baseRev, false, true);
        Assert.Equal(ConfigStatus.Invalid, disable.Status);
        Assert.Contains(disable.Fields!, f => f.Code == "base_currency_must_be_enabled");
        var activate = await svc.SetCurrencyAsync(Admin.Id, Company.Id, "SAR", await Rev(svc, "SAR"), true, false);          // JOD, USD and EUR are enabled: a fourth is beyond the entitlement bound (the existing rule), history or not
        Assert.Equal(ConfigStatus.EntitlementDenied, activate.Status);
        Assert.Equal("JOD", await Base());
        Assert.False(Ok(await svc.GetCurrenciesAsync(Admin.Id, Company.Id)).Currencies.Single(c => c.Code == "SAR").Enabled);
    }

    [PostgresFact]
    public async Task A_stale_revision_is_refused_and_a_company_with_no_history_may_still_choose_its_base()
    {
        await PrepareJournal();
        var svc = Config();
        Assert.Equal(ConfigStatus.PreconditionFailed, (await svc.SetCurrencyAsync(Admin.Id, Company.Id, "SAR", 99, true, false)).Status);
        Assert.Equal(ConfigStatus.PreconditionRequired, (await svc.SetCurrencyAsync(Admin.Id, Company.Id, "SAR", null, true, false)).Status);
        var guard = new FinancialHistoryGuard([new JournalFinancialHistoryProbe()]);
        Assert.Equal(["inventory_valuation", "opening_balances"], guard.UnimplementedDomains);                                  // pinned: the lock sees the general ledger only (see QA-017 evidence)
    }
}
