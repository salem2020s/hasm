namespace Hasm.Infrastructure.Purchasing;

/// <summary>Result of building a snapshot: the immutable snapshot, or a stable refusal code of the first loader that refused.</summary>
public sealed record Master2PurchaseReturnSnapshotResult(Master2PurchaseReturnFactsSnapshot? Snapshot, string? RefusalCode)
{
    public bool Refused => RefusalCode is not null;
}

/// <summary>
/// M2-PUR-09: an IMMUTABLE snapshot of the facts of ONE return request, built asynchronously from the three loaders (original, lineage, period) and implementing the SYNCHRONOUS <see cref="IPurchaseReturnFactsSource"/> (the port is not edited; nothing here blocks on a task).
/// It answers only the prefetched key: <see cref="ReadOriginal"/> returns the original for exactly that (document, line) and null otherwise; <see cref="IsPeriodOpen"/> is true only for the prefetched date and its fact; any other date reads NOT open (fail closed).
/// <see cref="ReadEngineIssueCost"/> is ALWAYS null: no read-only engine issue-cost capability exists (M2-PUR-05 stays BLOCKED), so <see cref="MasterPurchaseReturnApplication"/> refuses <c>cost_unprovable</c>. Any loader refusal refuses the whole snapshot. No cache beyond the object. INERT.
/// </summary>
public sealed class Master2PurchaseReturnFactsSnapshot : IPurchaseReturnFactsSource
{
    private readonly PurchaseReturnOriginal? _original;
    private readonly Guid _documentId;
    private readonly int _lineNo;
    private readonly DateOnly _returnDate;
    private readonly bool _periodOpen;

    private Master2PurchaseReturnFactsSnapshot(PurchaseReturnOriginal? original, Guid documentId, int lineNo, DateOnly returnDate, bool periodOpen)
    { _original = original; _documentId = documentId; _lineNo = lineNo; _returnDate = returnDate; _periodOpen = periodOpen; }

    public const string RequestInvalid = "return_snapshot_request_invalid";

    public static async Task<Master2PurchaseReturnSnapshotResult> BuildAsync(Guid companyId, Guid documentId, int lineNo, DateOnly returnDate,
        Master2PurchaseReturnOriginalLoader original, Master2PurchaseReturnLineageLoader lineage, Master2PurchaseReturnPeriodReader period, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(lineage); ArgumentNullException.ThrowIfNull(period);
        if (companyId == Guid.Empty || documentId == Guid.Empty || lineNo < 1 || returnDate == default) return new(null, RequestInvalid);

        var o = await original.LoadAsync(companyId, documentId, lineNo, ct);
        if (o.Refused) return new(null, o.RefusalCode);
        var p = await period.ReadAsync(companyId, returnDate, ct);
        if (!p.Readable) return new(null, p.RefusalCode);
        if (o.Original is null) return new(new(null, documentId, lineNo, returnDate, p.IsOpen), null);   // unknown to the company: the application refuses original_required

        var l = await lineage.LoadAsync(companyId, documentId, lineNo, ct);
        if (l.Refused) return new(null, l.RefusalCode);
        var b = o.Original; var f = l.Figures!;
        var full = new PurchaseReturnOriginal(b.DocumentId, b.LineNo, b.SupplierId, b.CurrencyCode, b.ExchangeRate, b.Quantity, b.RetainedValuation, b.ExpectedTax, b.TaxId, b.CostEntryReadable, b.CostEntryReversed,
            b.QuantityInvoiced, b.AmountInvoiced, b.TaxInvoiced, f.ReturnedUninvoicedQuantity, f.ReturnedUninvoicedAmount, f.ReturnedUninvoicedTaxShare, f.ReturnedInvoicedQuantity, f.ReturnedInvoicedAmount, f.ReturnedInvoicedTax, b.InventoryAccountId);
        return new(new(full, documentId, lineNo, returnDate, p.IsOpen), null);
    }

    public PurchaseReturnOriginal? ReadOriginal(Guid documentId, int lineNo) => documentId == _documentId && lineNo == _lineNo ? _original : null;

    public decimal? ReadEngineIssueCost(Guid documentId, int lineNo, decimal quantity) => null;

    public bool IsPeriodOpen(DateOnly returnDate) => returnDate == _returnDate && _periodOpen;
}
