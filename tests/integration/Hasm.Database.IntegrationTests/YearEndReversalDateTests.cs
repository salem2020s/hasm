using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Je = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// PKG-FIN-01 (F-330, F-331; decision D-455; company migration 0055) against real PostgreSQL, disposable cluster only. The reversal of a year-end closing entry is dated the closing date (the
/// fiscal year end), the reversal of an opening-balance entry is dated the opening date (R1, R2); the date is optional on the dedicated endpoints and defaults to exactly that date. The general
/// "a reversal is not dated before its original" rule R3 is held back (owner decision OD-FIN-A is OPEN) and is NOT tested as enforced; one test pins that it is still not enforced.
/// </summary>
public class YearEndReversalDateTests : YearEndHardeningBase
{
    private static readonly DateOnly YearEnd = new(2026, 12, 31);
    private static readonly DateOnly OpeningDay = new(2027, 1, 1);

    private async Task<Guid> PostedClosing()
    {
        await PrepareClosing();
        var closing = await Close();
        await SubmitApprovePost(closing.ClosingEntryId);
        return closing.ClosingEntryId;
    }

    private async Task<long> EntryCount() => await Sql<long>($"SELECT count(*) FROM {Je.Table}");

    [PostgresFact]
    public async Task F330_a_closing_reversal_dated_in_the_next_year_or_inside_the_year_is_refused_by_the_dedicated_and_the_generic_path_and_nothing_is_written()
    {
        var closingId = await PostedClosing();
        var before = await EntryCount();
        foreach (var bad in new[] { new DateOnly(2027, 1, 10), new DateOnly(2026, 12, 30), new DateOnly(2026, 6, 30), OpeningDay })
        {
            var r = await CMg.ReverseClosingAsync(Admin.Id, Company.Id, Year.Id, new YearEndReversalInput(bad));
            Assert.False(r.IsOk, $"dedicated path accepted {bad}");
            Assert.Equal((ConfigStatus.Conflict, "closing_reversal_must_be_dated_year_end"), (r.Status, r.Code));
            var g = await JMg.ReverseAsync(Admin.Id, Company.Id, closingId, (await Reload(closingId)).Header.Revision, new ReversalInput(bad, null));
            Assert.False(g.IsOk, $"generic path accepted {bad}");
            Assert.Equal((ConfigStatus.Conflict, "closing_reversal_must_be_dated_year_end"), (g.Status, g.Code));
        }
        Assert.Equal(before, await EntryCount());
        Assert.Equal(JournalStatus.Posted, (await Reload(closingId)).Header.Status);
        // The year end itself is accepted through the generic path too.
        var ok = await JMg.ReverseAsync(Admin.Id, Company.Id, closingId, (await Reload(closingId)).Header.Revision, new ReversalInput(YearEnd, null));
        Assert.True(ok.IsOk, $"{ok.Status} {ok.Code}");
        Assert.Equal(YearEnd, ok.Value!.Header.EntryDate);
    }

    [PostgresFact]
    public async Task F331_the_date_is_optional_on_the_dedicated_endpoints_and_defaults_to_the_year_end_and_the_opening_date()
    {
        await PrepareClosing();
        var (closing, carry) = await YearEnd(Year.Id);
        // Null input (no body) and an empty body both default.
        var revOpening = Ok(await CMg.ReverseOpeningAsync(Admin.Id, Company.Id, Year.Id, null));
        Assert.Equal(OpeningDay, revOpening.Header.EntryDate);
        Assert.Equal(carry.EntryId, revOpening.Header.ReversesId);
        await SubmitApprovePost(revOpening.Header.Id);
        var revClosing = Ok(await CMg.ReverseClosingAsync(Admin.Id, Company.Id, Year.Id, new YearEndReversalInput(null)));
        Assert.Equal(YearEnd, revClosing.Header.EntryDate);
        Assert.Equal(closing.ClosingEntryId, revClosing.Header.ReversesId);
    }

    [PostgresFact]
    public async Task F331_an_opening_reversal_on_any_other_date_is_refused()
    {
        await PrepareClosing();
        await YearEnd(Year.Id);
        var before = await EntryCount();
        foreach (var bad in new[] { new DateOnly(2027, 1, 2), new DateOnly(2027, 2, 15), new DateOnly(2026, 12, 31) })
        {
            var r = await CMg.ReverseOpeningAsync(Admin.Id, Company.Id, Year.Id, new YearEndReversalInput(bad));
            Assert.Equal((ConfigStatus.Conflict, "opening_reversal_must_be_dated_opening_date"), (r.Status, r.Code));
        }
        Assert.Equal(before, await EntryCount());
    }

