using Hasm.Infrastructure.Ledger;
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
    public const string SupplierControlAccountPartyMismatch = PurchaseAccountRefusal.SupplierControlAccountPartyMismatch;
    /// <summary>A receipt line with a zero (or negative) matched valuation is refused, as in direct mode (O5-A).</summary>
    public const string NetNotPositive = "net_amount_not_positive";
    public const string InvalidExchangeRate = ExchangeRateValidator.InvalidCode;
    public const string NoLines = "invoice_has_no_lines";
    public const string ReceiptLineInconsistent = "receipt_line_inconsistent";
    /// <summary>Review M-K (3.15-S6 accounting review 6): the cumulative cleared value of a receipt line (cleared plus uninvoiced returns plus this share) may never exceed the retained valuation rounded to the base minor units; mirrors the
    /// post-addition cap of the clearing register draft. A non-final share that would cross it is refused (fail closed); no rounding rule, tolerance or write-off is introduced.</summary>
    public const string ClearedValueExceedsRetainedValuation = "cleared_value_exceeds_retained_valuation";
    public const string ClearedTaxExceedsExpectedTax = "cleared_tax_exceeds_expected_tax";
}

/// <summary>
/// <c>QuantityReturned/AmountReturned/TaxReturned</c> are the UNINVOICED returns (S8) of the line: they consume the SAME rounding series as invoices (one coherent series per line, so no minor unit stays in GRNI), and the tax share is the virtual
/// proportional share of the returned units (never posted). Invoiceable quantity = received - returned - cleared.
/// </summary>
public sealed record ReceiptLineFacts(Guid ReceiptDocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal? ExchangeRate,
    decimal QuantityReceived, decimal RetainedValuation, decimal ExpectedTax, Guid? TaxId, decimal QuantityAlreadyCleared, decimal AmountAlreadyCleared, decimal TaxAlreadyCleared,
    decimal QuantityReturned = 0m, decimal AmountReturned = 0m, decimal TaxReturned = 0m);

/// <summary>An invoice line in BASE currency (any dated-rate conversion belongs to the commercial snapshot, never here). The matcher is base-currency only: a document or receipt in any other currency is refused.</summary>
public sealed record SupplierInvoiceLine(Guid ReceiptDocumentId, int ReceiptLineNo, decimal Quantity, decimal BaseNet, decimal BaseTax, int InvoiceLineNo = 0);

/// <summary><c>BaseMinorUnits</c> are the minor units of the BASE currency (all amounts here are base amounts; the matcher refuses every non-base-currency document).</summary>
public sealed record SupplierInvoiceInput(Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, int BaseMinorUnits, IReadOnlyList<SupplierInvoiceLine> Lines);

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
/// TEST-COMPOSITION seam for the rounding tolerance (D-650, D-214 test-only composition). A per-call value handed to <see cref="SupplierInvoiceMatcher.Match"/>; the default is <see cref="Closed"/> and production passes none, so
/// the constant gate <see cref="InvoiceRoundingTolerance.Enabled"/> stays false and nothing configurable reaches it. When opened by a test, a line whose base net differs from the retained valuation by at most ONE base minor unit is
/// accepted (the limit of the S6 sketch); the journal still clears the retained valuation exactly, so no difference is posted (no rounding-difference account exists). Not an approved accounting rule and not evidence for activation.
/// </summary>
public sealed record InvoiceRoundingToleranceOptions(bool Enabled = false)
{
    public static InvoiceRoundingToleranceOptions Closed { get; } = new();
    internal bool Accepts(decimal invoiceAmount, decimal retainedAmount, int minorUnits) =>
        Enabled && minorUnits >= 0 && minorUnits <= 8 && Math.Abs(invoiceAmount - retainedAmount) <= 1m / (decimal)Math.Pow(10, minorUnits);
}

