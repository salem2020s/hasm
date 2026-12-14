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
/// The due-date columns exist only with the P-TERMS migration (owner-authorized 2026-12-11, docs/PHASE-3.17-DUE-DATE-MIGRATION-AUTHORIZATION-PACKAGE.md), so this reader cannot run against a database without it.
/// </summary>
public sealed class OpenItemReader(CompanyDatabaseResolver resolver, IOpenItemAllocations allocations)
{
    /// <summary>Approved documents of <paramref name="documentTypes"/>, optionally of one party and/or branch, ordered by due date (no due date last), then number, then id (deterministic). An inconsistent row raises <see cref="OpenItemException"/>.</summary>
    public Task<IReadOnlyList<OpenItem>> ListAsync(Guid companyId, IReadOnlyCollection<string> documentTypes, Guid? partyId = null, Guid? branchId = null, CancellationToken ct = default) =>
        ListAsync(companyId, documentTypes, partyId, branchId, null, ct);

    /// <summary><paramref name="visibleBranches"/> (null = every branch) is applied IN SQL before any row is materialized or validated, so a broken row of a branch the caller cannot see never reaches the caller (V-19).</summary>
    public async Task<IReadOnlyList<OpenItem>> ListAsync(Guid companyId, IReadOnlyCollection<string> documentTypes, Guid? partyId, Guid? branchId, IReadOnlyCollection<Guid>? visibleBranches, CancellationToken ct = default)
    {
        if (documentTypes.Count == 0 || visibleBranches is { Count: 0 }) return [];
        var rows = new List<OpenItem>();
        await using (var conn = await resolver.OpenAsync(companyId, ct))
        {
            await using var q = new NpgsqlCommand(
                $"SELECT {CD.Id}, {CD.DocType}, {CDA.OfficialNumber}, {CD.PartyId}, {CD.BranchId}, {CD.Currency}, {CD.DocumentDate}, {DD.DueDate}, {CDA.TotalGross} FROM {CD.Table} " +
                $"WHERE {CD.Status} = 3 AND {CD.DocType} = ANY(@types) AND {CDA.TotalGross} IS NOT NULL AND (@party::uuid IS NULL OR {CD.PartyId} = @party) AND (@branch::uuid IS NULL OR {CD.BranchId} = @branch) AND (@visible::uuid[] IS NULL OR {CD.BranchId} = ANY(@visible)) " +
                $"ORDER BY {DD.DueDate} NULLS LAST, {CDA.OfficialNumber}, {CD.Id}", conn);
            q.Parameters.AddWithValue("types", documentTypes.ToArray());
            q.Parameters.Add(new NpgsqlParameter("party", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)partyId ?? DBNull.Value });
            q.Parameters.Add(new NpgsqlParameter("branch", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            q.Parameters.Add(new NpgsqlParameter("visible", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = visibleBranches is null ? DBNull.Value : visibleBranches.ToArray() });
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

    /// <summary>
    /// One page of the items with an open amount above zero, filtered, ordered, counted and paged IN SQL (V-19). Only rows of <paramref name="visibleBranches"/> (null = all) are ever read, so a broken row of a hidden branch can neither fail
    /// the read nor be counted. A broken VISIBLE row (anywhere in the filtered set, not only on the page) still fails closed with <see cref="OpenItemException"/>. <c>Total</c> is exact, also for a page past the end.
    /// Falls back to the in-memory read when the allocation source cannot be expressed in SQL.
    /// </summary>
    public async Task<(IReadOnlyList<OpenItem> Items, long Total)> PageOpenAsync(Guid companyId, IReadOnlyCollection<string> documentTypes, Guid? partyId, Guid? branchId, IReadOnlyCollection<Guid>? visibleBranches, int offset, int limit, CancellationToken ct = default)
    {
        if (documentTypes.Count == 0 || visibleBranches is { Count: 0 }) return ([], 0);
        var allocatedSql = allocations.AllocatedSql($"d.{CD.Id}");
        if (allocatedSql is null)
        {
            var all = (await ListAsync(companyId, documentTypes, partyId, branchId, visibleBranches, ct)).Where(i => i.OpenAmount > 0m).ToList();
            return ([.. all.Skip(offset).Take(limit)], all.Count);
        }
        var cte = $"WITH b AS (SELECT d.{CD.Id} AS id, d.{CD.DocType} AS doc_type, d.{CDA.OfficialNumber} AS num, d.{CD.PartyId} AS party, d.{CD.BranchId} AS branch, d.{CD.Currency} AS cur, d.{CD.DocumentDate} AS doc_date, d.{DD.DueDate} AS due, d.{CDA.TotalGross} AS gross, {allocatedSql} AS alloc " +
            $"FROM {CD.Table} d " +
            $"WHERE d.{CD.Status} = 3 AND d.{CD.DocType} = ANY(@types) AND d.{CDA.TotalGross} IS NOT NULL AND (@party::uuid IS NULL OR d.{CD.PartyId} = @party) AND (@branch::uuid IS NULL OR d.{CD.BranchId} = @branch) AND (@visible::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@visible))), " +
            "x AS (SELECT *, (cur IS NULL OR length(btrim(cur)) <> 3 OR gross < 0 OR alloc IS NULL OR alloc < 0 OR alloc > gross) AS broken FROM b) ";
        await using var conn = await resolver.OpenAsync(companyId, ct);
        // V-19 follow-up: the statistics and the page are read under ONE snapshot, so a concurrent allocation can never make Total and the page disagree (this method issues no writes; the transaction is plain RepeatableRead, not declared READ ONLY)
        await using var snapshot = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        void Bind(NpgsqlCommand q)
        {
            q.Parameters.AddWithValue("types", documentTypes.ToArray());
            q.Parameters.Add(new NpgsqlParameter("party", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)partyId ?? DBNull.Value });
            q.Parameters.Add(new NpgsqlParameter("branch", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            q.Parameters.Add(new NpgsqlParameter("visible", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = visibleBranches is null ? DBNull.Value : visibleBranches.ToArray() });
        }
        long total; Guid? brokenId;
        await using (var s = new NpgsqlCommand(cte + "SELECT count(*) FILTER (WHERE NOT broken AND gross - alloc > 0), (SELECT id FROM x WHERE broken ORDER BY due NULLS LAST, num, id LIMIT 1) FROM x", conn, snapshot))
        {
            Bind(s);
            await using var r = await s.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            total = r.GetInt64(0); brokenId = r.IsDBNull(1) ? null : r.GetGuid(1);
        }
        if (brokenId is { } bad) throw new OpenItemException("open_item_inconsistent", bad);
        var items = new List<OpenItem>();
        if (offset < total)
        {
            await using var q = new NpgsqlCommand(cte + "SELECT id, doc_type, num, party, branch, cur, doc_date, due, gross, alloc FROM x WHERE gross - alloc > 0 ORDER BY due NULLS LAST, num, id OFFSET @off LIMIT @lim", conn, snapshot);
            Bind(q); q.Parameters.AddWithValue("off", offset); q.Parameters.AddWithValue("lim", limit);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var item = new OpenItem(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetGuid(3), r.GetGuid(4), r.GetString(5).Trim(), DateOnly.FromDateTime(r.GetDateTime(6)),
                    r.IsDBNull(7) ? null : DateOnly.FromDateTime(r.GetDateTime(7)), r.GetDecimal(8), r.GetDecimal(9));
                if (OpenItemRules.Check(item) is { } code) throw new OpenItemException(code, item.DocumentId);
                items.Add(item);
            }
        }
        await snapshot.CommitAsync(ct);
        return (items, total);
    }
}

/// <summary>An open item broke a rule (fail closed): the stable code and the document.</summary>
public sealed class OpenItemException(string code, Guid documentId) : Exception(code)
{
    public string Code { get; } = code;
    public Guid DocumentId { get; } = documentId;
}
