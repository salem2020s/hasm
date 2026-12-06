using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// PKG-FIN-07 (findings F-351 and F-352, D-465): a stock reversal after the journal was reversed outside the stock reversal stays in the fiscal period of the reversing entry (never leaves a period that can no longer be closed),
/// and a posted stock effect whose draft reversal entry was cancelled shows Failed (and blocks the close) instead of Reversed. Disposable cluster only.
/// </summary>
public class StockReversalDiagnosticsTests : StockAdjustmentTestBase
{
    /// <summary>Reverses the (posted) journal through the ordinary journal reversal on the date and posts the reversing entry.</summary>
    private async Task ReverseJournalOutside(Guid journalId, string date)
    {
        var original = (await Journal.GetAsync(Company.Id, journalId))!;
        var draft = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, original.Header.Id, original.Header.Revision, new ReversalInput(DateOnly.Parse(date), null)));
        await PostJournalEntry(draft.Header.Id);
    }

    private async Task CancelJournal(Guid journalId)
    {
        var j = (await Journal.GetAsync(Company.Id, journalId))!;
        Ok(await Journal.CancelAsync(Admin.Id, Company.Id, j.Header.Id, j.Header.Revision));
    }

    private async Task<FiscalPeriodView> Period(int month) => (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, month, 1));

    private async Task<(StockDocumentView Doc, StockPostingView Posting)> PostedReceipt()
    {
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10)));
        var p = Ok(await Post(doc, Amounts(100m)));
        await PostJournal(p);
        return (doc, p);
    }

    private async Task<(StockAdjustmentView Adjustment, StockAdjustmentPostingView Posting)> PostedAdjustment()
    {
        var receipt = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10)));                                       // through a posted entry, so the ledger and the costing ledger agree before the count
        await PostJournal(Ok(await Post(receipt, Amounts(100m))));
        var a = Ok(await Generate(await ApprovedTake(W1, C(Fifo, Pcs, 8m))));
        var p = Ok(await Adj.PostAsync(Admin.Id, Company.Id, a.Id, null)).Posting!;
        await PostJournalEntry(p.JournalEntryId!.Value);
        return (a, p);
    }

    private Task<ConfigResult<StockAdjustmentView>> AdjReverse(StockAdjustmentView a, string date) => Adj.ReverseAsync(Admin.Id, Company.Id, a.Id, new StockReverseInput(date, "repair"));

    // ================================================================================================================ F-351: documents
    [PostgresFact]
    public async Task Document_after_an_outside_journal_reversal_in_another_period_is_refused_and_writes_nothing()
    {
        await PreparePosting();
        var (doc, p) = await PostedReceipt();
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-04-05");
        Assert.Equal((int)StockAccountingState.Failed, (await Posting.GetAsync(Company.Id, doc.Id))!.AccountingState);
        var counts = await Counts();
        Invalid(await Reverse(doc, "2026-05-03"), "effectiveDate", "must_match_journal_reversal_period");
        Assert.Equal(counts, await Counts());
        Invalid(await Reverse(doc, "2026-03-20"), "effectiveDate", "must_match_journal_reversal_period");                   // before the reversing entry's period: also refused
    }

    [PostgresFact]
    public async Task Document_after_an_outside_journal_reversal_in_the_same_period_is_allowed_and_the_period_closes()
    {
        await PreparePosting();
        var (doc, p) = await PostedReceipt();
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-04-05");
        var r = Ok(await Reverse(doc, "2026-04-20"));
        Assert.Equal((1, (int)StockAccountingState.Reversed), (r.Reversal!.JournalAction, r.AccountingState));
        var april = await Period(4);
        Ok(await CloseCalendar.SoftCloseAsync(Admin.Id, Company.Id, april.Id, april.Revision));
    }

    [PostgresFact]
    public async Task Document_mirror_case_stock_reversal_in_an_earlier_period_than_the_journal_reversal_is_refused()
    {
        await PreparePosting();
        var (doc, p) = await PostedReceipt();
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-05-05");
        Invalid(await Reverse(doc, "2026-04-20"), "effectiveDate", "must_match_journal_reversal_period");
        Ok(await Reverse(doc, "2026-05-20"));
    }

    [PostgresFact]
    public async Task Document_whose_journal_was_cancelled_keeps_the_posting_period_rule_unchanged()
    {
        await PreparePosting();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10)));
        var p = Ok(await Post(doc, Amounts(100m)));
        await CancelJournal(p.JournalEntryId!.Value);
        Invalid(await Reverse(doc, "2026-04-05"), "effectiveDate", "must_stay_in_posting_period");
        Ok(await Reverse(doc, "2026-03-25"));
    }

    // ================================================================================================================ F-351: adjustments
    [PostgresFact]
    public async Task Adjustment_after_an_outside_journal_reversal_in_another_period_is_refused_and_the_same_period_is_allowed()
    {
        await PrepareAdjustments();
        var (a, p) = await PostedAdjustment();
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-04-05");
        var counts = await AdjCounts();
        Invalid(await AdjReverse(a, "2026-05-03"), "effectiveDate", "must_match_journal_reversal_period");
        Assert.Equal(counts, await AdjCounts());
        var r = Ok(await AdjReverse(a, "2026-04-20"));
        Assert.Equal(1, r.Posting!.Reversal!.JournalAction);
        var april = await Period(4);
        Ok(await CloseCalendar.SoftCloseAsync(Admin.Id, Company.Id, april.Id, april.Revision));
    }

    [PostgresFact]
    public async Task Adjustment_mirror_case_stock_reversal_in_an_earlier_period_than_the_journal_reversal_is_refused()
    {
        await PrepareAdjustments();
        var (a, p) = await PostedAdjustment();
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-05-05");
        Invalid(await AdjReverse(a, "2026-04-20"), "effectiveDate", "must_match_journal_reversal_period");
        Ok(await AdjReverse(a, "2026-05-20"));
    }

    // ================================================================================================================ F-352
    [PostgresFact]
    public async Task Document_whose_draft_reversal_journal_was_cancelled_is_failed_blocks_the_close_and_is_repaired_by_reversing_the_original()
    {
        await PreparePosting();
        var (doc, p) = await PostedReceipt();
        var r = Ok(await Reverse(doc, "2026-03-20", "returned"));
        Assert.Equal((2, (int)StockAccountingState.Reversed), (r.Reversal!.JournalAction, r.AccountingState));                 // the draft reversal entry is a normal pending reversal
        await CancelJournal(r.Reversal.JournalEntryId!.Value);
        Assert.Equal((int)StockAccountingState.Failed, (await Posting.GetAsync(Company.Id, doc.Id))!.AccountingState);
        var march = await March();
        Fails(await CloseCalendar.SoftCloseAsync(Admin.Id, Company.Id, march.Id, march.Revision), ConfigStatus.Conflict, "period_close_blocked");
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-03-25");                                                      // the manual repair
        Assert.Equal((int)StockAccountingState.Reversed, (await Posting.GetAsync(Company.Id, doc.Id))!.AccountingState);
        Ok(await CloseCalendar.SoftCloseAsync(Admin.Id, Company.Id, march.Id, march.Revision));
    }

    [PostgresFact]
    public async Task The_failed_check_of_the_probe_blocks_the_close_on_its_own_when_the_difference_is_masked()
    {
        await PreparePosting();
        var (doc, p) = await PostedReceipt();
        var r = Ok(await Reverse(doc, "2026-03-20", "returned"));
        await CancelJournal(r.Reversal!.JournalEntryId!.Value);
        // a manual entry that hides the costing/ledger difference (the ledger still carries the receipt): only the failed check can block now
        var manual = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput("test:masking-entry", new JournalInput(new DateOnly(2026, 3, 22), "manual", doc.BranchId,
            [new JournalLineInput(StockAcc.Id, null, null, null, 100m, null, null, null, null), new JournalLineInput(CogsAcc.Id, null, null, 100m, null, null, null, null, null)], null)), false));
        await PostJournalEntry(manual.Header.Id);
        var march = await March();
        Fails(await CloseCalendar.SoftCloseAsync(Admin.Id, Company.Id, march.Id, march.Revision), ConfigStatus.Conflict, "period_close_blocked");
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-03-25");
    }

    [PostgresFact]
    public async Task Adjustment_whose_draft_reversal_journal_was_cancelled_is_failed_and_blocks_the_close()
    {
        await PrepareAdjustments();
        var (a, p) = await PostedAdjustment();
        var r = Ok(await AdjReverse(a, "2026-03-20"));
        Assert.Equal((2, (int)StockAccountingState.Reversed), (r.Posting!.Reversal!.JournalAction, r.Posting.AccountingState));
        await CancelJournal(r.Posting.Reversal.JournalEntryId!.Value);
        Assert.Equal((int)StockAccountingState.Failed, (await Adj.GetAsync(Company.Id, a.Id))!.Posting!.AccountingState);
        var march = await March();
        Fails(await CloseCalendar.SoftCloseAsync(Admin.Id, Company.Id, march.Id, march.Revision), ConfigStatus.Conflict, "period_close_blocked");
        await ReverseJournalOutside(p.JournalEntryId!.Value, "2026-03-25");
        Assert.Equal((int)StockAccountingState.Reversed, (await Adj.GetAsync(Company.Id, a.Id))!.Posting!.AccountingState);
        Ok(await CloseCalendar.SoftCloseAsync(Admin.Id, Company.Id, march.Id, march.Revision));
    }
}