    [PostgresFact]
    public async Task F330_the_documented_correction_workflow_with_the_defaults_leaves_the_closed_year_clean_and_the_second_carryforward_balanced()
    {
        await PrepareClosing();
        var (c1, k1) = await YearEnd(Year.Id);
        await SubmitApprovePost(Ok(await CMg.ReverseOpeningAsync(Admin.Id, Company.Id, Year.Id, null)).Header.Id);
        await SubmitApprovePost(Ok(await CMg.ReverseClosingAsync(Admin.Id, Company.Id, Year.Id, null)).Header.Id);
        Assert.Equal("reversed", (await Closing.StatusAsync(Company.Id, Year.Id))!.Closings.Single().State);
        var (c2, k2) = await YearEnd(Year.Id);
        Assert.Equal(2, c2.Version);
        var opening = await Reload(k2.EntryId);
        Assert.Equal(opening.BaseDebitTotal, opening.BaseCreditTotal);
        Assert.Equal(JournalStatus.Posted, opening.Header.Status);
        // The closed year, closing entries included: every profit-and-loss account nets to zero (income, expense) and the closed year's equity holds the profit exactly once.
        var tb = await TbOf("2026-01-01", "2026-12-31");
        Assert.Equal(0m, Row(tb, Sales.Id).ClosingBalance);
        Assert.Equal(0m, Row(tb, Expense.Id).ClosingBalance);
        Assert.Equal(-900m, Row(tb, Equity.Id).ClosingBalance);
        Assert.NotEqual(c1.ClosingEntryId, c2.ClosingEntryId);
        Assert.NotEqual(k1.EntryId, k2.EntryId);
    }

    [PostgresFact]
    public async Task F330_PostgreSQL_refuses_a_closing_or_opening_reversal_with_a_wrong_date_for_every_writer_and_leaves_posted_history_alone()
    {
        await PrepareClosing();
        var (closing, carry) = await YearEnd(Year.Id);
        // Draft reversals with the right dates; a writer that bypasses the service then moves the date.
        var rc = Ok(await CMg.ReverseClosingAsync(Admin.Id, Company.Id, Year.Id, null));
        var ro = Ok(await CMg.ReverseOpeningAsync(Admin.Id, Company.Id, Year.Id, null));
        Assert.Contains("closing_reversal_must_be_dated_year_end", await MessageOf($"UPDATE {Je.Table} SET {Je.Date} = '2027-01-10' WHERE {Je.Id} = '{rc.Header.Id}'"));
        Assert.Contains("opening_reversal_must_be_dated_opening_date", await MessageOf($"UPDATE {Je.Table} SET {Je.Date} = '2027-01-02' WHERE {Je.Id} = '{ro.Header.Id}'"));
        Assert.Equal(YearEnd, (await Reload(rc.Header.Id)).Header.EntryDate);
        Assert.Equal(OpeningDay, (await Reload(ro.Header.Id)).Header.EntryDate);
        // A direct INSERT of a reversal of the closing with a wrong date (copy of the draft with the date moved) is refused as well.
        Assert.Contains("closing_reversal_must_be_dated_year_end", await MessageOf(
            $"INSERT INTO {Je.Table} ({Je.Id}, {Je.Status}, {Je.Type}, {Je.Source}, {Je.Date}, {Je.Desc}, {Je.Branch}, {Je.BaseCur}, {Je.BaseTotal}, {Je.Rev}, {Je.CreatedBy}, {Je.CreatedAt}, {Je.UpdatedAt}, {Je.Reverses}) " +
            $"SELECT gen_random_uuid(), {Je.Status}, {Je.Type}, {Je.Source}, '2027-01-10', {Je.Desc}, {Je.Branch}, {Je.BaseCur}, {Je.BaseTotal}, 1, {Je.CreatedBy}, {Je.CreatedAt}, {Je.UpdatedAt}, {Je.Reverses} FROM {Je.Table} WHERE {Je.Id} = '{rc.Header.Id}'"));
        // A harmless update of the right-dated draft (description) and the whole posting history still work: the opening balances are reversed first, then the closing, whose posting turns the
        // ORIGINAL closing to Reversed (a status update of a row whose reversal is not re-evaluated).
        await SubmitApprovePost(ro.Header.Id);
        await SubmitApprovePost(rc.Header.Id);
        Assert.Equal("reversed", (await Closing.StatusAsync(Company.Id, Year.Id))!.Closings.Single().State);
        Assert.Equal(JournalStatus.Reversed, (await Reload(closing.ClosingEntryId)).Header.Status);
        Assert.Equal(JournalStatus.Reversed, (await Reload(carry.EntryId)).Header.Status);
        // Posted history is never re-evaluated: a status-only update of a posted reversal passes the new guard (OLD.status = 4 returns early).
        Assert.Null(await MessageOf($"UPDATE {Je.Table} SET {Je.UpdatedAt} = {Je.UpdatedAt} WHERE {Je.Id} = '{rc.Header.Id}'"));
    }

    [PostgresFact]
    public async Task OD_FIN_A_is_open_an_ordinary_reversal_dated_before_its_original_is_still_accepted_rule_R3_is_not_enforced_and_an_ordinary_reversal_is_unaffected()
    {
        await PrepareClosing();
        var entry = await Posted(Entry("2026-06-15", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var r = await JMg.ReverseAsync(Admin.Id, Company.Id, entry.Header.Id, entry.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 20), null));
        Assert.True(r.IsOk, $"{r.Status} {r.Code}");
        var entry2 = await Posted(Entry("2026-06-16", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var early = await JMg.ReverseAsync(Admin.Id, Company.Id, entry2.Header.Id, entry2.Header.Revision, new ReversalInput(new DateOnly(2026, 1, 1), null));
        Assert.True(early.IsOk, $"{early.Status} {early.Code}");   // R3 (OD-FIN-A) is OPEN: today's behaviour is kept until the owner decides
    }
}
