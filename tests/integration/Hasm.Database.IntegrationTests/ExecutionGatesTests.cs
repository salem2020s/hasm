using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using LS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialLineSource;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared composition of the S3h sub-slice 3 classes (D-308, no tests here): the sub-slice 2 composition (a role-0 ORDER, a DELIVERY of role 2 and an INVOICE of role 1 with their effects) plus a RETURN type of role 3 (no effect: S3f is not delivered) and the
/// extra link pairs the public-route refusals need. The test composition only: production registers none of it. Disposable cluster only.
/// </summary>
public abstract class ExecutionGatesBase : ExecutionApprovalBase
{
    protected const string ReturnType = "s3h_return";
    private int linkKeys;

    protected static ICommercialDocumentTypeRegistry Reg2() => new CommercialDocumentTypeRegistry(
        [DeliveryType, InvoiceType, Order, ReturnType],
        [(Order, DeliveryType, CommercialLinkKind.Fulfils), (Order, InvoiceType, CommercialLinkKind.Fulfils), (DeliveryType, InvoiceType, CommercialLinkKind.Invoices),
         (Order, InvoiceType, CommercialLinkKind.Invoices), (DeliveryType, Order, CommercialLinkKind.Invoices), (DeliveryType, Order, CommercialLinkKind.Returns), (Order, DeliveryType, CommercialLinkKind.Returns),
         (Order, DeliveryType, CommercialLinkKind.Amends), (DeliveryType, ReturnType, CommercialLinkKind.Returns)],
        [Order],
        [(DeliveryType, PhysicalRole.ExecutesAlways), (InvoiceType, PhysicalRole.ExecutesInDirectMode), (Order, PhysicalRole.None), (ReturnType, PhysicalRole.Return)]);

    protected ICommercialPhysicalEffect[] RealEffects() =>
        [new CommercialSeparateOutboundEffect(DeliveryType, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, Counter, Clock), new CommercialDirectOutboundEffect(InvoiceType, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, Counter, Clock)];

    protected CommercialDocumentService Compose(IEnumerable<ICommercialPhysicalEffect> effects) =>
        new(Resolver, AuditedTx, Clock, Reg2(), Pricing, Tax, new CommercialPhysicalEffectRegistry(effects));

    protected async Task Setup2(decimal stocked = 100m)
    {
        await PrepareDirect(accounting: true, flag: false, stocked: stocked);
        Docs = Compose(RealEffects());
        Links = new DocumentLinkService(Resolver, AuditedTx, Clock, Reg2());
        DocMgmt = new CommercialDocumentManagementService(Rbac, Docs);
    }

    protected Task<ConfigResult<DocumentLinkView>> Public(CommercialDocumentView from, CommercialDocumentView to, int kind, decimal quantity, string? key = null) =>
        Links.CreateAsync(Admin.Id, Company.Id, new DocumentLinkInput(from.Id, 1, to.Id, 1, kind, quantity, key ?? $"gate-link-{Interlocked.Increment(ref linkKeys):00000}"));

    /// <summary>An approved document of the type with one line of the given item and unit (a role-0 order or a plain document; the pricing of the item must exist).</summary>
    protected async Task<CommercialDocumentView> ApprovedOf(string type, int mode, Guid item, Guid unit, decimal qty)
    {
        var input = new CommercialDocumentInput(type, Branch, Party, "jod", Day, mode, null, $"gate-doc-{Interlocked.Increment(ref linkKeys):00000}", [new CommercialLineInput(item, unit, qty, W1)]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        return Ok(await Approve(Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision))));
    }

    /// <summary>The same link written by direct SQL as the owner (READ COMMITTED) is refused by the database guard with this text in its message.</summary>
    protected async Task DbRefuses(CommercialDocumentView from, CommercialDocumentView to, int kind, string qty, string text)
    {
        var (state, message) = await Link(from, to, kind, qty);
        Assert.Equal(Guard, state);
        Assert.Contains(text, message);
    }

    /// <summary>The refusal must be a validation refusal with this field and code, or a conflict with this code, and nothing may have been written.</summary>
    protected async Task Refused(Task<ConfigResult<DocumentLinkView>> call, ConfigStatus status, string code, string? field = null)
    {
        var before = await Footprint();
        var r = await call;
        Assert.Equal(status, r.Status);
        if (status == ConfigStatus.Invalid) Assert.Contains(r.Fields!, f => f.Code == code && (field is null || f.Field == field));
        else Assert.Equal(code, r.Code);
        Assert.Equal(before, await Footprint());
    }
}

