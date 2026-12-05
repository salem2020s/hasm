using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared fixtures of the 3.13-S3e classes (no tests here). The TEST composition flags the internal test type with the INBOUND physical effect and gives it an explicit <see cref="IReceiptValuationSource"/> (test data, NOT a policy:
/// by default every line is valued at quantity x 7); production registers no effect and no source. One stocked item in W1 (10 units at a total cost of 100). Disposable cluster only.
/// </summary>
public abstract class CommercialInboundTestBase : CommercialDirectTestBase
{
    /// <summary>The scripted valuation: the entries returned for a document (default: one entry per line at quantity x 7); a test replaces <see cref="Script"/> to make an amount missing, duplicated, unknown or non-positive.</summary>
    protected sealed class ScriptedValuation : IReceiptValuationSource
    {
        public Func<CommercialDocumentView, IReadOnlyList<ReceiptLineAmount>> Script { get; set; } = d => [.. d.Lines.Select(l => new ReceiptLineAmount(l.LineNo, l.Quantity * 7m))];
        public int Reads;
        public Task<IReadOnlyList<ReceiptLineAmount>> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Reads);
            return Task.FromResult(Script(document));
        }
    }

    protected ScriptedValuation Valuation = null!;
    protected CommercialInboundEffect Inbound = null!;

    /// <summary>Prepares the stocked company and composes the INBOUND effect of the given mode (Direct: purchase invoice, Separate: goods receipt document).</summary>
    protected async Task PrepareInbound(CommercialMode mode = CommercialMode.Direct, bool accounting = true, bool flag = true, decimal stocked = 10m, IReceiptValuationSource? source = null)
    {
        await PrepareDirect(accounting, false, stocked);
        Valuation = new ScriptedValuation();
        Inbound = new CommercialInboundEffect(CommercialTestType.Name, mode, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, source ?? Valuation, Clock);
        ComposeDirect(flag ? [Inbound] : []);
    }

    protected static int ModeNo(CommercialMode mode) => (int)mode;
}