/// <summary>
/// Pure matching of a separate-mode supplier invoice to retained receipt valuations (Phase 3.15 S6, Q-P3 default A, D-204, Q-S5-1). Accounting only: Dr GRNI (matched valuation), Dr input tax (fully recoverable, per mapping),
/// Cr supplier control account; creates no stock. Exact match: base net per line must equal the deterministic proportional (or, for the final invoice of a receipt line, the residual) valuation; tax must equal the expected tax derived the
/// same way; any other difference (price, tax, quantity, rate, party, currency) is refused. A short-closed line keeps its recorded valuation (no residue is invented). INERT: no caller, no persistence.
/// </summary>
public static class SupplierInvoiceMatcher
{
    public static SupplierInvoiceMatchResult Match(SupplierInvoiceInput invoice, IReadOnlyList<ReceiptLineFacts> receipts, IReadOnlyDictionary<Guid, TaxDeclaration> taxes,
        Guid? grniAccountId, ValidatedSupplierLiabilityAccount? supplierControlAccount, string baseCurrency, InvoiceRoundingToleranceOptions? rounding = null)
    {
        rounding ??= InvoiceRoundingToleranceOptions.Closed;
        if (grniAccountId is null) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.MappingMissing);
        if (supplierControlAccount is null) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.SupplierControlAccountMissing);
        if (supplierControlAccount.PartyId != invoice.SupplierId) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.SupplierControlAccountPartyMismatch);
        if (invoice.Lines.Count == 0) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.NoLines);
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
            if (!string.Equals(invoice.CurrencyCode, baseCurrency, StringComparison.Ordinal) && (!ExchangeRateValidator.IsValid(invoice.ExchangeRate) || !ExchangeRateValidator.IsValid(r.ExchangeRate)))
                return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.InvalidExchangeRate, no);
            if (r.ExchangeRate != invoice.ExchangeRate) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.FxDifferenceNotSupported, no);
            // Review L-L: base currency only, as the GRNI register (D-565) and the clearing register draft; a foreign-currency line is refused even at an equal rate (no rate-difference rule before 3.18)
            if (!string.Equals(invoice.CurrencyCode, baseCurrency, StringComparison.Ordinal) || !string.Equals(r.CurrencyCode, baseCurrency, StringComparison.Ordinal))
                return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.FxDifferenceNotSupported, no);
            var consumedQty = r.QuantityAlreadyCleared + r.QuantityReturned;
            var consumedAmount = r.AmountAlreadyCleared + r.AmountReturned;
            var consumedTax = r.TaxAlreadyCleared + r.TaxReturned;
            if (r.QuantityAlreadyCleared < 0m || r.QuantityReturned < 0m || consumedQty > r.QuantityReceived || consumedAmount > r.RetainedValuation || consumedTax > r.ExpectedTax || r.AmountAlreadyCleared < 0m || r.AmountReturned < 0m || r.TaxAlreadyCleared < 0m || r.TaxReturned < 0m)
                return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.ReceiptLineInconsistent, no);
            if (consumedQty + line.Quantity > r.QuantityReceived) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.QuantityExceedsReceived, no);

            ReceiptValuationDerivation.Result v;
            decimal expectedTax;
            try
            {
            v = ReceiptValuationDerivation.Derive(r.RetainedValuation, r.QuantityReceived, line.Quantity, consumedQty, consumedAmount, invoice.BaseMinorUnits);
            expectedTax = r.ExpectedTax == 0m && r.TaxId is null ? 0m
                : ReceiptValuationDerivation.Derive(r.ExpectedTax, r.QuantityReceived, line.Quantity, consumedQty, consumedTax, invoice.BaseMinorUnits).Amount;
            }
            catch (ArgumentOutOfRangeException) { return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.ReceiptLineInconsistent, no); }
            if (v.Amount <= 0m) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.NetNotPositive, no);
            if (line.BaseNet != v.Amount && !InvoiceRoundingTolerance.Accepts(line.BaseNet, v.Amount, invoice.BaseMinorUnits) && !rounding.Accepts(line.BaseNet, v.Amount, invoice.BaseMinorUnits))
                return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, no);
            // Review M-K: post-addition cumulative cap against the retained valuation rounded to the base minor units (same rounding as the residual), as the clearing register draft
            if (consumedAmount + v.Amount > Math.Round(r.RetainedValuation, invoice.BaseMinorUnits, MidpointRounding.AwayFromZero))
                return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.ClearedValueExceedsRetainedValuation, no);

            if (line.BaseTax != expectedTax) return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.TaxDiffersFromOrder, no);
            // Review M-1: tax counterpart of the value cap (post-addition, same rounding to the base minor units); per-share rounding drift never over-clears the expected tax
            if (consumedTax + expectedTax > Math.Round(r.ExpectedTax, invoice.BaseMinorUnits, MidpointRounding.AwayFromZero))
                return SupplierInvoiceMatchResult.Refuse(SupplierInvoiceRefusal.ClearedTaxExceedsExpectedTax, no);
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
        journal.Add(new(supplierControlAccount.AccountId, 0m, grni + tax));
        return new(new SupplierInvoiceClearing(cleared, journal), null, null);
    }
}
