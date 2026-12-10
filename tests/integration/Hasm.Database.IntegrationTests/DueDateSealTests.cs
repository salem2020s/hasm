using Hasm.Infrastructure.CompanyDatabase;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentDueDate;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Receivables;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The sealed due date of a commercial document (Phase 3.17 P-TERMS, company migration of tools/schema/company-0069-due-date-seal.cjs; NOT AUTHORIZED, branch only). Nothing in production writes the columns, so the approval
/// step that seals the due date is simulated by a TEST-ONLY trigger (zz_seal, fires before the migration's own seal trigger) around the REAL approval service. Disposable cluster only.
/// </summary>
public class DueDateSealTests : CommercialTestBase
{
    private const string Guard = "P0001";
    private Guid branch, party, item, unit, approver;

    private async Task PrepareSeal()
    {
        await Prepare();
        branch = await NewBranchId("DB1"); party = await NewCustomerId("C1"); (item, unit) = await NewItemAndUnit("DU1"); approver = await NewApprover();
        // test-only: the approving step writes the seal in the same UPDATE as the approval (what a later authorized slice would do inside its approval transaction)
        await Sql($@"CREATE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;
            CREATE TRIGGER r_aa_zz_seal BEFORE UPDATE ON {CD.Table} FOR EACH ROW EXECUTE FUNCTION zz_seal();");
        await SetSeal("{Date} + 30", "30");
    }

    private Task<CommercialDocumentView> Approved(string key) => NewApproved(branch, party, key, approver, CommercialTestType.Name, (item, unit, 2m));
    private Task<string> Seal(Guid id) => Sql<string>($"SELECT coalesce({DD.DueDate}::text, 'null') || '/' || coalesce({DD.TermsDaysSealed}::text, 'null') FROM {CD.Table} WHERE {CD.Id} = '{id}'");

    [PostgresFact]
    public async Task The_seal_is_written_once_by_the_approval_and_nothing_else_may_write_or_change_it()
    {
        await PrepareSeal();
        var draft = await NewDraft(branch, party, item, unit, "seal-draft-0001");
        var other = await NewDraft(branch, party, item, unit, "seal-draft-0002");
        Assert.Equal("null/null", await Seal(draft.Id));                                       // inert: nothing writes the columns
        Assert.Null(await Fails($"UPDATE {CD.Table} SET {DD.DueDate} = DATE '2026-07-15', {DD.TermsDaysSealed} = 30, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{other.Id}'"));   // a draft never keeps a seal: the trigger drops it
        Assert.Equal("null/null", await Seal(other.Id));
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, draft.Id, draft.Revision));
        Assert.Equal(Guard, await Fails($"UPDATE {CD.Table} SET {DD.DueDate} = DATE '2026-07-15', {DD.TermsDaysSealed} = 30, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{s.Id}'"));       // a submitted one neither
        var a = Ok(await Docs.ApproveAsync(approver, Company.Id, s.Id, s.Revision));          // the real approval, sealing through the test trigger
        Assert.Equal("2026-07-15/30", await Seal(a.Id));
        var sql = $"UPDATE {CD.Table} SET {{0}}, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{a.Id}'";
        Assert.Equal(Guard, await Fails(string.Format(sql, $"{DD.DueDate} = DATE '2026-07-16', {DD.TermsDaysSealed} = 31")));      // never changes
        Assert.Equal(Guard, await Fails(string.Format(sql, $"{DD.DueDate} = NULL, {DD.TermsDaysSealed} = NULL")));                  // never removed while approved
        Assert.Equal(Guard, await Fails(string.Format(sql, $"{DD.TermsDaysSealed} = 31")));
        Assert.Equal("2026-07-15/30", await Seal(a.Id));
    }

    [PostgresFact]
    public async Task A_document_returned_to_draft_drops_the_seal_and_is_sealed_again_at_the_next_approval()
    {
        await PrepareSeal();
        var a = await Approved("seal-redraft-0001");
        Assert.Equal("2026-07-15/30", await Seal(a.Id));
        var back = Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, a.Id, a.Revision, new CommercialDocumentInput(CommercialTestType.Name, branch, party, "jod", Day.AddDays(1), 1, null, "seal-redraft-0001", [new CommercialLineInput(item, unit, 2m, null)])));
        Assert.Equal("null/null", await Seal(back.Id));
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, back.Id, back.Revision));
        var again = Ok(await Docs.ApproveAsync(approver, Company.Id, s.Id, s.Revision));
        Assert.Equal("2026-07-16/30", await Seal(again.Id));                                   // re-derived from the NEW document date
        Assert.Equal(a.OfficialNumber, again.OfficialNumber);                                                  // the number is kept (D-050)
    }

    private async Task<bool> ApprovalRefused(string key)
    {
        var d = await NewDraft(branch, party, item, unit, key);
        var sub = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        bool refused;
        try { refused = !(await Docs.ApproveAsync(approver, Company.Id, sub.Id, sub.Revision)).IsOk; } catch (Exception) { refused = true; }   // the database error aborts the whole approval transaction
        Assert.Equal("null/null", await Seal(sub.Id));
        Assert.Equal((short)2, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{sub.Id}'"));
        return refused;
    }

    private Task SetSeal(string due, string terms) => Sql($@"CREATE OR REPLACE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
            IF OLD.{CD.Status} = 2 AND NEW.{CD.Status} = 3 THEN NEW.{DD.DueDate} := {due.Replace("{Date}", "NEW." + CD.DocumentDate)}; NEW.{DD.TermsDaysSealed} := {terms}; END IF; RETURN NEW; END; $$;");

    [PostgresFact]
    public async Task The_columns_are_both_null_or_both_set_the_days_are_not_negative_and_the_due_date_is_the_document_date_plus_the_days()
    {
        await PrepareSeal();
        await SetSeal("{Date} + 31", "30");          Assert.True(await ApprovalRefused("seal-check-0001"));   // due date is not the date plus the days
        await SetSeal("{Date} + 30", "NULL");        Assert.True(await ApprovalRefused("seal-check-0002"));   // due date without days
        await SetSeal("NULL", "30");                 Assert.True(await ApprovalRefused("seal-check-0003"));   // days without due date
        await SetSeal("{Date} - 1", "-1");           Assert.True(await ApprovalRefused("seal-check-0004"));   // negative days
        await SetSeal("{Date} + 0", "0");                                                                     // zero days (cash terms) is valid
        var ok = await Approved("seal-check-0005");
        Assert.Equal("2026-06-15/0", await Seal(ok.Id));
    }

    [PostgresFact]
    public async Task The_open_item_reader_lists_only_approved_documents_of_the_named_types_with_the_sealed_due_date_and_never_writes()
    {
        await PrepareSeal();
        var reader = new OpenItemReader(Resolver, OpenItemAllocations.None);
        var other = await NewCustomerId("C2");
        var sealedDoc = await Approved("reader-0001");                                         // sealed: 2026-06-15 + 30
        await SetSeal("NULL", "NULL");
        var unsealed = Ok(await Docs.ApproveAsync(approver, Company.Id, (Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, (await NewDraft(branch, other, item, unit, "reader-0002")).Id, 1))).Id, 2));   // approved with no seal, other party
        await NewDraft(branch, party, item, unit, "reader-0003");                              // a draft is never listed
        var before = await Sql<long>($"SELECT count(*) FROM {CD.Table}");
        Assert.Empty(await reader.ListAsync(Company.Id, []));                                  // no registered type: inert
        Assert.Empty(await reader.ListAsync(Company.Id, ["no_such_type"]));
        var all = await reader.ListAsync(Company.Id, [CommercialTestType.Name]);
        Assert.Equal([sealedDoc.Id, unsealed.Id], all.Select(x => x.DocumentId));              // due date first, no due date last
        Assert.Equal(new DateOnly(2026, 7, 15), all[0].DueDate); Assert.Equal(sealedDoc.TotalGross, all[0].Amount); Assert.Equal(0m, all[0].Allocated);
        Assert.Null(all[1].DueDate);
        Assert.Equal([unsealed.Id], (await reader.ListAsync(Company.Id, [CommercialTestType.Name], partyId: other)).Select(x => x.DocumentId));
        Assert.Empty(await reader.ListAsync(Company.Id, [CommercialTestType.Name], branchId: Guid.NewGuid()));
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {CD.Table}"));
        var report = AgeingCalculator.Build(all, new DateOnly(2026, 8, 20));                   // 36 days past due: the 31-60 band; the unsealed one is not aged
        Assert.Equal(sealedDoc.TotalGross, report.CurrencyTotals.Single().Buckets[2]);
        Assert.Equal(unsealed.TotalGross, report.CurrencyTotals.Single().NoDueDate);
    }
}
