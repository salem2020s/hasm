using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DocumentReports;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using SH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesDocumentHeader;

namespace Hasm.Infrastructure.DailyTransactions;

/// <summary>
/// Phase 3.13 (LW-M14/M-B): the daily transaction report. READ-ONLY, one RepeatableRead read transaction. The totals of an APPROVED document are the sealed, VERIFIED values (the same verification as the movement report, <see cref="DocumentSnapshotVerifier"/>); a document failing
/// verification is not listed or counted and is named in <c>UnverifiedDocumentIds</c> (<c>Complete = false</c>). A non-approved document is listed only when the status filter asks, marked provisional, with null totals, and never contributes to the summary.
/// Authorization restrictions run inside the query, before totals.
/// </summary>
public sealed class DailyTransactionService(CompanyDatabaseResolver resolver)
{
    public const int MaxDocuments = 50_000;

    private static short? StatusCode(DailyStatusFilter s) => s switch { DailyStatusFilter.Approved => 3, DailyStatusFilter.Draft => 1, DailyStatusFilter.Submitted => 2, DailyStatusFilter.Rejected => 4, DailyStatusFilter.Cancelled => 5, _ => null };

    /// <summary>The types read: the filtered one, else the four invoice/return types; a representative filter keeps sales types only.</summary>
    public static IReadOnlyList<string> TypesOf(DailyTransactionQuery q) =>
        q.DocType is not null ? [q.DocType] : q.RepresentativeId is not null ? DailyTransactionTypes.Sales : DailyTransactionTypes.All;

    private sealed record Head(Guid Id, string DocType, string? Number, DateOnly Date, Guid Branch, Guid Party, string Currency, CommercialStatus Status, DocumentSnapshotVerifier.DocumentSeal Seal);

    public async Task<DailyTransactionView> ReadAsync(Guid companyId, DailyTransactionQuery q, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var heads = new List<Head>();
        await using (var cmd = new NpgsqlCommand($@"
SELECT d.{CD.Id}, d.{CD.DocType}, d.{CDA.OfficialNumber}, d.{CD.DocumentDate}, d.{CD.BranchId}, d.{CD.PartyId}, d.{CD.Currency}, d.{CD.Status},
       CASE WHEN d.{CD.Status} = 3 THEN d.{CDA.TaxSnapshot}::text END, CASE WHEN d.{CD.Status} = 3 THEN d.{CDA.TaxHash} END, d.{CDA.TotalNet}, d.{CDA.TotalTax}, d.{CDA.TotalGross}
FROM {CD.Table} d
WHERE d.{CD.DocType} = ANY(@types) AND d.{CD.DocumentDate} >= @from AND d.{CD.DocumentDate} <= @to
  AND (@status::smallint IS NULL OR d.{CD.Status} = @status)
  AND (@branch::uuid IS NULL OR d.{CD.BranchId} = @branch)
  AND (@party::uuid IS NULL OR d.{CD.PartyId} = @party)
  AND (@branches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@branches))
  AND (NOT (d.{CD.DocType} = ANY(@ptypes)) OR @pbranches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@pbranches))
  AND (NOT (d.{CD.DocType} = ANY(@stypes)) OR @sbranches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@sbranches))
  AND (@rep::uuid IS NULL OR EXISTS (SELECT 1 FROM {SH.Table} h WHERE h.{SH.DocumentId} = d.{CD.Id} AND h.{SH.RepresentativeId} = @rep))
  AND (cardinality(@wh::uuid[]) = 0 OR EXISTS (SELECT 1 FROM {CL.Table} l WHERE l.{CL.DocumentId} = d.{CD.Id} AND l.{CL.WarehouseId} = ANY(@wh)))
ORDER BY d.{CD.DocumentDate}, d.{CDA.OfficialNumber} NULLS LAST, d.{CD.Id}
LIMIT {MaxDocuments + 1}", conn, tx))
        {
            cmd.Parameters.Add(new NpgsqlParameter("types", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = TypesOf(q).ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = q.From.ToDateTime(TimeOnly.MinValue) });
            cmd.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = q.To.ToDateTime(TimeOnly.MinValue) });
            cmd.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Smallint) { Value = StatusCode(q.Status) is { } s ? s : DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)q.BranchId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("party", NpgsqlDbType.Uuid) { Value = (object?)q.PartyId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("rep", NpgsqlDbType.Uuid) { Value = (object?)q.RepresentativeId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("wh", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.WarehouseIds.ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.CommercialBranches is null ? DBNull.Value : q.CommercialBranches.ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("ptypes", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = PurchaseDocumentTypes.All.ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("pbranches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.PurchaseBranches is null ? DBNull.Value : q.PurchaseBranches.ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("stypes", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = SalesDocumentTypes.All.ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("sbranches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.SalesBranches is null ? DBNull.Value : q.SalesBranches.ToArray() });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var seal = new DocumentSnapshotVerifier.DocumentSeal(r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : r.GetDecimal(10), r.IsDBNull(11) ? null : r.GetDecimal(11), r.IsDBNull(12) ? null : r.GetDecimal(12));
                heads.Add(new Head(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), DateOnly.FromDateTime(r.GetDateTime(3)), r.GetGuid(4), r.GetGuid(5), r.GetString(6).Trim(), (CommercialStatus)r.GetInt16(7), seal));
            }
        }
        if (heads.Count > MaxDocuments) throw new ReportTooLargeException();
        var linesByDoc = new Dictionary<Guid, List<SealedLineRow>>();
        var approvedIds = heads.Where(h => h.Status == CommercialStatus.Approved).Select(h => h.Id).ToArray();
        if (approvedIds.Length > 0)
        {
            await using var cmd = new NpgsqlCommand($@"
SELECT l.{CL.DocumentId}, l.{CL.LineNo}, l.{CL.ItemId}, l.{CL.UnitId}, l.{CL.Quantity}, l.{CL.WarehouseId}, l.{CDS.LineNet}, l.{CDS.PricingSnapshot}::text, l.{CDS.PricingHash}
FROM {CL.Table} l WHERE l.{CL.DocumentId} = ANY(@ids) ORDER BY l.{CL.DocumentId}, l.{CL.LineNo}", conn, tx);
            cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = approvedIds });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0);
                if (!linesByDoc.TryGetValue(id, out var list)) linesByDoc[id] = list = [];
                list.Add(new SealedLineRow(r.GetInt32(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), null));
            }
        }
        await tx.CommitAsync(ct);

        var documents = new List<DailyDocument>(); var unverified = new List<Guid>(); var provisional = 0;
        foreach (var h in heads)
        {
            var family = DailyTransactionTypes.FamilyOf(h.DocType);
            if (h.Status != CommercialStatus.Approved)
            {
                provisional++;
                documents.Add(new DailyDocument(h.Id, h.DocType, family, h.Number, h.Date, h.Branch, h.Party, h.Currency, DailyTransactionCalculator.StatusLabel(h.Status), true, null, null, null));
                continue;
            }
            var verified = DocumentSnapshotVerifier.VerifyLines(h.DocType, h.Seal, linesByDoc.GetValueOrDefault(h.Id) ?? [], ct);
            if (verified is null) { unverified.Add(h.Id); continue; }
            documents.Add(new DailyDocument(h.Id, h.DocType, family, h.Number, h.Date, h.Branch, h.Party, h.Currency, "approved", false, verified.Sum(v => v.Net), verified.Sum(v => v.Tax), verified.Sum(v => v.Gross)));
        }
        return new DailyTransactionView(q, DailyTransactionCalculator.Order(documents), DailyTransactionCalculator.Summarize(documents), unverified.Count == 0, [.. unverified.Order()], provisional);
    }
}

