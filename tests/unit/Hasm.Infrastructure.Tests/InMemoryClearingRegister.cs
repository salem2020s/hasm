using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Test double of the future append-only clearing register (S6 revision 6 shape), mirroring the invariants of the SQL DESIGN, NOT proving the SQL: one atomic batch per clearing document, ascending (receipt document, receipt line) order in the
/// PostgreSQL uuid order, snapshot check (optimistic concurrency), shared quantity and value caps over ALL kinds, kind 2 refused unless enabled, no update or delete. The SQL itself is NOT executed here (PostgreSQL facts are a documented request).
/// </summary>
internal sealed class InMemoryClearingRegister : IClearingFactsReader, IClearingRegisterWriter
{
    public sealed record Receipt(Guid DocumentId, int LineNo, Guid SupplierId, decimal Quantity, decimal Valuation, decimal ExpectedTax, Guid? TaxId, ReceiptRecognitionFact? Recognition);

    private readonly object _gate = new();
    private readonly List<Receipt> _receipts = [];
    private readonly List<ClearingRow> _rows = [];
    public bool ReturnKindEnabled { get; set; }
    public string BaseCurrency { get; init; } = "USD";
    public int MinorUnits { get; init; } = 2;
    public IReadOnlyList<ClearingRow> Rows { get { lock (_gate) return _rows.ToList(); } }
    public void Add(Receipt r) { lock (_gate) _receipts.Add(r); }

    private (decimal qty, decimal amount, decimal tax) Sum(Guid doc, int line, ClearingKind kind)
    {
        var x = _rows.Where(r => r.ReceiptDocumentId == doc && r.ReceiptLineNo == line && r.Kind == kind).ToList();
        return (x.Sum(r => r.Quantity), x.Sum(r => r.GrniDebit), x.Sum(r => r.TaxDebit));
    }

    public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys)
    {
        lock (_gate)
            return keys.Select(k => _receipts.FirstOrDefault(r => r.DocumentId == k.ReceiptDocumentId && r.LineNo == k.LineNo)).Where(r => r is not null).Select(r =>
            {
                var inv = Sum(r!.DocumentId, r.LineNo, ClearingKind.Invoice); var ret = Sum(r.DocumentId, r.LineNo, ClearingKind.UninvoicedReturn);
                return new ReceiptLineFacts(r.DocumentId, r.LineNo, r.SupplierId, BaseCurrency, null, r.Quantity, r.Valuation, r.ExpectedTax, r.TaxId, inv.qty, inv.amount, inv.tax, ret.qty, ret.amount, ret.tax);
            }).ToList();
    }

    public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids)
    {
        lock (_gate) return ids.Select(id => _receipts.FirstOrDefault(r => r.DocumentId == id)?.Recognition).Where(x => x is not null).Select(x => x!).ToList();
    }

    public ClearingAppendResult Append(IReadOnlyList<ClearingRow> rows, IReadOnlyList<ClearingSnapshot> expected)
    {
        lock (_gate)
        {
            if (rows.Count == 0) return ClearingAppendResult.Refuse("invoice_has_no_lines");
            if (rows.Any(r => r.Kind == ClearingKind.UninvoicedReturn) && !ReturnKindEnabled) return ClearingAppendResult.Refuse(ClearingServiceRefusal.KindNotEnabled);
            if (rows.Select(r => r.ClearingDocumentId).Distinct().Count() != 1 || _rows.Any(r => r.ClearingDocumentId == rows[0].ClearingDocumentId)) return ClearingAppendResult.Refuse("one_transaction_per_clearing_document");
            for (var i = 1; i < rows.Count; i++)
                if (PgUuidComparer.Instance.Compare(rows[i - 1].ReceiptDocumentId, rows[i].ReceiptDocumentId) is var c && (c > 0 || (c == 0 && rows[i - 1].ReceiptLineNo >= rows[i].ReceiptLineNo)))
                    return ClearingAppendResult.Refuse("rows_not_in_ascending_receipt_line_order");
            foreach (var s in expected)
            {
                var inv = Sum(s.ReceiptDocumentId, s.ReceiptLineNo, ClearingKind.Invoice); var ret = Sum(s.ReceiptDocumentId, s.ReceiptLineNo, ClearingKind.UninvoicedReturn);
                if (inv.qty + ret.qty != s.QuantityConsumed || inv.amount + ret.amount != s.AmountConsumed) return ClearingAppendResult.Refuse(ClearingServiceRefusal.RegisterChangedConcurrently);
            }
            foreach (var g in rows.GroupBy(r => (r.ReceiptDocumentId, r.ReceiptLineNo)))
            {
                var rc = _receipts.FirstOrDefault(r => r.DocumentId == g.Key.ReceiptDocumentId && r.LineNo == g.Key.ReceiptLineNo);
                if (rc is null) return ClearingAppendResult.Refuse(ClearingServiceRefusal.ReceiptFactsMissing);
                var inv = Sum(rc.DocumentId, rc.LineNo, ClearingKind.Invoice); var ret = Sum(rc.DocumentId, rc.LineNo, ClearingKind.UninvoicedReturn);
                if (inv.qty + ret.qty + g.Sum(r => r.Quantity) > rc.Quantity || inv.amount + ret.amount + g.Sum(r => r.GrniDebit) > Math.Round(rc.Valuation, MinorUnits, MidpointRounding.AwayFromZero))
                    return ClearingAppendResult.Refuse(ClearingServiceRefusal.CapExceeded);
            }
            _rows.AddRange(rows);
            return ClearingAppendResult.Ok;
        }
    }
}
