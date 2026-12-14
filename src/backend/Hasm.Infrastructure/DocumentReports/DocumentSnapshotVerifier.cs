using System.Globalization;
using System.Text.Json;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.DocumentReports;

/// <summary>One stored line as the report reads it (sealed columns only).</summary>
public sealed record SealedLineRow(int LineNo, Guid ItemId, Guid UnitId, decimal Quantity, Guid? WarehouseId, decimal? LineNet, string? PricingSnapshot, string? PricingHash, Guid? LiveItemGroupId);

/// <summary>The verified sealed values of one line.</summary>
public sealed record VerifiedLine(int LineNo, Guid ItemId, Guid UnitId, decimal Quantity, Guid? WarehouseId, Guid? LiveItemGroupId, decimal Net, decimal Tax, decimal Gross);

/// <summary>
/// Phase 3.13 (LW-M14/M-A): verification of the sealed snapshots of an APPROVED commercial document. Fail closed: a document that fails any check is never summed. Nothing here recomputes a figure from today's prices, taxes or costs:
/// the document-level tax snapshot is verified exactly as <c>TaxReportService</c> does (stored hash column equals the snapshot content hash, then <see cref="TaxSnapshots.Verify"/>), the stored header totals must equal the snapshot totals, and
/// every line's pricing snapshot is verified with the EXISTING verification of its family (sales: <see cref="PricingSnapshots.Verify"/> plus the stored hash and net; purchase: the sealed entered-price JSON hash and its net), and its stored net
/// must equal the net the tax snapshot sealed for the same line number.
/// </summary>
public static class DocumentSnapshotVerifier
{
    public sealed record DocumentSeal(string? TaxSnapshotJson, string? TaxHash, decimal? TotalNet, decimal? TotalTax, decimal? TotalGross);

    /// <summary>The verified totals of a document-level tax snapshot, or null when it fails verification.</summary>
    public static TaxSnapshot? VerifyDocument(DocumentSeal seal, CancellationToken ct = default)
    {
        if (seal.TaxSnapshotJson is null) return null;
        TaxSnapshot? snap = null;
        try { snap = JsonSerializer.Deserialize<TaxSnapshot>(seal.TaxSnapshotJson); } catch (JsonException) { }
        var stored = seal.TaxHash?.Trim();
        if (snap is null || !string.Equals(snap.ContentHash, stored, StringComparison.Ordinal) || !TaxSnapshots.Verify(snap, ct)) return null;
        if (seal.TotalNet != snap.Result.TotalNet || seal.TotalTax != snap.Result.TotalTax || seal.TotalGross != snap.Result.TotalGross) return null;
        return snap;
    }

    /// <summary>The verified lines of a document, or null when the document-level snapshot or any line fails verification.</summary>
    public static IReadOnlyList<VerifiedLine>? VerifyLines(string docType, DocumentSeal seal, IReadOnlyList<SealedLineRow> lines, CancellationToken ct = default)
    {
        var snap = VerifyDocument(seal, ct);
        if (snap is null) return null;
        if (snap.Result.Lines.Count != lines.Count) return null;
        var byNo = snap.Result.Lines.ToDictionary(l => l.LineNo);
        var result = new List<VerifiedLine>(lines.Count);
        foreach (var l in lines)
        {
            if (!byNo.TryGetValue(l.LineNo, out var t) || l.LineNet is null || l.PricingSnapshot is null || l.PricingHash is null) return null;
            if (t.Net != l.LineNet.Value) return null;
            if (!VerifyLinePricing(docType, l)) return null;
            result.Add(new VerifiedLine(l.LineNo, l.ItemId, l.UnitId, l.Quantity, l.WarehouseId, l.LiveItemGroupId, t.Net, t.TaxTotal, t.Gross));
        }
        return result;
    }

    private static bool VerifyLinePricing(string docType, SealedLineRow l)
    {
        try
        {
            var storedHash = l.PricingHash!.Trim();
            if (PurchaseDocumentTypes.IsPurchaseType(docType))
            {
                if (!string.Equals(PurchasePricingSnapshots.HashOf(l.PricingSnapshot!), storedHash, StringComparison.Ordinal)) return false;
                using var doc = JsonDocument.Parse(l.PricingSnapshot!);
                var net = decimal.Parse(doc.RootElement.GetProperty("LineNet").GetString()!, CultureInfo.InvariantCulture);
                return net == l.LineNet;
            }
            var snap = JsonSerializer.Deserialize<PricingSnapshot>(l.PricingSnapshot!);
            if (snap is null || !string.Equals(snap.ContentHash, storedHash, StringComparison.Ordinal)) return false;
            return PricingSnapshots.Verify(snap) && snap.Result.LineNet == l.LineNet;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException or ArgumentException) { return false; }
    }

    public static string FamilyOf(string docType) => SalesDocumentTypes.IsSalesType(docType) ? "sales" : PurchaseDocumentTypes.IsPurchaseType(docType) ? "purchase" : "other";
}