/// <summary>
/// Phase 3.13 slice S3e, INBOUND (docs/PHASE-3.13.md section 6.2): approving a purchase invoice (direct) or a goods receipt document (separate) of a flagged type executes exactly ONE stock Receipt document with explicit per-line amounts
/// from the valuation source, records ONE inbound physical event and its lines, in the transaction of the approval. A missing, duplicated, unknown or non-positive amount refuses the WHOLE approval <c>receipt_amount_required</c> and writes nothing;
/// no commercial journal (GRNI is S4) and no counting call. Disposable cluster only.
/// </summary>
public class CommercialInboundTests : CommercialInboundTestBase
{
    private async Task AssertOneReceipt(CommercialDocumentView doc, CommercialMode mode, decimal total, params decimal[] quantities)
    {
        var key = $"commdoc:{doc.Id:D}:physical:1";
        var after = await Everything();
        Assert.Equal(new Snapshot(1, 1, 1, 1, 1, quantities.Length, after.Numbers, 1, after.StockAudit, 1), after);
        var stockId = await Sql<Guid>($"SELECT {SD.Id} FROM {SD.Table}");
        var posting = (await Posting.GetAsync(Company.Id, stockId))!;
        Assert.Equal((key, (short)2, (short)mode, 1, stockId, posting.CostOperationId, quantities.Length, Approver.Id), (
            await Sql<string>($"SELECT {PE.EventKey} FROM {PE.Table}"), await Sql<short>($"SELECT {PE.Kind} FROM {PE.Table}"), await Sql<short>($"SELECT {PE.Mode} FROM {PE.Table}"), await Sql<int>($"SELECT {PE.Ordinal} FROM {PE.Table}"),
            await Sql<Guid>($"SELECT {PE.StockDocumentId} FROM {PE.Table}"), await Sql<Guid>($"SELECT {PE.CostOperationId} FROM {PE.Table}"), await Sql<int>($"SELECT {PE.LineCount} FROM {PE.Table}"), await Sql<Guid>($"SELECT {PE.CreatedBy} FROM {PE.Table}")));
        Assert.Equal(quantities, await SqlList<decimal>($"SELECT {PEL.Quantity} FROM {PEL.Table} ORDER BY {PEL.LineNo}"));
        var stock = (await StockDocs.GetAsync(Company.Id, stockId))!;
        Assert.Equal(((int)StockDocType.Receipt, (int)StockDocStatus.Approved, Submitter.Id, Approver.Id, W1, key), (stock.DocType, stock.Status, stock.CreatedBy, stock.DecidedBy, stock.TargetWarehouseId, stock.Reference));
        Assert.Null(stock.SourceWarehouseId);
        Assert.Equal(total, posting.TotalValue);                                                                           // exactly the supplied amounts, nothing computed
        Assert.Equal(StockPostingService.KeyOf(stockId), await Sql<string>($"SELECT {CO.Key} FROM {CO.Table} WHERE {CO.Id} = '{posting.CostOperationId}'"));
        Assert.Equal(1L, await Events(CommercialAuditEvents.PhysicalEventRecorded));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Direct_approval_receives_one_stock_document_at_the_supplied_amounts_and_records_one_inbound_event()
    {
        await PrepareInbound();
        var (item2, unit2) = await NewItemAndUnit("INB2");                                    // a (warehouse, item) pair with NO cost position yet: the receipt creates it
        var inv = await Submitted(lines: [(Item, Unit, 4m, W1), (item2, unit2, 1m, W1)]);
        Assert.Equal(Nothing, await Everything());
        var approved = Ok(await Approve(inv));
        Assert.Equal((CommercialStatus.Approved, Approver.Id), (approved.Status, approved.ApprovedBy));
        await AssertOneReceipt(inv, CommercialMode.Direct, 35m, 4m, 1m);                                                   // 4 x 7 + 1 x 7
        Assert.Equal((14m, 1m), (await OnHand(), await OnHand(item2)));
        var p = (await Cost.GetPositionAsync(Company.Id, Item, W1))!;
        Assert.Equal((14m, 128m), (p.Quantity, p.Value));                                                                  // 100 on hand value + 28 received
        Assert.Equal(1, Valuation.Reads);
        // every line carries ITS OWN supplied amount, in line order (a swap between lines would keep the total)
        var lines = (await Posting.GetAsync(Company.Id, await Sql<Guid>($"SELECT {SD.Id} FROM {SD.Table}")))!.Lines.OrderBy(l => l.LineNo).ToList();
        Assert.Equal([Item, item2], lines.Select(l => l.ItemId));
        Assert.Equal([28m, 7m], lines.Select(l => l.Amount));
        Assert.Equal([4m, 1m], lines.Select(l => l.BaseQuantity));
    }

    [PostgresFact]
    public async Task Separate_mode_receipt_document_receives_once_and_the_direct_effect_ignores_a_separate_mode_invoice()
    {
        await PrepareInbound(CommercialMode.Separate);
        var receipt = await Submitted(mode: ModeNo(CommercialMode.Separate), lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(receipt));
        await AssertOneReceipt(receipt, CommercialMode.Separate, 21m, 3m);
        Assert.Equal(13m, await OnHand());

        // the DIRECT effect leaves a separate-mode document alone: no event, no amount read, no stock effect
        await PrepareInbound(CommercialMode.Direct);
        var other = await Submitted(mode: ModeNo(CommercialMode.Separate), lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(other));
        Assert.Equal((Nothing with { ApprovedDocuments = 1, Numbers = 1 }, 0), (await Everything(), Valuation.Reads));
    }

    [PostgresFact]
    public async Task The_separate_effect_refuses_a_direct_mode_document_of_its_type()
    {
        await PrepareInbound(CommercialMode.Separate);
        Fails(await Approve(await Submitted(mode: 1)), ConfigStatus.Conflict, "receipt_requires_separate_mode");
        Assert.Equal((Nothing, 0), (await Everything(), Valuation.Reads));
    }

    [PostgresFact]
    public async Task Production_valuation_source_values_nothing_so_every_receipt_is_refused_in_both_modes()
    {
        foreach (var mode in new[] { CommercialMode.Direct, CommercialMode.Separate })
        {
            await PrepareInbound(mode, source: new NoReceiptValuationSource());
            var doc = await Submitted(mode: ModeNo(mode));
            Fails(await Approve(doc), ConfigStatus.Conflict, "receipt_amount_required");
            Assert.Equal(Nothing, await Everything());
            Assert.Equal(10m, await OnHand());
            Assert.Equal(CommercialStatus.Submitted, (await Reload(doc.Id)).Status);
        }
    }

    [PostgresFact]
    public async Task A_missing_ambiguous_unknown_or_non_positive_amount_refuses_the_whole_approval_and_a_corrected_source_approves()
    {
        await PrepareInbound();
        var (item2, unit2) = await NewItemAndUnit("INB3");
        var doc = await Submitted(lines: [(Item, Unit, 2m, W1), (item2, unit2, 3m, W1)]);
        var scripts = new Dictionary<string, Func<CommercialDocumentView, IReadOnlyList<ReceiptLineAmount>>>
        {
            ["none"] = d => [],
            ["one line missing"] = d => [new ReceiptLineAmount(1, 14m)],
            ["duplicated entry"] = d => [new ReceiptLineAmount(1, 14m), new ReceiptLineAmount(1, 14m), new ReceiptLineAmount(2, 21m)],
            ["two different amounts for one line"] = d => [new ReceiptLineAmount(1, 14m), new ReceiptLineAmount(1, 15m), new ReceiptLineAmount(2, 21m)],
            ["unknown line"] = d => [new ReceiptLineAmount(1, 14m), new ReceiptLineAmount(2, 21m), new ReceiptLineAmount(3, 1m)],
            ["zero amount"] = d => [new ReceiptLineAmount(1, 0m), new ReceiptLineAmount(2, 21m)],
            ["negative amount"] = d => [new ReceiptLineAmount(1, -14m), new ReceiptLineAmount(2, 21m)],
        };
        foreach (var (name, script) in scripts)
        {
            Valuation.Script = script;
            var r = await Approve(doc);
            Assert.True(!r.IsOk && (r.Status, r.Code) == (ConfigStatus.Conflict, "receipt_amount_required"), $"{name}: {r.Status} {r.Code}");
            Assert.Equal(Nothing, await Everything());
            Assert.Equal(10m, await OnHand());
            var d = await Reload(doc.Id);
            Assert.Equal((CommercialStatus.Submitted, doc.Revision, (string?)null), (d.Status, d.Revision, d.OfficialNumber));
        }
        Valuation.Script = d => [.. d.Lines.Select(l => new ReceiptLineAmount(l.LineNo, l.Quantity * 7m))];
        Ok(await Approve(doc));
        await AssertOneReceipt(doc, CommercialMode.Direct, 35m, 2m, 3m);
    }

    [PostgresFact]
    public async Task A_valuation_source_that_throws_aborts_the_approval_fail_closed()
    {
        await PrepareInbound();
        var doc = await Submitted();
        Valuation.Script = _ => throw new InvalidOperationException("valuation failed on purpose");
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => Approve(doc));
        Assert.Equal("valuation failed on purpose", e.Message);
        Assert.Equal((Nothing, 10m), (await Everything(), await OnHand()));
        Valuation.Script = d => [.. d.Lines.Select(l => new ReceiptLineAmount(l.LineNo, l.Quantity * 7m))];
        Ok(await Approve(doc));
        Assert.Equal(1, (await Everything()).Events);
    }

