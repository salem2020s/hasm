using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.15 slice S3 (docs/PHASE-3.15.md section 5, Block A): goods receipt, supplier invoice and purchase return SKELETONS in the TEST composition (all four purchase types, the plan's link pairs, role 0, no physical or accounting effect).
/// They run through the real commercial service and the real in-transaction link entry point of 3.13 S3h (a document's stored sources become links inside its approval). Nothing here moves stock or posts a journal entry. Disposable cluster only.
/// </summary>
public abstract class PurchaseSkeletonBase : PurchaseTestBase
{
    protected ICommercialDocumentTypeRegistry Skeleton = null!;
    protected DocumentLinkService PLinks = null!;
    protected Guid Approver;

    protected async Task PrepareSkeleton()
    {
        await PreparePurchase();
        Skeleton = new CommercialDocumentTypeRegistry([.. PurchaseDocumentTypes.All], PurchaseLinkPairs.All, null, [.. PurchaseDocumentTypes.All.Select(t => (t, PhysicalRole.None))]);
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        PDocs = new CommercialDocumentService(Resolver, tx, Clock, Skeleton, Pricing, Tax);
        Purchases = new PurchaseDocumentService(Resolver, tx, Clock, Skeleton, Pricing);
        PLinks = new DocumentLinkService(Resolver, tx, Clock, Skeleton);
        Approver = await NewApprover();
    }

    protected static LineSourceInput Src(Guid doc, int line, CommercialLinkKind kind, decimal qty) => new(doc, line, (int)kind, qty);

    /// <summary>A priced, submitted draft of <paramref name="type"/> with one line per quantity (each with the given sources), NOT yet approved.</summary>
    protected async Task<CommercialDocumentView> Submitted(string type, decimal[] quantities, Func<int, IReadOnlyList<LineSourceInput>?>? sources = null, Guid? party = null, string currency = "jod", Guid? warehouse = null)
    {
        var input = new CommercialDocumentInput(type, Branch, party ?? Supplier, currency, Day, 1, null, "sk-" + Guid.NewGuid().ToString("N")[..12],
            [.. quantities.Select((q, i) => new CommercialLineInput(Item, Unit, q, warehouse, sources?.Invoke(i)))]);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(type == PurchaseDocumentTypes.SupplierInvoice ? "INV-" + Guid.NewGuid().ToString("N")[..8] : null, null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices([.. quantities.Select((_, i) => (i + 1, 10m, 0m))])));
        return Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
    }

    protected async Task<CommercialDocumentView> Approved(string type, decimal[] quantities, Func<int, IReadOnlyList<LineSourceInput>?>? sources = null, Guid? party = null, string currency = "jod")
    {
        var s = await Submitted(type, quantities, sources, party, currency);
        return Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
    }

    protected async Task<(long Journal, long Stock)> Effects() => (await Rows(CompanySchema.JournalEntry.Table), await Rows(CompanySchema.StockDocument.Table));

    protected static void Invalid<T>(ConfigResult<T> r, string code)
    {
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Code == code);
    }
}

