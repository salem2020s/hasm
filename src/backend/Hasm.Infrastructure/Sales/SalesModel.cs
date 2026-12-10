using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Sales;

// Phase 3.16 slice S1 (docs/PHASE-3.16.md sections 4 and 5; Q-S1..Q-S10 answered A by D-530): the SALES-SPECIFIC data of a sales commercial document (a reference text, the customer's own document reference and the sales
// representative reference). It is INERT and FAIL-CLOSED: no sales document type is registered by this slice, nobody can obtain the permission codes (no preset), and nothing here posts a journal entry, moves stock, creates
// a receivable, a cash or a commission effect, reads a cost, or accepts a price, discount, tax, total or cost from the client (the sale quote path of the commercial document stays the only price source). The sealed customer
// payment mode and term days (P-TERMS) and the credit-limit seam are separate slices and are NOT part of this one.

/// <summary>Business audit events of the sales foundation (company stream, block 2500-2599 proposed for Phase 3.16 in docs/PHASE-3.16.md section 5; not yet recorded in the register). Persisted codes: never renumber.</summary>
public static class SalesAuditEvents
{
    /// <summary>The sales header of a draft document was created or changed (the detail names the document and the revision and whether a representative is set, never the texts).</summary>
    public const short HeaderSaved = 2500;
}

/// <summary>The sales document types (plan section 5). A type is a sales type here only by this list (PostgreSQL repeats it); whether it is REGISTERED is the commercial registry's business.</summary>
public static class SalesDocumentTypes
{
    public const string Quotation = "quotation";
    public const string SalesOrder = "sales_order";
    public const string DeliveryNote = "delivery_note";
    public const string SalesInvoice = "sales_invoice";
    public const string SalesReturn = "sales_return";
    public static IReadOnlyList<string> All { get; } = [Quotation, SalesOrder, DeliveryNote, SalesInvoice, SalesReturn];
    public static bool IsSalesType(string? docType) => docType is not null && All.Contains(docType, StringComparer.Ordinal);
}

/// <summary>Body of the sales header. All three values are optional (a draft); null or blank clears one. A representative is an ACTIVE sales representative of the company. Nothing here is a total, a price, a cost or a commission.</summary>
public sealed record SalesHeaderInput(string? Reference, string? CustomerReference, Guid? RepresentativeId);

public sealed record SalesHeaderView(string? Reference, string? CustomerReference, Guid? RepresentativeId, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, Guid UpdatedBy, DateTimeOffset UpdatedAtUtc);

/// <summary>The sales details of a document: its identity (type, branch, customer, currency, status) and the header when one exists.</summary>
public sealed record SalesDetailsView(Guid DocumentId, string DocType, Guid BranchId, Guid PartyId, string Currency, CommercialStatus Status, SalesHeaderView? Header);

/// <summary>What authorization needs to know before anything else about a sales document: where it belongs. Null from the service when the document does not exist or is not of a sales type.</summary>
public sealed record SalesDocumentRef(Guid DocumentId, string DocType, Guid BranchId, CommercialStatus Status);

/// <summary>
/// The sales composition DEFINITIONS (Phase 3.16 slices S2 and S3). <b>Definition only, INERT:</b> production registers NO sales type (the production registry is <c>purchase_order</c> alone; registering the role-0 pair is the
/// activation step, which needs a sales gate in the generic commercial services first, see docs/PHASE-3.16.md section 5a). The role-0 pair has no stock, ledger or reservation effect (D-200). The skeleton pairs of S3 are used by the TEST
/// composition only; each document of a pair is a draft, submit, cancel and approval document with no stock and no journal effect (no physical or accounting effect is registered for any of them).
/// </summary>
public static class SalesComposition
{
    /// <summary>The types that carry no physical role (D-200: orders and quotations have no physical or ledger effect, no automatic reservation).</summary>
    public static IReadOnlyList<(string DocType, PhysicalRole Role)> Role0Roles { get; } =
        [(SalesDocumentTypes.Quotation, PhysicalRole.None), (SalesDocumentTypes.SalesOrder, PhysicalRole.None)];

    /// <summary>The roles of the S3 skeleton types in the TEST composition: every sales type is declared role 0 until its Block B effect slice (B2 to B4) gives it an executing role together with its physical effect; a role other than 0 without an effect is refused by the composition guard.</summary>
    public static IReadOnlyList<(string DocType, PhysicalRole Role)> SkeletonRoles { get; } = [.. SalesDocumentTypes.All.Select(t => (t, PhysicalRole.None))];

    /// <summary>
    /// The link pairs of the sales documents (S3; the source is the EARLIER document): an order is fulfilled by a delivery note and invoiced by a sales invoice; a delivery note is invoiced by a sales invoice; a delivery note or a
    /// sales invoice is returned by a sales return. A quotation has NO link pair (Q-S1 answered A: conversion creates a new order carrying the quotation number as reference text only; the link kinds are Fulfils, Invoices, Returns, Amends).
    /// </summary>
    public static IReadOnlyList<(string From, string To, CommercialLinkKind Kind)> LinkPairs { get; } =
    [
        (SalesDocumentTypes.SalesOrder, SalesDocumentTypes.DeliveryNote, CommercialLinkKind.Fulfils),
        (SalesDocumentTypes.SalesOrder, SalesDocumentTypes.SalesInvoice, CommercialLinkKind.Invoices),
        (SalesDocumentTypes.DeliveryNote, SalesDocumentTypes.SalesInvoice, CommercialLinkKind.Invoices),
        (SalesDocumentTypes.DeliveryNote, SalesDocumentTypes.SalesReturn, CommercialLinkKind.Returns),
        (SalesDocumentTypes.SalesInvoice, SalesDocumentTypes.SalesReturn, CommercialLinkKind.Returns),
    ];
}

/// <summary>The extra permission a sales document needs when it is reached through the generic commercial services (Phase 3.16 S2b, the parallel of PurchaseGate): reading needs the sales view, every other action the privileged sales update. No preset holds either, so a sales document is unreachable through the generic paths until the codes are granted.</summary>
public static class SalesGate
{
    public static string RequiredCode(string commercialCode) =>
        commercialCode == Access.PermissionCatalog.Codes.CommercialView ? Access.PermissionCatalog.Codes.SalesView : Access.PermissionCatalog.Codes.SalesUpdate;
}
