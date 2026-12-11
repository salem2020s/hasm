using Hasm.Infrastructure.PurchaseAccounting;
namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the separate-mode supplier invoice matching (Phase 3.15 slice S6, Q-P3 default A: any difference is refused). Persisted nowhere yet; part of the future API contract.</summary>
public static class SupplierInvoiceRefusal
{
    public const string ValueDiffersFromReceiptValuation = "value_differs_from_receipt_valuation";
    public const string QuantityExceedsReceived = "quantity_exceeds_received";
    public const string TaxDiffersFromOrder = "tax_differs_from_order";
    public const string TaxRecoverabilityUndeclared = "tax_recoverability_undeclared";
    public const string TaxRecoverabilityNotSupported = "tax_recoverability_not_supported";
    public const string TaxAccountMissing = "tax_account_missing";
    public const string FxDifferenceNotSupported = "fx_difference_not_supported";
    public const string PartyDiffers = "party_differs_from_receipt";
    public const string CurrencyDiffers = "currency_differs_from_receipt";
    public const string ReceiptLineNotValued = "receipt_line_not_valued";
    public const string DuplicateReceiptLine = "duplicate_receipt_line";
    public const string NonPositiveQuantity = "quantity_not_positive";
    public const string MappingMissing = "purchase_accounting_mapping_missing";
    public const string SupplierControlAccountMissing = "supplier_control_account_missing";
}

public sealed record ReceiptLineFacts(Guid ReceiptDocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal? ExchangeRate,
    decimal QuantityReceived, decimal RetainedValuation, decimal ExpectedTax, Guid? TaxId, decimal QuantityAlreadyCleared, decimal AmountAlreadyCleared, decimal TaxAlreadyCleared);

/// <summary>An invoice line in BASE currency (the dated-rate conversion belongs to the commercial snapshot, never here). <c>Rate</c> is the rate the invoice was converted with; null for a base-currency document.</summary>
public sealed record SupplierInvoiceLine(Guid ReceiptDocumentId, int ReceiptLineNo, decimal Quantity, decimal BaseNet, decimal BaseTax);

public sealed record SupplierInvoiceInput(Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, int MinorUnits, IReadOnlyList<SupplierInvoiceLine> Lines);

public sealed record TaxDeclaration(int Recoverability, Guid? InputTaxAccountId);

public sealed record ClearedLine(Guid ReceiptDocumentId, int ReceiptLineNo, decimal Quantity, decimal GrniDebit, decimal TaxDebit, Guid? TaxId, bool IsFinalResidual);

public sealed record JournalEntryLine(Guid AccountId, decimal Debit, decimal Credit);

public sealed record SupplierInvoiceClearing(IReadOnlyList<ClearedLine> Lines, IReadOnlyList<JournalEntryLine> Journal);

public sealed record SupplierInvoiceMatchResult(SupplierInvoiceClearing? Clearing, string? RefusalCode, int? RefusedLine)
{
    public bool Accepted => Clearing is not null;
    public static SupplierInvoiceMatchResult Refuse(string code, int? line = null) => new(null, code, line);
}

/// <summary>
/// The INERT rounding-tolerance seam (owner decision S6 option B, D-472): approved as a design, activation DISABLED pending independent verification. This is deliberately NOT configurable: no setting, mapping, parameter, environment or
/// data value reaches it, and it has a single constant answer. Enabling it needs a reviewed code change plus the (not yet existing, unauthorized) settings and mapping migration sketched in docs/PHASE-3.15.md section S6.
/// </summary>
public static class InvoiceRoundingTolerance
{
    public const bool Enabled = false;

    /// <summary>Always <c>false</c>: a difference between the invoice and the retained valuation is never tolerated.</summary>
    public static bool Accepts(decimal invoiceAmount, decimal retainedAmount, int minorUnits) => false;
}