/// <summary>
/// Phase 3.13 S3h sub-slice 3 (D-308): the PUBLIC link route refuses, with stable codes and before any write, what the 0045 guards G0 to G4 refuse (design 6.2): a different item or unit, two executing documents, an amendment touching an executing
/// document, a separate invoice covered by a non-executing source, a return that is not from an executing line to a return document, the cross-kind execution cap of an order line (G3) and the invoiced-plus-returned bound (G4); the same cases are
/// refused by direct SQL as the owner (service and database agree); the key prefix of the approval's own links is reserved. Disposable cluster only.
/// </summary>
public class ExecutionLinkRouteTests : ExecutionGatesBase
{
    [PostgresFact]
    public async Task The_public_route_refuses_G2_G3_amendment_and_return_cases_with_stable_codes_writes_nothing_and_agrees_with_direct_SQL()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var d1 = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(order, 4m))));       // order -> d1 (4 of 10), executing
        var i1 = Ok(await Approve(await Submitted(InvoiceType, 1, 7m)));                          // a direct invoice with no source (7 units moved)
        var order2 = await ApprovedOrder(5m);
        var si = Ok(await Approve(await Submitted(InvoiceType, 2, 4m, From(d1, 4m, kind: 2))));   // a separate invoice covered by d1 (not executing itself)
        Assert.Equal(2L, await LinkCount());

        // G2: no kind 1 or 2 link between two executing documents (delivery -> direct invoice)
        await Refused(Public(d1, i1, 2, 1m), ConfigStatus.Invalid, "link_between_executing_documents", "toDocumentId");
        await DbRefuses(d1, i1, 2, "1", "never joins two executing documents");
        // G2: an amendment never touches an executing document
        await Refused(Public(order, d1, 4, 1m), ConfigStatus.Invalid, "link_not_allowed", "kind");
        await DbRefuses(order, d1, 4, "1", "amendment never touches an executing document");
        // G2: a separate-mode invoice is covered by an executing source only (an order -> separate invoice, kind 2)
        await Refused(Public(order2, si, 2, 1m), ConfigStatus.Invalid, "invoice_source_must_be_executing", "fromDocumentId");
        await DbRefuses(order2, si, 2, "1", "covered by an executing source only");
        // G2: a return names an executing source line and a return document (a return of an order, and an executing source into a non-return document)
        await Refused(Public(order2, d1, 3, 1m), ConfigStatus.Invalid, "return_source_not_executing", "fromDocumentId");
        await Refused(Public(d1, order2, 3, 1m), ConfigStatus.Invalid, "return_source_not_executing", "fromDocumentId");
        await DbRefuses(order2, d1, 3, "1", "names an executing source line");
        await DbRefuses(d1, order2, 3, "1", "names an executing source line");
        // G3: the executions of an order line never exceed its quantity across kinds 1 and 2 (4 delivered, an invoice of 7 more through kind 2 would be 11 of 10)
        await Refused(Public(order, i1, 2, 7m), ConfigStatus.Conflict, "quantity_already_executed");
        await DbRefuses(order, i1, 2, "7", "executions of a source line never exceed");
        // the route still links what the cap allows (4 + 6 = 10), and the very next unit is refused
        var ok = Ok(await Public(order, i1, 2, 6m));
        Assert.Equal((order.Id, i1.Id, CommercialLinkKind.Invoices, 6m), (ok.FromDocumentId, ok.ToDocumentId, ok.Kind, ok.Quantity));
        var i2 = Ok(await Approve(await Submitted(InvoiceType, 1, 1m)));
        await Refused(Public(order, i2, 2, 1m), ConfigStatus.Conflict, "quantity_already_executed");   // the next unit is over the cap
        Assert.Equal(3L, await LinkCount());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task The_public_route_refuses_a_different_item_or_unit_G0_and_the_invoiced_plus_returned_bound_G4()
    {
        await Setup2();
        var (item2, unit2) = await NewItemAndUnit("GATE2");
        var list = Ok(await Pricing.CreatePriceListAsync(Admin.Id, Company.Id, new PriceListInput("PL-GATEU", "قائمة", "List", 10, "JOD", new DateOnly(2026, 1, 1), null, true, null)));
        Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, list.Id, new PriceEntryInput(Item, null, unit2, 0m, 10m, null)));   // the same item priced in the other unit
        var d1 = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(await ApprovedOrder(10m), 4m))));
        var otherItem = await ApprovedOf(Order, 1, item2, unit2, 5m);
        var otherUnit = await ApprovedOf(Order, 1, Item, unit2, 5m);
        await Refused(Public(otherItem, d1, 1, 1m), ConfigStatus.Invalid, "link_item_mismatch", "toLineNo");
        await DbRefuses(otherItem, d1, 1, "1", "same item and the same unit");
        await Refused(Public(otherUnit, d1, 1, 1m), ConfigStatus.Invalid, "link_unit_mismatch", "toLineNo");
        await DbRefuses(otherUnit, d1, 1, "1", "same item and the same unit");

        // G4: 3 of the 4 delivered units are returned (a return document of role 3 named by d1), so invoicing 2 more through the route would be 2 + 3 > 4
        var ret = Ok(await Approve(await Submitted(ReturnType, 1, 3m, From(d1, 3m, kind: 3))));
        Assert.Equal(CommercialLinkKind.Returns, Assert.Single(await Links.ListAsync(Company.Id, ret.Id)).Kind);
        var order3 = await ApprovedOrder(10m);
        await Refused(Public(d1, order3, 2, 2m), ConfigStatus.Conflict, "quantity_already_executed");
        await DbRefuses(d1, order3, 2, "2", "invoiced plus returned");
        Ok(await Public(d1, order3, 2, 1m));   // 1 + 3 = 4: the bound holds exactly
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task The_idempotency_key_prefix_of_the_approvals_own_links_is_reserved_on_the_public_route_and_a_role_0_pair_is_not_judged()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var d1 = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(order, 4m))));
        var before = await Footprint();
        var r = await Public(order, d1, 1, 1m, key: DocumentLinkService.ApprovalKey(d1.Id, 2));
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Field == "idempotencyKey" && f.Code == "idempotency_key_reserved");
        Assert.Equal(before, await Footprint());
        // two role-0 documents (orders) are not judged by the new refusals: the S2 behavior is unchanged (an order -> order pair is not registered here, so the type pair decides)
        var other = await ApprovedOrder(10m);
        await Refused(Public(order, other, 1, 1m), ConfigStatus.Invalid, "link_not_allowed", "kind");
    }
}

