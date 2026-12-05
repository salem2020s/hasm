using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-5j, posting-path part (no migration, no permission, no trigger on a ledger table, nothing activated): a reclass journal under a cost of goods sold key is created as a DRAFT and Draft lines stay editable, so the facts it was planned from are re-checked when it is
/// POSTED, and a failing check refuses the posting (the reclass stays a draft): every issue journal it clears cost from must be Posted; the recorded rows must still equal the issue journal's debit (account AND amount); the attribution amounts of its record must equal its own debit total.
/// The reclass is created by the real effect (<see cref="CommercialCogsReclassEffect"/>, facts through the seam as in the S4d3-5h tests) over a real issue. The re-creation operation and the derived reporting of 5j stay out of this slice (see D-421). Disposable cluster only.
/// </summary>
public class CogsReclassPostGuardTests : CogsReclassBase
{
    private async Task Raw(string table, string statement) => await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; {statement}; ALTER TABLE {table} ENABLE TRIGGER USER");

    private async Task<Guid> Reclass()
    {
        await Issue();
        var (r, _) = await Run();
        Assert.False(r.IsRefused);
        return await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(F.Doc.Id)}'");
    }

    /// <summary>Submits and posts a journal as an authorized poster; returns the posting result (a refusal leaves the journal as it was).</summary>
    private async Task<ConfigResult<JournalEntryView>> TryPost(Guid id)
    {
        var poster = (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, id))!.Header;
        var revision = d.Status == JournalStatus.Draft ? Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Revision)).Header.Revision : d.Revision;
        return await Journal.PostAsync(poster.Id, Company.Id, id, revision, false);
    }

    private async Task<JournalStatus> StatusOf(Guid id) => (await Journal.GetAsync(Company.Id, id))!.Header.Status;

    [PostgresFact]
    public async Task The_reclass_cannot_be_posted_before_its_issue_journal_is_posted_and_posts_once_it_is()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(issue));                                                                      // the issue journal is still a draft in the ordinary workflow
        var refused = await TryPost(reclass);
        Assert.Equal((ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted), (refused.Status, refused.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));                                                                    // the reclass stays unposted
        await PostJournal(issue);
        Assert.Equal(JournalStatus.Posted, Ok(await TryPost(reclass)).Header.Status);                                                      // every referenced issue is Posted: it posts
    }

    [PostgresFact]
    public async Task An_issue_journal_whose_holder_debit_is_reduced_with_nothing_debited_elsewhere_refuses_the_reclass_posting()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        // the POSTED issue journal is changed (see below) so that the recorded holder is debited LESS than the recorded issued cost while nothing is debited on any other account (balanced: the credit moves with it); only the holder-debit equality clause can refuse this
        await PostJournal(issue);   // the ordinary posting of the issue journal refuses a changed amount, so the issue is posted first and the posted lines are then changed by a trigger-disabled write (a bypass the posting guard must still catch)
        await Raw(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1, {JL.Debit} = {JL.Debit} - 1 WHERE {JL.Id} = (SELECT {JL.Id} FROM {JL.Table} WHERE {JL.Entry} = '{issue}' AND {JL.BaseDebit} > 0 ORDER BY {JL.Id} LIMIT 1); UPDATE {JL.Table} SET {JL.BaseCredit} = {JL.BaseCredit} - 1, {JL.Credit} = {JL.Credit} - 1 WHERE {JL.Id} = (SELECT {JL.Id} FROM {JL.Table} WHERE {JL.Entry} = '{issue}' AND {JL.BaseCredit} > 0 ORDER BY {JL.Id} LIMIT 1)");
        var refused = await TryPost(reclass);
        Assert.Equal((ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent), (refused.Status, refused.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }

    [PostgresFact]
    public async Task An_issue_journal_edited_after_the_issue_refuses_the_reclass_posting()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        // the draft issue journal's debit moves to another account after the issue (the recorded holder no longer holds the cost)
        var other = await Make("asset");
        await Raw(JL.Table, $"UPDATE {JL.Table} SET {JL.Account} = '{other}' WHERE {JL.Entry} = '{issue}' AND {JL.BaseDebit} > 0");
        await PostJournal(issue);
        var refused = await TryPost(reclass);
        Assert.Equal((ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent), (refused.Status, refused.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }

    [PostgresFact]
    public async Task A_reclass_journal_edited_after_the_effect_no_longer_equals_its_record_and_is_refused_at_posting()
    {
        var reclass = await Reclass();
        await PostJournal(F.Stock.JournalEntryId!.Value);
        // both sides grow by one: still balanced, but the debit total no longer equals the attribution amounts of the record
        await Raw(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} + 1, {JL.Debit} = {JL.Debit} + 1 WHERE {JL.Entry} = '{reclass}' AND {JL.BaseDebit} > 0; UPDATE {JL.Table} SET {JL.BaseCredit} = {JL.BaseCredit} + 1, {JL.Credit} = {JL.Credit} + 1 WHERE {JL.Entry} = '{reclass}' AND {JL.BaseCredit} > 0; UPDATE {JE.Table} SET {JE.BaseTotal} = {JE.BaseTotal} + 1 WHERE {JE.Id} = '{reclass}'");
        var refused = await TryPost(reclass);
        Assert.Equal((ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent), (refused.Status, refused.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }

    [PostgresFact]
    public async Task An_issue_journal_with_a_balanced_extra_debit_on_another_account_refuses_the_reclass_posting_although_the_holder_debit_still_equals_the_cost()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        await PostJournal(issue);
        // the POSTED issue journal gets a balanced pair of extra lines by a trigger-disabled write (Dr another account 1 / Cr the existing credit account 1): the holder debit still equals the recorded cost, only "nothing is debited elsewhere" can refuse this
        var other = await Make("asset");
        await Raw(JL.Table, $"CREATE TEMP TABLE hasm_dr AS SELECT * FROM {JL.Table} WHERE {JL.Entry} = '{issue}' AND {JL.BaseDebit} > 0 LIMIT 1; UPDATE hasm_dr SET {JL.Id} = gen_random_uuid(), {JL.No} = 900, {JL.Account} = '{other}', {JL.Debit} = 1, {JL.BaseDebit} = 1; INSERT INTO {JL.Table} SELECT * FROM hasm_dr; " +
            $"CREATE TEMP TABLE hasm_cr AS SELECT * FROM {JL.Table} WHERE {JL.Entry} = '{issue}' AND {JL.BaseCredit} > 0 LIMIT 1; UPDATE hasm_cr SET {JL.Id} = gen_random_uuid(), {JL.No} = 901, {JL.Credit} = 1, {JL.BaseCredit} = 1; INSERT INTO {JL.Table} SELECT * FROM hasm_cr");
        var refused = await TryPost(reclass);
        Assert.Equal((ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent), (refused.Status, refused.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }

    private async Task EditedDraftIsRefusedAtPosting(bool moveDebit)
    {
        var reclass = await Reclass();
        await PostJournal(F.Stock.JournalEntryId!.Value);
        var other = await Make("asset");
        var view = (await Journal.GetAsync(Company.Id, reclass))!;
        // the REAL draft edit path (UpdateDraftAsync): one side moves to another account, the amounts, totals and balance stay equal
        var input = new JournalInput(view.Header.EntryDate, view.Header.Description, view.Header.BranchId,
            [.. view.Lines.Select(l => new JournalLineInput(moveDebit == l.Debit > 0m ? other : l.AccountId, l.Description, l.Currency, l.Debit > 0m ? l.Debit : null, l.Credit > 0m ? l.Credit : null, l.BranchId, null, null, null))], null);
        Ok(await Journal.UpdateDraftAsync(Admin.Id, Company.Id, reclass, view.Header.Revision, input, false));
        var refused = await TryPost(reclass);
        Assert.Equal((ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent), (refused.Status, refused.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }

    [PostgresFact]
    public Task A_reclass_draft_whose_debit_account_was_edited_through_the_ordinary_draft_edit_with_equal_totals_is_refused_at_posting() => EditedDraftIsRefusedAtPosting(moveDebit: true);

    [PostgresFact]
    public Task A_reclass_draft_whose_credit_account_was_edited_away_from_the_recorded_holder_through_the_ordinary_draft_edit_is_refused_at_posting() => EditedDraftIsRefusedAtPosting(moveDebit: false);

    [PostgresFact]
    public async Task A_reclass_journal_whose_record_is_missing_while_reclass_required_rows_exist_is_refused_at_posting()
    {
        var reclass = await Reclass();
        await PostJournal(F.Stock.JournalEntryId!.Value);
        await Raw(AERL.Table, $"DELETE FROM {AERL.Table} WHERE {AERL.DocumentId} = '{F.Doc.Id}'");
        await Raw(AER.Table, $"DELETE FROM {AER.Table} WHERE {AER.DocumentId} = '{F.Doc.Id}'");
        var refused = await TryPost(reclass);
        Assert.Equal((ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent), (refused.Status, refused.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }

    [PostgresFact]
    public async Task A_journal_under_the_cogs_key_without_a_reclass_required_issue_and_without_a_record_carries_no_obligation_and_other_journals_are_untouched()
    {
        await Issue(clearing: false);                                                                                                        // issue_on_company_k: nothing to clear
        var planted = await NewJournal(F.Doc.Id, 5m);                                                                                         // a journal under the key with neither rows nor a record (a derived finding, not a posting refusal)
        Assert.Equal(JournalStatus.Posted, Ok(await TryPost(planted)).Header.Status);
        var plain = await NewJournal(F.Doc.Id, 5m, "other:key");                                                                              // a journal under another key is never judged
        Assert.Equal(JournalStatus.Posted, Ok(await TryPost(plain)).Header.Status);
    }
}
