using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-4 (no migration, nothing posts): the S4b derivation requires the COGS reclass event (key <c>commdoc:&lt;id&gt;:accounting:cogs</c>) for a document that carries its own revenue and has an issued line RECORDED <c>reclass_required</c>, and reports
/// <c>accounting_cogs_inconsistent</c> for a reclass-required issue whose Posted journal no longer debits exactly its holder, or a Posted reclass over a non-Posted issue journal. Real issue-line rows come from the real flag-on approval (the writer of S4d3-5e); the revenue
/// and reclass journals are created through the real journal service (the effects are later slices); tampering uses direct SQL as the owner with user triggers off for one statement, then restores. The invoice type is declared role 1 (direct mode executes).
/// </summary>
public class CommercialCogsPendingTests : IssueLineRecordTestBase
{
    private static ICommercialDocumentTypeRegistry Reg() => new CommercialDocumentTypeRegistry([CommercialTestType.Name, CommercialTestType.Other],
        [(CommercialTestType.Name, CommercialTestType.Name, CommercialLinkKind.Fulfils), (CommercialTestType.Name, CommercialTestType.Name, CommercialLinkKind.Invoices)],
        [CommercialTestType.Name], [(CommercialTestType.Name, PhysicalRole.ExecutesInDirectMode), (CommercialTestType.Other, PhysicalRole.None)]);

    private Guid Revenue, Receivable;
    private Hasm.Infrastructure.Identity.UserRecord? poster;

    private async Task Prepare(bool clearing)
    {
        await PrepareRecords(flag: true);
        CAccount = await Make("expense", "5102");
        var facts = new FixedClearingFacts(new IssueClearingFacts(ClearingShape.Shape1, CAccount, await MappingVersion()));
        Effect = new CommercialDirectOutboundEffect(CommercialTestType.Name, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, Counter, Clock, new CommercialClearingOptions(clearing), clearing ? facts : null);
        ComposeDirect([Effect]);
        Revenue = await Make("revenue"); Receivable = await Make("asset");
    }

    private async Task<string[]> Nonzero()
    {
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync();
        var r = await CommercialAccountingPending.ReportAsync(conn, tx, Reg(), default);
        await tx.RollbackAsync();
        return [.. r.Where(f => f.Count > 0).Select(f => $"{f.Check}={f.Count}")];
    }

