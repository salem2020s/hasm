using System.Text.Json;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using PL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentLine;
using PR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PartyRole;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>One purchase line priced from its sealed entered price (Phase 3.15 slice S2): the snapshot JSON and hash that the commercial line stores, and the net values the tax and the totals use.</summary>
public sealed record PurchaseSealedLine(string Json, string Hash, decimal NetUnitPrice, decimal LineNet, decimal Quantity, Guid ItemId);

/// <summary>A refusal while pricing a purchase document: the line (zero based, or -1 for the document) and a stable code. The commercial service turns it into a validation error.</summary>
public sealed class PurchasePriceRefusal(int line, string code) : Exception(code)
{
    public int Line { get; } = line;
    public string Code { get; } = code;
}

/// <summary>
/// The purchase quote strategy of the commercial service (Phase 3.15 slice S2, Q-P2): a purchase document is NEVER priced by the customer price list. Each line is priced from the entered price that S1 sealed
/// (<c>purchase-pricing-snapshot-v1</c>), re-verified here by recomputation, and only while it still describes the live line (item, unit, quantity, currency, supplier and document date). A line without a sealed price,
/// a snapshot that fails verification, a stale price, or a party that is not an active supplier refuses the submit; nothing is invented and nothing is taken from the client.
/// </summary>
public static class PurchaseSealedPrices
{
    /// <summary>
    /// C-4 (PURCHASING-S2-FOLLOWUPS L2): the supplier check takes FOR SHARE on the party row and its supplier-role row until the transaction ends, so a deactivation in flight is waited for and then seen, and a later one
    /// waits for the submit. Lock sequence of a submit: the document row FOR UPDATE (first, as for every write), then party, then role (FOR SHARE); the party and role services lock only their own row, so no cycle exists.
    /// </summary>
    public static async Task<IReadOnlyList<PurchaseSealedLine>> ReadAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CommercialDocumentView doc, CancellationToken ct)
    {
        await using (var q = new NpgsqlCommand(
            $"SELECT 1 FROM {LP.Table} p JOIN {PR.Table} r ON r.{PR.PartyId} = p.{LP.Id} WHERE p.{LP.Id} = @p AND p.{LP.IsActive} AND r.{PR.Role} = 2 AND r.{PR.IsActive} FOR SHARE OF p, r", conn, tx))
        {
            q.Parameters.AddWithValue("p", doc.PartyId);
            if (await q.ExecuteScalarAsync(ct) is null) throw new PurchasePriceRefusal(-1, "supplier_required");
        }
        var result = new List<PurchaseSealedLine>();
        for (var n = 0; n < doc.Lines.Count; n++)
        {
            var line = doc.Lines[n];
            await using var q = new NpgsqlCommand(
                $"SELECT {PL.PartyId}, {PL.ItemId}, {PL.UnitId}, {PL.Quantity}, {PL.Currency}, {PL.UnitPrice}, {PL.DiscountPercent}, {PL.ExpectedDate}, {PL.NetUnitPrice}, {PL.LineNet}, {PL.PriceSource}, {PL.EvidenceReference}, " +
                $"{PL.SnapshotVersion}, {PL.Snapshot}, {PL.SnapshotHash}, {PL.SealedBy} FROM {PL.Table} WHERE {PL.DocumentId} = @d AND {PL.LineNo} = @n", conn, tx);
            q.Parameters.AddWithValue("d", doc.Id); q.Parameters.AddWithValue("n", line.LineNo);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new PurchasePriceRefusal(n, "purchase_price_missing");
            var stored = new PurchasePricingSnapshots.Stored(doc.Id, line.LineNo, r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetDecimal(3), r.GetString(4).Trim(), r.GetDecimal(5), r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetFieldValue<DateOnly>(7),
                r.GetDecimal(8), r.GetDecimal(9), r.GetInt16(10), r.GetString(11), r.GetString(12), r.GetString(13), r.GetString(14), r.GetGuid(15));
            if (!PurchasePricingSnapshots.Verify(stored)) throw new PurchasePriceRefusal(n, "purchase_price_invalid");
            if (stored.SupplierId != doc.PartyId || stored.ItemId != line.ItemId || stored.UnitId != line.UnitId || stored.Quantity != line.Quantity || !string.Equals(stored.Currency, doc.Currency.Trim(), StringComparison.OrdinalIgnoreCase) || SnapshotDate(stored.Snapshot) != doc.DocumentDate)
                throw new PurchasePriceRefusal(n, "purchase_price_stale");
            result.Add(new(stored.Snapshot, stored.SnapshotHash, stored.NetUnitPrice, stored.LineNet, line.Quantity, line.ItemId));
        }
        return result;
    }

    private static DateOnly? SnapshotDate(string snapshot)
    {
        try { using var d = JsonDocument.Parse(snapshot); return DateOnly.ParseExact(d.RootElement.GetProperty("DocumentDate").GetString()!, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException) { return null; }
    }
}
