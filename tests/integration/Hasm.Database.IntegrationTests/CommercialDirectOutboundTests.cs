using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared fixtures of the 3.13-S3c classes (no tests here). The TEST composition flags the internal test type with the direct-mode outbound physical effect through the DI seam (<see cref="ICommercialPhysicalEffectRegistry"/>);
/// production registers none. One stocked item in warehouse W1 (10 units at a total cost of 100), a submitter holding create+submit and an approver holding approve+post on W1. Disposable cluster only.
/// </summary>
public abstract class CommercialDirectTestBase : CommercialTestBase
{
    /// <summary>Counts the calls of the counting hook (and optionally throws): a test double of <see cref="IPostedBusinessTransactionCounter"/>.</summary>
    protected sealed class ProbeCounter : IPostedBusinessTransactionCounter
    {
        public readonly List<(string Kind, Guid Source)> Calls = [];
        public bool Throw { get; set; }
        public Task RecordOnceAsync(CompanyAuditedWork work, string kind, Guid sourceId, CancellationToken ct = default)
        {
            lock (Calls) Calls.Add((kind, sourceId));
            if (Throw) throw new InvalidOperationException("counter failed on purpose");
            return Task.CompletedTask;
        }
    }

    protected CompanyAuditedTransactions Tx => new(Resolver, Audit, Clock);
    protected InventoryCostingService Cost = null!;
    protected InventoryAccountingService Acc = null!;
    protected JournalService Journal = null!;
    protected StockPostingService Posting = null!;
    protected StockDocumentService StockDocs = null!;
    protected FiscalCalendarService Calendar = null!;
    protected CompanyWarehouseService Warehouses = null!;
    protected CommercialDirectOutboundEffect Effect = null!;
    protected ProbeCounter Counter = null!;
    protected Guid Branch, Party, W1;
    protected Guid Item, Unit;
    protected UserRecord Submitter = null!, Approver = null!;
    protected static readonly string[] SubmitterCodes = [PermissionCatalog.Codes.StockDocsCreate, PermissionCatalog.Codes.StockDocsSubmit];
    protected static readonly string[] ApproverCodes = [PermissionCatalog.Codes.StockDocsApprove, PermissionCatalog.Codes.StockDocsPost];
    private int keys, items;

