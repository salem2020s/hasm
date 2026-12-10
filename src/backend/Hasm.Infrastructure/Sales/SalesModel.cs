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
