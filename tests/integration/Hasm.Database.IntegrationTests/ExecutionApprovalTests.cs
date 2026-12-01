using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Costing;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialLineSource;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared composition of the S3h sub-slice 2 classes (D-304, no tests here): a role-0 ORDER type, a DELIVERY type (role 2, separate mode, the S3d effect) and an INVOICE type (role 1, the S3c direct-mode effect), the link pairs order to delivery
/// (kind 1), order to invoice (kind 1) and delivery to invoice (kind 2), and 100 units on hand. The test composition only: production registers none of it. Disposable cluster only.
/// </summary>
public abstract class ExecutionApprovalBase : ExecutionTestBase
{
    protected const string Order = "s3h_order";
    protected const string DeliveryType = CommercialTestType.Name, InvoiceType = CommercialTestType.Other;
    private int keys;
    protected CompanyAuditedTransactions AuditedTx => new(Resolver, Audit, Clock);

    protected static ICommercialDocumentTypeRegistry Reg() => new CommercialDocumentTypeRegistry(
        [DeliveryType, InvoiceType, Order],
        [(Order, DeliveryType, CommercialLinkKind.Fulfils), (Order, InvoiceType, CommercialLinkKind.Fulfils), (DeliveryType, InvoiceType, CommercialLinkKind.Invoices)],
        [Order],
        [(DeliveryType, PhysicalRole.ExecutesAlways), (InvoiceType, PhysicalRole.ExecutesInDirectMode), (Order, PhysicalRole.None)]);

    protected async Task Setup(decimal stocked = 100m, bool accounting = true)
    {
        await PrepareDirect(accounting: accounting, flag: false, stocked: stocked);
        var authority = new CommercialStockAuthorityCheck(Rbac);
        ICommercialPhysicalEffect[] effects = [new CommercialSeparateOutboundEffect(DeliveryType, authority, StockDocs, Posting, Counter, Clock), new CommercialDirectOutboundEffect(InvoiceType, authority, StockDocs, Posting, Counter, Clock)];
        Docs = new CommercialDocumentService(Resolver, AuditedTx, Clock, Reg(), Pricing, Tax, new CommercialPhysicalEffectRegistry(effects));
        Links = new DocumentLinkService(Resolver, AuditedTx, Clock, Reg());
    }