    protected async Task PrepareDirect(bool accounting = true, bool flag = true, decimal stocked = 10m)
    {
        await Prepare();
        var tx = Tx;
        Calendar = new FiscalCalendarService(Resolver, tx, new PeriodCloseGuard(), new FinancialHistoryGuard(), Clock);
        Ok(await Inv.SaveSettingsAsync(Admin.Id, Company.Id, 0, new InventorySettingsInput(2)));
        Cost = new InventoryCostingService(Resolver, tx, Inv, Clock);
        Acc = new InventoryAccountingService(Resolver, tx, Clock);
        Journal = new JournalService(Resolver, tx, Clock);
        Posting = new StockPostingService(Resolver, tx, Cost, Journal, Clock);
        StockDocs = new StockDocumentService(Resolver, tx, Clock);
        Warehouses = new CompanyWarehouseService(Resolver, tx, new WarehouseLimitPolicy(50), Clock);
        if (accounting)
        {
            var chart = new ChartOfAccountsService(Resolver, tx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
            AccountView Make(string code, string type) => Ok(chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult());
            Ok(await Acc.SaveAsync(Admin.Id, Company.Id, 0, new InventoryAccountingInput(Make("1301", "asset").Id, Make("2101", "liability").Id, Make("5101", "expense").Id, [], null)));
        }
        Branch = (await Main()).Id;
        Party = await NewCustomerId("C1");
        W1 = await NewWarehouse("DW1");
        (Item, Unit) = await NewItemAndUnit("DIR1");
        if (stocked > 0) await Stock(Item, W1, stocked, stocked * 10m);
        Submitter = (await Member(SubmitterCodes, ScopeKind.Warehouse, W1)).User;
        Approver = (await Member(ApproverCodes, ScopeKind.Warehouse, W1)).User;
        Counter = new ProbeCounter();
        Effect = new CommercialDirectOutboundEffect(CommercialTestType.Name, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, Counter, Clock);
        ComposeDirect(flag ? [Effect] : []);
    }

    /// <summary>Recomposes the commercial service with the given physical effects (the DI seam: a registry built from the effects).</summary>
    protected void ComposeDirect(IEnumerable<ICommercialPhysicalEffect> effects)
    {
        Docs = new CommercialDocumentService(Resolver, Tx, Clock, TestRegistry(), Pricing, Tax, new CommercialPhysicalEffectRegistry(effects));
        DocMgmt = new CommercialDocumentManagementService(Rbac, Docs);
    }

    protected async Task<Guid> NewWarehouse(string code) =>
        Ok(await Warehouses.CreateAsync(Admin.Id, Company.Id, new WarehouseInput(code, Branch, "مستودع", "Warehouse " + code, null, null, null, null, null, null, null, null))).Id;

    protected async Task Stock(Guid item, Guid warehouse, decimal quantity, decimal amount) =>
        await Cost.ReceiveAsync(Company.Id, Admin.Id, new CostingReceiptRequest($"seed-{Interlocked.Increment(ref keys)}", new DateOnly(2026, 3, 10), null, [new CostingReceiptLine(item, warehouse, quantity, amount)]));

    /// <summary>A priced service item (no stock effect possible).</summary>
    protected async Task<(Guid Item, Guid Unit)> NewServiceItem()
    {
        var code = "SRV" + Interlocked.Increment(ref items);
        var u = Ok(await CInv.CreateUnitAsync(Admin.Id, Company.Id, new UnitInput("PCS-" + code, "وحدة", "Piece", 3)));
        var g = Ok(await CInv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("G-" + code, "مجموعة", "Group", null, null)));
        var item = Ok(await CInv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, "خدمة", "Service", 2, g.Id, u.Id, null, null, false, false, false, null, [])));
        var list = Ok(await Pricing.CreatePriceListAsync(Admin.Id, Company.Id, new PriceListInput("PL-" + code, "قائمة", "List", 10, "JOD", new DateOnly(2026, 1, 1), null, true, null)));
        Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, list.Id, new PriceEntryInput(item.Id, null, u.Id, 0m, 10m, null)));
        return (item.Id, u.Id);
    }

    /// <summary>A direct-mode invoice of the given lines (item, unit, quantity, warehouse), created by the administrator and submitted by <see cref="Submitter"/>.</summary>
    protected async Task<CommercialDocumentView> Submitted(string type = CommercialTestType.Name, int mode = 1, DateOnly? date = null, params (Guid Item, Guid Unit, decimal Qty, Guid? Warehouse)[] lines)
    {
        if (lines.Length == 0) lines = [(Item, Unit, 2m, W1)];
        var input = new CommercialDocumentInput(type, Branch, Party, "jod", date ?? Day, mode, null, $"dir-key-{Interlocked.Increment(ref keys):00000}", [.. lines.Select(l => new CommercialLineInput(l.Item, l.Unit, l.Qty, l.Warehouse))]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        return Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision));
    }

    protected Task<ConfigResult<CommercialDocumentView>> Approve(CommercialDocumentView d, Guid? approver = null) => Docs.ApproveAsync(approver ?? Approver.Id, Company.Id, d.Id, d.Revision);

    protected sealed record Snapshot(long StockDocuments, long CostOperations, long Postings, long Journals, long Events, long EventLines, long Numbers, long PhysicalAudit, long StockAudit, long ApprovedDocuments);

    protected async Task<Snapshot> Everything() =>
        new(await Sql<long>($"SELECT count(*) FROM {SD.Table}"), await Sql<long>($"SELECT count(*) FROM {CO.Table} WHERE {CO.Key} LIKE 'stock_document:%'"), await Sql<long>($"SELECT count(*) FROM {SP.Table}"),
            await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Sql<long>($"SELECT count(*) FROM {PE.Table}"), await Sql<long>($"SELECT count(*) FROM {PEL.Table}"),
            await Sql<long>($"SELECT count(*) FROM {NI.Table}"), await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded}"),
            await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} BETWEEN 1140 AND 1146 OR {Audit_.EventType} IN ({CostingAuditEvents.Issued}, {StockPostingAuditEvents.Posted})"), await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3"));

    protected async Task<List<T>> SqlList<T>(string sql)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await r.ReadAsync()) list.Add(r.GetFieldValue<T>(0));
        return list;
    }

    protected static readonly Snapshot Nothing = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    protected async Task<decimal> OnHand(Guid? item = null) => (await Cost.GetPositionAsync(Company.Id, item ?? Item, W1))!.Quantity;
    protected async Task<CommercialDocumentView> Reload(Guid id) => (await Docs.GetAsync(Company.Id, id))!;

    protected async Task AssertBusinessAuditSound()
    {
        var report = await new AuditVerifier(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), AuditKeys, AuditCheckpoints).VerifyAsync(AuditStream.ForBusiness(Company.Id));
        Assert.True(report.Verdict == AuditVerdict.Verified || report.Findings.All(f => f.Severity == FindingSeverity.Note), $"business audit stream: {report.Verdict}: {string.Join(", ", report.Findings.Select(f => $"{f.Code}@{f.Seq}"))}");
        Assert.Equal(await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"), report.Events);
        Assert.Equal(report.Events, report.VerifiedThroughSeq);
    }

    protected const string FailFunction = "CREATE FUNCTION zz_forced_failure() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'forced failure' USING ERRCODE = 'P0001'; END $$;";
}