/// <summary>
/// Phase 3.13 S3h sub-slice 3 (D-308): the source rules of a draft after the L-1, L-2, L-3 follow-ups and the FK race net of PR 332 (L-A, L-B): the role judged is the STORED one, the number of sources of a document is capped, a caller who may not view documents
/// of the branch cannot probe a source, and the foreign key of a stored source is exercised on both sides independently of the pre-check. Disposable cluster only.
/// </summary>
public class ExecutionSourceHardeningTests : ExecutionGatesBase
{
    [PostgresFact]
    public async Task L2_the_role_stored_on_a_document_decides_the_mode_rule_not_the_current_registry()
    {
        await Setup2();
        var delivery = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(DeliveryType, Branch, Party, "jod", Day, 2, null, "gate-l2-00001", [new CommercialLineInput(Item, Unit, 2m, W1)])));
        var plain = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(Order, Branch, Party, "jod", Day, 2, null, "gate-l2-00002", [new CommercialLineInput(Item, Unit, 2m, W1)])));
        // a LATER registry that declares the delivery type as role 0 and the order type as role 2 (a registry change after the documents exist)
        var changed = new CommercialDocumentService(Resolver, AuditedTx, Clock, new CommercialDocumentTypeRegistry([DeliveryType, InvoiceType, Order], null, null,
            [(DeliveryType, PhysicalRole.None), (InvoiceType, PhysicalRole.ExecutesInDirectMode), (Order, PhysicalRole.ExecutesAlways)]), Pricing, Tax);
        CommercialDocumentInput In(string type, string key) => new(type, Branch, Party, "jod", Day, 1, null, key, [new CommercialLineInput(Item, Unit, 2m, W1)]);
        var toDirect = In(DeliveryType, "gate-l2-00003"); var orderDirect = In(Order, "gate-l2-00004");
        // the stored role 2 of the delivery still forbids the direct mode (the database CHECK says the same), although the registry now says role 0
        var r = await changed.UpdateAsync(Admin.Id, Company.Id, delivery.Id, delivery.Revision, toDirect);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Field == "mode" && f.Code == "mode_not_allowed_for_type");
        Assert.Equal(CommercialMode.Separate, (await Reload(delivery.Id)).Mode);
        // the stored role 0 of the order is not re-judged by the new registry's role 2: the direct mode stays allowed
        Assert.Equal(CommercialMode.Direct, Ok(await changed.UpdateAsync(Admin.Id, Company.Id, plain.Id, plain.Revision, orderDirect)).Mode);
    }

    [PostgresFact]
    public async Task L3_a_document_carries_at_most_1000_sources_and_a_line_at_most_100()
    {
        await Setup2();
        CommercialLineInput Line(int n, int count) => new(Item, Unit, 1m, W1, [.. Enumerable.Range(0, count).Select(i => new LineSourceInput(Guid.NewGuid(), 1, 1, 1m))]);
        CommercialDocumentInput Doc(int lines, int perLine, string key) => new(DeliveryType, Branch, Party, "jod", Day, 2, null, key, [.. Enumerable.Range(0, lines).Select(n => Line(n, perLine))]);
        var over = await Docs.CreateAsync(Admin.Id, Company.Id, Doc(11, 100, "gate-l3-00001"));   // 1100 sources
        Assert.Equal(ConfigStatus.Invalid, over.Status);
        Assert.Contains(over.Fields!, f => f.Code == "too_many_sources" && f.Field == "lines[10].sources");
        Assert.DoesNotContain(over.Fields!, f => f.Code == "source_not_found");   // refused by shape, before any database read
        var line = await Docs.CreateAsync(Admin.Id, Company.Id, Doc(1, 101, "gate-l3-00002"));
        Assert.Contains(line.Fields!, f => f.Code == "too_many_sources" && f.Field == "lines[0].sources");
        var atCap = await Docs.CreateAsync(Admin.Id, Company.Id, Doc(10, 100, "gate-l3-00003"));   // exactly 1000: passes the shape and fails on the (random) documents
        Assert.Equal(ConfigStatus.Invalid, atCap.Status);
        Assert.DoesNotContain(atCap.Fields!, f => f.Code == "too_many_sources");
        Assert.Contains(atCap.Fields!, f => f.Code == "source_not_found");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
    }

    [PostgresFact]
    public async Task L1_a_caller_who_may_create_or_update_but_not_view_cannot_probe_a_source_and_one_who_may_view_can_use_it()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var blind = (await Member([PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.CommercialUpdate], ScopeKind.Branch, Branch)).User;
        var seeing = (await Member([PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.CommercialUpdate, PermissionCatalog.Codes.CommercialView], ScopeKind.Branch, Branch)).User;
        CommercialDocumentInput WithSource(string key, params LineSourceInput[] s) => new(DeliveryType, Branch, Party, "jod", Day, 2, null, key, [new CommercialLineInput(Item, Unit, 2m, W1, s.Length == 0 ? null : s)]);
        var denied = await DocMgmt.CreateAsync(blind.Id, Company.Id, WithSource("gate-l1-00001", From(order, 2m)));
        Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (denied.Status, denied.Code));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.DocType} = '{DeliveryType}'"));
        // without sources the same caller creates and updates as before
        var own = Ok(await DocMgmt.CreateAsync(blind.Id, Company.Id, WithSource("gate-l1-00002")));
        var denyUpdate = await DocMgmt.UpdateAsync(blind.Id, Company.Id, own.Id, own.Revision, WithSource("gate-l1-00002", From(order, 2m)));
        Assert.Equal(ConfigStatus.Forbidden, denyUpdate.Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
        // a caller who may view documents of the branch uses the source normally
        var created = Ok(await DocMgmt.CreateAsync(seeing.Id, Company.Id, WithSource("gate-l1-00003", From(order, 2m))));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {LS.Table} WHERE {LS.TargetDocumentId} = '{created.Id}'"));
    }

    /// <summary>A STATEMENT-level trigger that holds the material edit of an approved document before (or after) the statement that deletes its lines, until the test releases an advisory lock (a row-level BEFORE trigger would already lock the row and block the foreign key check of the test's own insert).</summary>
    private async Task<(NpgsqlConnection Holder, NpgsqlTransaction Tx)> GateLines(string timing)
    {
        await Sql($"CREATE FUNCTION zz_gate_l() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_advisory_xact_lock(777003, 1); RETURN NULL; END $$; CREATE TRIGGER zz_gate_l {timing} DELETE ON {CL.Table} FOR EACH STATEMENT EXECUTE FUNCTION zz_gate_l();");
        var holder = await Resolver.OpenAsync(Company.Id);
        var tx = await holder.BeginTransactionAsync();
        await using var g = new NpgsqlCommand("SELECT pg_advisory_xact_lock(777003, 1)", holder, tx);
        await g.ExecuteNonQueryAsync();
        return (holder, tx);
    }

    private async Task WaitFor(string waitPredicate)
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

    [PostgresFact]
    public async Task LA_the_foreign_key_of_a_stored_source_refuses_the_material_edit_even_when_the_pre_check_saw_no_source()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(DeliveryType, Branch, Party, "jod", Day, 2, null, "gate-la-00001", [new CommercialLineInput(Item, Unit, 2m, W1)])));   // a draft with no source yet
        var (holder, tx) = await GateLines("BEFORE");   // the editor passes the pre-check (no source yet), then waits at its first line delete
        Task<ConfigResult<CommercialDocumentView>> edit;
        try
        {
            edit = Task.Run(() => Docs.UpdateAsync(Admin.Id, Company.Id, order.Id, order.Revision, new CommercialDocumentInput(Order, Branch, Party, "jod", Day, 1, null, "gate-edit-key", [new CommercialLineInput(Item, Unit, 9m, W1)])));
            await WaitFor("wait_event_type = 'Lock' AND wait_event = 'advisory'");
            // the draft now names the order's line (committed before the delete runs; written directly, because a service call would wait for the audit stream lock the editor already holds)
            var sourceLine = await LineId(order.Id, 1);
            await Sql($"INSERT INTO {LS.Table} ({LS.Id}, {LS.TargetDocumentId}, {LS.TargetLineNo}, {LS.SourceLineId}, {LS.Kind}, {LS.Quantity}, {LS.CreatedBy}, {LS.CreatedAtUtc}) VALUES (gen_random_uuid(), '{draft.Id}', 1, '{sourceLine}', 1, 2, '{Admin.Id}', now())");
            Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {LS.Table} WHERE {LS.TargetDocumentId} = '{draft.Id}'"));
        }
        finally { await holder.DisposeAsync(); }
        var r = await edit.WaitAsync(TimeSpan.FromSeconds(60));
        await Sql("DROP TRIGGER zz_gate_l ON " + CL.Table + "; DROP FUNCTION zz_gate_l();");
        Assert.Equal((ConfigStatus.Conflict, "document_referenced_by_sources"), (r.Status, r.Code));   // the FK mapped by Mutate, not the pre-check
        var after = await Reload(order.Id);
        Assert.Equal((CommercialStatus.Approved, order.Revision, 10m), (after.Status, after.Revision, after.Lines[0].Quantity));
    }

    [PostgresFact]
    public async Task LB_a_draft_whose_source_line_a_concurrent_material_edit_deleted_gets_a_code_about_its_own_source()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var (holder, tx) = await GateLines("AFTER");   // the editor has deleted the line (uncommitted) and waits before inserting the new ones
        Task<ConfigResult<CommercialDocumentView>> edit;
        Task<ConfigResult<CommercialDocumentView>> draft;
        try
        {
            edit = Task.Run(() => Docs.UpdateAsync(Admin.Id, Company.Id, order.Id, order.Revision, new CommercialDocumentInput(Order, Branch, Party, "jod", Day, 1, null, "gate-edit-key", [new CommercialLineInput(Item, Unit, 9m, W1)])));
            await WaitFor("wait_event_type = 'Lock' AND wait_event = 'advisory'");
            // the draft reads the committed state (approved order, line present), then its source insert waits for the deleted row's fate
            draft = Task.Run(() => Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(DeliveryType, Branch, Party, "jod", Day, 2, null, "gate-lb-00001", [new CommercialLineInput(Item, Unit, 2m, W1, [From(order, 2m)])])));
            await WaitFor("wait_event_type = 'Lock' AND wait_event IN ('transactionid', 'tuple')");
        }
        finally { await holder.DisposeAsync(); }
        var e = await edit.WaitAsync(TimeSpan.FromSeconds(60));
        var d = await draft.WaitAsync(TimeSpan.FromSeconds(60));
        await Sql("DROP TRIGGER zz_gate_l ON " + CL.Table + "; DROP FUNCTION zz_gate_l();");
        Assert.True(e.IsOk, $"{e.Status} {e.Code}");
        Assert.Equal((ConfigStatus.Conflict, "source_changed_concurrently"), (d.Status, d.Code));   // not document_referenced_by_sources: that code describes the OTHER document
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
    }
}

