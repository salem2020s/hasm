using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared fixtures of the 3.13-S3d classes (no tests here). The TEST composition flags the DELIVERY type (<see cref="CommercialTestType.Name"/>) with the separate-mode outbound effect and the INVOICE type
/// (<see cref="CommercialTestType.Other"/>) with the S3c direct-mode effect, and registers the S2 link pair (delivery to invoice, kind 2 invoices); production registers none of it. Disposable cluster only.
/// </summary>
public abstract class CommercialSeparateTestBase : CommercialDirectTestBase
{
    protected CommercialSeparateOutboundEffect Delivery = null!;
    protected CommercialDirectOutboundEffect InvoiceEffect = null!;

    protected async Task PrepareSeparate(bool accounting = true, bool flag = true, decimal stocked = 10m)
    {
        await PrepareDirect(accounting, flag: false, stocked);
        var authority = new CommercialStockAuthorityCheck(Rbac);
        Delivery = new CommercialSeparateOutboundEffect(CommercialTestType.Name, authority, StockDocs, Posting, Counter, Clock);
        InvoiceEffect = new CommercialDirectOutboundEffect(CommercialTestType.Other, authority, StockDocs, Posting, Counter, Clock);
        ComposeDirect(flag ? [Delivery, InvoiceEffect] : []);
        Links = new DocumentLinkService(Resolver, Tx, Clock, new CommercialDocumentTypeRegistry([CommercialTestType.Name, CommercialTestType.Other], [(CommercialTestType.Name, CommercialTestType.Other, CommercialLinkKind.Invoices)]));
        LinkMgmt = new DocumentLinkManagementService(Rbac, Links, Docs);
    }

    /// <summary>A separate-mode DELIVERY document (flagged type, mode 2).</summary>
    protected Task<CommercialDocumentView> Delivered(decimal qty = 2m) => Submitted(CommercialTestType.Name, 2, null, (Item, Unit, qty, W1));
    /// <summary>A separate-mode INVOICE document (type Other, mode 2): it has no physical effect.</summary>
    protected Task<CommercialDocumentView> SeparateInvoice(decimal qty = 2m) => Submitted(CommercialTestType.Other, 2, null, (Item, Unit, qty, W1));

    /// <summary>The delivered quantity of a delivery line, DERIVED from the outbound event lines (never stored anywhere else).</summary>
    protected Task<decimal> DeliveredQuantity(Guid documentId, int lineNo) => Sql<decimal>(
        $"SELECT COALESCE(sum(l.{PEL.Quantity}), 0) FROM {PEL.Table} l JOIN {PE.Table} e ON e.{PE.Id} = l.{PEL.EventId} JOIN {CompanySchema.CommercialDocumentLine.Table} cl ON cl.{CompanySchema.CommercialDocumentLine.Id} = l.{PEL.DocumentLineId} " +
        $"WHERE e.{PE.DocumentId} = '{documentId}' AND e.{PE.Kind} = 1 AND cl.{CompanySchema.CommercialDocumentLine.LineNo} = {lineNo}");

    protected static DocumentLinkInput InvoicesLink(Guid delivery, Guid invoice, decimal qty, string key) => new(delivery, 1, invoice, 1, (int)CommercialLinkKind.Invoices, qty, key);
}

