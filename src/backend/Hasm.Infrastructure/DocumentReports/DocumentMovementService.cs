using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using IT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;

namespace Hasm.Infrastructure.DocumentReports;

/// <summary>
/// Phase 3.13 (LW-M14/M-A): the customer and supplier document movement report over APPROVED documents. READ-ONLY (one RepeatableRead read transaction, nothing is written), no migration, no permission. Values come only from the sealed snapshots
/// (<see cref="DocumentSnapshotVerifier"/>); a document that fails verification is never counted and is listed. The authorization restriction (branches) is applied INSIDE the query, before any total.
/// </summary>
public sealed class DocumentMovementService(CompanyDatabaseResolver resolver)
{
    /// <summary>Hard bound on the documents of one report (refused with <c>report_too_large</c> above it; never truncated).</summary>
    public const int MaxDocuments = 50_000;

    public static IReadOnlyList<string> TypesOf(DocumentMovementQuery q) =>
        q.DocType is not null ? [q.DocType] : q.Family == "sales" ? SalesDocumentTypes.All : PurchaseDocumentTypes.All;

    private sealed record Head(Guid Id, string DocType, string Number, DateOnly Date, Guid Branch, Guid Party, string Currency, DocumentSnapshotVerifier.DocumentSeal Seal);

    /// <summary>Throws <see cref="ReportTooLargeException"/> above <see cref="MaxDocuments"/>.</summary>
    public async Task<DocumentMovementView> ReadAsync(Guid companyId, DocumentMovementQuery q, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var heads = new List<Head>();
        await using (var cmd = new NpgsqlCommand($@"
SELECT d.{CD.Id}, d.{CD.DocType}, d.{CDA.OfficialNumber}, d.{CD.DocumentDate}, d.{CD.BranchId}, d.{CD.PartyId}, d.{CD.Currency}, d.{CDA.TaxSnapshot}::text, d.{CDA.TaxHash}, d.{CDA.TotalNet}, d.{CDA.TotalTax}, d.{CDA.TotalGross}
FROM {CD.Table} d
WHERE d.{CD.Status} = 3 AND d.{CDA.OfficialNumber} IS NOT NULL AND d.{CD.DocType} = ANY(@types)
  AND d.{CD.DocumentDate} >= @from AND d.{CD.DocumentDate} <= @to
  AND (@branch::uuid IS NULL OR d.{CD.BranchId} = @branch)
  AND (@party::uuid IS NULL OR d.{CD.PartyId} = @party)
  AND (@branches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@branches))
  AND (NOT (d.{CD.DocType} = ANY(@ptypes)) OR @pbranches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@pbranches))
  AND (NOT (d.{CD.DocType} = ANY(@stypes)) OR @sbranches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@sbranches))
  AND EXISTS (SELECT 1 FROM {CL.Table} l LEFT JOIN {IT.Table} i ON i.{IT.Id} = l.{CL.ItemId}
              WHERE l.{CL.DocumentId} = d.{CD.Id} AND (@item::uuid IS NULL OR l.{CL.ItemId} = @item) AND (@group::uuid IS NULL OR i.{IT.GroupId} = @group)
                AND (cardinality(@wh::uuid[]) = 0 OR l.{CL.WarehouseId} = ANY(@wh)))
ORDER BY d.{CD.DocumentDate}, d.{CDA.OfficialNumber}, d.{CD.Id}
LIMIT {MaxDocuments + 1}", conn, tx))
        {
            Bind(cmd, q);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var seal = new DocumentSnapshotVerifier.DocumentSeal(r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetDecimal(9), r.IsDBNull(10) ? null : r.GetDecimal(10), r.IsDBNull(11) ? null : r.GetDecimal(11));
                heads.Add(new Head(r.GetGuid(0), r.GetString(1), r.GetString(2), DateOnly.FromDateTime(r.GetDateTime(3)), r.GetGuid(4), r.GetGuid(5), r.GetString(6).Trim(), seal));
            }
        }
        if (heads.Count > MaxDocuments) throw new ReportTooLargeException();
        var linesByDoc = new Dictionary<Guid, List<SealedLineRow>>();
        if (heads.Count > 0)
        {
            await using var cmd = new NpgsqlCommand($@"
SELECT l.{CL.DocumentId}, l.{CL.LineNo}, l.{CL.ItemId}, l.{CL.UnitId}, l.{CL.Quantity}, l.{CL.WarehouseId}, l.{CDS.LineNet}, l.{CDS.PricingSnapshot}::text, l.{CDS.PricingHash}, i.{IT.GroupId}
FROM {CL.Table} l LEFT JOIN {IT.Table} i ON i.{IT.Id} = l.{CL.ItemId}
WHERE l.{CL.DocumentId} = ANY(@ids)
ORDER BY l.{CL.DocumentId}, l.{CL.LineNo}", conn, tx);
            cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = heads.Select(h => h.Id).ToArray() });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0);
                if (!linesByDoc.TryGetValue(id, out var list)) linesByDoc[id] = list = [];
                list.Add(new SealedLineRow(r.GetInt32(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetGuid(9)));
            }
        }
        await tx.CommitAsync(ct);

        var lines = new List<MovementLine>();
        var unverified = new List<Guid>();
        var included = 0;
        foreach (var h in heads)
        {
            var verified = DocumentSnapshotVerifier.VerifyLines(h.DocType, h.Seal, linesByDoc.GetValueOrDefault(h.Id) ?? [], ct);
            if (verified is null) { unverified.Add(h.Id); continue; }
            var any = false;
            foreach (var v in verified)
            {
                if (q.ItemId is { } it && v.ItemId != it) continue;
                if (q.ItemGroupId is { } g && v.LiveItemGroupId != g) continue;
                if (q.WarehouseIds.Count > 0 && (v.WarehouseId is null || !q.WarehouseIds.Contains(v.WarehouseId.Value))) continue;
                any = true;
                lines.Add(new MovementLine(h.Id, h.DocType, h.Number, h.Date, h.Branch, h.Party, h.Currency, v.LineNo, v.ItemId, v.UnitId, v.LiveItemGroupId, v.WarehouseId, v.Quantity, v.Net, v.Tax, v.Gross));
            }
            if (any) included++;
        }
        return new DocumentMovementView(q, DocumentMovementCalculator.Order(lines), DocumentMovementCalculator.Totals(lines), unverified.Count == 0, [.. unverified.Order()], included);
    }

    private static void Bind(NpgsqlCommand cmd, DocumentMovementQuery q)
    {
        cmd.Parameters.Add(new NpgsqlParameter("types", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = TypesOf(q).ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = q.From.ToDateTime(TimeOnly.MinValue) });
        cmd.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = q.To.ToDateTime(TimeOnly.MinValue) });
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)q.BranchId ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("party", NpgsqlDbType.Uuid) { Value = (object?)q.PartyId ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("item", NpgsqlDbType.Uuid) { Value = (object?)q.ItemId ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("group", NpgsqlDbType.Uuid) { Value = (object?)q.ItemGroupId ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("wh", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.WarehouseIds.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.CommercialBranches is null ? DBNull.Value : q.CommercialBranches.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("ptypes", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = PurchaseDocumentTypes.All.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("pbranches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.PurchaseBranches is null ? DBNull.Value : q.PurchaseBranches.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("stypes", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = SalesDocumentTypes.All.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("sbranches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.SalesBranches is null ? DBNull.Value : q.SalesBranches.ToArray() });
    }
}

/// <summary>The report exceeds the documented bound (mapped to <c>409 report_too_large</c>); never a silent truncation.</summary>
public sealed class ReportTooLargeException : Exception { }