    private async Task<Guid> KeyJournal(Guid document, string eventName, Guid debit, Guid credit, decimal amount)
    {
        JournalLineInput L(Guid account, bool isDebit) => new(account, null, "jod", isDebit ? amount : null, isDebit ? null : amount, Branch, null, null, null);
        var entry = new JournalInput(Day, "s4d3-4", Branch, [L(debit, true), L(credit, false)], null);
        return Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(CommercialAccountingEventKey.Of(document, eventName), entry), false)).Header.Id;
    }

    private async Task Post(Guid journal)
    {
        poster ??= (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, journal))!;
        if (d.Header.Status == JournalStatus.Posted) return;
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, journal, d.Header.Revision));
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, journal, submitted.Header.Revision, false)).Header.Status);
    }

    /// <summary>Sets a journal Posted by a trigger-disabled write (the posting stamps are copied from an already posted donor journal so the table's CHECK holds): the state the S4d3-5j posting guard refuses to reach through the real posting path.</summary>
    private async Task PostByBypass(Guid journal, Guid donor) => await Sql($"ALTER TABLE {JE.Table} DISABLE TRIGGER USER; UPDATE {JE.Table} t SET {JE.Status} = 4, {JE.Number} = 'BYPASS-' || t.{JE.Id}::text, {JE.PostedBy} = d.{JE.PostedBy}, {JE.PostedAt} = d.{JE.PostedAt}, {JE.Period} = d.{JE.Period} FROM {JE.Table} d WHERE d.{JE.Id} = '{donor}' AND t.{JE.Id} = '{journal}'; ALTER TABLE {JE.Table} ENABLE TRIGGER USER");

    private async Task Raw(string table, string set, string where) => await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; UPDATE {table} SET {set} WHERE {where}; ALTER TABLE {table} ENABLE TRIGGER USER");

    [PostgresFact]
    public async Task A_reclass_required_issue_makes_the_cogs_event_a_second_required_event_and_each_stage_is_reported()
    {
        await Prepare(clearing: true);
        var inv = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(inv));
        var issue = (await PostingOf(inv.Id)).JournalEntryId!.Value;
        Assert.True(Assert.Single(await Rows()).ReclassRequired);
        Assert.Equal(["accounting_effect_missing=1"], await Nonzero());                         // revenue stage
        var revenue = await KeyJournal(inv.Id, CommercialAccountingEventKey.Revenue, Receivable, Revenue, 50m);
        Assert.Equal(["accounting_effect_pending=1"], await Nonzero());
        await Post(revenue);
        Assert.Equal(["accounting_effect_missing=1"], await Nonzero());                         // revenue Posted: the cogs reclass is still required
        var cogs = await KeyJournal(inv.Id, CommercialAccountingEventKey.Cogs, CAccount, K, 30m);
        Assert.Equal(["accounting_effect_pending=1"], await Nonzero());                         // a Draft reclass is pending, never done
        await PostByBypass(cogs, revenue);                                                               // a Posted reclass over an issue journal that is NOT Posted (still a Draft) is inconsistent: the S4d3-5j posting guard refuses to post it, so the state is reached by a trigger-disabled write (the derived finding exists for exactly the bypass)
        Assert.Equal(["accounting_cogs_inconsistent=1"], await Nonzero());
        await Post(issue);                                                                      // the issue journal posts: the invariant holds, nothing pending
        Assert.Empty(await Nonzero());
        await Raw(JE.Table, $"{JE.Status} = 5", $"{JE.Id} = '{cogs}'");                         // a Reversed reclass (status 5; Cancelled is 6, same result) reports failed (OQ-7 applies), restored afterwards
        try { Assert.Equal(["accounting_effect_failed=1"], await Nonzero()); }
        finally { await Raw(JE.Table, $"{JE.Status} = 4", $"{JE.Id} = '{cogs}'"); }
        Assert.Empty(await Nonzero());
    }

    [PostgresFact]
    public async Task A_posted_issue_journal_that_no_longer_debits_its_holder_for_the_recorded_cost_is_inconsistent()
    {
        await Prepare(clearing: true);
        var inv = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(inv));
        var issue = (await PostingOf(inv.Id)).JournalEntryId!.Value;
        await Post(issue);
        var revenue = await KeyJournal(inv.Id, CommercialAccountingEventKey.Revenue, Receivable, Revenue, 50m);
        await Post(revenue);
        await PostByBypass(await KeyJournal(inv.Id, CommercialAccountingEventKey.Cogs, CAccount, K, 30m), revenue);   // planted without the effect's record: the S4d3-5j posting guard refuses it (rows without a record), so it is set Posted by a trigger-disabled write
        Assert.Empty(await Nonzero());
        var where = $"{JL.Entry} = '{issue}' AND {JL.BaseDebit} > 0";
        await Raw(JL.Table, $"{JL.Account} = '{CAccount}'", where);                             // the counter debit moved to another account (the draft-edit case of plan M-1, once it left Draft)
        try { Assert.Equal(["accounting_cogs_inconsistent=1"], await Nonzero()); }
        finally { await Raw(JL.Table, $"{JL.Account} = '{K}'", where); }
        Assert.Empty(await Nonzero());
    }

    [PostgresFact]
    public async Task A_flag_off_issue_requires_no_cogs_event_and_an_edited_issue_journal_is_never_reported_for_it()
    {
        await Prepare(clearing: false);
        var inv = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(inv));
        var issue = (await PostingOf(inv.Id)).JournalEntryId!.Value;
        Assert.False(Assert.Single(await Rows()).ReclassRequired);                              // issue_on_company_k
        await Post(issue);
        Assert.Equal(["accounting_effect_missing=1"], await Nonzero());                         // only the revenue event
        await Post(await KeyJournal(inv.Id, CommercialAccountingEventKey.Revenue, Receivable, Revenue, 50m));
        Assert.Empty(await Nonzero());                                                          // no cogs event required
        await Raw(JL.Table, $"{JL.Account} = '{CAccount}'", $"{JL.Entry} = '{issue}' AND {JL.BaseDebit} > 0");
        Assert.Empty(await Nonzero());                                                          // informational only for flag-off rows: never blocks
    }

    [PostgresFact]
    public async Task The_close_probe_blocks_on_the_missing_cogs_event_and_agrees_with_the_report()
    {
        await Prepare(clearing: true);
        var inv = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(inv));
        await Post(await KeyJournal(inv.Id, CommercialAccountingEventKey.Revenue, Receivable, Revenue, 50m));
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync();
        Assert.True(await CommercialAccountingPending.HasPendingAsync(conn, tx, Reg(), Day, Day, default));   // the cogs event is missing: the close probe blocks
        await tx.RollbackAsync();
        Assert.Equal(["accounting_effect_missing=1"], await Nonzero());                         // same SQL behind the report and the probe
    }
}