/// <summary>
/// Phase 3.13 slice S3d, separate mode OUTBOUND (docs/PHASE-3.13.md section 6.2): approving a DELIVERY document of a flagged type executes ONE stock Issue document and records ONE event (mode separate); approving the
/// separate-mode invoice later, and linking it (S2 kind 2), moves nothing. Everything else is the S3c effect (same steps and lock order). Disposable cluster only.
/// </summary>
public class CommercialSeparateOutboundTests : CommercialSeparateTestBase
{
    [PostgresFact]
    public async Task Approving_the_delivery_moves_stock_once_with_a_separate_mode_event_and_no_counting_call()
    {
        await PrepareSeparate();
        var d = await Delivered(4m);
        Assert.Equal(Nothing, await Everything());
        var approved = Ok(await Approve(d));
        Assert.Equal((CommercialStatus.Approved, Approver.Id), (approved.Status, approved.ApprovedBy));
        var after = await Everything();
        Assert.Equal(new Snapshot(1, 1, 1, 1, 1, 1, after.Numbers, 1, after.StockAudit, 1), after);
        var key = $"commdoc:{d.Id:D}:physical:1";
        var stockId = await Sql<Guid>($"SELECT {SD.Id} FROM {SD.Table}");
        var posting = (await Posting.GetAsync(Company.Id, stockId))!;
        Assert.Equal((key, (short)1, (short)2, 1, stockId, posting.CostOperationId, 1), (
            await Sql<string>($"SELECT {PE.EventKey} FROM {PE.Table}"), await Sql<short>($"SELECT {PE.Kind} FROM {PE.Table}"), await Sql<short>($"SELECT {PE.Mode} FROM {PE.Table}"), await Sql<int>($"SELECT {PE.Ordinal} FROM {PE.Table}"),
            await Sql<Guid>($"SELECT {PE.StockDocumentId} FROM {PE.Table}"), await Sql<Guid>($"SELECT {PE.CostOperationId} FROM {PE.Table}"), await Sql<int>($"SELECT {PE.LineCount} FROM {PE.Table}")));
        var stock = (await StockDocs.GetAsync(Company.Id, stockId))!;
        Assert.Equal(((int)StockDocType.Issue, (int)StockDocStatus.Approved, Submitter.Id, Approver.Id, W1, key), (stock.DocType, stock.Status, stock.CreatedBy, stock.DecidedBy, stock.SourceWarehouseId, stock.Reference));
        Assert.Equal(6m, await OnHand());
        Assert.Equal(4m, await DeliveredQuantity(d.Id, 1));
        Assert.Equal(1L, await Events(CommercialAuditEvents.PhysicalEventRecorded));
        Assert.Contains("mode=separate", await Sql<string>($"SELECT {Audit_.Detail} FROM {Audit_.Table} WHERE {Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded}"));
        Assert.Empty(Counter.Calls);                                                                                   // S3d wires NO counting call site (O-4)
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_retry_after_success_is_idempotent_and_writes_nothing_more()
    {
        await PrepareSeparate();
        var d = await Delivered();
        var approved = Ok(await Approve(d));
        var snapshot = await Everything();
        Fails(await Approve(d), ConfigStatus.PreconditionFailed, "revision_conflict");
        Fails(await Docs.ApproveAsync(Approver.Id, Company.Id, d.Id, approved.Revision), ConfigStatus.Conflict, "document_not_submitted");
        Assert.Equal(snapshot, await Everything());
        Assert.Equal(8m, await OnHand());
    }

    [PostgresFact]
    public async Task Approving_and_linking_the_separate_mode_invoice_later_moves_nothing_and_creates_no_second_effect()
    {
        await PrepareSeparate();
        var d = await Delivered(2m);
        Ok(await Approve(d));
        var afterDelivery = await Everything();
        var inv = await SeparateInvoice(2m);
        var approvedInvoice = Ok(await Approve(inv));                                                                  // separate mode: the invoice has no physical effect
        Assert.Equal(CommercialStatus.Approved, approvedInvoice.Status);
        Assert.Equal(afterDelivery with { ApprovedDocuments = 2, Numbers = (await Everything()).Numbers, StockAudit = afterDelivery.StockAudit }, await Everything());
        var link = Ok(await Links.CreateAsync(Admin.Id, Company.Id, InvoicesLink(d.Id, inv.Id, 2m, "sep-link-1")));    // S2 kind 2: the delivery line is invoiced by the invoice line
        Assert.Equal(CommercialLinkKind.Invoices, link.Kind);
        var q = (await Links.QuantitiesAsync(Company.Id, d.Id)).Single();
        Assert.Equal((2m, 2m), (q.Invoiced, await DeliveredQuantity(d.Id, 1)));                                        // delivered (derived from the event lines) equals invoiced (derived from the links): nothing stored
        Assert.Equal(afterDelivery with { ApprovedDocuments = 2, Numbers = (await Everything()).Numbers }, (await Everything()) with { StockAudit = afterDelivery.StockAudit });
        Assert.Equal(8m, await OnHand());
        Assert.Equal(1, (await Everything()).Events);
        Assert.Empty(Counter.Calls);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task An_approver_without_authority_or_not_independent_is_refused_atomically_and_a_retry_succeeds()
    {
        await PrepareSeparate();
        var noPost = (await Member([PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Warehouse, W1)).User;
        var d = await Delivered();
        Fails(await Approve(d, noPost.Id), ConfigStatus.Forbidden, "stock_authority_missing");
        foreach (var same in new[] { Submitter.Id, Admin.Id }) Fails(await Approve(d, same), ConfigStatus.Conflict, "approver_not_independent");
        Assert.Equal(Nothing, await Everything());
        Assert.Equal((CommercialStatus.Submitted, d.Revision, (string?)null), ((await Reload(d.Id)).Status, (await Reload(d.Id)).Revision, (await Reload(d.Id)).OfficialNumber));
        Ok(await Approve(d));
        Assert.Equal(1, (await Everything()).Events);
    }

    [PostgresFact]
    public async Task Insufficient_stock_refuses_the_whole_delivery_approval_and_a_later_retry_succeeds()
    {
        await PrepareSeparate();
        var d = await Delivered(11m);
        var r = await Approve(d);
        Assert.False(r.IsOk);
        Assert.Equal(ConfigStatus.Conflict, r.Status);
        Assert.Equal(Nothing, await Everything());
        Assert.Equal(CommercialStatus.Submitted, (await Reload(d.Id)).Status);
        await Stock(Item, W1, 5m, 50m);
        Ok(await Approve(d));
        Assert.Equal(4m, await OnHand());
    }

    [PostgresFact]
    public async Task A_direct_mode_document_of_the_delivery_type_is_refused_and_an_unflagged_composition_produces_no_event()
    {
        await PrepareSeparate();
        var direct = await Submitted(CommercialTestType.Name, 1, null, (Item, Unit, 1m, W1));
        var r = await Approve(direct);                                                                                 // M2 of the review: it would approve with no stock effect, so it is refused (fail closed)
        Fails(r, ConfigStatus.Conflict, "delivery_requires_separate_mode");
        Assert.Equal(Nothing, await Everything());
        Assert.Equal(CommercialStatus.Submitted, (await Reload(direct.Id)).Status);
        ComposeDirect([]);                                                                                             // nothing flagged (the production composition): approvals are unchanged
        Ok(await Approve(await Delivered()));
        Assert.Equal((0L, 0L, 1L), ((await Everything()).Events, (await Everything()).StockDocuments, (await Everything()).ApprovedDocuments));
        Assert.Equal(10m, await OnHand());
    }

    [PostgresFact]
    public async Task KNOWN_LIMITATION_a_direct_mode_invoice_and_a_separate_delivery_without_a_relation_each_execute_their_own_event_and_the_link_is_refused()
    {
        await PrepareSeparate(stocked: 10m);
        var delivery = await Delivered(2m);
        var invoice = await Submitted(CommercialTestType.Other, 1, null, (Item, Unit, 2m, W1));                         // a DIRECT-mode invoice of the same goods
        Ok(await Approve(delivery));
        Ok(await Approve(invoice));
        var s = await Everything();
        Assert.Equal((2L, 2L), (s.StockDocuments, s.Events));                                                          // documented double effect: no pre-approval relation exists to prevent it (D-272 (4); activation condition)
        Assert.Equal(6m, await OnHand());
        Fails(await Links.CreateAsync(Admin.Id, Company.Id, InvoicesLink(delivery.Id, invoice.Id, 2m, "double-1")), ConfigStatus.Conflict, "quantity_already_executed");   // M1: the relation is refused, never recorded
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.DocumentLink.Table}"));
        Assert.Equal(6m, await OnHand());
    }

    [PostgresFact]
    public async Task Concurrent_attempts_to_link_a_double_executed_pair_are_all_refused_and_a_separate_invoice_still_links()
    {
        await PrepareSeparate(stocked: 10m);
        var delivery = await Delivered(2m);
        var direct = await Submitted(CommercialTestType.Other, 1, null, (Item, Unit, 2m, W1));
        var separate = await SeparateInvoice(2m);
        Ok(await Approve(delivery)); Ok(await Approve(direct)); Ok(await Approve(separate));
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => Links.CreateAsync(Admin.Id, Company.Id, InvoicesLink(delivery.Id, direct.Id, 1m, $"dbl-key-{i:000000}")))));
        Assert.All(results, r => Fails(r, ConfigStatus.Conflict, "quantity_already_executed"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.DocumentLink.Table}"));
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, InvoicesLink(delivery.Id, separate.Id, 2m, "sep-ok-link-1")));            // the separate-mode invoice has no event of its own: the S3d relation
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.DocumentLink.Table}"));
    }

    [PostgresFact]
    public async Task A_delivery_with_an_event_cannot_be_cancelled_by_the_service_or_by_direct_SQL()
    {
        await PrepareSeparate();
        var d = await Delivered();
        Ok(await Approve(d));
        var approved = await Reload(d.Id);
        Assert.False((await Docs.CancelAsync(Admin.Id, Company.Id, d.Id, approved.Revision, "no")).IsOk);
        Assert.Equal("P0001", await InTx($"UPDATE {CD.Table} SET {CD.Status} = 5 WHERE {CD.Id} = '{d.Id}'"));
        Assert.Equal((CommercialStatus.Approved, 1L), ((await Reload(d.Id)).Status, (await Everything()).Events));
    }
}

