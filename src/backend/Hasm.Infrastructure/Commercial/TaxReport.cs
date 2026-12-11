using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Taxes;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;

namespace Hasm.Infrastructure.Commercial;

// Phase 3.23 slice (b) (docs/PHASE-3.23.md, roadmap OD-8 default): the tax report over the SEALED tax snapshots of APPROVED commercial documents. READ-ONLY: no table, migration or permission is added and nothing is posted or recomputed
// from today's rules; every figure is a value stored in a document's own snapshot (SRS 6.3). A snapshot that fails its integrity check (its content hash equal to the stored hash column, and the hash and recalculation verification) is NEVER summed: it is counted and listed as excluded.

/// <summary>Totals keyed by document type, document currency, tax, treatment and rate. Currencies are never added together (no rate is invented here) and returns are not netted against invoices (that treatment is an open question in docs/PHASE-3.23.md): each document type is its own group.</summary>
public sealed record TaxReportRow(string DocType, string Currency, Guid TaxId, string TaxCode, TaxTreatment Treatment, decimal RatePercent, int Documents, decimal Base, decimal Amount);

/// <summary>Per document type and currency: the net, tax and gross totals of the included documents (the document-level snapshot totals; they reconcile to the sum of the tax rows plus untaxed lines).</summary>
public sealed record TaxReportTotal(string DocType, string Currency, int Documents, decimal Net, decimal Tax, decimal Gross);

public sealed record TaxReportView(DateOnly From, DateOnly To, IReadOnlyList<TaxReportRow> Rows, IReadOnlyList<TaxReportTotal> Totals, int IncludedDocuments, IReadOnlyList<Guid> ExcludedDocumentIds);

public sealed class TaxReportService(CompanyDatabaseResolver resolver)
{
    /// <param name="branches">null = every branch; otherwise only these branches.</param>
    /// <param name="purchaseBranches">null = purchase documents on every branch; otherwise only on these branches.</param>
    public async Task<TaxReportView> ReportAsync(Guid companyId, DateOnly from, DateOnly to, Guid? branchId, string? docType, IReadOnlyList<Guid>? branches, IReadOnlyList<Guid>? purchaseBranches, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using var cmd = new NpgsqlCommand($@"
SELECT d.{CD.Id}, d.{CD.DocType}, d.{CD.Currency}, d.{CDA.TaxSnapshot}::text, d.{CDA.TaxHash}
FROM {CD.Table} d
WHERE d.{CD.Status} = 3 AND d.{CDA.TaxSnapshot} IS NOT NULL AND d.{CD.DocumentDate} >= @from AND d.{CD.DocumentDate} <= @to
  AND (@branch::uuid IS NULL OR d.{CD.BranchId} = @branch)
  AND (@type::text IS NULL OR d.{CD.DocType} = @type)
  AND (@branches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@branches))
  AND (NOT (d.{CD.DocType} = ANY(@ptypes)) OR @pbranches::uuid[] IS NULL OR d.{CD.BranchId} = ANY(@pbranches))
ORDER BY d.{CD.DocumentDate}, d.{CD.Id}", conn, tx);
        cmd.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = from.ToDateTime(TimeOnly.MinValue) });
        cmd.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = to.ToDateTime(TimeOnly.MinValue) });
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("type", NpgsqlDbType.Varchar) { Value = (object?)docType ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = branches is null ? DBNull.Value : branches.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("ptypes", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = PurchaseDocumentTypes.All.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("pbranches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = purchaseBranches is null ? DBNull.Value : purchaseBranches.ToArray() });
        var rows = new Dictionary<(string, string, Guid, string, TaxTreatment, decimal), (int Docs, decimal Base, decimal Amount)>();
        var totals = new Dictionary<(string, string), (int Docs, decimal Net, decimal Tax, decimal Gross)>();
        var excluded = new List<Guid>(); var included = 0;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0); var type = r.GetString(1); var cur = r.GetString(2).Trim();
                TaxSnapshot? snap = null;
                try { snap = JsonSerializer.Deserialize<TaxSnapshot>(r.GetString(3)); } catch (JsonException) { }
                var storedHash = r.IsDBNull(4) ? null : r.GetString(4).Trim();
                if (snap is null || !string.Equals(snap.ContentHash, storedHash, StringComparison.Ordinal) || !TaxSnapshots.Verify(snap, ct)) { excluded.Add(id); continue; }
                included++;
                foreach (var t in snap.Result.TotalsByTax)
                {
                    var k = (type, cur, t.TaxId, t.Code, t.Treatment, t.RatePercent);
                    var o = rows.GetValueOrDefault(k);
                    rows[k] = (o.Docs + 1, o.Base + t.Base, o.Amount + t.Amount);
                }
                var tk = (type, cur); var to2 = totals.GetValueOrDefault(tk);
                totals[tk] = (to2.Docs + 1, to2.Net + snap.Result.TotalNet, to2.Tax + snap.Result.TotalTax, to2.Gross + snap.Result.TotalGross);
            }
        await tx.CommitAsync(ct);
        return new TaxReportView(from, to,
            [.. rows.OrderBy(x => x.Key.Item1, StringComparer.Ordinal).ThenBy(x => x.Key.Item2, StringComparer.Ordinal).ThenBy(x => x.Key.Item4, StringComparer.Ordinal).ThenBy(x => x.Key.Item6)
                .Select(x => new TaxReportRow(x.Key.Item1, x.Key.Item2, x.Key.Item3, x.Key.Item4, x.Key.Item5, x.Key.Item6, x.Value.Docs, x.Value.Base, x.Value.Amount))],
            [.. totals.OrderBy(x => x.Key.Item1, StringComparer.Ordinal).ThenBy(x => x.Key.Item2, StringComparer.Ordinal).Select(x => new TaxReportTotal(x.Key.Item1, x.Key.Item2, x.Value.Docs, x.Value.Net, x.Value.Tax, x.Value.Gross))],
            included, excluded);
    }
}