/// <summary>
/// Phase 3.13 slice S3c, direct mode OUTBOUND (docs/PHASE-3.13.md section 6.2, Q17 / D-206 design (a)): approving a direct-mode invoice of a type registered with the physical effect executes exactly ONE stock Issue document
/// through the stock posting service, records ONE physical event (<c>commdoc:&lt;id&gt;:physical:1</c>) with its lines and calls the counting hook once, all in the transaction of the approval; every refusal refuses the WHOLE approval and
/// writes nothing. The effect is registered by this TEST composition only. Disposable cluster only.
/// </summary>
public class CommercialDirectOutboundTests : CommercialDirectTestBase
{
    [PostgresFact]
    public async Task Approval_executes_exactly_one_stock_document_one_costing_operation_and_writes_one_event_with_its_lines()
    {
        await PrepareDirect();
        var (item2, unit2) = await NewItemAndUnit("DIR2");
        await Stock(item2, W1, 5m, 50m);
        var inv = await Submitted(lines: [(Item, Unit, 4m, W1), (item2, unit2, 1m, W1)]);
        var before = await Everything();
        Assert.Equal(Nothing, before);

        var approved = Ok(await Approve(inv));
        Assert.Equal((CommercialStatus.Approved, Approver.Id), (approved.Status, approved.ApprovedBy));
        Assert.NotNull(approved.OfficialNumber);
        var key = $"commdoc:{inv.Id:D}:physical:1";
        var after = await Everything();
        Assert.Equal(new Snapshot(1, 1, 1, 1, 1, 2, after.Numbers, 1, after.StockAudit, 1), after);

        // the event: key, kind outbound, mode direct, ordinal 1, the stock document and the costing operation of the posting, an exact LineCount
        var stockId = await Sql<Guid>($"SELECT {SD.Id} FROM {SD.Table}");
        var posting = (await Posting.GetAsync(Company.Id, stockId))!;
        Assert.Equal((key, (short)1, (short)1, 1, stockId, posting.CostOperationId, 2, Approver.Id), (
            await Sql<string>($"SELECT {PE.EventKey} FROM {PE.Table}"), await Sql<short>($"SELECT {PE.Kind} FROM {PE.Table}"), await Sql<short>($"SELECT {PE.Mode} FROM {PE.Table}"), await Sql<int>($"SELECT {PE.Ordinal} FROM {PE.Table}"),
            await Sql<Guid>($"SELECT {PE.StockDocumentId} FROM {PE.Table}"), await Sql<Guid>($"SELECT {PE.CostOperationId} FROM {PE.Table}"), await Sql<int>($"SELECT {PE.LineCount} FROM {PE.Table}"), await Sql<Guid>($"SELECT {PE.CreatedBy} FROM {PE.Table}")));
        Assert.Equal([4m, 1m], (await SqlList<decimal>($"SELECT {PEL.Quantity} FROM {PEL.Table} ORDER BY {PEL.LineNo}")));
        // the stock document is an APPROVED, numbered Issue created by the invoice's submitter and approved by its approver, posted once at the actual cost
        var stock = (await StockDocs.GetAsync(Company.Id, stockId))!;
        Assert.Equal(((int)StockDocType.Issue, (int)StockDocStatus.Approved, Submitter.Id, Approver.Id, W1, key), (stock.DocType, stock.Status, stock.CreatedBy, stock.DecidedBy, stock.SourceWarehouseId, stock.Reference));
        Assert.NotNull(stock.Number);
        Assert.Equal(StockPostingService.KeyOf(stockId), await Sql<string>($"SELECT {CO.Key} FROM {CO.Table} WHERE {CO.Id} = '{posting.CostOperationId}'"));
        Assert.Equal(50m, posting.TotalValue);                                                                       // 4 x 10 + 1 x 10 at the actual cost
        Assert.Equal((6m, 4m), (await OnHand(), await OnHand(item2)));
        // the counting hook was called exactly once, at this single call site
        Assert.Equal([(CommercialDirectOutboundEffect.CountingKind, inv.Id)], Counter.Calls);
        Assert.Equal(1L, await Events(CommercialAuditEvents.PhysicalEventRecorded));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_retry_after_success_is_idempotent_and_writes_nothing_more()
    {
        await PrepareDirect();
        var inv = await Submitted();
        var approved = Ok(await Approve(inv));
        var snapshot = await Everything();
        Assert.Equal(1, snapshot.Events);
        Fails(await Approve(inv), ConfigStatus.PreconditionFailed, "revision_conflict");                             // the old revision
        Fails(await Docs.ApproveAsync(Approver.Id, Company.Id, inv.Id, approved.Revision), ConfigStatus.Conflict, "document_not_submitted");   // the current one
        Assert.Equal(snapshot, await Everything());
        Assert.Single(Counter.Calls);
        Assert.Equal(8m, await OnHand());
    }

    [PostgresFact]
    public async Task An_approver_without_post_on_the_warehouse_or_a_submitter_without_create_is_refused_atomically()
    {
        await PrepareDirect();
        var noPost = (await Member([PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Warehouse, W1)).User;
        var otherWarehouse = (await Member(ApproverCodes, ScopeKind.Warehouse, await NewWarehouse("DW2"))).User;
        var inv = await Submitted();
        foreach (var lacking in new[] { noPost.Id, otherWarehouse.Id })
        {
            Fails(await Approve(inv, lacking), ConfigStatus.Forbidden, "stock_authority_missing");
            Assert.Equal(Nothing, await Everything());
            var doc = await Reload(inv.Id);
            Assert.Equal((CommercialStatus.Submitted, inv.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));   // still submitted, no number consumed
        }
        // a submitter who cannot create or submit stock documents on the warehouse
        var weak = (await Member([PermissionCatalog.Codes.StockDocsView], ScopeKind.Warehouse, W1)).User;
        var input = new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 1, null, "dir-weak-submitter", [new CommercialLineInput(Item, Unit, 1m, W1)]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        var s = Ok(await Docs.SubmitAsync(weak.Id, Company.Id, d.Id, d.Revision));
        Fails(await Approve(s), ConfigStatus.Forbidden, "stock_authority_missing");
        Assert.Equal(Nothing, await Everything());
        Assert.Equal(10m, await OnHand());
        Assert.Empty(Counter.Calls);
        // with the authority in place the very same documents approve
        Ok(await Approve(inv));
        Assert.Equal(1, (await Everything()).Events);
    }

    [PostgresFact]
    public async Task An_approver_who_is_the_creator_the_last_editor_or_the_submitter_is_refused_and_nothing_is_written()
    {
        await PrepareDirect();
        var inv = await Submitted();
        foreach (var same in new[] { Submitter.Id, Admin.Id })
        {
            Fails(await Approve(inv, same), ConfigStatus.Conflict, "approver_not_independent");
            Assert.Equal(Nothing, await Everything());
        }
        Assert.Empty(Counter.Calls);
        Assert.Equal(CommercialStatus.Submitted, (await Reload(inv.Id)).Status);
    }

    [PostgresFact]
    public async Task Insufficient_stock_refuses_the_whole_approval_and_a_later_retry_succeeds()
    {
        await PrepareDirect(stocked: 3m);
        var inv = await Submitted(lines: [(Item, Unit, 5m, W1)]);
        Fails(await Approve(inv), ConfigStatus.Conflict, "insufficient_stock");
        Assert.Equal(Nothing, await Everything());                                                                    // no number, no stock document, no cost operation, no event
        var doc = await Reload(inv.Id);
        Assert.Equal((CommercialStatus.Submitted, inv.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));
        Assert.Equal(3m, await OnHand());
        Assert.Empty(Counter.Calls);
        await Stock(Item, W1, 10m, 100m);
        Ok(await Approve(inv));
        Assert.Equal(new[] { 1L, 1L }, new[] { (await Everything()).Events, (long)Counter.Calls.Count });
        Assert.Equal(8m, await OnHand());
    }

    [PostgresFact]
    public async Task A_missing_inventory_accounting_configuration_refuses_after_costing_and_leaves_no_trace()
    {
        await PrepareDirect(accounting: false);
        var inv = await Submitted();
        Fails(await Approve(inv), ConfigStatus.Conflict, "inventory_accounting_not_configured");                    // thrown by the posting AFTER the engine costed the issue
        Assert.Equal(Nothing, await Everything());
        Assert.Equal(10m, await OnHand());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Equal(CommercialStatus.Submitted, (await Reload(inv.Id)).Status);
    }

    [PostgresFact]
    public async Task A_service_line_a_missing_warehouse_or_two_warehouses_refuse_the_whole_approval_with_stable_codes()
    {
        await PrepareDirect();
        var (svc, svcUnit) = await NewServiceItem();
        Fails(await Approve(await Submitted(lines: [(Item, Unit, 1m, W1), (svc, svcUnit, 1m, W1)])), ConfigStatus.Conflict, "non_stock_item");
        Fails(await Approve(await Submitted(lines: [(Item, Unit, 1m, null)])), ConfigStatus.Conflict, "warehouse_required");
        var w2 = await NewWarehouse("DW2");
        var both = (await Member([.. ApproverCodes], ScopeKind.Company, null)).User;
        var subm = (await Member([.. SubmitterCodes], ScopeKind.Company, null)).User;
        var input = new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 1, null, "dir-two-wh", [new CommercialLineInput(Item, Unit, 1m, W1), new CommercialLineInput(Item, Unit, 1m, w2)]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        Fails(await Approve(Ok(await Docs.SubmitAsync(subm.Id, Company.Id, d.Id, d.Revision)), both.Id), ConfigStatus.Conflict, "multiple_warehouses_not_supported");
        Assert.Equal(Nothing, await Everything());
        Assert.Empty(Counter.Calls);
    }

    [PostgresFact]
    public async Task A_closed_fiscal_period_refuses_the_approval_and_nothing_is_written()
    {
        await PrepareDirect();
        var inv = await Submitted(date: new DateOnly(2026, 8, 5));
        var p = (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, 8, 1));
        Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, p.Id, p.Revision));
        Fails(await Approve(inv), ConfigStatus.Conflict, "fiscal_period_soft_closed");
        Assert.Equal(Nothing, await Everything());
        Assert.Empty(Counter.Calls);
    }

    [PostgresFact]
    public async Task A_type_without_the_physical_flag_and_a_separate_mode_document_never_produce_an_event_or_a_stock_effect()
    {
        await PrepareDirect();
        var other = await Submitted(CommercialTestType.Other);                                                       // registered type, NOT flagged: orders and quotes (D-200)
        Assert.False(new CommercialPhysicalEffectRegistry([Effect]).HasPhysicalEffect(CommercialTestType.Other));
        Ok(await Approve(other));
        var separate = await Submitted(mode: 2);                                                                     // flagged type, separate mode: the event belongs to the delivery (S3d)
        Ok(await Approve(separate));
        var snapshot = await Everything();
        Assert.Equal((0L, 0L, 0L, 0L, 0L, 0L, 2L), (snapshot.StockDocuments, snapshot.CostOperations, snapshot.Postings, snapshot.Events, snapshot.EventLines, snapshot.PhysicalAudit, snapshot.ApprovedDocuments));
        Assert.Equal(10m, await OnHand());
        Assert.Empty(Counter.Calls);
    }

    [PostgresFact]
    public async Task A_document_with_an_event_cannot_be_cancelled_or_sent_back_to_draft_by_the_service_or_by_direct_SQL()
    {
        await PrepareDirect();
        var inv = Ok(await Approve(await Submitted()));
        Assert.False((await Docs.CancelAsync(Admin.Id, Company.Id, inv.Id, inv.Revision, "no longer wanted")).IsOk);
        Assert.False((await Docs.UpdateAsync(Admin.Id, Company.Id, inv.Id, inv.Revision, new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 1, "edit", null, [new CommercialLineInput(Item, Unit, 1m, W1)]))).IsOk);
        Assert.Equal("P0001", await InTx($"UPDATE {CD.Table} SET {CD.Status} = 5 WHERE {CD.Id} = '{inv.Id}'"));     // the S3b guard of 0044 refuses a document that has an event
        Assert.Equal((CommercialStatus.Approved, 1L), ((await Reload(inv.Id)).Status, (await Everything()).Events));
    }
}