/// <summary>
/// Phase 3.13 S3h sub-slice 3 (D-308), ATOMICITY of every new step of the approval of a document with sources (design 6.4): a forced failure at the status update, the number, each link insert, the audit appends, the physical event, the pre-lock phase and
/// the effect (a failure or a refusal after the effect wrote everything) leaves no link, event, stock document, costing operation, number or audit residue, the document stays submitted, and the very same document approves once the cause is gone. Disposable cluster only.
/// </summary>
public class ExecutionApprovalAtomicityTests : ExecutionGatesBase
{
    private async Task<(CommercialDocumentView Order, CommercialDocumentView Delivery, string Before)> Ready()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var delivery = await Submitted(DeliveryType, 2, 4m, From(order, 4m));
        return (order, delivery, await Footprint());
    }

    private async Task AssertNothingLeft(CommercialDocumentView delivery, string before)
    {
        Assert.Equal(before, await Footprint());
        var doc = await Reload(delivery.Id);
        Assert.Equal((CommercialStatus.Submitted, delivery.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));
        Assert.Equal(100m, await OnHand());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    private async Task AssertApprovesOnce(CommercialDocumentView order, CommercialDocumentView delivery)
    {
        Ok(await Approve(delivery));   // nothing was half done: the same delivery approves, once
        Assert.Equal((1L, 1L, 96m), (await EventCount(), await LinkCount(delivery.Id), await OnHand()));
        Assert.Equal(1L, await AuditCount(CommercialAuditEvents.LinkCreated));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    private async Task Forced(string table, string when, string op = "INSERT")
    {
        var (order, delivery, before) = await Ready();
        await Sql(FailFunction + $" CREATE TRIGGER zz_forced_failure BEFORE {op} ON {table} FOR EACH ROW {when} EXECUTE FUNCTION zz_forced_failure();");
        var r = await Approve(delivery);
        Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (r.Status, r.Code));
        await AssertNothingLeft(delivery, before);
        await Sql($"DROP TRIGGER zz_forced_failure ON {table}; DROP FUNCTION zz_forced_failure();");
        await AssertApprovesOnce(order, delivery);
    }

    [PostgresFact] public Task A_failure_of_the_status_update_leaves_nothing() => Forced(CD.Table, $"WHEN (OLD.{CD.Status} = 2 AND NEW.{CD.Status} = 3)", "UPDATE");
    [PostgresFact] public Task A_failure_issuing_the_number_leaves_nothing() => Forced(NI.Table, "");
    [PostgresFact] public Task A_failure_of_the_Approved_audit_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.Approved})");
    [PostgresFact] public Task A_failure_inserting_the_link_of_a_source_leaves_nothing() => Forced(DL.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_link_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.LinkCreated})");
    [PostgresFact] public Task A_failure_inserting_the_physical_event_after_the_link_leaves_nothing() => Forced(PE.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_physical_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded})");

    private sealed class FaultyEffect(ICommercialPhysicalEffect inner, bool failPreLock, bool throwAfter, bool refuseAfter) : ICommercialPhysicalEffect
    {
        public string DocType => inner.DocType;
        public Task PreLockAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default) =>
            failPreLock ? throw new InvalidOperationException("forced pre-lock failure") : inner.PreLockAsync(work, document, ct);
        public async Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default)
        {
            var r = await inner.ApplyAsync(work, document, approver, ct);   // the effect has written its stock document, event and audit events
            if (throwAfter) throw new InvalidOperationException("forced failure after the effect");
            return refuseAfter ? PhysicalEffectResult.Refused("forced_refusal") : r;
        }
    }

    private async Task FaultyEffectCase(bool failPreLock, bool throwAfter, bool refuseAfter)
    {
        var (order, delivery, before) = await Ready();
        var real = Docs;
        var faulty = Compose([new FaultyEffect(new CommercialSeparateOutboundEffect(DeliveryType, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, Counter, Clock), failPreLock, throwAfter, refuseAfter), RealEffects()[1]]);
        try { await faulty.ApproveAsync(Approver.Id, Company.Id, delivery.Id, delivery.Revision); } catch (InvalidOperationException) { }
        await AssertNothingLeft(delivery, before);
        Counter.Calls.Clear();
        Docs = real;
        await AssertApprovesOnce(order, delivery);
    }

    [PostgresFact] public Task A_failure_of_the_pre_lock_phase_leaves_nothing() => FaultyEffectCase(failPreLock: true, throwAfter: false, refuseAfter: false);
    [PostgresFact] public Task An_exception_after_the_effect_wrote_everything_leaves_nothing() => FaultyEffectCase(failPreLock: false, throwAfter: true, refuseAfter: false);
    [PostgresFact] public Task A_refusal_of_the_effect_after_the_link_was_written_leaves_nothing() => FaultyEffectCase(failPreLock: false, throwAfter: false, refuseAfter: true);

    [PostgresFact]
    public async Task A_refusal_of_a_source_at_the_re_validation_step_leaves_nothing_and_a_second_source_failing_leaves_no_first_link()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var second = await ApprovedOrder(10m);
        // one draft with TWO sources: the second is consumed by another document before the approval, so the first link must not survive the refusal
        var input = new CommercialDocumentInput(DeliveryType, Branch, Party, "jod", Day, 2, null, "gate-at-00001", [new CommercialLineInput(Item, Unit, 6m, W1, [From(order, 3m), From(second, 3m)])]);
        var draft = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input)).Id, 1));
        Ok(await Approve(await Submitted(InvoiceType, 1, 9m, From(second, 9m))));   // consumes 9 of 10 of the second order
        var before = await Footprint();
        var r = await Approve(draft);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Field.EndsWith(".quantity") && f.Code == "quantity_already_executed");
        Assert.Equal(before, await Footprint());
        Assert.Equal(CommercialStatus.Submitted, (await Reload(draft.Id)).Status);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }
}

