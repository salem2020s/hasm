using System.Net;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using JA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalAllocation;
using RDG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReversalDimensionGuard;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferVoid;

namespace Hasm.Database.IntegrationTests;

/// <summary>Company migration 0080 (PA-3 reversal dimension guard): promoted from docs/drafts/ReversalDimensionGuardTests.cs.draft (compiled and run 6 of 6 on the isolated 5433 cluster as a temporary class) with the structure fact and the mutant added.</summary>
public class ReversalDimensionGuardTests : CashTransferPostingTestBase
{
    private const string Refusal = "a reversal must keep the branch, the rounding flag, the override reason and the cost-center allocations of its original";

    private CostCenterService Centers => factory!.Services.GetRequiredService<CostCenterService>();
    private static JournalLineInput L(Guid a, decimal? d, decimal? c, Guid branch, IReadOnlyList<JournalAllocationInput>? alloc = null) => new(a, null, null, d, c, branch, null, null, alloc);

    /// <summary>A posted MANUAL entry (rent 100 debit with a cost-center allocation, equity credit), its reversal drafted through the service: returns the reversal id, its rent line id and the cost center.</summary>
    private async Task<(Guid Reversal, Guid RentLine, Guid Cc, Guid Cc2)> ManualReversalDraft()
    {
        await StartP();
        var cc = (await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("RC1", null, "م", "C1", null, false))).Value!.Id;
        var cc2 = (await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("RC2", null, "م", "C2", null, false))).Value!.Id;
        var d = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 1), "manual", Main, [L(Rent, 100m, null, Main, [new JournalAllocationInput(cc, 100m)]), L(Equity, null, 100m, Main)], null), false);
        Assert.True(d.IsOk, d.Code);
        await PostEntry(d.Value!.Header.Id, d.Value.Header.Revision);
        var r = await Jrn.ReverseAsync(Guid.NewGuid(), Company.Id, d.Value.Header.Id, (await Jrn.GetAsync(Company.Id, d.Value.Header.Id))!.Header.Revision, new ReversalInput(new DateOnly(2026, 3, 12), null));
        Assert.True(r.IsOk, r.Code);
        var rid = r.Value!.Header.Id;
        var line = await Sql<Guid>($"SELECT {JL.Id} FROM {JL.Table} WHERE {JL.Entry} = '{rid}' AND {JL.Account} = '{Rent}'");
        return (rid, line, cc, cc2);
    }

    private async Task<string> SubmitError(Guid entry)
    {
        var s = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, entry, await EntryRev(entry));
        return s.IsOk ? "" : (s.Code ?? "");
    }

    [PostgresFact]
    public async Task The_legitimate_reverse_of_a_manual_entry_with_allocations_submits_and_posts()
    {
        var (reversal, _, _, _) = await ManualReversalDraft();
        await PostEntry(reversal, await EntryRev(reversal));
        Assert.Equal((short)4, await EntryStatus(reversal));
    }

    [PostgresFact]
    public async Task A_changed_branch_of_a_reversal_line_is_refused_at_submit_for_every_reversal_not_only_cash()
    {
        var (reversal, rentLine, _, _) = await ManualReversalDraft();
        var other = (await Domain.CreateAsync(Admin.Id, Company.Id, new BranchInput("B2", "فرع", "Branch", null, null, null, null, null, null, null, null))).Value!.Id;
        await Sql($"UPDATE {JL.Table} SET {JL.Branch} = '{other}' WHERE {JL.Id} = '{rentLine}'");   // the existing guards allow this draft edit
        Assert.Contains(Refusal, await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{reversal}'"));
        Assert.Equal((short)1, await EntryStatus(reversal));                                           // still a draft
    }

    [PostgresFact]
    public async Task A_changed_HEADER_branch_of_a_reversal_is_refused_at_submit_directly_and_through_the_service_with_the_reversal_invalid_code()
    {
        var (reversal, rentLine, _, _) = await ManualReversalDraft();
        var other = (await Domain.CreateAsync(Admin.Id, Company.Id, new BranchInput("B2", "فرع", "Branch", null, null, null, null, null, null, null, null))).Value!.Id;
        await Sql($"UPDATE {JE.Table} SET {JE.Branch} = '{other}' WHERE {JE.Id} = '{reversal}'");     // the existing guards allow this draft edit of a manual reversal header
        Assert.Contains(Refusal, await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{reversal}'"));
        // through the service (the message must not collide with the generic "rate" rule of MapDatabaseRule: it must map to reversal_invalid)
        Assert.Equal("reversal_invalid", await SubmitError(reversal));
        // a changed LINE branch maps the same way
        await Sql($"UPDATE {JE.Table} e SET {JE.Branch} = o.{JE.Branch} FROM {JE.Table} o WHERE e.{JE.Id} = '{reversal}' AND o.{JE.Id} = e.{JE.Reverses}");   // header restored
        await Sql($"UPDATE {JL.Table} SET {JL.Branch} = '{other}' WHERE {JL.Id} = '{rentLine}'");
        Assert.Equal("reversal_invalid", await SubmitError(reversal));
    }

    [PostgresFact]
    public async Task Redirected_added_or_removed_cost_center_allocations_of_a_reversal_line_are_refused_at_submit()
    {
        var (reversal, rentLine, cc, cc2) = await ManualReversalDraft();
        // redirected to another cost center
        await Sql($"UPDATE {JA.Table} SET {JA.CC} = '{cc2}' WHERE {JA.Line} = '{rentLine}'");
        Assert.Contains(Refusal, await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{reversal}'"));
        // restored: the submit now works through the service
        await Sql($"UPDATE {JA.Table} SET {JA.CC} = '{cc}' WHERE {JA.Line} = '{rentLine}'");
        // removed
        await Sql($"DELETE FROM {JA.Table} WHERE {JA.Line} = '{rentLine}'");
        Assert.Contains(Refusal, await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{reversal}'"));
        Assert.Equal((short)1, await EntryStatus(reversal));
    }

    [PostgresFact]
    public async Task A_changed_rounding_flag_of_a_reversal_line_is_refused_at_submit_and_a_rate_reason_on_a_base_line_is_already_refused_by_a_check_constraint()
    {
        var (reversal, rentLine, _, _) = await ManualReversalDraft();
        await Sql($"UPDATE {JL.Table} SET {JL.IsRounding} = true WHERE {JL.Id} = '{rentLine}'");
        Assert.Contains(Refusal, await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{reversal}'"));
        // the rate reason of a base-currency line cannot be set at all (check constraint of the line table): the rate_reason comparison only matters for foreign-currency lines (NOT exercised here)
        Assert.Contains("violates check constraint", await SqlError($"UPDATE {JL.Table} SET {JL.RateReason} = 'x' WHERE {JL.Id} = '{rentLine}'"));
    }

    [PostgresFact]
    public async Task A_header_inserted_without_lines_and_ordinary_entries_are_not_affected()
    {
        // an ordinary (type 1) entry update to Submitted never fires the trigger: the manual entry flow of Fund() and PostEntry() is the proof
        await StartP();
        await Fund(GlA, 100m);
        Assert.Equal(100m, await Balance(GlA));
        // a reversal header without lines is refused by the older rule (at least two lines) when it moves to Submitted; this guard adds nothing and must not fail earlier with a different error
        var original = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Status} = 4 LIMIT 1");
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {JE.Table} ({JE.Id}, {JE.Status}, {JE.Type}, {JE.Source}, {JE.Date}, {JE.Desc}, {JE.Branch}, {JE.BaseCur}, {JE.BaseTotal}, {JE.Rev}, {JE.CreatedBy}, {JE.CreatedAt}, {JE.UpdatedAt}, {JE.Reverses}) " +
                  $"SELECT '{id}', 1, 2, 1, '2026-03-12', 'x', {JE.Branch}, {JE.BaseCur}, {JE.BaseTotal}, 1, {JE.CreatedBy}, now(), now(), {JE.Id} FROM {JE.Table} WHERE {JE.Id} = '{original}'");
        Assert.Contains("at least two lines", await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{id}'"));
    }

    [PostgresFact]
    public async Task The_legitimate_reverse_of_a_posted_transfer_still_posts_and_its_original_lines_stay_protected()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("rdg-key-000001", 40m);
        var approver = await Approver();
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, id, rev)).Status);
        var entry = await EntryOf(id);
        await PostEntry(entry, await EntryRev(entry));
        Assert.Equal(HttpStatusCode.OK, (await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" })).Status);
        var reversal = await Sql<Guid>($"SELECT {VD.ReversalEntryId} FROM {VD.Table} WHERE {VD.TransferId} = '{id}'");
        await PostEntry(reversal, 1);
        Assert.Equal((100m, 0m), (await Balance(GlA), await Balance(GlB)));
        Assert.NotEqual("", await SqlError($"DELETE FROM {JL.Table} WHERE {JL.Entry} = '{entry}'"));   // the posted original lines stay protected (0008 and 0065)
    }

    [PostgresFact]
    public async Task The_guard_is_one_function_and_one_status_trigger_on_the_journal_entry_table_and_without_it_the_redirected_header_branch_submits_a_mutant()
    {
        var (reversal, _, _, _) = await ManualReversalDraft();
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname = '{RDG.TrDimensions}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_proc WHERE proname = '{RDG.FnDimensions}' AND (prosecdef OR proconfig IS NOT NULL)"));
        var other = (await Domain.CreateAsync(Admin.Id, Company.Id, new BranchInput("B3", "فرع", "Branch", null, null, null, null, null, null, null, null))).Value!.Id;
        await Sql($"UPDATE {JE.Table} SET {JE.Branch} = '{other}' WHERE {JE.Id} = '{reversal}'");
        Assert.Contains(Refusal, await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{reversal}'"));
        // mutant: the trigger switched off, the existing posting-grade validation does not compare the branch, so the submit now succeeds
        await Sql($"ALTER TABLE {JE.Table} DISABLE TRIGGER {RDG.TrDimensions}");
        Assert.Equal("", await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 2, {JE.SubmittedBy} = {JE.CreatedBy}, {JE.SubmittedAt} = now() WHERE {JE.Id} = '{reversal}'"));
    }
}