/// <summary>
/// Authorized entry point. Needs the company-wide <c>company.tax.view</c> (the tax configuration view) AND <c>company.commercialdocs.view</c>; the document view is branch-scoped (a branch viewer sees only its branches) and purchase documents additionally need
/// <c>company.purchasing.view</c> on their branch, exactly like the document list. Permissions are re-read on every call.
/// </summary>
public sealed class TaxReportManagementService(AccessService access, TaxReportService report)
{
    public async Task<ConfigResult<TaxReportView>> ReportAsync(Guid userId, Guid companyId, DateOnly from, DateOnly to, Guid? branchId, string? docType, CancellationToken ct = default)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366 * 5) return ConfigResult<TaxReportView>.Invalid([new("to", "invalid_range")]);
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.Has(PermissionCatalog.Codes.TaxView, ScopeTarget.Company)) return ConfigResult<TaxReportView>.Fail(ConfigStatus.Forbidden, "forbidden");
        IReadOnlyList<Guid>? allowed = null;
        if (!eff.Has(PermissionCatalog.Codes.CommercialView, ScopeTarget.Company))
        {
            allowed = [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.CommercialView)).Select(g => g.ScopeId!.Value).Distinct()];
            if (allowed.Count == 0) return ConfigResult<TaxReportView>.Fail(ConfigStatus.Forbidden, "forbidden");
        }
        IReadOnlyList<Guid>? purchase = null;
        if (!eff.Has(PermissionCatalog.Codes.PurchasingView, ScopeTarget.Company))
            purchase = [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.PurchasingView)).Select(g => g.ScopeId!.Value).Distinct()];
        return ConfigResult<TaxReportView>.Ok(await report.ReportAsync(companyId, from, to, branchId, docType, allowed, purchase, ct));
    }
}