/// <summary>
/// Phase 3.13 S3h sub-slice 3 (D-308): the two extra 16-way races of design 6.4. (1) The PUBLIC link route against approvals: eight public links of one order line into already executed direct invoices race eight approvals of deliveries of the same line; exactly the
/// quantity the line allows is consumed, the others are cleanly refused with stable codes, and stock, links, events, costing and the audit chain agree. (2) CANCEL of the source order against approvals of referencing deliveries: either the order is cancelled and no
/// approval committed, or approvals committed and the cancel was refused, never a mixture. Disposable cluster only.
/// </summary>
public class ExecutionApprovalRaceVariantTests : ExecutionGatesBase
{
    [PostgresFact]
    public async Task Sixteen_concurrent_public_links_and_approvals_against_the_last_5_units_of_one_order_line_consume_exactly_5()
    {
        await Setup2(stocked: 100m);
        var order = await ApprovedOrder(5m);
        var invoices = new List<CommercialDocumentView>();
        for (var i = 0; i < 8; i++) invoices.Add(Ok(await Approve(await Submitted(InvoiceType, 1, 1m))));   // eight executed direct invoices of 1 unit, no source
        var deliveries = new List<CommercialDocumentView>();
        for (var i = 0; i < 8; i++) deliveries.Add(await Submitted(DeliveryType, 2, 1m, From(order, 1m)));   // eight drafts: a draft reserves nothing
        Assert.Equal((8L, 0L), (await EventCount(), await LinkCount()));
        var links = invoices.Select(inv => Task.Run(() => Public(order, inv, 1, 1m))).ToArray();
        var approvals = deliveries.Select(d => Task.Run(() => Approve(d))).ToArray();
        await Task.WhenAll(links.Cast<Task>().Concat(approvals));
        var okLinks = links.Count(t => t.Result.IsOk); var okApprovals = approvals.Count(t => t.Result.IsOk);
        Assert.Equal(5, okLinks + okApprovals);
        foreach (var t in links.Where(t => !t.Result.IsOk))
        {
            Assert.Equal(ConfigStatus.Conflict, t.Result.Status);
            Assert.Contains(t.Result.Code, new[] { "over_fulfilment", "quantity_already_executed" });
        }
        foreach (var t in approvals.Where(t => !t.Result.IsOk))
        {
            Assert.Equal(ConfigStatus.Invalid, t.Result.Status);
            Assert.Contains(t.Result.Fields!, f => f.Code == "quantity_already_executed");
        }
        Assert.Equal(5L, await LinkCount());
        Assert.Equal(5m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table}"));
        Assert.Equal((long)(8 + okApprovals), await EventCount());
        Assert.Equal(100m - 8m - okApprovals, await OnHand());
        Assert.Equal(5L, await AuditCount(CommercialAuditEvents.LinkCreated));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Sixteen_concurrent_cancels_of_the_source_order_and_approvals_of_referencing_deliveries_never_mix_the_two_outcomes()
    {
        await Setup2(stocked: 100m);
        var cancelledRounds = 0; var approvedRounds = 0;
        for (var round = 0; round < 3; round++)
        {
            var order = await ApprovedOrder(10m);
            var deliveries = new List<CommercialDocumentView>();
            for (var i = 0; i < 8; i++) deliveries.Add(await Submitted(DeliveryType, 2, 1m, From(order, 1m)));
            var eventsBefore = await EventCount();
            var cancels = Enumerable.Range(0, 8).Select(_ => Task.Run(() => Docs.CancelAsync(Admin.Id, Company.Id, order.Id, order.Revision, "race"))).ToArray();
            var approvals = deliveries.Select(d => Task.Run(() => Approve(d))).ToArray();
            await Task.WhenAll(cancels.Cast<Task>().Concat(approvals));
            var cancelled = (await Reload(order.Id)).Status == CommercialStatus.Cancelled;
            var okApprovals = approvals.Count(t => t.Result.IsOk);
            var linkedFromOrder = await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.FromDocumentId} = '{order.Id}'");
            Assert.True(cancelled ^ okApprovals > 0, $"round {round}: cancelled {cancelled} with {okApprovals} approvals");
            Assert.Equal(okApprovals, linkedFromOrder);
            Assert.Equal(eventsBefore + okApprovals, await EventCount());
            Assert.Equal(cancelled ? 1 : 0, cancels.Count(t => t.Result.IsOk));
            foreach (var t in cancels.Where(t => !t.Result.IsOk)) Assert.Contains((t.Result.Status, t.Result.Code!), new[] { (ConfigStatus.Conflict, "document_has_links"), (ConfigStatus.PreconditionFailed, "revision_conflict"), (ConfigStatus.Conflict, "document_not_approved") });
            foreach (var t in approvals.Where(t => !t.Result.IsOk))
            {
                Assert.Equal(ConfigStatus.Invalid, t.Result.Status);
                Assert.Contains(t.Result.Fields!, f => f.Code == "source_not_approved");
            }
            if (cancelled) cancelledRounds++; else approvedRounds++;
            Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        }
        Assert.Equal(3, cancelledRounds + approvedRounds);
        await AssertBusinessAuditSound();
    }
}