    /// <summary>A SUBMITTED document of the type with one line (item, unit, quantity) and the given sources.</summary>
    protected async Task<ConfigResult<CommercialDocumentView>> Draft(string type, int mode, decimal qty, params LineSourceInput[] sources)
    {
        var input = new CommercialDocumentInput(type, Branch, Party, "jod", Day, mode, null, $"s3h2-key-{Interlocked.Increment(ref keys):00000}", [new CommercialLineInput(Item, Unit, qty, W1, sources.Length == 0 ? null : sources)]);
        var d = await Docs.CreateAsync(Admin.Id, Company.Id, input);
        return d.IsOk ? await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Value.Id, d.Value.Revision) : d;
    }

    protected async Task<CommercialDocumentView> Submitted(string type, int mode, decimal qty, params LineSourceInput[] sources) => Ok(await Draft(type, mode, qty, sources));

    protected async Task<CommercialDocumentView> ApprovedOrder(decimal qty = 10m) => Ok(await Approve(await Submitted(Order, 1, qty)));

    protected static LineSourceInput From(CommercialDocumentView d, decimal qty, int kind = 1) => new(d.Id, 1, kind, qty);

    protected Task<long> LinkCount(Guid? toDoc = null) => Sql<long>($"SELECT count(*) FROM {DL.Table}" + (toDoc is null ? "" : $" WHERE {DL.ToDocumentId} = '{toDoc}'"));
    protected Task<long> EventCount() => Sql<long>($"SELECT count(*) FROM {PE.Table}");
    protected Task<long> AuditCount(int type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");

    /// <summary>The state a refused approval must leave untouched.</summary>
    protected async Task<string> Footprint() => string.Join("|", await Everything(), await LinkCount(), await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"), await Sql<long>($"SELECT count(*) FROM {NI.Table}"));
}

/// <summary>
/// Phase 3.13 S3h sub-slice 2 (D-304): the approval of a document with sources turns them into links through the in-transaction entry point under the lock order of design 4.2, an executing document executes once, a refusal leaves nothing behind,
/// the generic stock reversal and the cancel of an executed document are refused, the delivered quantity is derived. Disposable cluster only.
/// </summary>
public class ExecutionApprovalTests : ExecutionApprovalBase
{
    [PostgresFact]
    public async Task Approving_a_delivery_with_a_source_writes_the_link_the_event_and_the_stock_effect_in_order_and_the_quantities_are_derived()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var delivery = await Submitted(DeliveryType, 2, 4m, From(order, 4m));
        Assert.Equal(0L, await LinkCount());   // a source is not a link and reserves nothing (D-200, D-257)
        var approved = Ok(await Approve(delivery));
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        var link = Assert.Single(await Links.ListAsync(Company.Id, delivery.Id));
        Assert.Equal((order.Id, 1, delivery.Id, 1, CommercialLinkKind.Fulfils, 4m), (link.FromDocumentId, link.FromLineNo, link.ToDocumentId, link.ToLineNo, link.Kind, link.Quantity));
        Assert.Equal(1L, await EventCount());
        Assert.Equal(96m, await OnHand());
        Assert.Equal(4m, (await Links.QuantitiesAsync(Company.Id, order.Id)).Single().Fulfilled);
        Assert.Equal(4m, (await Links.DeliveredQuantitiesAsync(Company.Id, delivery.Id)).Single().Delivered);
        Assert.Equal(0m, (await Links.DeliveredQuantitiesAsync(Company.Id, order.Id)).Single().Delivered);   // an order delivers nothing itself
        // audit order inside the approval: Approved, then the link event (1909), then the stock and physical events (the audit stream is appended after every row lock)
        var seqs = await SqlList<int>($"SELECT {Audit_.EventType} FROM {Audit_.Table} WHERE {Audit_.EventType} IN ({CommercialAuditEvents.Approved}, {CommercialAuditEvents.LinkCreated}, {CommercialAuditEvents.PhysicalEventRecorded}) ORDER BY {Audit_.Seq}");
        Assert.Equal([CommercialAuditEvents.Approved, CommercialAuditEvents.Approved, CommercialAuditEvents.LinkCreated, CommercialAuditEvents.PhysicalEventRecorded], seqs);   // the order's own approval, then the delivery's
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_direct_invoice_and_a_separate_invoice_covered_by_the_delivery_link_their_sources_and_the_separate_one_moves_nothing()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var direct = Ok(await Approve(await Submitted(InvoiceType, 1, 3m, From(order, 3m))));
        Assert.Equal(97m, await OnHand());
        var delivery = Ok(await Approve(await Submitted(DeliveryType, 2, 5m, From(order, 5m))));
        var separate = Ok(await Approve(await Submitted(InvoiceType, 2, 5m, From(delivery, 5m, kind: 2))));
        Assert.Equal(92m, await OnHand());                                                          // the separate invoice moved nothing
        Assert.Equal(2L, await EventCount());
        Assert.Equal(CommercialLinkKind.Invoices, Assert.Single(await Links.ListAsync(Company.Id, separate.Id)).Kind);
        Assert.Equal(8m, (await Links.QuantitiesAsync(Company.Id, order.Id)).Single().Fulfilled);
        Assert.Equal(5m, (await Links.QuantitiesAsync(Company.Id, delivery.Id)).Single().Invoiced);
        Assert.Equal(3m, (await Links.DeliveredQuantitiesAsync(Company.Id, direct.Id)).Single().Delivered);
        Assert.Equal(0m, (await Links.DeliveredQuantitiesAsync(Company.Id, separate.Id)).Single().Delivered);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_source_consumed_by_another_approval_since_the_draft_is_refused_at_approval_with_its_stable_code_and_nothing_is_left_behind()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var first = await Submitted(DeliveryType, 2, 6m, From(order, 6m));
        var second = await Submitted(InvoiceType, 1, 6m, From(order, 6m));   // both drafts are valid when written: a draft reserves nothing
        Ok(await Approve(first));
        var before = await Footprint();
        var r = await Approve(second);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Field == "lines[0].sources[0].quantity" && f.Code == "quantity_already_executed");
        Assert.Equal(before, await Footprint());
        var again = await Reload(second.Id);
        Assert.Equal((CommercialStatus.Submitted, second.Revision, (string?)null), (again.Status, again.Revision, again.OfficialNumber));
        Assert.Equal(94m, await OnHand());
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_source_cancelled_after_the_draft_and_a_refused_link_roll_the_whole_approval_back_including_the_number()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var delivery = await Submitted(DeliveryType, 2, 4m, From(order, 4m));
        var cancelled = Ok(await Docs.CancelAsync(Admin.Id, Company.Id, order.Id, order.Revision + 0, "no longer needed"));   // a source is no hold: the order has no link yet and may be cancelled
        var before = await Footprint();
        var r = await Approve(delivery);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Code == "source_not_approved");
        Assert.Equal(before, await Footprint());
        Assert.Equal(CommercialStatus.Cancelled, cancelled.Status);
        Assert.Equal(CommercialStatus.Submitted, (await Reload(delivery.Id)).Status);
    }

    [PostgresFact]
    public async Task The_generic_stock_reversal_of_the_stock_document_of_a_physical_event_is_refused_before_any_write_and_an_executed_document_cannot_be_cancelled()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var delivery = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(order, 4m))));
        var stockDoc = await Sql<Guid>($"SELECT {PE.StockDocumentId} FROM {PE.Table} WHERE {PE.DocumentId} = '{delivery.Id}'");
        var before = await Footprint();
        var r = await Posting.ReverseAsync(Admin.Id, Company.Id, stockDoc, new StockReverseInput("2026-06-15", "customer changed the mind"));
        Assert.Equal((ConfigStatus.Conflict, "stock_document_owned_by_commercial_document"), (r.Status, r.Code));
        Assert.Equal(before, await Footprint());
        Assert.Equal(96m, await OnHand());
        var cancel = await Docs.CancelAsync(Admin.Id, Company.Id, delivery.Id, delivery.Revision, "undo");
        Assert.Equal((ConfigStatus.Conflict, "document_has_effects"), (cancel.Status, cancel.Code));
        Assert.Equal(before, await Footprint());
        // a document of the order type without an event can still be cancelled (no effect)
        var plain = await Submitted(Order, 1, 1m);
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, plain.Id, plain.Revision, "typo"));
    }

    [PostgresFact]
    public async Task The_in_transaction_link_entry_point_is_idempotent_per_key_and_refuses_a_same_document_link_and_a_reused_key_with_another_payload()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var delivery = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(order, 4m))));
        // the approval used the key appr:<delivery>:1; replaying the same link through the entry point returns the SAME link, a different payload under that key is refused
        var links = new DocumentLinkService(Resolver, AuditedTx, Clock, Reg());
        var key = DocumentLinkService.ApprovalKey(delivery.Id, 1);
        Guid same = Guid.Empty;
        await AuditedTx.ExecuteAsync(Company.Id, async work =>
        {
            same = await links.CreateInWorkAsync(work, Approver.Id, order.Id, 1, delivery.Id, 1, CommercialLinkKind.Fulfils, 4m, key);
            var e = await Assert.ThrowsAsync<LinkRefusedException>(() => links.CreateInWorkAsync(work, Approver.Id, order.Id, 1, delivery.Id, 1, CommercialLinkKind.Fulfils, 3m, key));
            Assert.Equal("idempotency_key_reused", e.Code);
            var s = await Assert.ThrowsAsync<LinkRefusedException>(() => links.CreateInWorkAsync(work, Approver.Id, order.Id, 1, order.Id, 1, CommercialLinkKind.Fulfils, 1m, "appr:00000000:99"));
            Assert.Equal("same_document", s.Code);
            await work.AppendAuditAsync(new Hasm.Infrastructure.Audit.AuditEventData(CommercialAuditEvents.LinkCreated, ActorUserId: Admin.Id, SubjectId: delivery.Id, Detail: "test marker"));
        });
        Assert.Equal((await Links.ListAsync(Company.Id, delivery.Id)).Single().Id, same);
        Assert.Equal(1L, await LinkCount());
    }
}

