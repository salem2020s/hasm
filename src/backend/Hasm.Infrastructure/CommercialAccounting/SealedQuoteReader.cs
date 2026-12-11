using System.Text.Json;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Taxes;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Phase 3.13 S4d-8 R2 (design Q11, decided under D-048, see DECISIONS): the outcome of rebuilding the typed sealed quote of an Approved document. <see cref="Failure"/> is non-null exactly when <see cref="Quote"/> is null.</summary>
public sealed record SealedQuoteRead(SealedAccountingQuote? Quote, string? Failure);

/// <summary>
/// Rebuilds the <see cref="SealedAccountingQuote"/> of an Approved document from its STORED sealed snapshots (no re-pricing: a later price or tax rule change can never alter a recovered amount). Fail closed: any missing, undeserializable or unverifiable snapshot is a failure
/// (<see cref="Unreadable"/>), never a partial quote. Per line the stored pricing snapshot must deserialize, pass <see cref="PricingSnapshots.Verify"/> (hash and recalculation), carry the content hash stored in the line's hash column and a result net equal to the stored line net; the stored tax
/// snapshot must deserialize, pass <see cref="TaxSnapshots.Verify"/> and carry the stored tax hash and the same number of lines. Sale path only: a purchase type stores another pricing form and is therefore unreadable here (fail closed). INERT: no caller before R3. Read only.
/// </summary>
public static class SealedQuoteReader
{
    /// <summary>The stable failure code: the sealed snapshots of the document cannot be proved intact.</summary>
    public const string Unreadable = "sealed_quote_unreadable";

    public static async Task<SealedQuoteRead> ReadAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid documentId, CancellationToken ct = default)
    {
        string? taxJson = null, taxHash = null, rateRef = null;
        await using (var q = new NpgsqlCommand($"SELECT {CDA.TaxSnapshot}::text, {CDA.TaxHash}, {CDA.ExchangeRateRef} FROM {CD.Table} WHERE {CD.Id} = @d", conn, tx))
        {
            q.Parameters.AddWithValue("d", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return Fail();
            taxJson = r.IsDBNull(0) ? null : r.GetString(0); taxHash = r.IsDBNull(1) ? null : r.GetString(1).Trim(); rateRef = r.IsDBNull(2) ? null : r.GetString(2);
        }
        var lines = new List<(string? Json, string? Hash, decimal? Net)>();
        await using (var q = new NpgsqlCommand($"SELECT {CDS.PricingSnapshot}::text, {CDS.PricingHash}, {CDS.LineNet} FROM {CL.Table} WHERE {CL.DocumentId} = @d ORDER BY {CL.LineNo}", conn, tx))
        {
            q.Parameters.AddWithValue("d", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lines.Add((r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1).Trim(), r.IsDBNull(2) ? null : r.GetDecimal(2)));
        }
        return Parse(taxJson, taxHash, rateRef, lines);
    }

    /// <summary>The pure part (unit tested without a database): deserialize and verify.</summary>
    public static SealedQuoteRead Parse(string? taxJson, string? taxHash, string? rateRef, IReadOnlyList<(string? Json, string? Hash, decimal? Net)> lines)
    {
        try
        {
            if (string.IsNullOrEmpty(taxJson) || string.IsNullOrEmpty(taxHash) || string.IsNullOrEmpty(rateRef) || lines.Count == 0) return Fail();
            var tax = JsonSerializer.Deserialize<TaxSnapshot>(taxJson);
            if (tax is null || tax.Result is null || tax.Result.Lines is null || !string.Equals(tax.ContentHash, taxHash, StringComparison.Ordinal) || !TaxSnapshots.Verify(tax) || tax.Result.Lines.Count != lines.Count) return Fail();
            var results = new List<PricingResult>();
            foreach (var (json, hash, net) in lines)
            {
                if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(hash) || net is null) return Fail();
                var snap = JsonSerializer.Deserialize<PricingSnapshot>(json);
                if (snap is null || snap.Result is null || !string.Equals(snap.ContentHash, hash, StringComparison.Ordinal) || !PricingSnapshots.Verify(snap) || snap.Result.LineNet != net.Value) return Fail();
                results.Add(snap.Result);
            }
            return new(new SealedAccountingQuote(results, tax, rateRef == "base"), null);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException or OverflowException) { return Fail(); }   // a malformed snapshot is invalid evidence
    }

    private static SealedQuoteRead Fail() => new(null, Unreadable);
}