/// <summary>
/// Pure matching of a separate-mode supplier invoice to retained receipt valuations (Phase 3.15 S6, Q-P3 default A, D-204, Q-S5-1). Accounting only: Dr GRNI (matched valuation), Dr input tax (fully recoverable, per mapping),
/// Cr supplier control account; creates no stock. Exact match: base net per line must equal the deterministic proportional (or, for the final invoice of a receipt line, the residual) valuation; tax must equal the expected tax derived the
/// same way; any other difference (price, tax, quantity, rate, party, currency) is refused. A short-closed line keeps its recorded valuation (no residue is invented). INERT: no caller, no persistence.
/// </summary>
public static class SupplierInvoiceMatcher
{
    public static SupplierInvoiceMatchResult Match(SupplierInvoiceInput invoice, IReadOnlyList<ReceiptLineFacts> receipts, IReadOnlyDictionary<Guid, TaxDeclaration> taxes,
        Guid? grniAccountId, Guid? supplierControlAccountId)
    {
        if (grniAccountId is null) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.MappingMissing);
        if (supplierControlAccountId is null) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.SupplierControlAccountMissing);
        var seen = new HashSet<(Guid, int)>();
        var cleared = new List<ClearedLine>();
        var inputTax = new Dictionary<Guid, decimal>();
        decimal grni = 0m, tax = 0m;
        for (var i = 0; i < invoice.Lines.Count; i++)
        {
            var line = invoice.Lines[i];
            var no = i + 1;
            if (!seen.Add((line.ReceiptDocumentId, line.ReceiptLineNo))) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.DuplicateReceiptLine, no);
            var r = receipts.FirstOrDefault(x => x.ReceiptDocumentId == line.ReceiptDocumentId && x.LineNo == line.ReceiptLineNo);
            if (r is null) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.ReceiptLineNotValued, no);
            if (line.Quantity <= 0m) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.NonPositiveQuantity, no);
            if (r.SupplierId != invoice.SupplierId) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.PartyDiffers, no);
            if (!string.Equals(r.CurrencyCode, invoice.CurrencyCode, StringComparison.Ordinal)) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.CurrencyDiffers, no);
            if (r.ExchangeRate != invoice.ExchangeRate) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.FxDifferenceNotSupported, no);
            if (r.QuantityAlreadyCleared + line.Quantity > r.QuantityReceived) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.QuantityExceedsReceived, no);

            var v = ReceiptValuationDerivation.Derive(r.RetainedValuation, r.QuantityReceived, line.Quantity, r.QuantityAlreadyCleared, r.AmountAlreadyCleared, invoice.MinorUnits);
            if (line.BaseNet != v.Amount && !InvoiceRoundingTolerance.Accepts(line.BaseNet, v.Amount, invoice.MinorUnits))
                return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, no);

            var expectedTax = r.ExpectedTax == 0m && r.TaxId is null ? 0m
                : ReceiptValuationDerivation.Derive(r.ExpectedTax, r.QuantityReceived, line.Quantity, r.QuantityAlreadyCleared, r.TaxAlreadyCleared, invoice.MinorUnits).Amount;
            if (line.BaseTax != expectedTax) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.TaxDiffersFromOrder, no);
            if (expectedTax > 0m || r.TaxId is not null)
            {
                if (r.TaxId is null || !taxes.TryGetValue(r.TaxId.Value, out var d)) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.TaxRecoverabilityUndeclared, no);
                switch (d.Recoverability)
                {
                    case TaxRecoverability.FullyRecoverable:
                        if (expectedTax > 0m)
                        {
                            if (d.InputTaxAccountId is null) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.TaxAccountMissing, no);
                            inputTax[d.InputTaxAccountId.Value] = inputTax.GetValueOrDefault(d.InputTaxAccountId.Value) + expectedTax;
                        }
                        break;
                    case TaxRecoverability.ZeroRatedOrExempt:
                        if (expectedTax != 0m) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.TaxDiffersFromOrder, no);
                        break;
                    default: // non-recoverable and partly recoverable would change the capitalised cost after the receipt: no approved rule, refused
                        return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.TaxRecoverabilityNotSupported, no);
                }
            }
            cleared.Add(new(r.ReceiptDocumentId, r.LineNo, line.Quantity, v.Amount, expectedTax, r.TaxId, v.IsResidual));
            grni += v.Amount;
            tax += expectedTax;
        }
        var journal = new List<JournalEntryLine> { new(grniAccountId.Value, grni, 0m) };
        journal.AddRange(inputTax.OrderBy(k => k.Key).Select(k => new JournalEntryLine(k.Key, k.Value, 0m)));
        journal.Add(new(supplierControlAccountId.Value, 0m, grni + tax));
        return new(new SupplierInvoiceClearing(cleared, journal), null, null);
    }
}