    [PostgresFact]
    public async Task A_retry_after_success_is_idempotent_and_writes_nothing_more()
    {
        await PrepareInbound();
        var doc = await Submitted();
        var approved = Ok(await Approve(doc));
        var snapshot = await Everything();
        Fails(await Approve(doc), ConfigStatus.PreconditionFailed, "revision_conflict");
        Fails(await Docs.ApproveAsync(Approver.Id, Company.Id, doc.Id, approved.Revision), ConfigStatus.Conflict, "document_not_submitted");
        Assert.Equal(snapshot, await Everything());
        Assert.Equal((12m, 1), (await OnHand(), Valuation.Reads));
    }

    [PostgresFact]
    public async Task The_stock_authority_and_independence_rules_of_the_outbound_effect_apply_unchanged()
    {
        await PrepareInbound();
        var noPost = (await Member([PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Warehouse, W1)).User;
        var doc = await Submitted();
        Fails(await Approve(doc, noPost.Id), ConfigStatus.Forbidden, "stock_authority_missing");
        Fails(await Approve(doc, Submitter.Id), ConfigStatus.Conflict, "approver_not_independent");
        Fails(await Approve(doc, Admin.Id), ConfigStatus.Conflict, "approver_not_independent");
        Assert.Equal((Nothing, 0), (await Everything(), Valuation.Reads));                                                   // refused before the valuation is even asked
        Ok(await Approve(doc));
        Assert.Equal(1, (await Everything()).Events);
    }

    [PostgresFact]
    public async Task A_service_line_a_missing_warehouse_or_two_warehouses_refuse_with_the_stable_codes_before_any_amount_is_read()
    {
        await PrepareInbound();
        var (svc, svcUnit) = await NewServiceItem();
        Fails(await Approve(await Submitted(lines: [(Item, Unit, 1m, W1), (svc, svcUnit, 1m, W1)])), ConfigStatus.Conflict, "non_stock_item");
        Fails(await Approve(await Submitted(lines: [(Item, Unit, 1m, null)])), ConfigStatus.Conflict, "warehouse_required");
        var w2 = await NewWarehouse("INW2");
        var both = (await Member([.. ApproverCodes], ScopeKind.Company, null)).User;
        var subm = (await Member([.. SubmitterCodes], ScopeKind.Company, null)).User;
        var input = new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 1, null, "inb-two-wh", [new CommercialLineInput(Item, Unit, 1m, W1), new CommercialLineInput(Item, Unit, 1m, w2)]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        Fails(await Approve(Ok(await Docs.SubmitAsync(subm.Id, Company.Id, d.Id, d.Revision)), both.Id), ConfigStatus.Conflict, "multiple_warehouses_not_supported");
        Assert.Equal((Nothing, 0), (await Everything(), Valuation.Reads));
    }

    [PostgresFact]
    public async Task A_missing_inventory_accounting_configuration_refuses_after_costing_and_leaves_no_trace()
    {
        await PrepareInbound(accounting: false);
        var doc = await Submitted();
        Fails(await Approve(doc), ConfigStatus.Conflict, "inventory_accounting_not_configured");
        Assert.Equal((Nothing, 10m), (await Everything(), await OnHand()));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Equal(CommercialStatus.Submitted, (await Reload(doc.Id)).Status);
    }

    [PostgresFact]
    public async Task A_closed_fiscal_period_refuses_the_approval_and_nothing_is_written()
    {
        await PrepareInbound();
        var doc = await Submitted(date: new DateOnly(2026, 8, 5));
        var p = (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, 8, 1));
        Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, p.Id, p.Revision));
        Fails(await Approve(doc), ConfigStatus.Conflict, "fiscal_period_soft_closed");
        Assert.Equal(Nothing, await Everything());
    }

    [PostgresFact]
    public async Task A_type_without_the_flag_or_without_the_effect_never_produces_an_event_or_asks_for_an_amount()
    {
        await PrepareInbound();
        Ok(await Approve(await Submitted(CommercialTestType.Other)));                                                      // registered type, NOT flagged
        Assert.Equal((Nothing with { ApprovedDocuments = 1, Numbers = 1 }, 0), (await Everything(), Valuation.Reads));
        await PrepareInbound(flag: false);                                                                                  // production composition: no effect registered
        Ok(await Approve(await Submitted()));
        Assert.Equal((Nothing with { ApprovedDocuments = 1, Numbers = 1 }, 0), (await Everything(), Valuation.Reads));
        Assert.Equal(10m, await OnHand());
    }

    [PostgresFact]
    public async Task A_document_with_an_inbound_event_cannot_be_cancelled_edited_or_sent_back_to_draft()
    {
        await PrepareInbound();
        var doc = Ok(await Approve(await Submitted()));
        Assert.False((await Docs.CancelAsync(Admin.Id, Company.Id, doc.Id, doc.Revision, "no longer wanted")).IsOk);
        Assert.Equal("P0001", await InTx($"UPDATE {CompanySchema.CommercialDocument.Table} SET {CompanySchema.CommercialDocument.Status} = 5 WHERE {CompanySchema.CommercialDocument.Id} = '{doc.Id}'"));
        Assert.Equal((CommercialStatus.Approved, 1L), ((await Reload(doc.Id)).Status, (await Everything()).Events));
    }

    [PostgresFact]
    public async Task The_pre_lock_phase_locks_the_items_positions_and_the_inventory_and_RECEIPT_counter_accounts_and_nothing_else()
    {
        await PrepareInbound();
        var (item2, unit2) = await NewItemAndUnit("INB4");
        var doc = await Submitted(lines: [(Item, Unit, 1m, W1)]);
        await using var readConn = await Resolver.OpenAsync(Company.Id);
        var cfg = await InventoryAccountingService.ReadAsync(readConn, null, null, default);
        var inventoryAccount = cfg.DefaultInventoryAccountId!.Value;
        var receiptCounter = cfg.ReceiptCounterAccountId!.Value;
        var issueCounter = cfg.IssueCounterAccountId!.Value;
        async Task<string?> Probe(string sql)
        {
            await using var conn = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
            await conn.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand(sql + " FOR UPDATE NOWAIT", conn);
            try { await cmd.ExecuteNonQueryAsync(); return null; } catch (Npgsql.PostgresException e) { return e.SqlState; }
        }
        var locked = new List<string?>();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Tx.ExecuteAsync(Company.Id, async work =>
        {
            await Inbound.PreLockAsync(work, doc);
            locked.Add(await Probe($"SELECT 1 FROM {CompanySchema.Item.Table} WHERE {CompanySchema.Item.Id} = '{Item}'"));
            locked.Add(await Probe($"SELECT 1 FROM {CompanySchema.CostPosition.Table} WHERE {CompanySchema.CostPosition.ItemId} = '{Item}' AND {CompanySchema.CostPosition.WarehouseId} = '{W1}'"));
            locked.Add(await Probe($"SELECT 1 FROM {CompanySchema.Warehouse.Table} WHERE {CompanySchema.Warehouse.Id} = '{W1}'"));
            locked.Add(await Probe($"SELECT 1 FROM {CompanySchema.Account.Table} WHERE {CompanySchema.Account.Id} = '{inventoryAccount}'"));
            locked.Add(await Probe($"SELECT 1 FROM {CompanySchema.Account.Table} WHERE {CompanySchema.Account.Id} = '{receiptCounter}'"));
            // NOT locked: an item the document does not carry, and the ISSUE counter account (an inbound posting never touches it)
            locked.Add(await Probe($"SELECT 1 FROM {CompanySchema.Item.Table} WHERE {CompanySchema.Item.Id} = '{item2}'"));
            locked.Add(await Probe($"SELECT 1 FROM {CompanySchema.Account.Table} WHERE {CompanySchema.Account.Id} = '{issueCounter}'"));
            throw new OperationCanceledException();                                                                          // roll back: the pre-lock is not a mutation and appends no audit event
        }));
        Assert.Equal(["55P03", "55P03", "55P03", "55P03", "55P03", null, null], locked);
        Assert.Equal(Nothing, await Everything());                                                                           // the pre-lock writes nothing
        Assert.Equal(0, Valuation.Reads);
    }

    [PostgresFact]
    public async Task The_inbound_effect_posts_no_commercial_journal_and_makes_no_counting_call()
    {
        await PrepareInbound();
        var doc = Ok(await Approve(await Submitted()));
        // the only journal is the stock posting's own inventory journal (3.7B), tied to the stock document: S4 (GRNI, commdoc: journals) is not part of this slice
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {JE.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} LIKE 'commdoc:%'"));
        Assert.Empty(Counter.Calls);                                                                                         // the effect has no counter: O-4 keeps the hook unwired
        Assert.Equal(CommercialStatus.Approved, (await Reload(doc.Id)).Status);
    }
}