/// <summary>
/// Phase 3.13 S3h sub-slice 2 (D-304), the REAL race that replaces the structurally trivial S3d race test: sixteen drafts of deliveries and direct invoices all reference the same order line whose remaining quantity allows only some of them; they are
/// approved concurrently. Exactly the allowed ones commit (one stock effect and one link each), every other approval is refused cleanly with the stable code and leaves nothing, the stock, the costing and the audit chain reconcile. The lock-order
/// test pins that a standard-order writer racing an approval of an executing document no longer deadlocks (the pre-lock phase). Disposable cluster only.
/// </summary>
public class ExecutionApprovalRaceTests : ExecutionApprovalBase
{
    [PostgresFact]
    public async Task Sixteen_concurrent_approvals_of_deliveries_and_direct_invoices_against_the_last_5_units_of_one_order_line_commit_exactly_5()
    {
        await Setup(stocked: 100m);
        var order = await ApprovedOrder(5m);
        var drafts = new List<CommercialDocumentView>();
        for (var i = 0; i < 16; i++)   // every draft is valid when written (a draft reserves nothing): 8 deliveries and 8 direct invoices of 1 unit each
            drafts.Add(i % 2 == 0 ? await Submitted(DeliveryType, 2, 1m, From(order, 1m)) : await Submitted(InvoiceType, 1, 1m, From(order, 1m)));
        var results = await Task.WhenAll(drafts.Select(d => Task.Run(() => Approve(d))));
        var ok = results.Count(r => r.IsOk);
        Assert.Equal(5, ok);
        foreach (var r in results.Where(r => !r.IsOk))
        {
            Assert.Equal(ConfigStatus.Invalid, r.Status);
            Assert.Contains(r.Fields!, f => f.Code == "quantity_already_executed");
        }
        Assert.Equal(5L, await EventCount());
        Assert.Equal(5L, await LinkCount());
        Assert.Equal(5m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table}"));
        Assert.Equal(95m, await OnHand());
        Assert.Equal(5L, (await Everything()).StockDocuments);
        Assert.Equal(5L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3 AND {CD.DocType} <> '{Order}'"));
        Assert.Equal(11L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 2"));   // the refused ones are still submitted
        Assert.Equal(5L, await AuditCount(CommercialAuditEvents.LinkCreated));
        Assert.Equal(5L, await AuditCount(CommercialAuditEvents.PhysicalEventRecorded));
        Assert.Equal(6L, await Sql<long>($"SELECT count(*) FROM {NI.Table} WHERE {NI.DocType} IN ('{Order}', '{DeliveryType}', '{InvoiceType}')"));   // the order and the five executed documents; a refused approval issued no number
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Sixteen_concurrent_approvals_of_one_delivery_execute_it_once()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var d = await Submitted(DeliveryType, 2, 3m, From(order, 3m));
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => Approve(d))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Contains((r.Status, r.Code!), new[] { (ConfigStatus.PreconditionFailed, "revision_conflict"), (ConfigStatus.Conflict, "document_not_submitted") }));
        Assert.Equal((1L, 1L), (await EventCount(), await LinkCount()));
        Assert.Equal(97m, await OnHand());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_standard_order_writer_racing_the_approval_of_an_executing_document_no_longer_deadlocks_because_of_the_pre_lock_phase()
    {
        await Setup();
        var order = await ApprovedOrder(10m);
        var delivery = await Submitted(DeliveryType, 2, 3m, From(order, 3m));
        var cur = (await CInv.GetItemAsync(Company.Id, Item))!;
        var input = new ItemInput(cur.Code, "اسم جديد", cur.NameEn, cur.ItemType, cur.GroupId, cur.BaseUnitId, cur.PurchaseUnitId, cur.SalesUnitId, cur.IsLot, cur.IsSerial, cur.HasExpiry, cur.Notes, []);
        // the gate (as the pinned S3c test): the rival's UPDATE waits for an advisory lock AFTER it has locked the item row and BEFORE it appends its audit event
        await Sql($"CREATE FUNCTION zz_gate() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_advisory_xact_lock(777002, 1); RETURN NEW; END $$; CREATE TRIGGER zz_gate BEFORE UPDATE ON {I.Table} FOR EACH ROW EXECUTE FUNCTION zz_gate();");
        Task<(ConfigResult<ItemView>? Result, PostgresException? Error)> rival;
        Task<ConfigResult<CommercialDocumentView>> approval;
        var deadlocksBefore = await Sql<long>("SELECT deadlocks FROM pg_stat_database WHERE datname = current_database()");
        var holder = await Resolver.OpenAsync(Company.Id);
        try
        {
            var htx = await holder.BeginTransactionAsync();
            await using (var g = new NpgsqlCommand("SELECT pg_advisory_xact_lock(777002, 1)", holder, htx)) await g.ExecuteNonQueryAsync();
            rival = Task.Run<(ConfigResult<ItemView>?, PostgresException?)>(async () =>
            {
                try { return (await CInv.UpdateItemAsync(Admin.Id, Company.Id, Item, cur.Revision, input), null); }
                catch (PostgresException e) { return (null, e); }
            });
            await WaitUntil("wait_event_type = 'Lock' AND wait_event = 'advisory'");                                      // the rival holds the item row and waits at the gate
            approval = Task.Run(() => Approve(delivery));                                                               // the pre-lock phase waits for the item row BEFORE any audit event is appended
            await WaitUntil("wait_event_type = 'Lock' AND wait_event IN ('transactionid', 'tuple')");
            Assert.False(approval.IsCompleted);
        }
        finally { await holder.DisposeAsync(); }                                                                        // the gate opens: the rival appends its audit event and commits, then the approval proceeds
        var (rr, rivalError) = await rival.WaitAsync(TimeSpan.FromSeconds(60));
        var r = await approval.WaitAsync(TimeSpan.FromSeconds(60));
        await Sql("DROP TRIGGER zz_gate ON " + I.Table + "; DROP FUNCTION zz_gate();");
        // D-304 (2) / D-308: the rare unexplained `concurrent_change` of this test. The document service maps a deadlock, a serialization failure and a unique/foreign-key violation to the same code, so a failure here records what the database says
        // (the rival's own PostgreSQL error, the deadlock counter of the database, and the code of the approval) instead of only the mapped code.
        await Task.Delay(1500);   // the statistics collector reports the counter shortly after the transaction ends
        var deadlocks = await Sql<long>("SELECT deadlocks FROM pg_stat_database WHERE datname = current_database()") - deadlocksBefore;
        Assert.True(rivalError is null, $"rival failed: SqlState {rivalError?.SqlState} {rivalError?.MessageText} (deadlocks since start: {deadlocks})");   // no 40P01 on either side: both complete
        Assert.True(rr!.IsOk);
        Assert.True(r.IsOk, $"approval refused: {r.Status} {r.Code} (deadlocks since start: {deadlocks}; a count above 0 means SqlState 40P01, 0 means another SqlState)");
        Assert.Equal((1L, 1L, 1L), (await EventCount(), await LinkCount(), (await Everything()).StockDocuments));
        Assert.Equal(cur.Revision + 1, (await CInv.GetItemAsync(Company.Id, Item))!.Revision);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    private async Task WaitUntil(string waitPredicate)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        for (var i = 0; i < 1000; i++)
        {
            await using var q = new NpgsqlCommand($"SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid() AND {waitPredicate}", conn);
            if ((long)(await q.ExecuteScalarAsync())! >= 1) return;
            await Task.Delay(50);
        }
        throw new Xunit.Sdk.XunitException("timed out waiting for " + waitPredicate);
    }
}
