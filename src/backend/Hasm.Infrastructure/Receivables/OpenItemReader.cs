using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentDueDate;

namespace Hasm.Infrastructure.Receivables;

/// <summary>
/// READ-ONLY open-item read model (Phase 3.17 R1). Lists the APPROVED documents of the receivable or payable types the CALLER names (none is registered in production today, so an empty list of types gives an empty result: inert),
/// with the sealed gross total, the sealed due date (null when none is sealed) and the allocated total of <see cref="IOpenItemAllocations"/>. It writes nothing, creates no journal, no allocation and no balance.
/// <b>No authorization here by design:</b> the permission wrapper (company.receivables.read family, none in any preset) is a later step that needs the permission catalog and classification pins.
/// The due-date columns exist only with the P-TERMS migration (branch-only, NOT AUTHORIZED, docs/PHASE-3.17-DUE-DATE-MIGRATION-AUTHORIZATION-PACKAGE.md), so this reader cannot run against a database without it.
/// </summary>
public sealed class OpenItemReader(CompanyDatabaseResolver resolver, IOpenItemAllocations allocations)
{
    /// <summary>Approved documents of <paramref name="documentTypes"/>, optionally of one party and/or branch, ordered by due date (no due date last), then number, then id (deterministic). An inconsistent row raises <see cref="OpenItemException"/>.</summary>
    public async Task<IReadOnlyList<OpenItem>> ListAsync(Guid companyId, IReadOnlyCollection<string> documentTypes, Guid? partyId = null, Guid? branchId = null, CancellationToken ct = default)
    {
        if (documentTypes.Count == 0) return [];
        var rows = new List<OpenItem>();
        await using (var conn = await resolver.OpenAsync(companyId, ct))
        {
            await using var q = new NpgsqlCommand(
                $"SELECT {CD.Id}, {CD.DocType}, {CDA.OfficialNumber}, {CD.PartyId}, {CD.BranchId}, {CD.Currency}, {CD.DocumentDate}, {DD.DueDate}, {CDA.TotalGross} FROM {CD.Table} " +
                $"WHERE {CD.Status} = 3 AND {CD.DocType} = ANY(@types) AND {CDA.TotalGross} IS NOT NULL AND (@party::uuid IS NULL OR {CD.PartyId} = @party) AND (@branch::uuid IS NULL OR {CD.BranchId} = @branch) " +
                $"ORDER BY {DD.DueDate} NULLS LAST, {CDA.OfficialNumber}, {CD.Id}", conn);
            q.Parameters.AddWithValue("types", documentTypes.ToArray());
            q.Parameters.Add(new NpgsqlParameter("party", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)partyId ?? DBNull.Value });
            q.Parameters.Add(new NpgsqlParameter("branch", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                rows.Add(new OpenItem(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetGuid(3), r.GetGuid(4), r.GetString(5).Trim(), DateOnly.FromDateTime(r.GetDateTime(6)),
                    r.IsDBNull(7) ? null : DateOnly.FromDateTime(r.GetDateTime(7)), r.GetDecimal(8), 0m));
        }
        var totals = await allocations.TotalsAsync(companyId, [.. rows.Select(x => x.DocumentId)], ct);
        var result = new List<OpenItem>(rows.Count);
        foreach (var row in rows)
        {
            var item = row with { Allocated = totals.TryGetValue(row.DocumentId, out var a) ? a : 0m };
            if (OpenItemRules.Check(item) is { } code) throw new OpenItemException(code, item.DocumentId);
            result.Add(item);
        }
        return result;
    }
}

/// <summary>An open item broke a rule (fail closed): the stable code and the document.</summary>
public sealed class OpenItemException(string code, Guid documentId) : Exception(code)
{
    public string Code { get; } = code;
    public Guid DocumentId { get; } = documentId;
}