public class PurchaseSkeletonLifecycleTests : PurchaseSkeletonBase
{
    [PostgresFact]
    public async Task Order_receipt_invoice_and_return_chain_through_the_plan_pairs_with_no_stock_or_ledger_effect_and_exact_links()
    {
        await PrepareSkeleton();
        var effects = await Effects();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]);
        var gr = await Approved(PurchaseDocumentTypes.GoodsReceipt, [6m], _ => [Src(po.Id, 1, CommercialLinkKind.Fulfils, 6m)]);
        var si = await Approved(PurchaseDocumentTypes.SupplierInvoice, [4m], _ => [Src(gr.Id, 1, CommercialLinkKind.Invoices, 4m)]);
        var siFromPo = await Approved(PurchaseDocumentTypes.SupplierInvoice, [3m], _ => [Src(po.Id, 1, CommercialLinkKind.Invoices, 3m)]);
        var retFromReceipt = await Approved(PurchaseDocumentTypes.PurchaseReturn, [2m], _ => [Src(gr.Id, 1, CommercialLinkKind.Returns, 2m)]);
        var retFromInvoice = await Approved(PurchaseDocumentTypes.PurchaseReturn, [1m], _ => [Src(si.Id, 1, CommercialLinkKind.Returns, 1m)]);

        Assert.All(new[] { po, gr, si, siFromPo, retFromReceipt, retFromInvoice }, d => Assert.Equal(CommercialStatus.Approved, (PDocs.GetAsync(Company.Id, d.Id).Result!).Status));
        var links = await Sql<long>($"SELECT count(*) FROM {DL.Table}");
        Assert.Equal(5L, links);   // one per stored source, written inside the approval of the target
        Assert.Equal(6m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        Assert.Equal(7m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 2"));
        Assert.Equal(3m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 3"));
        Assert.Equal(effects, await Effects());   // no journal entry and no stock document during the whole chain
        Assert.Equal(0L, await Rows(CompanySchema.StockPosting.Table));
        Assert.Equal(0L, await Rows(CompanySchema.DocumentPhysicalEvent.Table));   // no physical event either
        // an approved document that has links can no longer be cancelled (D-075)
        var cancel = await PDocs.CancelAsync(Admin.Id, Company.Id, po.Id, (await PDocs.GetAsync(Company.Id, po.Id))!.Revision, "x");
        Assert.False(cancel.IsOk);
    }

    [PostgresFact]
    public async Task Only_the_plan_pairs_are_linkable_every_other_pair_and_kind_is_refused_at_the_draft_and_nothing_is_written()
    {
        await PrepareSkeleton();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [5m]);
        var gr = await Approved(PurchaseDocumentTypes.GoodsReceipt, [5m]);
        var si = await Approved(PurchaseDocumentTypes.SupplierInvoice, [5m]);
        var pr = await Approved(PurchaseDocumentTypes.PurchaseReturn, [5m]);
        var before = await Rows(DL.Table);
        // (source, target type, kind): not in the plan
        var refused = new (CommercialDocumentView Source, string Target, CommercialLinkKind Kind)[]
        {
            (po, PurchaseDocumentTypes.PurchaseOrder, CommercialLinkKind.Fulfils), (po, PurchaseDocumentTypes.GoodsReceipt, CommercialLinkKind.Invoices), (po, PurchaseDocumentTypes.GoodsReceipt, CommercialLinkKind.Returns),
            (po, PurchaseDocumentTypes.PurchaseReturn, CommercialLinkKind.Returns), (gr, PurchaseDocumentTypes.PurchaseOrder, CommercialLinkKind.Fulfils), (gr, PurchaseDocumentTypes.GoodsReceipt, CommercialLinkKind.Fulfils),
            (gr, PurchaseDocumentTypes.SupplierInvoice, CommercialLinkKind.Returns), (si, PurchaseDocumentTypes.GoodsReceipt, CommercialLinkKind.Fulfils), (si, PurchaseDocumentTypes.SupplierInvoice, CommercialLinkKind.Invoices),
            (si, PurchaseDocumentTypes.PurchaseReturn, CommercialLinkKind.Invoices), (pr, PurchaseDocumentTypes.GoodsReceipt, CommercialLinkKind.Fulfils), (pr, PurchaseDocumentTypes.PurchaseReturn, CommercialLinkKind.Returns),
        };
        var n = 0;
        foreach (var (source, target, kind) in refused)
        {
            var input = new CommercialDocumentInput(target, Branch, Supplier, "jod", Day, 1, null, "pair-key-" + (++n).ToString("000"), [new(Item, Unit, 1m, null, [Src(source.Id, 1, kind, 1m)])]);
            Invalid(await PDocs.CreateAsync(Admin.Id, Company.Id, input), "link_not_allowed");
        }
        Assert.Equal(before, await Rows(DL.Table));
        // and the five plan pairs are exactly what the registry allows
        foreach (var (from, to, kind) in PurchaseLinkPairs.All) Assert.True(Skeleton.IsLinkAllowed(from, to, kind));
        Assert.Equal(5, Skeleton.LinkPairs.Count);
    }

    [PostgresFact]
    public async Task A_receipt_for_another_supplier_or_currency_or_branch_item_is_refused_and_a_draft_source_is_refused()
    {
        await PrepareSkeleton();
        var other = await NewSupplierId("S2");
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [5m]);
        var draftPo = await Submitted(PurchaseDocumentTypes.PurchaseOrder, [5m]);
        CommercialDocumentInput Receipt(Guid party, string cur, Guid src, decimal q, Guid? unit = null) =>
            new(PurchaseDocumentTypes.GoodsReceipt, Branch, party, cur, Day, 1, null, "mm-" + Guid.NewGuid().ToString("N")[..10], [new(Item, unit ?? Unit, q, null, [Src(src, 1, CommercialLinkKind.Fulfils, q)])]);
        Invalid(await PDocs.CreateAsync(Admin.Id, Company.Id, Receipt(other, "jod", po.Id, 1m)), "source_party_mismatch");
        Invalid(await PDocs.CreateAsync(Admin.Id, Company.Id, Receipt(Supplier, "usd", po.Id, 1m)), "source_currency_mismatch");
        Invalid(await PDocs.CreateAsync(Admin.Id, Company.Id, Receipt(Supplier, "jod", draftPo.Id, 1m)), "source_not_approved");
        Invalid(await PDocs.CreateAsync(Admin.Id, Company.Id, Receipt(Supplier, "jod", po.Id, 6m)), "exceeds_line_quantity");
        var otherBranch = await NewBranchId("PB2");
        var wrongBranch = new CommercialDocumentInput(PurchaseDocumentTypes.GoodsReceipt, otherBranch, Supplier, "jod", Day, 1, null, "mm-branch", [new(Item, Unit, 1m, null, [Src(po.Id, 1, CommercialLinkKind.Fulfils, 1m)])]);
        Invalid(await PDocs.CreateAsync(Admin.Id, Company.Id, wrongBranch), "source_not_found");   // another branch answers like an unknown document
        Assert.Equal(0L, await Rows(DL.Table));
    }

    [PostgresFact]
    public async Task Fulfilment_has_tolerance_zero_the_exact_remainder_is_accepted_and_one_more_is_refused_at_approval()
    {
        await PrepareSkeleton();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]);
        await Approved(PurchaseDocumentTypes.GoodsReceipt, [6m], _ => [Src(po.Id, 1, CommercialLinkKind.Fulfils, 6m)]);
        // both drafts pass the advisory draft check (nothing is reserved, D-200); the second approval is the authority
        var rest = await Submitted(PurchaseDocumentTypes.GoodsReceipt, [4m], _ => [Src(po.Id, 1, CommercialLinkKind.Fulfils, 4m)]);
        var over = await Submitted(PurchaseDocumentTypes.GoodsReceipt, [1m], _ => [Src(po.Id, 1, CommercialLinkKind.Fulfils, 1m)]);
        Ok(await PDocs.ApproveAsync(Approver, Company.Id, rest.Id, rest.Revision));
        var refused = await PDocs.ApproveAsync(Approver, Company.Id, over.Id, over.Revision);
        Assert.False(refused.IsOk);
        Assert.Equal(CommercialStatus.Submitted, (await PDocs.GetAsync(Company.Id, over.Id))!.Status);   // the whole approval rolled back
        Assert.Equal(10m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        Assert.Equal(2L, await Rows(DL.Table));
    }

    [PostgresFact]
    public async Task Sixteen_concurrent_receipt_approvals_against_one_order_line_create_exactly_the_allowed_quantity()
    {
        await PrepareSkeleton();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]);
        var drafts = new List<CommercialDocumentView>();
        for (var i = 0; i < 16; i++) drafts.Add(await Submitted(PurchaseDocumentTypes.GoodsReceipt, [1m], _ => [Src(po.Id, 1, CommercialLinkKind.Fulfils, 1m)]));
        var results = await Task.WhenAll(drafts.Select(d => PDocs.ApproveAsync(Approver, Company.Id, d.Id, d.Revision)));
        Assert.Equal(10, results.Count(r => r.IsOk));
        Assert.Equal(6, results.Count(r => !r.IsOk));
        Assert.Equal(10m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        Assert.Equal(10L, await Rows(DL.Table));
        Assert.Equal(10L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.CommercialDocument.Table} WHERE {CompanySchema.CommercialDocument.DocType} = 'goods_receipt' AND {CompanySchema.CommercialDocument.Status} = 3"));
        Assert.Equal((0L, 0L), await Effects());
    }

    [PostgresFact]
    public async Task The_in_transaction_link_entry_point_is_idempotent_refuses_a_key_reused_for_other_content_and_rolls_back_with_the_caller()
    {
        await PrepareSkeleton();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m, 10m, 10m]);
        var gr = await Approved(PurchaseDocumentTypes.GoodsReceipt, [10m, 10m, 10m]);   // approved WITHOUT sources: the link is added by the entry point below
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var id = await tx.ExecuteAsync(Company.Id, w => PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 1, gr.Id, 1, CommercialLinkKind.Fulfils, 3m, "link-key-001"));
        Assert.Equal(1L, await Rows(DL.Table));
        // a replay returns the SAME link and writes nothing (a transaction needs an audit event, so a genuinely new second link rides along)
        var replayed = await tx.ExecuteAsync(Company.Id, async w =>
        {
            var again = await PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 1, gr.Id, 1, CommercialLinkKind.Fulfils, 3m, "link-key-001");
            await PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 2, gr.Id, 2, CommercialLinkKind.Fulfils, 1m, "link-key-004");
            return again;
        });
        Assert.Equal(id, replayed);
        Assert.Equal(2L, await Rows(DL.Table));
        await Assert.ThrowsAnyAsync<Exception>(() => tx.ExecuteAsync(Company.Id, w => PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 1, gr.Id, 1, CommercialLinkKind.Fulfils, 2m, "link-key-001")));
        // a link that is refused by the pair table (receipt to order) writes nothing
        await Assert.ThrowsAnyAsync<Exception>(() => tx.ExecuteAsync(Company.Id, w => PLinks.CreateInWorkAsync(w, Admin.Id, gr.Id, 1, po.Id, 1, CommercialLinkKind.Fulfils, 1m, "link-key-002")));
        // the caller's later failure rolls the link back with the rest of the transaction
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.ExecuteAsync<Guid>(Company.Id, async w =>
        {
            await PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 3, gr.Id, 3, CommercialLinkKind.Fulfils, 1m, "link-key-003");
            throw new InvalidOperationException("caller failed after the link");
        }));
        Assert.Equal(2L, await Rows(DL.Table));
        Assert.Equal((0L, 0L), await Effects());
    }
}