/// <summary>
/// Atomicity of the direct-mode approval (3.13-S3c): a forced failure at ANY step after the first write (the stock posting and its costing, the audit event of the stock posting, the event row, an event line, the audit event of the
/// physical event, the counting hook) leaves NO approval, number, stock document, costing operation, posting, journal, event, audit residue or stock movement, and the very same invoice approves once the cause is removed. Disposable cluster only.
/// </summary>
public class CommercialDirectOutboundAtomicityTests : CommercialDirectTestBase
{
    private async Task AssertNothingLeft(CommercialDocumentView inv)
    {
        Assert.Equal(Nothing, await Everything());
        Assert.Equal(10m, await OnHand());
        var doc = await Reload(inv.Id);
        Assert.Equal((CommercialStatus.Submitted, inv.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();                                                                              // no rolled-back event kept, committed or anchored
    }

    private async Task Forced(string table, string? when, string op = "INSERT")
    {
        await PrepareDirect();
        var inv = await Submitted();
        await Sql(FailFunction + $" CREATE TRIGGER zz_forced_failure BEFORE {op} ON {table} FOR EACH ROW {when} EXECUTE FUNCTION zz_forced_failure();");
        var r = await Approve(inv);
        Assert.False(r.IsOk);
        Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (r.Status, r.Code));                              // a database error is never a partial success
        await AssertNothingLeft(inv);
        Assert.Empty(Counter.Calls);
        Counter.Calls.Clear();
        await Sql($"DROP TRIGGER zz_forced_failure ON {table}; DROP FUNCTION zz_forced_failure();");
        Ok(await Approve(inv));                                                                                         // nothing was half done: the same invoice approves, once
        var after = await Everything();
        Assert.Equal((1L, 1L, 1L, 1L, 1L, 1L), (after.StockDocuments, after.CostOperations, after.Postings, after.Events, after.EventLines, after.PhysicalAudit));
        Assert.Equal(8m, await OnHand());
    }

    [PostgresFact] public Task A_failure_in_the_stock_posting_after_costing_leaves_nothing() => Forced(CompanySchema.StockPosting.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_stock_posting_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {StockPostingAuditEvents.Posted})");
    [PostgresFact] public Task A_failure_inserting_the_event_after_costing_leaves_nothing() => Forced(PE.Table, "");
    [PostgresFact] public Task A_failure_inserting_an_event_line_after_the_event_leaves_nothing() => Forced(PEL.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_physical_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded})");