/// <summary>Forced failures at every step of a DELIVERY approval (as 3.13-S3c's atomicity class): nothing survives and the same delivery then approves once.</summary>
public class CommercialSeparateOutboundAtomicityTests : CommercialSeparateTestBase
{
    private async Task Forced(string table, string? when, string op = "INSERT")
    {
        await PrepareSeparate();
        var d = await Delivered();
        await Sql(FailFunction + $" CREATE TRIGGER zz_forced_failure BEFORE {op} ON {table} FOR EACH ROW {when} EXECUTE FUNCTION zz_forced_failure();");
        var r = await Approve(d);
        Assert.False(r.IsOk);
        Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (r.Status, r.Code));
        Assert.Equal(Nothing, await Everything());
        Assert.Equal(10m, await OnHand());
        var doc = await Reload(d.Id);
        Assert.Equal((CommercialStatus.Submitted, d.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
        Assert.Empty(Counter.Calls);
        await Sql($"DROP TRIGGER zz_forced_failure ON {table}; DROP FUNCTION zz_forced_failure();");
        Ok(await Approve(d));
        var after = await Everything();
        Assert.Equal((1L, 1L, 1L, 1L, 1L, 1L), (after.StockDocuments, after.CostOperations, after.Postings, after.Events, after.EventLines, after.PhysicalAudit));
        Assert.Equal(8m, await OnHand());
    }

    private static string StockAudit(StockEventKind kind) => $"WHEN (NEW.{Audit_.EventType} = {StockAuditEvents.Of(kind)})";
    private static string StockStatus(StockDocStatus from, StockDocStatus to) => $"WHEN (OLD.{SD.Status} = {(short)from} AND NEW.{SD.Status} = {(short)to})";

    [PostgresFact] public Task A_failure_creating_the_stock_document_leaves_nothing() => Forced(SD.Table, "");
    [PostgresFact] public Task A_failure_submitting_the_stock_document_leaves_nothing() => Forced(SD.Table, StockStatus(StockDocStatus.Draft, StockDocStatus.Submitted), "UPDATE");
    [PostgresFact] public Task A_failure_approving_the_stock_document_leaves_nothing() => Forced(SD.Table, StockStatus(StockDocStatus.Submitted, StockDocStatus.Approved), "UPDATE");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_stock_document_approve_leaves_nothing() => Forced(Audit_.Table, StockAudit(StockEventKind.Approved));
    [PostgresFact] public Task A_failure_inserting_the_costing_operation_leaves_nothing() => Forced(CO.Table, "");
    [PostgresFact] public Task A_failure_inserting_the_journal_draft_leaves_nothing() => Forced(JE.Table, "");
    [PostgresFact] public Task A_failure_in_the_stock_posting_after_costing_leaves_nothing() => Forced(CompanySchema.StockPosting.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_stock_posting_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {StockPostingAuditEvents.Posted})");
    [PostgresFact] public Task A_failure_inserting_the_event_after_costing_leaves_nothing() => Forced(PE.Table, "");
    [PostgresFact] public Task A_failure_inserting_an_event_line_after_the_event_leaves_nothing() => Forced(PEL.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_physical_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded})");
    [PostgresFact] public Task A_failure_of_the_commercial_Approved_audit_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.Approved})");
}

