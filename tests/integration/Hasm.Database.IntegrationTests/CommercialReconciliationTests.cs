using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 slice S4-R1 (D-318, no migration): the READ-ONLY, company-scoped, permission-gated reconciliation report (stock valuation probe, physical track against stock postings and journals, and the NOT BUILT commercial
/// accounting section that keeps the report incomplete). Real company database on the disposable cluster. Tampering uses direct SQL as the owner with the user triggers switched off for one statement, then restores the row.
/// </summary>
public class CommercialReconciliationTests : ExecutionGatesBase
{
    private static readonly DateOnly AsOf = new(2026, 12, 31);
    private CommercialReconciliationService Service() => new(Rbac, Resolver, new CommercialPhysicalEffectRegistry(RealEffects()), Reg2());

    private Hasm.Infrastructure.Identity.UserRecord reader = null!;
    private int holders;

    /// <summary>A member holding exactly the given codes (a code in no preset role cannot be granted through the API: the administrator does not hold it; the role rows are written by the owner, as the purchasing tests do).</summary>
    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"reconholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"reconrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        var a = SystemSchema.RoleAssignment.Table;
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {a} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    private async Task<CommercialReconciliationReport> Report()
    {
        reader ??= await Holder([PermissionCatalog.Codes.ReconciliationView], ScopeKind.Company, null);
        return Ok(await Service().ReportAsync(reader.Id, Company.Id, AsOf));
    }

    /// <summary>The non-zero checks of the report as "section/check=count".</summary>
    private static string[] Nonzero(CommercialReconciliationReport r) => [.. r.Sections.Where(s => s.Name != CommercialReconciliationSections.CommercialAccounting).SelectMany(s => s.Findings.Where(f => f.Count > 0).Select(f => $"{s.Name}/{f.Check}={f.Count}"))];   // the derived commercial accounting section has its own tests (CommercialAccountingPendingTests)

    private static string Flatten(CommercialReconciliationReport r) =>
        string.Join("|", r.Sections.Select(s => $"{s.Name}:{s.Implemented}:{s.UnavailableReason}:" + string.Join(",", s.Findings.Select(f => $"{f.Check}={f.Count}[{string.Join(";", f.Sample)}]"))));

    private async Task<string> Row(string table, string idColumn, Guid id, string column) => (await Sql<string>($"SELECT {column}::text FROM {table} WHERE {idColumn} = '{id}'"))!;

    private async Task Tamper(string table, string set, string where, string restoreSet)
    {
        await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; UPDATE {table} SET {set} WHERE {where}; ALTER TABLE {table} ENABLE TRIGGER USER");
        // the restore runs in the finally block of the caller through Restore
        pending.Add((table, restoreSet, where));
    }

    private readonly List<(string Table, string Set, string Where)> pending = [];

    private async Task Restore()
    {
        foreach (var (table, set, where) in pending) await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; UPDATE {table} SET {set} WHERE {where}; ALTER TABLE {table} ENABLE TRIGGER USER");
        pending.Clear();
    }

    private Hasm.Infrastructure.Identity.UserRecord? poster;

    /// <summary>Takes every draft journal (the stock postings of the approved documents are drafts until the ordinary workflow posts them) through submit and post, so the books are consistent.</summary>
    private async Task PostAllDraftJournals()
    {
        poster ??= (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        foreach (var id in await SqlList<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Status} = 1 ORDER BY {JE.Id}"))
        {
            var d = (await Journal.GetAsync(Company.Id, id))!;
            var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Header.Revision));
            Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, id, submitted.Header.Revision, false)).Header.Status);
        }
    }

    /// <summary>Opening stock through a REAL posted receipt document and its posted journal, so the costing ledger and the inventory account agree (a bare costing receipt is the documented opening-balance limitation of the close probe).</summary>
    private async Task Seed(decimal quantity, decimal amount) => await Seed(Item, Unit, quantity, amount);

    private async Task Seed(Guid item, Guid unit, decimal quantity, decimal amount)
    {
        var created = Ok(await StockDocs.CreateAsync(Submitter.Id, Company.Id, new StockDocumentInput((int)StockDocType.Receipt, null, W1, "2026-03-10", $"recon-seed-{item:N}", null, [new StockLineInput(item, unit, quantity, null)])));
        var submitted = Ok(await StockDocs.SubmitAsync(Submitter.Id, Company.Id, created.Id, created.Revision));
        var approved = Ok(await StockDocs.ApproveAsync(Approver.Id, Company.Id, created.Id, submitted.Revision));
        Ok(await Posting.PostAsync(Approver.Id, Company.Id, created.Id, approved.Revision, new StockPostInput([new StockPostLineInput(1, amount)])));
        await PostAllDraftJournals();
    }

    private async Task<Guid> OrdinaryIssue(string reference, bool reverse)
    {
        var created = Ok(await StockDocs.CreateAsync(Submitter.Id, Company.Id, new StockDocumentInput((int)StockDocType.Issue, W1, null, Day.ToString("yyyy-MM-dd"), reference, null, [new StockLineInput(Item, Unit, 1m, null)])));
        var submitted = Ok(await StockDocs.SubmitAsync(Submitter.Id, Company.Id, created.Id, created.Revision));
        var approved = Ok(await StockDocs.ApproveAsync(Approver.Id, Company.Id, created.Id, submitted.Revision));
        Ok(await Posting.PostAsync(Approver.Id, Company.Id, created.Id, approved.Revision, null));
        await PostAllDraftJournals();
        if (reverse) { Ok(await Posting.ReverseAsync(Admin.Id, Company.Id, created.Id, new StockReverseInput(Day.ToString("yyyy-MM-dd"), "reconciliation test"))); await PostAllDraftJournals(); }
        return created.Id;
    }

    [PostgresFact]
    public async Task The_report_needs_the_company_scope_permission_and_a_branch_grant_or_no_grant_is_refused()
    {
        await Setup2(stocked: 0m); await Seed(100m, 1000m);
        var service = Service();
        var none = await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        var branchOnly = await Holder([PermissionCatalog.Codes.ReconciliationView], ScopeKind.Branch, Branch);
        var company = await Holder([PermissionCatalog.Codes.ReconciliationView], ScopeKind.Company, null);
        Assert.Equal(ConfigStatus.Forbidden, (await service.ReportAsync(Admin.Id, Company.Id, AsOf)).Status);   // the administrator preset does not hold it either
        foreach (var denied in new[] { none, branchOnly })
        {
            var r = await service.ReportAsync(denied.Id, Company.Id, AsOf);
            Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (r.Status, r.Code));
            Assert.Null(r.Value);
        }
        var ok = await service.ReportAsync(company.Id, Company.Id, AsOf);
        Assert.True(ok.IsOk, ok.Code);
        // a user of ANOTHER company id gets the same refusal (the grant is per company)
        Assert.Equal(ConfigStatus.Forbidden, (await service.ReportAsync(company.Id, Guid.NewGuid(), AsOf)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await service.ReportAsync(Guid.NewGuid(), Company.Id, AsOf)).Status);
    }

    [PostgresFact]
    public async Task A_consistent_company_reports_nothing_in_the_physical_and_valuation_sections_the_accounting_section_is_derived_and_not_clean_while_documents_are_unmapped_and_the_report_writes_nothing()
    {
        await Setup2(stocked: 0m); await Seed(100m, 1000m);
        var empty = await Report();
        Assert.Empty(Nonzero(empty));
        // direct invoice (stock effect), separate delivery and its separate invoice (moves nothing)
        var direct = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        var delivery = await ApprovedOf(DeliveryType, 2, Item, Unit, 3m);
        // a SEPARATE-mode invoice covered by the delivery is approved too: role 1 in mode 2 is NOT executing (I2), moves nothing and must never be judged (no event, no missing execution)
        var separate = Ok(await Approve(await Submitted(InvoiceType, 2, 3m, From(delivery, 3m, kind: 2))));
        Assert.Equal(CommercialMode.Separate, separate.Mode);
        Assert.Equal(2L, await EventCount());
        // until the ordinary workflow posts the stock journals the ledger effect is PENDING and the valuation differs (D-202, D-216): the report says so
        Assert.Equal(["physical_track/event_ledger_effect_pending=2", "stock_valuation/inventory_valuation_differences=1"], Nonzero(await Report()).Order());
        await PostAllDraftJournals();
        var before = await Footprint();
        var report = await Report();
        Assert.Equal(before, await Footprint());   // not one document, stock, costing, journal, number or audit row was written
        Assert.Empty(Nonzero(report));
        Assert.Equal(AsOf, report.AsOf);
        Assert.Equal([CommercialReconciliationSections.StockValuation, CommercialReconciliationSections.PhysicalTrack, CommercialReconciliationSections.CommercialAccounting], report.Sections.Select(s => s.Name));
        Assert.Equal(PhysicalTrackChecks.All, report.Sections[1].Findings.Select(f => f.Check));
        var accounting = report.Sections[2];
        Assert.True(accounting.Implemented);   // S4b: derived from the documents and the effective mapping, never stored
        Assert.Null(accounting.UnavailableReason);
        Assert.Equal(CommercialAccountingPendingReasons.All, accounting.Findings.Select(f => f.Check));
        Assert.True(report.Complete);
        // no mapping exists: the three approved executing documents (two invoices, one delivery) are pending, so the report is complete but NOT clean (the evidence of AG-5 itself is S4c)
        Assert.Equal(3L, accounting.Findings.Single(f => f.Check == CommercialAccountingPendingReasons.ConfigurationMissing).Count);
        Assert.False(report.Clean);
        Assert.NotEqual(Guid.Empty, direct.Id); Assert.NotEqual(Guid.Empty, delivery.Id);
        Assert.Equal(Flatten(report), Flatten(await Report()));   // deterministic
    }

    [PostgresFact]
    public async Task A_free_goods_event_whose_stock_posting_needs_no_journal_is_not_pending_it_is_the_explicit_no_journal_required_state()
    {
        await Setup2(stocked: 0m);
        var (free, freeUnit) = await NewItemAndUnit("FREE1");
        await Seed(free, freeUnit, 10m, 0m);   // zero-value receipt: no journal is created (StockPostingService: no journal for a zero total)
        var invoice = await ApprovedOf(InvoiceType, 1, free, freeUnit, 2m);
        await PostAllDraftJournals();
        var ev = await Sql<string>($"SELECT {PE.StockDocumentId}::text FROM {PE.Table} WHERE {PE.DocumentId} = '{invoice.Id}'");
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SP.Table} WHERE {SP.DocumentId} = '{ev}' AND {SP.JournalEntryId} IS NULL"));   // the premise: the posting really has NO journal
        Assert.Empty(Nonzero(await Report()));
    }

    [PostgresFact]
    public async Task Every_check_reports_exactly_its_own_tampering_with_the_total_and_a_sample_and_nothing_else_and_the_restore_makes_it_empty_again()
    {
        await Setup2(stocked: 0m); await Seed(100m, 1000m);
        var invoice = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        var line = Guid.Parse(await Sql<string>($"SELECT {CL.Id}::text FROM {CL.Table} WHERE {CL.DocumentId} = '{invoice.Id}'"));
        var ev = Guid.Parse(await Sql<string>($"SELECT {PE.Id}::text FROM {PE.Table} WHERE {PE.DocumentId} = '{invoice.Id}'"));
        var stockDoc = await Sql<string>($"SELECT {PE.StockDocumentId}::text FROM {PE.Table} WHERE {PE.Id} = '{ev}'");
        var journal = await Sql<string>($"SELECT {SP.JournalEntryId}::text FROM {SP.Table} WHERE {SP.DocumentId} = '{stockDoc}'");
        await PostAllDraftJournals();
        Assert.Empty(Nonzero(await Report()));
        var draftDoc = Ok(await StockDocs.CreateAsync(Submitter.Id, Company.Id, new StockDocumentInput((int)StockDocType.Issue, W1, null, Day.ToString("yyyy-MM-dd"), "recon-draft", null, [new StockLineInput(Item, Unit, 1m, null)]))).Id.ToString();
        var reversedDoc = (await OrdinaryIssue("recon-reversed", reverse: true)).ToString();

        async Task Case(string table, string set, string where, string restore, params string[] expected)
        {
            try
            {
                await Tamper(table, set, where, restore);
                Assert.Equal(expected.Order(), Nonzero(await Report()).Order());
            }
            finally { await Restore(); }
            Assert.Empty(Nonzero(await Report()));
        }

        var lineWhere = $"{CL.Id} = '{line}'"; var evWhere = $"{PE.Id} = '{ev}'"; var jeWhere = $"{JE.Id} = '{journal}'";
        await Case(CL.Table, $"{CL.Quantity} = 1", lineWhere, $"{CL.Quantity} = 2", "physical_track/line_over_executed=1");
        await Case(CL.Table, $"{CL.Quantity} = 5", lineWhere, $"{CL.Quantity} = 2", "physical_track/executing_line_not_executed=1");
        await Case(CD.Table, $"{CD.Status} = 2", $"{CD.Id} = '{invoice.Id}'", $"{CD.Status} = 3", "physical_track/event_on_non_executing_document=1");
        await Case(CD.Table, $"{Role.PhysicalRole} = 0", $"{CD.Id} = '{invoice.Id}'", $"{Role.PhysicalRole} = 1", "physical_track/event_on_non_executing_document=1");
        await Case(PE.Table, $"{PE.LineCount} = 2", evWhere, $"{PE.LineCount} = 1", "physical_track/event_line_count_mismatch=1");
        await Case(PE.Table, $"{PE.StockDocumentId} = '{draftDoc}'", evWhere, $"{PE.StockDocumentId} = '{stockDoc}'", "physical_track/event_stock_document_not_posted=1");
        await Case(PE.Table, $"{PE.StockDocumentId} = '{reversedDoc}'", evWhere, $"{PE.StockDocumentId} = '{stockDoc}'", "physical_track/event_stock_posting_reversed=1");
        // the journal of the event's stock posting still draft: the ledger effect is pending and the costing ledger no longer equals the inventory accounts
        // (a posted journal carries its number, poster, time and period; the table check ties them to the status, so the tampering clears and the restore re-sets them)
        var restoreJe = $"{JE.Status} = 4, {JE.Number} = '{await Row(JE.Table, JE.Id, Guid.Parse(journal), JE.Number)}', {JE.PostedBy} = '{await Row(JE.Table, JE.Id, Guid.Parse(journal), JE.PostedBy)}', " +
            $"{JE.PostedAt} = '{await Row(JE.Table, JE.Id, Guid.Parse(journal), JE.PostedAt)}', {JE.Period} = '{await Row(JE.Table, JE.Id, Guid.Parse(journal), JE.Period)}'";
        string Unposted(int status) => $"{JE.Status} = {status}, {JE.Number} = NULL, {JE.PostedBy} = NULL, {JE.PostedAt} = NULL, {JE.Period} = NULL";
        await Case(JE.Table, Unposted(1), jeWhere, restoreJe, "physical_track/event_ledger_effect_pending=1", "stock_valuation/inventory_valuation_differences=1");
        await Case(JE.Table, Unposted(2), jeWhere, restoreJe, "physical_track/event_ledger_effect_pending=1", "stock_valuation/inventory_valuation_differences=1");
        await Case(JE.Table, Unposted(3), jeWhere, restoreJe, "physical_track/event_ledger_effect_pending=1", "stock_valuation/inventory_valuation_differences=1");
        // reversed outside the stock reversal (status 5, posted fields kept) is a failed ledger effect too
        await Case(JE.Table, $"{JE.Status} = 5", jeWhere, $"{JE.Status} = 4", "physical_track/event_ledger_effect_failed=1", "stock_valuation/inventory_valuation_differences=1");
        await Case(JE.Table, Unposted(6), jeWhere, restoreJe, "physical_track/event_ledger_effect_failed=1", "stock_valuation/inventory_valuation_differences=1");
        // a type WITHOUT a registered physical effect is never judged for a missing execution (an inert type legitimately has no event): only the delivery type is registered here
        try
        {
            await Tamper(CL.Table, $"{CL.Quantity} = 5", lineWhere, $"{CL.Quantity} = 2");
            var delivery = Ok(await new CommercialReconciliationService(Rbac, Resolver, new CommercialPhysicalEffectRegistry([RealEffects()[0]]), Reg2()).ReportAsync(reader.Id, Company.Id, AsOf));
            Assert.Empty(Nonzero(delivery));
            Assert.Equal(["physical_track/executing_line_not_executed=1"], Nonzero(await Report()));
        }
        finally { await Restore(); }
        // the sample carries the offending id and the total counts it
        try
        {
            await Tamper(CL.Table, $"{CL.Quantity} = 1", lineWhere, $"{CL.Quantity} = 2");
            var finding = (await Report()).Sections[1].Findings.Single(f => f.Check == PhysicalTrackChecks.LineOverExecuted);
            Assert.Equal(1L, finding.Count);
            Assert.Equal([line], finding.Sample);
        }
        finally { await Restore(); }
    }
}