    // L1 of the independent review of PR 261: the steps BEFORE the posting (the stock document create / submit / approve, their audit events, the costing operation, the journal draft) and the commercial Approved audit event
    private static string StockAudit(StockEventKind kind) => $"WHEN (NEW.{Audit_.EventType} = {StockAuditEvents.Of(kind)})";
    private static string StockStatus(StockDocStatus from, StockDocStatus to) => $"WHEN (OLD.{SD.Status} = {(short)from} AND NEW.{SD.Status} = {(short)to})";

    [PostgresFact] public Task A_failure_creating_the_stock_document_leaves_nothing() => Forced(SD.Table, "");
    [PostgresFact] public Task A_failure_submitting_the_stock_document_leaves_nothing() => Forced(SD.Table, StockStatus(StockDocStatus.Draft, StockDocStatus.Submitted), "UPDATE");
    [PostgresFact] public Task A_failure_approving_the_stock_document_leaves_nothing() => Forced(SD.Table, StockStatus(StockDocStatus.Submitted, StockDocStatus.Approved), "UPDATE");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_stock_document_create_leaves_nothing() => Forced(Audit_.Table, StockAudit(StockEventKind.Created));
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_stock_document_submit_leaves_nothing() => Forced(Audit_.Table, StockAudit(StockEventKind.Submitted));
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_stock_document_approve_leaves_nothing() => Forced(Audit_.Table, StockAudit(StockEventKind.Approved));
    [PostgresFact] public Task A_failure_inserting_the_costing_operation_leaves_nothing() => Forced(CO.Table, "");
    [PostgresFact] public Task A_failure_inserting_the_journal_draft_leaves_nothing() => Forced(JE.Table, "");
    [PostgresFact] public Task A_failure_of_the_commercial_Approved_audit_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.Approved})");

    [PostgresFact]
    public async Task A_counting_hook_that_throws_aborts_the_whole_approval_fail_closed()
    {
        await PrepareDirect();
        var inv = await Submitted();
        Counter.Throw = true;
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => Approve(inv));
        Assert.Equal("counter failed on purpose", e.Message);
        Assert.Single(Counter.Calls);                                                                                   // it was reached (after the event), and everything before it went with it
        await AssertNothingLeft(inv);
        Counter.Throw = false; Counter.Calls.Clear();
        Ok(await Approve(inv));
        Assert.Equal([(CommercialDirectOutboundEffect.CountingKind, inv.Id)], Counter.Calls);
        Assert.Equal(1, (await Everything()).Events);
    }
}

