using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Taxes;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.16 slices S2 and S3 (docs/PHASE-3.16.md section 5; Q-S1..Q-S10 answered A by D-530): the role-0 pair (quotation, sales order) and the delivery note, sales invoice and sales return SKELETONS in the TEST composition with the plan link
/// pairs and declared roles. Every type is a draft, submit, cancel and approval document with NO stock, journal, receivable or reservation effect; prices come from the existing sale quote path (the client sends none). Production registers no
/// sales type. Disposable cluster only.
/// </summary>
public abstract class SalesSkeletonBase : SalesTestBase
{
    protected static readonly DateOnly Jan = new(2026, 1, 1);
    protected ICommercialDocumentTypeRegistry Skeleton = null!;
    protected DocumentLinkService SLinks = null!;
    protected Guid Approver;

    protected async Task PrepareSkeleton()
    {
        await PrepareSales();
        Skeleton = new CommercialDocumentTypeRegistry([.. SalesDocumentTypes.All], SalesComposition.LinkPairs, null, SalesComposition.SkeletonRoles);
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        SDocs = new CommercialDocumentService(Resolver, tx, Clock, Skeleton, Pricing, Tax);
        Sales = new SalesDocumentService(Resolver, tx, Clock, Skeleton);
        SLinks = new DocumentLinkService(Resolver, tx, Clock, Skeleton);
        // the sale operation needs an explicit rule per type (D-520): a 16 % VAT rule for each sales type
        var vat = Ok(await Tax.CreateTaxAsync(Admin.Id, Company.Id, new TaxInput("SVAT", "ضريبة", "VAT")));
        Ok(await Tax.AddRateAsync(Admin.Id, Company.Id, vat.Id, new TaxRateInput(Jan, TaxTreatment.Standard, 16m)));
        foreach (var t in SalesDocumentTypes.All) Ok(await Tax.CreateRuleAsync(Admin.Id, Company.Id, new TaxRuleInput(t, CommercialDefaults.TaxOperation, null, null, vat.Id, 10, [], Jan, null)));
        Approver = await NewApprover();
    }

    protected static LineSourceInput Src(Guid doc, int line, CommercialLinkKind kind, decimal qty) => new(doc, line, (int)kind, qty);

    /// <summary>A submitted draft of <paramref name="type"/> with one line per quantity (each with the given sources), NOT yet approved. The price is quoted by the server from the customer price list (10 JOD).</summary>
    protected async Task<CommercialDocumentView> Submitted(string type, decimal[] quantities, Func<int, IReadOnlyList<LineSourceInput>?>? sources = null, Guid? party = null, string currency = "jod", Guid? branch = null)
    {
        var input = new CommercialDocumentInput(type, branch ?? Branch, party ?? Customer, currency, Day, 1, null, "sk-" + Guid.NewGuid().ToString("N")[..12],
            [.. quantities.Select((q, i) => new CommercialLineInput(Item, Unit, q, null, sources?.Invoke(i)))]);
        var doc = Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, input));
        return Ok(await SDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
    }

    protected async Task<CommercialDocumentView> Approved(string type, decimal[] quantities, Func<int, IReadOnlyList<LineSourceInput>?>? sources = null, Guid? party = null, string currency = "jod")
    {
        var s = await Submitted(type, quantities, sources, party, currency);
        return Ok(await SDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
    }

    protected async Task<(long Journal, long Stock, long Posting, long Event)> Effects() =>
        (await Rows(CompanySchema.JournalEntry.Table), await Rows(CompanySchema.StockDocument.Table), await Rows(CompanySchema.StockPosting.Table), await Rows(CompanySchema.DocumentPhysicalEvent.Table));

    protected static void Invalid<T>(ConfigResult<T> r, string code)
    {
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Code == code);
    }
}