/// <summary>
/// Concurrency of the DELIVERY approval and the delivery-versus-invoice race (3.13-S3d). With the S2 rules as merged a link needs two APPROVED documents, so no relation between a delivery and an invoice exists at the moment either is approved;
/// what is pinned here is the invariant that does hold (STRUCTURALLY trivial, review L1: a separate-mode invoice never has an effect; the real pre-approval race is NOT built, see D-272 and the follow-up slice 3.13-S3d2): a delivery approval racing the approval of its separate-mode invoice yields exactly ONE stock effect and one event (the invoice has none), repeated; 12 concurrent approvals of one
/// delivery create exactly one effect. Disposable cluster only.
/// </summary>
public class CommercialDeliveryConcurrencyTests : CommercialSeparateTestBase
{
    [PostgresFact]
    public async Task Twelve_concurrent_approvals_of_the_same_delivery_create_exactly_one_effect()
    {
        await PrepareSeparate();
        var d = await Delivered(3m);
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Approve(d))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Contains((r.Status, r.Code!), new[] { (ConfigStatus.PreconditionFailed, "revision_conflict"), (ConfigStatus.Conflict, "document_not_submitted") }));
        var s = await Everything();
        Assert.Equal((1L, 1L, 1L, 1L, 1L, 1L, 1L), (s.StockDocuments, s.CostOperations, s.Postings, s.Events, s.EventLines, s.PhysicalAudit, s.ApprovedDocuments));
        Assert.Equal(7m, await OnHand());
        Assert.Equal(1L, await Events(CommercialAuditEvents.Approved));
        Assert.Empty(Counter.Calls);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Concurrent_approvals_of_different_deliveries_each_have_exactly_one_effect()
    {
        await PrepareSeparate(stocked: 30m);
        var list = new List<CommercialDocumentView>();
        for (var i = 0; i < 6; i++) list.Add(await Delivered(2m));
        var results = await Task.WhenAll(list.Select(x => Task.Run(() => Approve(x))));
        Assert.All(results, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
        var s = await Everything();
        Assert.Equal((6L, 6L, 6L, 6L, 6L), (s.StockDocuments, s.CostOperations, s.Postings, s.Events, s.PhysicalAudit));
        Assert.Equal(18m, await OnHand());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_delivery_approval_racing_the_approval_of_its_separate_mode_invoice_gives_exactly_one_stock_effect_in_every_round()
    {
        await PrepareSeparate(stocked: 40m);
        const int Rounds = 6;
        for (var i = 0; i < Rounds; i++)
        {
            var d = await Delivered(2m);
            var inv = await SeparateInvoice(2m);
            var both = await Task.WhenAll(Task.Run(() => Approve(d)), Task.Run(() => Approve(inv)));
            Assert.All(both, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
            Ok(await Links.CreateAsync(Admin.Id, Company.Id, InvoicesLink(d.Id, inv.Id, 2m, $"race-link-{i}")));
            var s = await Everything();
            Assert.Equal(((long)i + 1, (long)i + 1, (long)i + 1, (long)(i + 1) * 2), (s.StockDocuments, s.Events, s.PhysicalAudit, s.ApprovedDocuments));
            Assert.Equal(40m - 2m * (i + 1), await OnHand());
        }
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Empty(Counter.Calls);
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Twelve_concurrent_approvals_of_a_separate_mode_invoice_move_no_stock()
    {
        await PrepareSeparate();
        var inv = await SeparateInvoice(3m);
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Approve(inv))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        var s = await Everything();
        Assert.Equal((0L, 0L, 0L, 1L), (s.StockDocuments, s.CostOperations, s.Events, s.ApprovedDocuments));
        Assert.Equal(10m, await OnHand());
    }
}

/// <summary>Lock order of the DELIVERY approval path (S3d, docs/PHASE-3.13.md "Lock order"): the branch advisory lock FIRST, the commercial row lock second; the stress runs deliveries against stock posting, stock approval and a branch change. Disposable cluster only.</summary>
public class CommercialDeliveryLockOrderTests : CommercialSeparateTestBase
{
    private async Task<NpgsqlConnection> HoldBranchLockAsync()
    {
        var holder = await Resolver.OpenAsync(Company.Id);
        var htx = await holder.BeginTransactionAsync();
        await using var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", holder, htx);
        lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2);
        await lk.ExecuteNonQueryAsync();
        return holder;
    }

    private async Task<long> WaitingForBranchLock()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND classid = @a AND objid = @b AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", conn);
        q.Parameters.AddWithValue("a", (long)CompanyBranchService.LockKey1); q.Parameters.AddWithValue("b", (long)CompanyBranchService.LockKey2);
        return (long)(await q.ExecuteScalarAsync())!;
    }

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
    public async Task A_delivery_approval_takes_the_branch_advisory_lock_BEFORE_the_commercial_row_lock()
    {
        await PrepareSeparate();
        var d = await Delivered();
        Task<ConfigResult<CommercialDocumentView>> approval;
        await using (await HoldBranchLockAsync())
        {
            approval = Task.Run(() => Approve(d));
            for (var i = 0; i < 200 && await WaitingForBranchLock() == 0; i++) await Task.Delay(50);
            Assert.Equal(1L, await WaitingForBranchLock());
            Assert.False(approval.IsCompleted);
            Assert.True(await RowIsFree(d.Id));                                                                         // advisory first, row second
        }
        Ok(await approval.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal(1, (await Everything()).Events);
    }

    [PostgresFact]
    public async Task The_correct_order_never_deadlocks_deliveries_against_stock_posting_stock_approval_and_a_branch_change()
    {
        await PrepareSeparate(stocked: 60m);
        var approver = (await Member([PermissionCatalog.Codes.StockDocsView, PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Company, null)).User;
        const int Rounds = 6;
        var failures = new List<string>();
        var approvals = 0;
        for (var i = 0; i < Rounds; i++)
        {
            var deliveries = new[] { await Delivered(1m), await Delivered(1m), await Delivered(1m) };
            StockDocumentView Receipt() => Ok(StockDocs.CreateAsync(Admin.Id, Company.Id, new StockDocumentInput(1, null, W1, "2026-06-15", "lk", null, [new StockLineInput(Item, Unit, 1m, null)])).GetAwaiter().GetResult());
            var toPost = Receipt(); toPost = Ok(await StockDocs.SubmitAsync(Admin.Id, Company.Id, toPost.Id, toPost.Revision)); toPost = Ok(await StockDocs.ApproveAsync(approver.Id, Company.Id, toPost.Id, toPost.Revision));
            var toApprove = Receipt(); toApprove = Ok(await StockDocs.SubmitAsync(Admin.Id, Company.Id, toApprove.Id, toApprove.Revision));
            var round = i;
            async Task Guard(Func<Task> step)
            {
                try { await step(); }
                catch (Exception e) { lock (failures) failures.Add(e is PostgresException p ? $"{p.SqlState} {p.MessageText}" : e.GetType().Name + ": " + e.Message); }
            }
            async Task GuardApproval(CommercialDocumentView x)
            {
                var r = await Approve(x);
                if (r.IsOk) Interlocked.Increment(ref approvals); else lock (failures) failures.Add($"approval {r.Status} {r.Code}");
            }
            void Expect<T>(string what, ConfigResult<T> r) { if (!r.IsOk) lock (failures) failures.Add($"{what} {r.Status} {r.Code}"); }
            await Task.WhenAll(deliveries.Select(x => Guard(() => GuardApproval(x))).Concat(
            [
                Guard(async () => Expect("stock approve", await StockDocs.ApproveAsync(approver.Id, Company.Id, toApprove.Id, toApprove.Revision))),
                Guard(async () => Expect("stock post", await Posting.PostAsync(Admin.Id, Company.Id, toPost.Id, toPost.Revision, new StockPostInput([new StockPostLineInput(1, 10m)])))),
                Guard(async () => Expect("warehouse", await Warehouses.CreateAsync(Admin.Id, Company.Id, new WarehouseInput("DLK" + round, Branch, "مستودع", "Warehouse", null, null, null, null, null, null, null, null)))),
            ]));
        }
        Assert.True(failures.Count == 0, "unexpected: " + string.Join(" | ", failures));
        Assert.Equal(Rounds * 3, approvals);
        Assert.Equal((long)Rounds * 3, (await Everything()).Events);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }
}
