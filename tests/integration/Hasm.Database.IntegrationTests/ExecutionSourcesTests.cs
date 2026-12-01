using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using LS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialLineSource;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;
using TR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialTypeRole;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S3h sub-slice 1 (D-303): the role is written at document creation from the registry, the mode rule of a delivery type, and the <c>sources</c> of a draft (stored in CommercialLineSource, validated with stable codes, replaced with the
/// draft, part of the payload hash and of the submit fingerprint, re-checked at submit). Source documents are approved as role 0 and given their role afterwards by the fixtures of <see cref="ExecutionTestBase"/> (an executing document cannot be approved
/// without its event); the TARGET documents are created by the real service with the roles of the test registry below. Disposable cluster only.
/// </summary>
public class ExecutionSourcesTests : ExecutionTestBase
{
    private const string Invoice = "s3h_invoice", Delivery = "s3h_delivery", Return = "s3h_return";
    private int keys;

    /// <summary>The test composition with roles: an invoice (role 1), a delivery (role 2) and a return (role 3), and the pairs the tests need (every source below is a document of the plain test type, whatever its stored role).</summary>
    private static ICommercialDocumentTypeRegistry Reg() => new CommercialDocumentTypeRegistry(
        [CommercialTestType.Name, CommercialTestType.Other, Invoice, Delivery, Return],
        [(CommercialTestType.Name, Delivery, CommercialLinkKind.Fulfils), (CommercialTestType.Name, Invoice, CommercialLinkKind.Invoices), (CommercialTestType.Name, Invoice, CommercialLinkKind.Fulfils),
         (CommercialTestType.Name, Return, CommercialLinkKind.Returns), (CommercialTestType.Name, CommercialTestType.Name, CommercialLinkKind.Fulfils), (CommercialTestType.Name, CommercialTestType.Name, CommercialLinkKind.Returns)],
        null,
        [(Invoice, PhysicalRole.ExecutesInDirectMode), (Delivery, PhysicalRole.ExecutesAlways), (Return, PhysicalRole.Return)]);

    private async Task Setup()
    {
        await Prepare0045();
        Docs = new CommercialDocumentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, Reg(), Pricing, Tax);
        Links = new DocumentLinkService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, Reg());
    }

    private CommercialDocumentInput Body(string type, int mode, decimal qty = 10m, Guid? item = null, Guid? unit = null, Guid? party = null, string currency = "jod", params LineSourceInput[] sources) =>
        new(type, Branch, party ?? Party, currency, Day, mode, null, $"s3h-key-{Interlocked.Increment(ref keys):00000}", [new CommercialLineInput(item ?? Item, unit ?? Unit, qty, W1, sources.Length == 0 ? null : sources)]);

    private static LineSourceInput Src(CommercialDocumentView d, int kind, decimal qty, int lineNo = 1) => new(d.Id, lineNo, kind, qty);

    private async Task<ConfigResult<CommercialDocumentView>> Draft(string type, int mode, decimal qty = 10m, Guid? item = null, Guid? unit = null, Guid? party = null, string currency = "jod", params LineSourceInput[] sources) =>
        await Docs.CreateAsync(Admin.Id, Company.Id, Body(type, mode, qty, item, unit, party, currency, sources));

    private static void Refused(ConfigResult<CommercialDocumentView> r, string field, string code)
    {
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Field == field && f.Code == code);
    }

    private Task<long> SourceRows(Guid doc) => Sql<long>($"SELECT count(*) FROM {LS.Table} WHERE {LS.TargetDocumentId} = '{doc}'");

    [PostgresFact]
    public async Task The_role_is_written_at_creation_from_the_registry_the_type_role_is_fixed_and_a_role_0_type_writes_none()
    {
        await Setup();
        var inv = Ok(await Draft(Invoice, 1)); var del = Ok(await Draft(Delivery, 2)); var ret = Ok(await Draft(Return, 1)); var plain = Ok(await Draft(CommercialTestType.Name, 1));
        Assert.Equal([(short)1, (short)2, (short)3, (short)0], new[] { inv, del, ret, plain }.Select(d => Sql<short>($"SELECT {Role.PhysicalRole} FROM {CD.Table} WHERE {CD.Id} = '{d.Id}'").GetAwaiter().GetResult()).ToArray());
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {TR.Table}"));   // role 0 writes nothing (D-274 (7))
        Assert.Equal((short)2, await Sql<short>($"SELECT {TR.Role} FROM {TR.Table} WHERE {TR.DocType} = '{Delivery}'"));
        // a second document of the same type and the same role is accepted; the role of the stored document can no longer change
        Ok(await Draft(Delivery, 2));
        Assert.Equal(Guard, (await Tx($"UPDATE {CD.Table} SET {Role.PhysicalRole} = 0 WHERE {CD.Id} = '{del.Id}'")).State);
    }

    [PostgresFact]
    public async Task M2_a_delivery_type_is_separate_mode_only_at_create_and_update_and_every_other_type_keeps_both_modes()
    {
        await Setup();
        Refused(await Draft(Delivery, 1), "mode", "mode_not_allowed_for_type");
        var d = Ok(await Draft(Delivery, 2));
        var toDirect = await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, d.Revision, Body(Delivery, 1));
        Refused(toDirect, "mode", "mode_not_allowed_for_type");
        Assert.Equal(CommercialMode.Separate, (await Docs.GetAsync(Company.Id, d.Id))!.Mode);
        Ok(await Draft(Invoice, 1)); Ok(await Draft(Invoice, 2)); Ok(await Draft(Return, 1)); Ok(await Draft(Return, 2));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.DocType} = '{Delivery}' AND {CD.Mode} = 1"));
    }

    [PostgresFact]
    public async Task Sources_are_stored_with_the_draft_read_back_replaced_by_an_update_and_removed_by_an_update_without_sources()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var d = Ok(await Draft(Delivery, 2, 6m, sources: Src(order, 1, 4m)));
        Assert.Equal(1L, await SourceRows(d.Id));
        Assert.Equal([new LineSourceView(order.Id, 1, CommercialLinkKind.Fulfils, 4m)], d.Lines[0].Sources);
        Assert.Equal(d.Lines[0].Sources, (await Docs.GetAsync(Company.Id, d.Id))!.Lines[0].Sources);   // read back, not only returned
        var u = Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, d.Revision, Body(Delivery, 2, 6m, sources: Src(order, 1, 5m))));
        Assert.Equal(1L, await SourceRows(d.Id)); Assert.Equal(5m, u.Lines[0].Sources![0].Quantity);
        var none = Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, u.Revision, Body(Delivery, 2, 6m)));
        Assert.Equal(0L, await SourceRows(d.Id)); Assert.Empty(none.Lines[0].Sources ?? []);
        // a source is a relation, not a link and not a reservation: nothing derived changes
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {DL.Table}"));
        Assert.Equal(0m, (await Links.QuantitiesAsync(Company.Id, order.Id)).Sum(q => q.Fulfilled));
    }

    [PostgresFact]
    public async Task A_replayed_create_returns_the_original_and_the_same_key_with_other_sources_is_a_reused_key()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var input = Body(Delivery, 2, 6m, sources: Src(order, 1, 4m));
        var first = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        var again = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        Assert.True(again.Replayed); Assert.Equal(first.Id, again.Id);
        Assert.Equal(1L, await SourceRows(first.Id));
        var other = input with { Lines = [new CommercialLineInput(Item, Unit, 6m, W1, [Src(order, 1, 3m)])] };
        var reused = await Docs.CreateAsync(Admin.Id, Company.Id, other);
        Assert.Equal((ConfigStatus.Conflict, "idempotency_key_reused"), (reused.Status, reused.Code));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
    }

    [PostgresFact]
    public async Task Every_source_refusal_has_its_stable_code_and_field_and_writes_nothing()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var (item2, unit2) = await NewItemAndUnit("S3H2");
        var party2 = await NewCustomerId("C2");
        var draftOnly = Ok(await Draft(CommercialTestType.Name, 1));
        var usdList = Ok(await Pricing.CreatePriceListAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.Pricing.PriceListInput("PL-USD", "قائمة", "USD list", 10, "USD", new DateOnly(2026, 1, 1), null, true, null)));
        Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, usdList.Id, new Hasm.Infrastructure.Pricing.PriceEntryInput(Item, null, Unit, 0m, 14m, null)));   // a price in the source's currency, so a USD document can be submitted
        var usd = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Body(CommercialTestType.Name, 1, currency: "usd"))).Id, 1));
        usd = Ok(await Approve(usd));
        var otherParty = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Body(CommercialTestType.Name, 1, party: party2))).Id, 1));
        otherParty = Ok(await Approve(otherParty));
        void Case(ConfigResult<CommercialDocumentView> r, string field, string code) => Refused(r, field, code);
        Case(await Draft(Delivery, 2, sources: new LineSourceInput(Guid.NewGuid(), 1, 1, 1m)), "lines[0].sources[0].documentId", "source_not_found");
        Case(await Draft(Delivery, 2, sources: Src(order, 1, 1m, lineNo: 9)), "lines[0].sources[0].lineNo", "source_line_not_found");
        Case(await Draft(Delivery, 2, sources: Src(draftOnly, 1, 1m)), "lines[0].sources[0].documentId", "source_not_approved");
        Case(await Draft(Delivery, 2, sources: Src(otherParty, 1, 1m)), "lines[0].sources[0].documentId", "source_party_mismatch");
        Case(await Draft(Delivery, 2, sources: Src(usd, 1, 1m)), "lines[0].sources[0].documentId", "source_currency_mismatch");
        Case(await Draft(CommercialTestType.Other, 1, sources: Src(order, 1, 1m)), "lines[0].sources[0].kind", "link_not_allowed");   // the pair (test type, other type) is not registered
        Case(await Draft(Delivery, 2, sources: Src(order, 2, 1m)), "lines[0].sources[0].kind", "link_not_allowed");   // nor is the kind 2 pair test type -> delivery... registered only as invoices of a delivery source
        Case(await Draft(Delivery, 2, item: item2, unit: unit2, sources: Src(order, 1, 1m)), "lines[0].sources[0].lineNo", "link_item_mismatch");
        Case(await Draft(Delivery, 2, unit: unit2, sources: Src(order, 1, 1m)), "lines[0].sources[0].lineNo", "link_unit_mismatch");
        Case(await Draft(Delivery, 2, 20m, sources: Src(order, 1, 11m)), "lines[0].sources[0].quantity", "exceeds_line_quantity");   // above the source line
        Case(await Draft(Delivery, 2, 3m, sources: Src(order, 1, 4m)), "lines[0].sources[0].quantity", "exceeds_line_quantity");    // above the target line
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.DocType} = '{Delivery}'"));   // a refused create leaves no document
    }

    [PostgresFact]
    public async Task The_shape_of_a_source_is_checked_before_anything_is_read()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        Refused(await Draft(Delivery, 2, sources: [Src(order, 1, 1m), Src(order, 1, 2m)]), "lines[0].sources[1].documentId", "duplicate_source");
        Refused(await Draft(Delivery, 2, sources: Src(order, 4, 1m)), "lines[0].sources[0].kind", "out_of_range");   // kind 4 (amends) is not a source kind
        Refused(await Draft(Delivery, 2, sources: Src(order, 1, 0m)), "lines[0].sources[0].quantity", "out_of_range");
        Refused(await Draft(Delivery, 2, sources: Src(order, 1, 1.00000000001m)), "lines[0].sources[0].quantity", "out_of_range");
        Refused(await Draft(Delivery, 2, sources: new LineSourceInput(Guid.Empty, 1, 1, 1m)), "lines[0].sources[0].documentId", "required");
        Refused(await Draft(Delivery, 2, sources: new LineSourceInput(order.Id, 0, 1, 1m)), "lines[0].sources[0].lineNo", "out_of_range");
        Refused(await Draft(Delivery, 2, sources: [.. Enumerable.Range(1, 101).Select(i => new LineSourceInput(order.Id, i, 1, 1m))]), "lines[0].sources", "too_many_sources");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
    }

    [PostgresFact]
    public async Task The_role_rules_M1_M2_H2_refuse_executing_to_executing_uncovered_separate_invoices_and_returns_of_non_executing_sources()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var delivery = await Approved(2, 2, (Item, Unit, 10m)); await Execute(delivery);             // executing, executed 10
        var directInvoice = await Approved(1, 1, (Item, Unit, 10m));                                  // executing (role 1 direct)
        // M1: no source of an executing document may itself be executing (kinds 1 and 2)
        Refused(await Draft(Delivery, 2, sources: Src(directInvoice, 1, 1m)), "lines[0].sources[0].documentId", "link_between_executing_documents");
        Refused(await Draft(Invoice, 1, sources: Src(delivery, 2, 1m)), "lines[0].sources[0].documentId", "link_between_executing_documents");
        var exec2 = Ok(await Draft(Invoice, 1, sources: Src(order, 1, 3m)));   // order -> direct invoice kind 1 is fine (an order is not executing)
        Assert.Equal(1L, await SourceRows(exec2.Id));
        // M-2: a SEPARATE-mode invoice is covered by executing sources only, never directly by an order
        Refused(await Draft(Invoice, 2, sources: Src(order, 2, 1m)), "lines[0].sources[0].documentId", "invoice_source_must_be_executing");
        // H-2: a return names an executing source and a return document
        Refused(await Draft(Return, 1, sources: Src(order, 3, 1m)), "lines[0].sources[0].documentId", "return_source_not_executing");
        Ok(await Draft(Return, 1, sources: Src(delivery, 3, 2m)));
        Refused(await Draft(CommercialTestType.Name, 1, sources: Src(delivery, 3, 1m)), "lines[0].sources[0].documentId", "return_source_not_executing");   // a return into a non-return document
        // role 0 to role 0: not judged (inert), exactly like the database guard
        var plainOrder = await Approved(1, 0, (Item, Unit, 10m));
        Ok(await Draft(CommercialTestType.Name, 1, sources: Src(plainOrder, 3, 1m)));
    }

    [PostgresFact]
    public async Task G3_G4_quantity_already_executed_counts_the_executions_in_the_database_and_the_other_sources_of_the_same_draft()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var delivery = await Approved(2, 2, (Item, Unit, 10m)); await Execute(delivery);
        Assert.Equal((null, ""), await Link(order, delivery, 1, "7"));   // 7 of the order line are already delivered (G3 of the database)
        Refused(await Draft(Delivery, 2, 4m, sources: Src(order, 1, 4m)), "lines[0].sources[0].quantity", "quantity_already_executed");   // 7 + 4 > 10
        Ok(await Draft(Delivery, 2, 3m, sources: Src(order, 1, 3m)));                                                                         // 7 + 3 = 10
        // two lines of one draft that together take more than what is left
        var two = Body(Delivery, 2) with { Lines = [new CommercialLineInput(Item, Unit, 2m, W1, [Src(order, 1, 2m)]), new CommercialLineInput(Item, Unit, 2m, W1, [Src(order, 1, 2m)])] };
        Refused(await Docs.CreateAsync(Admin.Id, Company.Id, two), "lines[1].sources[0].quantity", "quantity_already_executed");
        // G4: invoicing from the executing delivery line: invoiced + new + returned <= executed
        var sepInvoice = await Approved(2, 1, (Item, Unit, 10m));
        Assert.Equal((null, ""), await Link(delivery, sepInvoice, 2, "8"));
        Refused(await Draft(Invoice, 2, 3m, sources: Src(delivery, 2, 3m)), "lines[0].sources[0].quantity", "quantity_already_executed");   // 8 + 3 > 10
        var ok = Ok(await Draft(Invoice, 2, 2m, sources: Src(delivery, 2, 2m)));                                                               // 8 + 2 = 10
        Assert.Equal(1L, await SourceRows(ok.Id));
    }

    [PostgresFact]
    public async Task Submit_checks_the_sources_again_and_the_sources_are_part_of_the_fingerprint_while_a_document_without_sources_keeps_its_fingerprint()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var with = Ok(await Draft(CommercialTestType.Name, 1, 5m, sources: Src(order, 1, 2m)));
        var without1 = Ok(await Draft(CommercialTestType.Name, 1, 5m));
        var without2 = Ok(await Draft(CommercialTestType.Name, 1, 5m));
        var sWith = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, with.Id, with.Revision));
        var s1 = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, without1.Id, without1.Revision));
        var s2 = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, without2.Id, without2.Revision));
        Assert.Equal(s1.Fingerprint, s2.Fingerprint);
        Assert.NotEqual(s1.Fingerprint, sWith.Fingerprint);
        // the approval recomputes the fingerprint from the stored sources: it still matches
        Assert.Equal(CommercialStatus.Approved, Ok(await Approve(sWith)).Status);
        // a source cancelled between save and submit is refused at submit (advisory re-check) and the document stays a draft
        var order2 = await Approved(1, 0, (Item, Unit, 10m));
        var d = Ok(await Draft(CommercialTestType.Name, 1, 5m, sources: Src(order2, 1, 2m)));
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, order2.Id, order2.Revision, "gone"));
        var refused = await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision);
        Refused(refused, "lines[0].sources[0].documentId", "source_not_approved");
        Assert.Equal(CommercialStatus.Draft, (await Docs.GetAsync(Company.Id, d.Id))!.Status);
    }

    [PostgresFact]
    public async Task Approving_a_document_with_sources_turns_them_into_links_so_a_new_note_still_edits_in_place_but_other_sources_are_refused_D_075()
    {
        // S3h sub-slice 2 (D-304): the approval turns the stored sources into links; a linked document stays approved (D-075), so the material-edit path of a document WITH sources is closed
        // (before this slice the sources of an approved document were only stored). The change of sources of a DRAFT is covered by the replacement tests above.
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var d = Ok(await Draft(CommercialTestType.Name, 1, 5m, sources: Src(order, 1, 2m)));
        var approved = Ok(await Approve(Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision))));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.ToDocumentId} = '{approved.Id}'"));
        var noteOnly = Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, approved.Id, approved.Revision, Body(CommercialTestType.Name, 1, 5m, sources: Src(order, 1, 2m)) with { Note = "n" }));
        Assert.Equal(CommercialStatus.Approved, noteOnly.Status);   // the note is not material: in place, as before
        var changed = await Docs.UpdateAsync(Admin.Id, Company.Id, approved.Id, noteOnly.Revision, Body(CommercialTestType.Name, 1, 5m, sources: Src(order, 1, 3m)));
        Assert.Equal((ConfigStatus.Conflict, "document_has_links"), (changed.Status, changed.Code));
        var after = (await Docs.GetAsync(Company.Id, approved.Id))!;
        Assert.Equal((CommercialStatus.Approved, noteOnly.Revision, 2m), (after.Status, after.Revision, after.Lines[0].Sources![0].Quantity));
        Assert.Equal(1L, await SourceRows(approved.Id));
    }

    [PostgresFact]
    public async Task M3_a_source_of_another_branch_is_not_found_and_nothing_is_stored()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var branch2 = await NewBranchId("S3HB2");
        var r = await Docs.CreateAsync(Admin.Id, Company.Id, Body(Delivery, 2, 4m, sources: Src(order, 1, 1m)) with { BranchId = branch2 });
        Refused(r, "lines[0].sources[0].documentId", "source_not_found");   // another branch looks like not found: nothing is revealed
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
    }

    [PostgresFact]
    public async Task M1_a_material_edit_of_an_approved_document_that_a_draft_names_as_a_source_is_a_conflict_with_a_stable_code_and_changes_nothing()
    {
        await Setup();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var d = Ok(await Draft(Delivery, 2, 4m, sources: Src(order, 1, 2m)));
        var edit = await Docs.UpdateAsync(Admin.Id, Company.Id, order.Id, order.Revision, Body(CommercialTestType.Name, 1, 9m));
        Assert.Equal((ConfigStatus.Conflict, "document_referenced_by_sources"), (edit.Status, edit.Code));
        var after = (await Docs.GetAsync(Company.Id, order.Id))!;
        Assert.Equal((CommercialStatus.Approved, order.Revision, 10m), (after.Status, after.Revision, after.Lines[0].Quantity));
        Assert.Equal(1L, await SourceRows(d.Id));
        // a note-only edit is not material and stays allowed
        Assert.Equal(CommercialStatus.Approved, Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, order.Id, order.Revision, Body(CommercialTestType.Name, 1, 10m) with { Note = "n" })).Status);
        // once the draft drops its source the material edit goes through
        Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, d.Revision, Body(Delivery, 2, 4m)));
        var cur = (await Docs.GetAsync(Company.Id, order.Id))!;
        Assert.Equal(CommercialStatus.Draft, Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, order.Id, cur.Revision, Body(CommercialTestType.Name, 1, 9m))).Status);
    }
}