/// <summary>
/// Authorized entry point: the same permissions as the movement report (commercial view per branch and the purchasing / sales view per branch). A representative filter applies to sales documents only: with a purchase <c>docType</c> it is a
/// validation error (<c>representativeId</c>), with no <c>docType</c> it selects sales documents (D-048 assumption).
/// </summary>
public sealed class DailyTransactionManagementService(AccessService access, DailyTransactionService service)
{
    public async Task<ConfigResult<DailyTransactionView>> ReadAsync(Guid userId, Guid companyId, DailyTransactionQuery q, CancellationToken ct = default)
    {
        if (q.To < q.From || q.To.DayNumber - q.From.DayNumber > 366 * 5) return ConfigResult<DailyTransactionView>.Invalid([new("to", "invalid_range")]);
        if (q.DocType is not null && !DailyTransactionTypes.All.Contains(q.DocType)) return ConfigResult<DailyTransactionView>.Invalid([new("docType", "invalid_doc_type")]);
        if (q.RepresentativeId is not null && q.DocType is not null && !SalesDocumentTypes.IsSalesType(q.DocType)) return ConfigResult<DailyTransactionView>.Invalid([new("representativeId", "representative_applies_to_sales_only")]);
        var family = q.DocType is null ? (q.RepresentativeId is not null ? "sales" : null) : DailyTransactionTypes.FamilyOf(q.DocType);
        var scope = await DocumentReportScope.ResolveAsync(access, userId, companyId, family, ct);
        if (scope is null) return ConfigResult<DailyTransactionView>.Fail(ConfigStatus.Forbidden, "forbidden");
        try { return ConfigResult<DailyTransactionView>.Ok(await service.ReadAsync(companyId, q with { CommercialBranches = scope.Commercial, PurchaseBranches = scope.Purchase, SalesBranches = scope.Sales }, ct)); }
        catch (ReportTooLargeException) { return ConfigResult<DailyTransactionView>.Fail(ConfigStatus.Conflict, "report_too_large"); }
    }
}
