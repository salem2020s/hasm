using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Purchasing;

// Phase 3.15 slice S1 (docs/PHASE-3.15.md section 4 and slice S1; team decision D-280): the PURCHASE-SPECIFIC data of a purchase commercial document (the supplier's document number, date and reference; the ENTERED price of
// each line and its sealed snapshot). It is INERT and FAIL-CLOSED: no purchase document type is registered in production, nobody can obtain the permission codes (no preset), and nothing here posts a journal entry, moves stock,
// creates a GRNI, a payable or a cash effect, or reads or writes a cost. The per-type quote strategy of the commercial service is NOT part of this slice (a purchase price source does not exist; none is invented).

/// <summary>Business audit events of the purchase foundation (company stream, block 2200-2299 allocated to Phase 3.15 by D-280). Persisted codes: never renumber.</summary>
public static class PurchaseAuditEvents
{
    /// <summary>The purchase header of a draft document was created or changed (the detail names the document, the revision and whether the supplier document number is set, never the texts).</summary>
    public const short HeaderSaved = 2200;
    /// <summary>The entered prices of a draft document were sealed (the detail names the document, the revision, the line count and the line total; identifiers and totals only).</summary>
    public const short PricesSet = 2201;
}

/// <summary>The purchase document types (plan section 5). A type is a purchase type here only by this list (PostgreSQL repeats it); whether it is REGISTERED is the commercial registry's business and production registers none.</summary>
public static class PurchaseDocumentTypes
{
    public const string PurchaseOrder = "purchase_order";
    public const string GoodsReceipt = "goods_receipt";
    public const string SupplierInvoice = "supplier_invoice";
    public const string PurchaseReturn = "purchase_return";
    public static IReadOnlyList<string> All { get; } = [PurchaseOrder, GoodsReceipt, SupplierInvoice, PurchaseReturn];
    public static bool IsPurchaseType(string? docType) => docType is not null && All.Contains(docType, StringComparer.Ordinal);
}

/// <summary>
/// The link pairs of the purchase documents (Phase 3.15 slice S3, docs/PHASE-3.15.md section 5; the source is the EARLIER document): a purchase order is fulfilled by a goods receipt and invoiced by a supplier invoice; a goods receipt
/// is invoiced by a supplier invoice; a goods receipt or a supplier invoice is returned by a purchase return. <b>Definition only, INERT:</b> production registers none of these pairs (it registers only <c>purchase_order</c>, no pair, no
/// effect); the pairs are used by the TEST composition until the activation conditions of the plan (section 6) hold. Nothing here has a stock, journal, GRNI, payable or cash effect.
/// </summary>
public static class PurchaseLinkPairs
{
    public static IReadOnlyList<(string From, string To, CommercialLinkKind Kind)> All { get; } =
    [
        (PurchaseDocumentTypes.PurchaseOrder, PurchaseDocumentTypes.GoodsReceipt, CommercialLinkKind.Fulfils),
        (PurchaseDocumentTypes.PurchaseOrder, PurchaseDocumentTypes.SupplierInvoice, CommercialLinkKind.Invoices),
        (PurchaseDocumentTypes.GoodsReceipt, PurchaseDocumentTypes.SupplierInvoice, CommercialLinkKind.Invoices),
        (PurchaseDocumentTypes.GoodsReceipt, PurchaseDocumentTypes.PurchaseReturn, CommercialLinkKind.Returns),
        (PurchaseDocumentTypes.SupplierInvoice, PurchaseDocumentTypes.PurchaseReturn, CommercialLinkKind.Returns),
    ];
}

/// <summary>
/// Body of the purchase header. All three values are optional (a draft); null or blank clears one. The supplier document number is the supplier's OWN number (1-64 characters); for a supplier invoice it is unique per
/// supplier among the non-cancelled invoices (Q-P6). The date is the supplier's own document date. Nothing here is a total, a price or a cost.
/// </summary>
public sealed record PurchaseHeaderInput(string? SupplierDocumentNumber, DateOnly? SupplierDocumentDate, string? Reference);

/// <summary>One line of the price set: the line number of the document, the ENTERED unit price in the document currency, the discount percent (default 0), the expected date (purchase orders only) and the mandatory evidence reference (1-200 characters).</summary>
public sealed record PurchaseLinePriceInput(int? LineNo, decimal? UnitPrice, decimal? DiscountPercent, DateOnly? ExpectedDate, string? EvidenceReference);

/// <summary>The price set of a draft: it names EVERY line of the document exactly once. There is no field for a net, a total, a tax or a cost: the server computes and seals them.</summary>
public sealed record PurchasePricesInput(IReadOnlyList<PurchaseLinePriceInput>? Lines);

public sealed record PurchaseHeaderView(string? SupplierDocumentNumber, DateOnly? SupplierDocumentDate, string? Reference, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, Guid UpdatedBy, DateTimeOffset UpdatedAtUtc);

/// <summary>
/// A priced line as sealed. <c>Verified</c> is true only when the stored snapshot's hash matches its content AND recomputing the net and the line net from the stored values reproduces the stored columns exactly;
/// <c>Stale</c> is true when the document line no longer has the item, unit and quantity that were priced (the draft's lines were replaced after pricing): a stale price is never evidence.
/// </summary>
public sealed record PurchaseLineView(int LineNo, Guid ItemId, Guid UnitId, decimal Quantity, string Currency, decimal UnitPrice, decimal DiscountPercent, DateOnly? ExpectedDate, decimal NetUnitPrice, decimal LineNet,
    short PriceSource, string EvidenceReference, string SnapshotVersion, string SnapshotHash, Guid SealedBy, DateTimeOffset SealedAtUtc, bool Verified, bool Stale);

/// <summary>The purchase details of a document: its identity (type, branch, supplier, currency, status), the header when one exists and the sealed prices.</summary>
public sealed record PurchaseDetailsView(Guid DocumentId, string DocType, Guid BranchId, Guid PartyId, string Currency, CommercialStatus Status, PurchaseHeaderView? Header, IReadOnlyList<PurchaseLineView> Lines);

/// <summary>What authorization needs to know before anything else about a purchase document: where it belongs. Null from the service when the document does not exist or is not of a purchase type.</summary>
public sealed record PurchaseDocumentRef(Guid DocumentId, string DocType, Guid BranchId, CommercialStatus Status);

/// <summary>The extra permission a purchase document needs when it is reached through the generic commercial services (Phase 3.15 S2): reading needs the purchasing view, every other action the privileged purchasing update.</summary>
public static class PurchaseGate
{
    public static string RequiredCode(string commercialCode) =>
        commercialCode == Access.PermissionCatalog.Codes.CommercialView ? Access.PermissionCatalog.Codes.PurchasingView : Access.PermissionCatalog.Codes.PurchasingUpdate;
}