/// <summary>
/// Concurrency of the direct-mode approval (3.13-S3c): 12 concurrent approvals of ONE invoice create exactly one approval, one stock effect, one event and one counting call; concurrent approvals of different invoices lose no
/// stock movement; an approval racing a fiscal period close is serialised by the period gate (it commits before the close or is refused after it, never into a closed period). Disposable cluster only.
/// </summary>
public class CommercialDirectOutboundConcurrencyTests : CommercialDirectTestBase
{
    [PostgresFact]
    public async Task Twelve_concurrent_approvals_of_the_same_invoice_create_exactly_one_effect()
    {
        await PrepareDirect();
        var inv = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Approve(inv))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Contains((r.Status, r.Code!), new[] { (ConfigStatus.PreconditionFailed, "revision_conflict"), (ConfigStatus.Conflict, "document_not_submitted") }));
        var s = await Everything();
        Assert.Equal((1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L), (s.StockDocuments, s.CostOperations, s.Postings, s.Events, s.EventLines, s.PhysicalAudit, s.ApprovedDocuments, (long)Counter.Calls.Count));
        Assert.Equal(7m, await OnHand());                                                                               // issued once
        Assert.Equal(1L, await Events(CommercialAuditEvents.Approved));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Concurrent_approvals_of_different_invoices_each_have_exactly_one_effect_and_lose_no_movement()
    {
        await PrepareDirect(stocked: 30m);
        var invoices = new List<CommercialDocumentView>();
        for (var i = 0; i < 6; i++) invoices.Add(await Submitted(lines: [(Item, Unit, 2m, W1)]));
        var results = await Task.WhenAll(invoices.Select(d => Task.Run(() => Approve(d))));
        Assert.All(results, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
        var s = await Everything();
        Assert.Equal((6L, 6L, 6L, 6L, 6L, 6L), (s.StockDocuments, s.CostOperations, s.Postings, s.Events, s.PhysicalAudit, s.ApprovedDocuments));
        Assert.Equal(18m, await OnHand());
        Assert.Equal(6, Counter.Calls.Select(c => c.Source).Distinct().Count());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task An_approval_racing_a_period_close_is_serialised_by_the_period_gate_and_never_lands_in_a_closed_period()
    {
        await PrepareDirect(stocked: 30m);
        foreach (var month in new[] { 4, 5, 7 })
        {
            var date = new DateOnly(2026, month, 10);
            var inv = await Submitted(date: date, lines: [(Item, Unit, 1m, W1)]);
            var p = (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, month, 1));
            var events0 = (await Everything()).Events;
            var approve = Task.Run(() => Approve(inv));
            var close = Task.Run(() => Calendar.SoftCloseAsync(Admin.Id, Company.Id, p.Id, p.Revision));
            await Task.WhenAll(approve, close);
            Assert.True(close.Result.IsOk, $"{close.Result.Status} {close.Result.Code}");
            var r = approve.Result;
            var s = await Everything();
            if (r.IsOk)
            {
                Assert.Equal(events0 + 1, s.Events);                                                                    // committed before the close took the period row
                Assert.Equal(CommercialStatus.Approved, (await Reload(inv.Id)).Status);
            }
            else
            {
                Assert.Equal((ConfigStatus.Conflict, "fiscal_period_soft_closed"), (r.Status, r.Code));                // refused after it, with the stable period code
                Assert.Equal(events0, s.Events);
                Assert.Equal(CommercialStatus.Submitted, (await Reload(inv.Id)).Status);
            }
            Assert.Equal(s.Events, s.StockDocuments); Assert.Equal(s.Events, s.CostOperations);                      // one stock document and one costing operation per event, never one without the other
        }
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }
}