public class SalesSkeletonLifecycleTests : SalesSkeletonBase
{
    [PostgresFact]
    public async Task S2_a_quotation_and_a_sales_order_are_priced_by_the_sale_path_approved_numbered_with_their_default_prefix_and_have_no_stock_ledger_or_reservation_effect()
    {
        await PrepareSkeleton();
        var effects = await Effects();
        var quotation = await Submitted(SalesDocumentTypes.Quotation, [2m, 3m]);
        Assert.Equal([20m, 30m], quotation.Lines.Select(l => l.LineNet!.Value));   // server-quoted 10 JOD per unit; the input carried no price
        Assert.Equal((50m, 8m, 58m), (quotation.TotalNet!.Value, quotation.TotalTax!.Value, quotation.TotalGross!.Value));
        var q = Ok(await SDocs.ApproveAsync(Approver, Company.Id, quotation.Id, quotation.Revision));
        var order = Ok(await SDocs.ApproveAsync(Approver, Company.Id, (await Submitted(SalesDocumentTypes.SalesOrder, [5m])).Id, 2));
        Assert.StartsWith("QT-", q.OfficialNumber!);
        Assert.StartsWith("SO-", order.OfficialNumber!);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {NI.Table}"));
        Assert.Equal(effects, await Effects());   // D-200: no journal entry, no stock document or posting, no physical event; no reservation exists in the model (D-257)
        // an approved document can still be cancelled while it has no link (no effect to undo)
        Ok(await SDocs.CancelAsync(Admin.Id, Company.Id, order.Id, (await SDocs.GetAsync(Company.Id, order.Id))!.Revision, "x"));
        Assert.Equal(effects, await Effects());
    }