/// <summary>
/// Atomicity of the inbound approval (3.13-S3e): a forced failure at ANY step after the first write leaves NO approval, number, stock document, costing operation, posting, journal, event or audit residue, and the very same document approves once
/// the cause is removed. Disposable cluster only.
/// </summary>
public class CommercialInboundAtomicityTests : CommercialInboundTestBase
{
    private async Task Forced(string table, string? when, string op = "INSERT")
    {
        await PrepareInbound();
        var doc = await Submitted();
        await Sql(FailFunction + $" CREATE TRIGGER zz_forced_failure BEFORE {op} ON {table} FOR EACH ROW {when} EXECUTE FUNCTION zz_forced_failure();");
        var r = await Approve(doc);
        Assert.False(r.IsOk);
        Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (r.Status, r.Code));
        Assert.Equal(Nothing, await Everything());
        Assert.Equal(10m, await OnHand());
        var d = await Reload(doc.Id);
        Assert.Equal((CommercialStatus.Submitted, doc.Revision, (string?)null), (d.Status, d.Revision, d.OfficialNumber));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
        await Sql($"DROP TRIGGER zz_forced_failure ON {table}; DROP FUNCTION zz_forced_failure();");
        Ok(await Approve(doc));
        var after = await Everything();
        Assert.Equal((1L, 1L, 1L, 1L, 1L, 1L), (after.StockDocuments, after.CostOperations, after.Postings, after.Events, after.EventLines, after.PhysicalAudit));
        Assert.Equal(12m, await OnHand());
    }

    [PostgresFact] public Task A_failure_creating_the_stock_document_leaves_nothing() => Forced(SD.Table, "");
    [PostgresFact] public Task A_failure_in_the_stock_posting_after_costing_leaves_nothing() => Forced(CompanySchema.StockPosting.Table, "");
    [PostgresFact] public Task A_failure_inserting_the_costing_operation_leaves_nothing() => Forced(CO.Table, "");
    [PostgresFact] public Task A_failure_inserting_the_journal_draft_leaves_nothing() => Forced(JE.Table, "");
    [PostgresFact] public Task A_failure_inserting_the_event_after_costing_leaves_nothing() => Forced(PE.Table, "");
    [PostgresFact] public Task A_failure_inserting_an_event_line_after_the_event_leaves_nothing() => Forced(PEL.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_physical_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded})");
}

