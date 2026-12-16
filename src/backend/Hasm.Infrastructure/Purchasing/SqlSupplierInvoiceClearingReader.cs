using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// M-PUR-01: the read adapter of the installed 0076 supplier invoice clearing register for <see cref="IClearingFactsReader"/> (the interface is synchronous, so the adapter works on a connection and transaction its CALLER supplies: a read-only connection of
/// the resolved company, or the connection of a <see cref="CompanyAuditedWork"/>; it opens nothing and never commits). Every fact comes from authoritative rows, never from request totals: the receipt line (an APPROVED goods receipt document, its party and
/// currency, the line quantity), its receipt valuation record (the retained valuation) and the register sums per receipt line (kind 1 clearings as cleared, kind 2 as returned: both consume the same caps). A receipt line without an approved receipt or without a valuation
/// record is OMITTED, so the matcher refuses it (fail closed). EXPECTED TAX: the receipt valuation record holds no tax and no approved source of the expected tax exists (Q-S6-2 / Q-TAX pending), so the facts carry 0 and no tax id and the expected-tax seam decides.
/// RECOGNITION: no sealed link from a receipt line to its recognition journal exists (see the E-5 note of <see cref="ClearingDatePolicy"/>), so the recognition date and period are reported as unknown and the date rule refuses (receipt_recognition_unknown) instead of guessing.
/// INERT: not registered.
/// </summary>
public sealed class SqlSupplierInvoiceClearingReader(NpgsqlConnection connection, NpgsqlTransaction? transaction = null) : IClearingFactsReader, IClearingTaxFactsStatus
{
    /// <summary>False: the 0 in the facts is a placeholder, not "no tax" (no approved source, Q-TAX). <see cref="MasterSupplierClearingApplication"/> then requires a resolved source answer for every line.</summary>
    public bool ExpectedTaxKnown => false;

    private const string GoodsReceiptType = "goods_receipt";
    private const short ApprovedStatus = 3;

    public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys)
    {
        var result = new List<ReceiptLineFacts>();
        foreach (var (doc, line) in keys.Distinct())
        {
            using var q = new NpgsqlCommand(
                $"SELECT d.{CD.PartyId}, btrim(d.{CD.Currency}::text), l.{CL.Quantity}, v.{RV.Amount}, " +
                $"coalesce(sum(c.{SIC.Quantity}) FILTER (WHERE c.{SIC.Kind} = 1), 0), coalesce(sum(c.{SIC.GrniDebit}) FILTER (WHERE c.{SIC.Kind} = 1), 0), coalesce(sum(c.{SIC.TaxDebit}) FILTER (WHERE c.{SIC.Kind} = 1), 0), " +
                $"coalesce(sum(c.{SIC.Quantity}) FILTER (WHERE c.{SIC.Kind} = 2), 0), coalesce(sum(c.{SIC.GrniDebit}) FILTER (WHERE c.{SIC.Kind} = 2), 0), coalesce(sum(c.{SIC.TaxDebit}) FILTER (WHERE c.{SIC.Kind} = 2), 0) " +
                $"FROM {CL.Table} l JOIN {CD.Table} d ON d.{CD.Id} = l.{CL.DocumentId} " +
                $"JOIN {RV.Table} v ON v.{RV.DocumentId} = l.{CL.DocumentId} AND v.{RV.LineNo} = l.{CL.LineNo} " +
                $"LEFT JOIN {SIC.Table} c ON c.{SIC.ReceiptDocumentId} = l.{CL.DocumentId} AND c.{SIC.ReceiptLineNo} = l.{CL.LineNo} " +
                $"WHERE l.{CL.DocumentId} = @doc AND l.{CL.LineNo} = @line AND d.{CD.DocType} = @type AND d.{CD.Status} = @status " +
                $"GROUP BY d.{CD.PartyId}, d.{CD.Currency}, l.{CL.Quantity}, v.{RV.Amount}", connection, transaction);
            q.Parameters.AddWithValue("doc", doc); q.Parameters.AddWithValue("line", line);
            q.Parameters.AddWithValue("type", GoodsReceiptType); q.Parameters.AddWithValue("status", ApprovedStatus);
            using var r = q.ExecuteReader();
            if (!r.Read()) continue;   // not an approved receipt line with a valuation record: unknown (fail closed)
            result.Add(new ReceiptLineFacts(doc, line, r.GetGuid(0), r.GetString(1), null, r.GetDecimal(2), r.GetDecimal(3), 0m, null,
                r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9)));
        }
        return result;
    }

    public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> receiptDocumentIds) =>
        [.. receiptDocumentIds.Distinct().Select(id => new ReceiptRecognitionFact(id, null, null))];   // unknown: no sealed receipt-to-journal link exists, the E-5 rule refuses
}
