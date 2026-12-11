namespace Hasm.Infrastructure.Purchasing;

/// <summary>One approved receipt line as the GRNI register sees it: the retained (sealed) valuation, what has been received, what supplier invoices have cleared and what UNINVOICED purchase returns (S8, Dr GRNI) have removed so far. Returns of invoiced goods never touch GRNI.</summary>
public sealed record GrniReceiptLine(Guid ReceiptDocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal QuantityReceived, decimal RetainedValuation, decimal QuantityCleared, decimal AmountCleared, decimal QuantityReturned = 0m, decimal AmountReturned = 0m);

/// <summary>One open item of the GRNI register: a receipt line whose valuation is not yet fully cleared.</summary>
public sealed record GrniOpenItem(Guid ReceiptDocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal OpenQuantity, decimal OpenValue);

public sealed record GrniSupplierTotal(Guid SupplierId, string CurrencyCode, decimal OpenValue, int OpenItems);

/// <summary>A receipt line that violates a register invariant (never silently corrected; the register reports it and the identity check fails).</summary>
public sealed record GrniInconsistency(Guid ReceiptDocumentId, int LineNo, string Code);

public static class GrniInconsistencyCodes
{
    public const string ClearedExceedsReceived = "cleared_quantity_exceeds_received";
    public const string ClearedValueExceedsValuation = "cleared_value_exceeds_valuation";
    public const string NegativeFigure = "negative_figure";
    public const string FullyClearedWithValueLeft = "quantity_fully_cleared_but_value_left";
    public const string DuplicateLine = "duplicate_receipt_line";
    /// <summary>D-048 default (S9-1, docs/DECISIONS.md): a receipt valuation in a currency other than the base currency is reported, never converted or tracked, until 3.18.</summary>
    public const string ForeignCurrencyNotSupported = "fx_difference_not_supported";
}

public sealed record GrniRegisterReport(IReadOnlyList<GrniOpenItem> OpenItems, IReadOnlyList<GrniSupplierTotal> BySupplier, decimal OpenValue, IReadOnlyList<GrniInconsistency> Inconsistencies)
{
    public bool Consistent => Inconsistencies.Count == 0;
}

/// <summary>Result of comparing the register with the GRNI control account of the ledger. <c>LedgerBalance</c> is credit-positive (credits minus debits of the GRNI account in the base currency).</summary>
public sealed record GrniReconciliation(decimal LedgerBalance, decimal RegisterOpenValue, decimal Difference, bool Holds);

/// <summary>
/// The derived GRNI register and open-item report (Phase 3.15 S9, SRS 7.5, D-205; plan identity "GRNI balance = sum of open receipt value"). Pure read model over receipt valuations and invoice clearings: nothing is stored,
/// no migration, no caller, INERT. Uninvoiced purchase returns (S8) reduce the open quantity and value. Base currency only (D-048 default S9-1): a foreign-currency line is reported as an
/// inconsistency (<c>fx_difference_not_supported</c>), never converted or tracked here (cross-rate treatment waits for 3.18).
/// </summary>
public static class GrniRegister
{
    public static GrniRegisterReport Build(IEnumerable<GrniReceiptLine> lines, string baseCurrency)
    {
        var open = new List<GrniOpenItem>();
        var bad = new List<GrniInconsistency>();
        var seen = new HashSet<(Guid, int)>();
        foreach (var l in lines.OrderBy(x => x.ReceiptDocumentId).ThenBy(x => x.LineNo))
        {
            if (!seen.Add((l.ReceiptDocumentId, l.LineNo))) { bad.Add(new(l.ReceiptDocumentId, l.LineNo, GrniInconsistencyCodes.DuplicateLine)); continue; }
            if (!string.Equals(l.CurrencyCode, baseCurrency, StringComparison.Ordinal)) { bad.Add(new(l.ReceiptDocumentId, l.LineNo, GrniInconsistencyCodes.ForeignCurrencyNotSupported)); continue; }
            if (l.QuantityReceived < 0m || l.RetainedValuation < 0m || l.QuantityCleared < 0m || l.AmountCleared < 0m || l.QuantityReturned < 0m || l.AmountReturned < 0m) { bad.Add(new(l.ReceiptDocumentId, l.LineNo, GrniInconsistencyCodes.NegativeFigure)); continue; }
            if (l.QuantityCleared + l.QuantityReturned > l.QuantityReceived) { bad.Add(new(l.ReceiptDocumentId, l.LineNo, GrniInconsistencyCodes.ClearedExceedsReceived)); continue; }
            if (l.AmountCleared + l.AmountReturned > l.RetainedValuation) { bad.Add(new(l.ReceiptDocumentId, l.LineNo, GrniInconsistencyCodes.ClearedValueExceedsValuation)); continue; }
            var openQty = l.QuantityReceived - l.QuantityCleared - l.QuantityReturned;
            var openValue = l.RetainedValuation - l.AmountCleared - l.AmountReturned;
            if (openQty == 0m && openValue != 0m) { bad.Add(new(l.ReceiptDocumentId, l.LineNo, GrniInconsistencyCodes.FullyClearedWithValueLeft)); continue; }
            if (openValue == 0m && openQty == 0m) continue;
            open.Add(new(l.ReceiptDocumentId, l.LineNo, l.SupplierId, l.CurrencyCode, openQty, openValue));
        }
        var bySupplier = open.GroupBy(o => (o.SupplierId, o.CurrencyCode)).OrderBy(g => g.Key.SupplierId).ThenBy(g => g.Key.CurrencyCode, StringComparer.Ordinal)
            .Select(g => new GrniSupplierTotal(g.Key.SupplierId, g.Key.CurrencyCode, g.Sum(x => x.OpenValue), g.Count())).ToList();
        return new(open, bySupplier, open.Sum(o => o.OpenValue), bad);
    }

    /// <summary>The identity: the base-currency GRNI ledger balance equals the register's open value, and the register is consistent. An inconsistent register never "holds".</summary>
    public static GrniReconciliation Reconcile(decimal ledgerBalanceCreditPositive, GrniRegisterReport report) =>
        new(ledgerBalanceCreditPositive, report.OpenValue, ledgerBalanceCreditPositive - report.OpenValue, report.Consistent && ledgerBalanceCreditPositive == report.OpenValue);
}