    [PostgresFact]
    public async Task S2_a_quotation_has_no_link_pair_and_the_short_close_of_a_sales_order_is_refused_because_no_type_is_closable()
    {
        await PrepareSkeleton();
        var quotation = await Approved(SalesDocumentTypes.Quotation, [5m]);
        Assert.Empty(Skeleton.ShortCloseTypes);
        Assert.All(SalesDocumentTypes.All, t => Assert.False(Skeleton.IsShortCloseAllowed(t)));
        // a sales order cannot be built from a quotation (Q-S1 A: conversion is a new order with the quotation number as reference text only)
        var input = new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "conv-key-001", [new(Item, Unit, 1m, null, [Src(quotation.Id, 1, CommercialLinkKind.Fulfils, 1m)])]);
        Invalid(await SDocs.CreateAsync(Admin.Id, Company.Id, input), "link_not_allowed");
        Assert.Equal(0L, await Rows(DL.Table));
        // the reference text carries the quotation number, nothing else links them
        var draft = Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "conv-key-002", [new(Item, Unit, 5m, null)])));
        var header = Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, draft.Id, 0, new SalesHeaderInput(quotation.OfficialNumber, null, null)));
        Assert.Equal(quotation.OfficialNumber, header.Header!.Reference);
        Assert.Equal(0L, await Rows(DL.Table));
    }

    [PostgresFact]
    public async Task S3_order_delivery_invoice_and_return_chain_through_the_plan_pairs_with_no_stock_or_ledger_effect_and_exact_links()
    {
        await PrepareSkeleton();
        var effects = await Effects();
        var so = await Approved(SalesDocumentTypes.SalesOrder, [10m]);
        var dn = await Approved(SalesDocumentTypes.DeliveryNote, [6m], _ => [Src(so.Id, 1, CommercialLinkKind.Fulfils, 6m)]);
        var inv = await Approved(SalesDocumentTypes.SalesInvoice, [4m], _ => [Src(dn.Id, 1, CommercialLinkKind.Invoices, 4m)]);
        var invFromSo = await Approved(SalesDocumentTypes.SalesInvoice, [3m], _ => [Src(so.Id, 1, CommercialLinkKind.Invoices, 3m)]);
        var retFromDelivery = await Approved(SalesDocumentTypes.SalesReturn, [2m], _ => [Src(dn.Id, 1, CommercialLinkKind.Returns, 2m)]);
        var retFromInvoice = await Approved(SalesDocumentTypes.SalesReturn, [1m], _ => [Src(inv.Id, 1, CommercialLinkKind.Returns, 1m)]);
        Assert.All(new[] { so, dn, inv, invFromSo, retFromDelivery, retFromInvoice }, d => Assert.Equal(CommercialStatus.Approved, SDocs.GetAsync(Company.Id, d.Id).Result!.Status));
        Assert.Equal(5L, await Sql<long>($"SELECT count(*) FROM {DL.Table}"));
        Assert.Equal(6m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        Assert.Equal(7m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 2"));
        Assert.Equal(3m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 3"));
        Assert.Equal(effects, await Effects());   // delivery plus invoice create no stock, no journal, no revenue and no receivable in the skeleton (Block B owns the effects)
        // an approved document that has links can no longer be cancelled (D-075)
        Assert.False((await SDocs.CancelAsync(Admin.Id, Company.Id, so.Id, (await SDocs.GetAsync(Company.Id, so.Id))!.Revision, "x")).IsOk);
    }

    [PostgresFact]
    public async Task S3_only_the_plan_pairs_are_linkable_every_other_pair_and_kind_is_refused_at_the_draft_and_nothing_is_written()
    {
        await PrepareSkeleton();
        var qt = await Approved(SalesDocumentTypes.Quotation, [5m]);
        var so = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var dn = await Approved(SalesDocumentTypes.DeliveryNote, [5m]);
        var inv = await Approved(SalesDocumentTypes.SalesInvoice, [5m]);
        var ret = await Approved(SalesDocumentTypes.SalesReturn, [5m]);
        var before = await Rows(DL.Table);
        var refused = new (CommercialDocumentView Source, string Target, CommercialLinkKind Kind)[]
        {
            (qt, SalesDocumentTypes.SalesOrder, CommercialLinkKind.Fulfils), (qt, SalesDocumentTypes.SalesInvoice, CommercialLinkKind.Invoices),
            (so, SalesDocumentTypes.SalesOrder, CommercialLinkKind.Fulfils), (so, SalesDocumentTypes.DeliveryNote, CommercialLinkKind.Invoices), (so, SalesDocumentTypes.DeliveryNote, CommercialLinkKind.Returns),
            (so, SalesDocumentTypes.SalesReturn, CommercialLinkKind.Returns), (dn, SalesDocumentTypes.SalesOrder, CommercialLinkKind.Fulfils), (dn, SalesDocumentTypes.DeliveryNote, CommercialLinkKind.Fulfils),
            (dn, SalesDocumentTypes.SalesInvoice, CommercialLinkKind.Returns), (inv, SalesDocumentTypes.DeliveryNote, CommercialLinkKind.Fulfils), (inv, SalesDocumentTypes.SalesInvoice, CommercialLinkKind.Invoices),
            (inv, SalesDocumentTypes.SalesReturn, CommercialLinkKind.Invoices), (ret, SalesDocumentTypes.DeliveryNote, CommercialLinkKind.Fulfils), (ret, SalesDocumentTypes.SalesReturn, CommercialLinkKind.Returns),
        };
        var n = 0;
        foreach (var (source, target, kind) in refused)
        {
            var input = new CommercialDocumentInput(target, Branch, Customer, "jod", Day, 1, null, "pair-key-" + (++n).ToString("000"), [new(Item, Unit, 1m, null, [Src(source.Id, 1, kind, 1m)])]);
            Invalid(await SDocs.CreateAsync(Admin.Id, Company.Id, input), "link_not_allowed");
        }
        Assert.Equal(before, await Rows(DL.Table));
        foreach (var (from, to, kind) in SalesComposition.LinkPairs) Assert.True(Skeleton.IsLinkAllowed(from, to, kind));
        Assert.Equal(5, Skeleton.LinkPairs.Count);
    }

    [PostgresFact]
    public async Task S3_a_delivery_for_another_customer_currency_or_branch_and_a_draft_source_are_refused()
    {
        await PrepareSkeleton();
        var other = await NewCustomerId("SC2");
        var so = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var draftSo = await Submitted(SalesDocumentTypes.SalesOrder, [5m]);
        CommercialDocumentInput Delivery(Guid party, string cur, Guid src, decimal q) =>
            new(SalesDocumentTypes.DeliveryNote, Branch, party, cur, Day, 1, null, "mm-" + Guid.NewGuid().ToString("N")[..10], [new(Item, Unit, q, null, [Src(src, 1, CommercialLinkKind.Fulfils, q)])]);
        Invalid(await SDocs.CreateAsync(Admin.Id, Company.Id, Delivery(other, "jod", so.Id, 1m)), "source_party_mismatch");
        Invalid(await SDocs.CreateAsync(Admin.Id, Company.Id, Delivery(Customer, "usd", so.Id, 1m)), "source_currency_mismatch");
        Invalid(await SDocs.CreateAsync(Admin.Id, Company.Id, Delivery(Customer, "jod", draftSo.Id, 1m)), "source_not_approved");
        Invalid(await SDocs.CreateAsync(Admin.Id, Company.Id, Delivery(Customer, "jod", so.Id, 6m)), "exceeds_line_quantity");
        var otherBranch = await NewBranchId("SB2");
        var wrongBranch = new CommercialDocumentInput(SalesDocumentTypes.DeliveryNote, otherBranch, Customer, "jod", Day, 1, null, "mm-branch", [new(Item, Unit, 1m, null, [Src(so.Id, 1, CommercialLinkKind.Fulfils, 1m)])]);
        Invalid(await SDocs.CreateAsync(Admin.Id, Company.Id, wrongBranch), "source_not_found");   // another branch answers like an unknown document
        Assert.Equal(0L, await Rows(DL.Table));
    }

    [PostgresFact]
    public async Task S3_fulfilment_has_tolerance_zero_and_sixteen_concurrent_delivery_approvals_create_exactly_the_allowed_quantity()
    {
        await PrepareSkeleton();
        var so = await Approved(SalesDocumentTypes.SalesOrder, [10m]);
        await Approved(SalesDocumentTypes.DeliveryNote, [6m], _ => [Src(so.Id, 1, CommercialLinkKind.Fulfils, 6m)]);
        var rest = await Submitted(SalesDocumentTypes.DeliveryNote, [4m], _ => [Src(so.Id, 1, CommercialLinkKind.Fulfils, 4m)]);
        var over = await Submitted(SalesDocumentTypes.DeliveryNote, [1m], _ => [Src(so.Id, 1, CommercialLinkKind.Fulfils, 1m)]);
        Ok(await SDocs.ApproveAsync(Approver, Company.Id, rest.Id, rest.Revision));
        Assert.False((await SDocs.ApproveAsync(Approver, Company.Id, over.Id, over.Revision)).IsOk);
        Assert.Equal(CommercialStatus.Submitted, (await SDocs.GetAsync(Company.Id, over.Id))!.Status);   // the whole approval rolled back
        Assert.Equal(10m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        // sixteen concurrent approvals against a second order line
        var so2 = await Approved(SalesDocumentTypes.SalesOrder, [10m]);
        var drafts = new List<CommercialDocumentView>();
        for (var i = 0; i < 16; i++) drafts.Add(await Submitted(SalesDocumentTypes.DeliveryNote, [1m], _ => [Src(so2.Id, 1, CommercialLinkKind.Fulfils, 1m)]));
        var results = await Task.WhenAll(drafts.Select(d => SDocs.ApproveAsync(Approver, Company.Id, d.Id, d.Revision)));
        Assert.Equal(10, results.Count(r => r.IsOk));
        Assert.Equal(6, results.Count(r => !r.IsOk));
        Assert.Equal(20m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        Assert.Equal((0L, 0L, 0L, 0L), await Effects());
    }

    [PostgresFact]
    public async Task S3_a_foreign_currency_order_is_refused_without_a_price_in_that_currency_and_no_settlement_or_difference_record_exists()
    {
        await PrepareSkeleton();
        // the customer price list is in JOD only: a USD document has no price (the sale path never converts a price silently); nothing is written
        var input = new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "usd", Day, 1, null, "usd-key-001", [new(Item, Unit, 1m, null)]);
        var created = Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, input));
        var submitted = await SDocs.SubmitAsync(Admin.Id, Company.Id, created.Id, created.Revision);
        Assert.False(submitted.IsOk);   // refused: no price for the document currency
        Assert.Equal(CommercialStatus.Draft, (await SDocs.GetAsync(Company.Id, created.Id))!.Status);
        Assert.Equal((0L, 0L, 0L, 0L), await Effects());
    }
}