/// <summary>
/// The lock order of the approval of a type WITH a physical effect (docs/PHASE-3.13.md "Lock order", the pin the S3-0 review left to S3c): the branch advisory lock FIRST, then the commercial row lock, then the stock rows, the audit last.
/// Pinned deterministically (an external holder of the advisory lock sees the approval wait for it WITHOUT having taken the row lock), the unflagged type keeps its old order (no advisory lock at all), the inverted order is shown to
/// be the deadlock hazard with no partial effect, and the correct order is stressed against concurrent public stock posting, stock approval and a branch (warehouse) change. Disposable cluster only.
/// </summary>
public class CommercialApprovalLockOrderTests : CommercialDirectTestBase
{
    private async Task<NpgsqlConnection> HoldBranchLockAsync()
    {
        var holder = await Resolver.OpenAsync(Company.Id);
        var htx = await holder.BeginTransactionAsync();
        await using var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", holder, htx);
        lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2);
        await lk.ExecuteNonQueryAsync();
        return holder;                                                                                                  // the open transaction holds the lock until the connection is disposed
    }

    private async Task<long> WaitingForBranchLock()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND classid = @a AND objid = @b AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", conn);
        q.Parameters.AddWithValue("a", (long)CompanyBranchService.LockKey1); q.Parameters.AddWithValue("b", (long)CompanyBranchService.LockKey2);
        return (long)(await q.ExecuteScalarAsync())!;
    }

    private async Task WaitUntilWaiting()
    {
        for (var i = 0; i < 200 && await WaitingForBranchLock() == 0; i++) await Task.Delay(50);
        Assert.Equal(1L, await WaitingForBranchLock());
    }

    /// <summary>Whether the row of the document can be locked right now by somebody else (it cannot while the approval holds it).</summary>
    private async Task<bool> RowIsFree(Guid id)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await using var q = new NpgsqlCommand($"SELECT 1 FROM {CD.Table} WHERE {CD.Id} = @id FOR UPDATE NOWAIT", conn, tx);
            q.Parameters.AddWithValue("id", id);
            await q.ExecuteScalarAsync();
            return true;
        }
        catch (PostgresException e) when (e.SqlState == "55P03") { return false; }
    }

    [PostgresFact]
    public async Task A_flagged_type_takes_the_branch_advisory_lock_BEFORE_the_commercial_row_lock()
    {
        await PrepareDirect();
        var inv = await Submitted();
        Task<ConfigResult<CommercialDocumentView>> approval;
        await using (await HoldBranchLockAsync())
        {
            approval = Task.Run(() => Approve(inv));
            await WaitUntilWaiting();                                                                                   // the approval is waiting for the advisory lock ...
            Assert.False(approval.IsCompleted);
            Assert.True(await RowIsFree(inv.Id));                                                                       // ... and holds NO row lock yet: advisory first, row second
        }
        Ok(await approval.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal(1, (await Everything()).Events);
    }

    [PostgresFact]
    public async Task An_unflagged_type_keeps_its_old_order_and_never_takes_the_advisory_lock()
    {
        await PrepareDirect();
        var other = await Submitted(CommercialTestType.Other);
        await using (await HoldBranchLockAsync())
        {
            var approved = await Approve(other).WaitAsync(TimeSpan.FromSeconds(60));                                    // completes while somebody else holds the branch lock: no advisory lock is taken
            Ok(approved);
            Assert.Equal(0L, await WaitingForBranchLock());
        }
        Assert.Equal(Nothing with { ApprovedDocuments = 1, Numbers = (await Everything()).Numbers }, await Everything());
    }

    [PostgresFact]
    public async Task The_inverted_order_is_the_deadlock_hazard_and_the_safety_net_leaves_no_partial_effect()
    {
        await PrepareDirect();
        var inv = await Submitted();
        await using var rival = await Resolver.OpenAsync(Company.Id);
        await using var rtx = await rival.BeginTransactionAsync();
        await using (var rl = new NpgsqlCommand($"SELECT 1 FROM {CD.Table} WHERE {CD.Id} = @id FOR UPDATE", rival, rtx))      // the INVERTED order: the commercial row first ...
        {
            rl.Parameters.AddWithValue("id", inv.Id);
            await rl.ExecuteScalarAsync();
        }
        var approval = Task.Run(() => Approve(inv));                                                                    // the approval takes the advisory lock, then waits for the row
        for (var i = 0; i < 200 && !(await BranchLockHeld() == 1 && await WaitingForARowLock() >= 1); i++) await Task.Delay(50);   // the approval HOLDS the advisory lock and waits for the row
        Assert.Equal(1L, await BranchLockHeld());
        Assert.False(approval.IsCompleted);
        string? rivalError = null;
        try
        {
            await using var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", rival, rtx);               // ... then the advisory lock: a cycle
            lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2);
            await lk.ExecuteNonQueryAsync();
        }
        catch (PostgresException e) { rivalError = e.SqlState; }
        await rtx.RollbackAsync();
        var r = await approval.WaitAsync(TimeSpan.FromSeconds(60));
        var s = await Everything();
        if (rivalError is not null)
        {
            Assert.Equal("40P01", rivalError);                                                                          // the inverted caller was the victim; the approval then completes normally
            Ok(r);
            Assert.Equal((1L, 1L), (s.Events, s.StockDocuments));
        }
        else
        {
            Assert.Equal((ConfigStatus.Conflict, "concurrent_change"), (r.Status, r.Code));                             // the approval was the victim: a retryable conflict, nothing written
            Assert.Equal(Nothing, s);
        }
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    private async Task<long> BranchLockHeld()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND granted AND classid = @a AND objid = @b AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", conn);
        q.Parameters.AddWithValue("a", (long)CompanyBranchService.LockKey1); q.Parameters.AddWithValue("b", (long)CompanyBranchService.LockKey2);
        return (long)(await q.ExecuteScalarAsync())!;
    }

    private async Task<long> WaitingForARowLock()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand("SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a ON a.pid = l.pid WHERE NOT l.granted AND l.locktype IN ('transactionid', 'tuple') AND a.datname = current_database() AND l.pid <> pg_backend_pid()", conn);
        return (long)(await q.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// M1 of the independent review of PR 261, PINNED (recorded as an ACTIVATION CONDITION in D-271): the business audit stream lock is NOT the last lock of a direct approval (the commercial Approved audit event precedes the effect, whose stock steps
    /// still take row locks), while every other service takes its row locks first and the audit stream lock last. A REAL standard-order writer (<see cref="CompanyInventoryService.UpdateItemAsync"/> of the invoiced item: inventory lock, item row,
    /// audit) racing a flagged approval therefore forms a lock cycle that PostgreSQL detects (40P01). Pinned: exactly ONE side is the victim and rolls back WHOLLY, the other completes, nothing is half done, the ledger and the audit chain stay
    /// sound, and the victim's retry succeeds. The approval as victim returns the clean, retryable 409 <c>concurrent_change</c> (the commercial <c>Mutate</c> maps 40P01; the endpoint maps Conflict to HTTP 409). The rival, if it is the victim, gets the
    /// raw 40P01 exception (the item service maps no deadlock: a finding for that service, not changed here). Production is inert (no type is flagged).
    /// </summary>
    [PostgresFact]
    public async Task A_standard_order_writer_racing_a_flagged_approval_deadlocks_with_one_clean_victim_and_no_partial_effect()
    {
        await PrepareDirect();
        var inv = await Submitted();
        var cur = (await CInv.GetItemAsync(Company.Id, Item))!;
        var input = new ItemInput(cur.Code, "اسم جديد", cur.NameEn, cur.ItemType, cur.GroupId, cur.BaseUnitId, cur.PurchaseUnitId, cur.SalesUnitId, cur.IsLot, cur.IsSerial, cur.HasExpiry, cur.Notes, []);
        // the gate: a trigger makes the rival's UPDATE wait for an advisory lock held by this test AFTER the rival has locked the item row (and before it appends its audit event)
        await Sql($"CREATE FUNCTION zz_gate() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_advisory_xact_lock(777001, 1); RETURN NEW; END $$; CREATE TRIGGER zz_gate BEFORE UPDATE ON {I.Table} FOR EACH ROW EXECUTE FUNCTION zz_gate();");
        Task<(ConfigResult<ItemView>? Result, PostgresException? Error)> rival;
        Task<ConfigResult<CommercialDocumentView>> approval;
        var holder = await Resolver.OpenAsync(Company.Id);
        try
        {
            var htx = await holder.BeginTransactionAsync();
            await using (var g = new NpgsqlCommand("SELECT pg_advisory_xact_lock(777001, 1)", holder, htx)) await g.ExecuteNonQueryAsync();
            rival = Task.Run<(ConfigResult<ItemView>?, PostgresException?)>(async () =>
            {
                try { return (await CInv.UpdateItemAsync(Admin.Id, Company.Id, Item, cur.Revision, input), null); }
                catch (PostgresException e) { return (null, e); }
            });
            await WaitUntil("rival holds the item row and waits at the gate", "wait_event_type = 'Lock' AND wait_event = 'advisory'");
            approval = Task.Run(() => Approve(inv));                                                                    // takes the audit stream lock (Approved event), then waits for the item row of the rival
            await WaitUntil("approval waits for the item row", "wait_event_type = 'Lock' AND wait_event IN ('transactionid', 'tuple')");
        }
        finally { await holder.DisposeAsync(); }                                                                        // rolls the gate transaction back: the rival continues to its audit event = the cycle closes
        var (rr, rivalError) = await rival.WaitAsync(TimeSpan.FromSeconds(60));
        var r = await approval.WaitAsync(TimeSpan.FromSeconds(60));
        await Sql("DROP TRIGGER zz_gate ON " + I.Table + "; DROP FUNCTION zz_gate();");
        var s = await Everything();
        var item = (await CInv.GetItemAsync(Company.Id, Item))!;
        if (rivalError is null)
        {
            Assert.True(rr!.IsOk);
            Assert.False(r.IsOk, "a cycle was expected: both sides cannot complete");
            Assert.Equal((ConfigStatus.Conflict, "concurrent_change"), (r.Status, r.Code));                             // the approval was the victim: a clean, retryable 409, nothing written
            Assert.Equal(Nothing, s);
            Assert.Equal(10m, await OnHand());
            Assert.Equal((CommercialStatus.Submitted, inv.Revision, (string?)null), ((await Reload(inv.Id)).Status, (await Reload(inv.Id)).Revision, (await Reload(inv.Id)).OfficialNumber));
            Assert.Equal(cur.Revision + 1, item.Revision);
            Ok(await Approve(inv));                                                                                     // the retry succeeds
        }
        else
        {
            Assert.Equal("40P01", rivalError.SqlState);                                                                 // the rival was the victim (raw exception: UpdateItemAsync maps no deadlock)
            Ok(r);
            Assert.Equal(cur.Revision, item.Revision);                                                                  // the rival's change rolled back wholly
            Assert.Equal((1L, 1L), (s.Events, s.StockDocuments));
            Ok(await CInv.UpdateItemAsync(Admin.Id, Company.Id, Item, cur.Revision, input));                           // its retry succeeds
        }
        var after = await Everything();
        Assert.Equal((1L, 1L, 1L, 1L), (after.Events, after.StockDocuments, after.CostOperations, after.Postings));
        Assert.Equal(cur.Revision + 1, (await CInv.GetItemAsync(Company.Id, Item))!.Revision);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    /// <summary>Waits until a backend of THIS test's own database is in the given wait state (never counts another database of the shared cluster).</summary>
    private async Task WaitUntil(string what, string waitPredicate)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        for (var i = 0; i < 1000; i++)
        {
            await using var q = new NpgsqlCommand($"SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid() AND {waitPredicate}", conn);
            if ((long)(await q.ExecuteScalarAsync())! >= 1) return;
            await Task.Delay(10);
        }
        Assert.Fail("timed out waiting: " + what);
    }

    [PostgresFact]
    public async Task The_correct_order_never_deadlocks_against_concurrent_approvals_stock_posting_stock_approval_and_a_branch_change()
    {
        await PrepareDirect(stocked: 60m);
        var approver = (await Member([PermissionCatalog.Codes.StockDocsView, PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Company, null)).User;
        const int Rounds = 6;
        var failures = new List<string>();
        var approvals = 0;
        for (var i = 0; i < Rounds; i++)
        {
            var invoices = new[] { await Submitted(lines: [(Item, Unit, 1m, W1)]), await Submitted(lines: [(Item, Unit, 1m, W1)]), await Submitted(lines: [(Item, Unit, 1m, W1)]) };
            StockDocumentView Receipt() => Ok(StockDocs.CreateAsync(Admin.Id, Company.Id, new StockDocumentInput(1, null, W1, "2026-06-15", "lk", null, [new StockLineInput(Item, Unit, 1m, null)])).GetAwaiter().GetResult());
            var toPost = Receipt(); toPost = Ok(await StockDocs.SubmitAsync(Admin.Id, Company.Id, toPost.Id, toPost.Revision)); toPost = Ok(await StockDocs.ApproveAsync(approver.Id, Company.Id, toPost.Id, toPost.Revision));
            var toApprove = Receipt(); toApprove = Ok(await StockDocs.SubmitAsync(Admin.Id, Company.Id, toApprove.Id, toApprove.Revision));
            var round = i;

            async Task Guard(Func<Task> step)
            {
                try { await step(); }
                catch (Exception e) { lock (failures) failures.Add(e is PostgresException p ? $"{p.SqlState} {p.MessageText}" : e.GetType().Name + ": " + e.Message); }
            }
            async Task GuardApproval(CommercialDocumentView d)
            {
                var r = await Approve(d);
                if (r.IsOk) Interlocked.Increment(ref approvals);
                else lock (failures) failures.Add($"approval {r.Status} {r.Code}");
            }

            void Expect<T>(string what, ConfigResult<T> r) { if (!r.IsOk) lock (failures) failures.Add($"{what} {r.Status} {r.Code}"); }
            await Task.WhenAll(invoices.Select(d => Guard(() => GuardApproval(d))).Concat(
            [
                Guard(async () => Expect("stock approve", await StockDocs.ApproveAsync(approver.Id, Company.Id, toApprove.Id, toApprove.Revision))),
                Guard(async () => Expect("stock post", await Posting.PostAsync(Admin.Id, Company.Id, toPost.Id, toPost.Revision, new StockPostInput([new StockPostLineInput(1, 10m)])))),
                Guard(async () => Expect("warehouse", await Warehouses.CreateAsync(Admin.Id, Company.Id, new WarehouseInput("LK" + round, Branch, "مستودع", "Warehouse", null, null, null, null, null, null, null, null)))),
            ]));
        }
        Assert.True(failures.Count == 0, "unexpected: " + string.Join(" | ", failures));
        Assert.Equal(Rounds * 3, approvals);
        Assert.Equal((long)Rounds * 3, (await Everything()).Events);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }
}
