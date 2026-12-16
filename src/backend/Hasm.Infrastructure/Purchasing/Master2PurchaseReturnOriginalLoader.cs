namespace Hasm.Infrastructure.Purchasing;

/// <summary>The recorded facts of one direct-invoice line (read through the existing purchase document service by the composition). A direct invoice has the receipt and the invoice together: its invoiced quantity is the line quantity.</summary>
public sealed record DirectInvoiceLineFacts(Guid DocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, decimal Quantity, decimal BaseNet, decimal BaseTax, Guid? TaxId);

/// <summary>The cost-entry facts of the original: whether its cost entry can be read and is not reversed, and its inventory account. There is NO read-only capability for these on the base (NEEDS N-23): without a source the loader reports "not readable".</summary>
public sealed record ReturnCostEntryFacts(bool Readable, bool Reversed, Guid InventoryAccountId);

/// <summary>ONE read session of one company (one connection and transaction owned by the composition; this file touches no database API).</summary>
public interface IPurchaseReturnOriginalSession : IAsyncDisposable
{
    /// <summary>The allow-listed register reader over the session connection (<c>SqlSupplierInvoiceClearingReader</c>); an unknown or other-company line is simply absent.</summary>
    IClearingFactsReader ClearingReader { get; }
    Task<DirectInvoiceLineFacts?> ReadDirectInvoiceLineAsync(Guid documentId, int lineNo, CancellationToken ct);
}

public interface IPurchaseReturnOriginalSessionFactory
{
    Task<IPurchaseReturnOriginalSession> BeginAsync(Guid companyId, CancellationToken ct);
}

/// <summary>Authoritative expected tax of a RECEIPT line (the E-2 source of the receipt line); null when it cannot be answered. The 0 of the register reader is a placeholder, never this answer.</summary>
public interface IReturnReceiptExpectedTax
{
    Task<decimal?> ResolveAsync(Guid companyId, Guid receiptDocumentId, int lineNo, CancellationToken ct);
}

public interface IPurchaseReturnCostEntryFacts
{
    Task<ReturnCostEntryFacts?> ReadAsync(Guid companyId, Guid documentId, int lineNo, CancellationToken ct);
}

public enum ReturnOriginalSourceKind { Receipt = 1, DirectInvoice = 2 }

/// <summary>The recorded original WITHOUT any earlier-return figure (those come from the lineage loader, M2-PUR-04).</summary>
public sealed record Master2ReturnOriginalBase(ReturnOriginalSourceKind Source, Guid DocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, decimal Quantity, decimal RetainedValuation,
    decimal ExpectedTax, Guid? TaxId, bool CostEntryReadable, bool CostEntryReversed, decimal QuantityInvoiced, decimal AmountInvoiced, decimal TaxInvoiced, Guid InventoryAccountId);

/// <summary>Loader answer: the original, null when the line is unknown to the company (indistinguishable from another company's), or a stable refusal code.</summary>
public sealed record Master2ReturnOriginalResult(Master2ReturnOriginalBase? Original, string? RefusalCode)
{
    public bool Refused => RefusalCode is not null;
}

/// <summary>
/// M2-PUR-03: ASYNCHRONOUS prefetch of the original receipt or direct-invoice line facts of ONE company into a value (the synchronous <c>IPurchaseReturnFactsSource</c> is not edited; no sync-over-async here). Receipt lines come from the register reader
/// and direct invoices from the document service port; a line found in both sources is ambiguous and refuses. The expected tax of a receipt line must be answered by its authoritative source (never the reader's 0 placeholder); without a cost-entry source the
/// cost entry reads as NOT readable (the planner then refuses <c>cost_unprovable</c>; M2-PUR-05 stays blocked). No raw SQL. INERT.
/// </summary>
public sealed class Master2PurchaseReturnOriginalLoader(IPurchaseReturnOriginalSessionFactory sessions, IReturnReceiptExpectedTax? receiptTax = null, IPurchaseReturnCostEntryFacts? costEntries = null)
{
    public const string RequestInvalid = "return_original_request_invalid";
    public const string SourceUnreadable = "return_original_source_unreadable";
    public const string Ambiguous = "return_original_source_ambiguous";
    public const string FactInvalid = "return_original_fact_invalid";
    public const string ExpectedTaxUnknown = "return_original_expected_tax_unknown";

    public async Task<Master2ReturnOriginalResult> LoadAsync(Guid companyId, Guid documentId, int lineNo, CancellationToken ct)
    {
        if (companyId == Guid.Empty || documentId == Guid.Empty || lineNo < 1) return new(null, RequestInvalid);
        IPurchaseReturnOriginalSession session;
        try { session = await sessions.BeginAsync(companyId, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return new(null, SourceUnreadable); }

        ReceiptLineFacts? receipt; DirectInvoiceLineFacts? direct;
        await using (session)
        {
            try
            {
                var found = session.ClearingReader.ReadReceiptFacts([(documentId, lineNo)]);
                if (found is null) return new(null, SourceUnreadable);
                receipt = found.FirstOrDefault(f => f.ReceiptDocumentId == documentId && f.LineNo == lineNo);
                if (found.Any(f => f.ReceiptDocumentId != documentId || f.LineNo != lineNo) || found.Count > 1) return new(null, FactInvalid);
                direct = await session.ReadDirectInvoiceLineAsync(documentId, lineNo, ct);
            }
            catch (OperationCanceledException) { throw; }
            catch { return new(null, SourceUnreadable); }
        }
        if (receipt is null && direct is null) return new(null, null);                       // unknown or another company's: one answer
        if (receipt is not null && direct is not null) return new(null, Ambiguous);
        if (direct is not null && (direct.DocumentId != documentId || direct.LineNo != lineNo)) return new(null, FactInvalid);

        decimal expectedTax;
        if (receipt is not null)
        {
            decimal? tax;
            try { tax = receiptTax is null ? null : await receiptTax.ResolveAsync(companyId, documentId, lineNo, ct); }
            catch (OperationCanceledException) { throw; }
            catch { tax = null; }
            if (tax is not { } t || t < 0m) return new(null, ExpectedTaxUnknown);
            expectedTax = t;
        }
        else expectedTax = direct!.BaseTax;

        ReturnCostEntryFacts? cost = null;
        if (costEntries is not null)
        {
            try { cost = await costEntries.ReadAsync(companyId, documentId, lineNo, ct); }
            catch (OperationCanceledException) { throw; }
            catch { cost = null; }
        }
        var readable = cost?.Readable ?? false;                                              // no source: NOT readable (fail closed), the inventory account is then unreachable by the planner
        var account = cost?.InventoryAccountId ?? Guid.Empty;
        if (readable && account == Guid.Empty) return new(null, FactInvalid);

        return receipt is not null
            ? new(new Master2ReturnOriginalBase(ReturnOriginalSourceKind.Receipt, documentId, lineNo, receipt.SupplierId, receipt.CurrencyCode, receipt.ExchangeRate, receipt.QuantityReceived, receipt.RetainedValuation, expectedTax, receipt.TaxId,
                readable, cost?.Reversed ?? false, receipt.QuantityAlreadyCleared, receipt.AmountAlreadyCleared, receipt.TaxAlreadyCleared, account), null)
            : new(new Master2ReturnOriginalBase(ReturnOriginalSourceKind.DirectInvoice, documentId, lineNo, direct!.SupplierId, direct.CurrencyCode, direct.ExchangeRate, direct.Quantity, direct.BaseNet, expectedTax, direct.TaxId,
                readable, cost?.Reversed ?? false, direct.Quantity, direct.BaseNet, direct.BaseTax, account), null);
    }
}