/// <summary>
/// Concurrency of the inbound approval (3.13-S3e): 12 concurrent approvals of ONE document create exactly one approval, one stock effect and one event; concurrent approvals of different documents lose no movement; an approval racing a
/// fiscal period close is serialised by the period gate. Disposable cluster only.
/// </summary>
public class CommercialInboundConcurrencyTests : CommercialInboundTestBase
{
    [PostgresFact]
    public async Task Twelve_concurrent_approvals_of_the_same_receipt_create_exactly_one_effect()
    {
        await PrepareInbound();
        var doc = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Approve(doc))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Contains((r.Status, r.Code!), new[] { (ConfigStatus.PreconditionFailed, "revision_conflict"), (ConfigStatus.Conflict, "document_not_submitted") }));
        var s = await Everything();
        Assert.Equal((1L, 1L, 1L, 1L, 1L, 1L, 1L), (s.StockDocuments, s.CostOperations, s.Postings, s.Events, s.EventLines, s.PhysicalAudit, s.ApprovedDocuments));
        Assert.Equal(13m, await OnHand());                                                                                   // received once
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Concurrent_receipts_of_different_documents_each_have_exactly_one_effect_and_lose_no_movement()
    {
        await PrepareInbound();
        var docs = new List<CommercialDocumentView>();
        for (var i = 0; i < 6; i++) docs.Add(await Submitted(lines: [(Item, Unit, 2m, W1)]));
        var results = await Task.WhenAll(docs.Select(d => Task.Run(() => Approve(d))));
        Assert.All(results, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
        var s = await Everything();
        Assert.Equal((6L, 6L, 6L, 6L, 6L, 6L), (s.StockDocuments, s.CostOperations, s.Postings, s.Events, s.PhysicalAudit, s.ApprovedDocuments));
        var p = (await Cost.GetPositionAsync(Company.Id, Item, W1))!;
        Assert.Equal((22m, 184m), (p.Quantity, p.Value));                                                                    // 10 + 6 x 2 units, 100 + 6 x 14
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task An_approval_racing_a_period_close_is_serialised_by_the_period_gate_and_never_lands_in_a_closed_period()
    {
        await PrepareInbound();
        foreach (var month in new[] { 4, 5, 7 })
        {
            var inv = await Submitted(date: new DateOnly(2026, month, 10), lines: [(Item, Unit, 1m, W1)]);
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
                Assert.Equal(events0 + 1, s.Events);
                Assert.Equal(CommercialStatus.Approved, (await Reload(inv.Id)).Status);
            }
            else
            {
                Assert.Equal((ConfigStatus.Conflict, "fiscal_period_soft_closed"), (r.Status, r.Code));
                Assert.Equal(events0, s.Events);
                Assert.Equal(CommercialStatus.Submitted, (await Reload(inv.Id)).Status);
            }
            Assert.Equal(s.Events, s.StockDocuments); Assert.Equal(s.Events, s.CostOperations);
        }
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }
}
