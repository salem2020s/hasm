using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Npgsql;
using NpgsqlTypes;
using Ac = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using B = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using BS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using CCe = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostCenter;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using FY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear;
using IG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemGroup;
using It = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Lookup;

/// <summary>
/// Read-only PostgreSQL source of <see cref="EntityLookupService"/> (read queries over existing tables only; no migration, no new privilege). Every restriction of <see cref="LookupRestriction"/> is part of the WHERE clause, so a row the caller may not see is never read,
/// counted or labelled. Search is a literal, case-insensitive substring (<see cref="ListPaging.LikeClause"/>); every value is a parameter; names are the opaque schema constants. The search also matches the names, which are not part of the label sort key.
/// </summary>
public sealed class PostgresEntityLookupStore(CompanyDatabaseResolver resolver) : IEntityLookupStore
{
    private sealed record Spec(string From, string Id, string Sort, string Code, string NameAr, string NameEn, string Detail, string[] Search, string Fixed, Func<LookupRestriction, string> Restrict);

    private static string Arr(string column, string param) => $"({param}::uuid[] IS NULL OR {column} = ANY({param}))";
    private static string Br(string column) => $"(@sb::uuid IS NULL OR {column} = @sb)";

    private static Spec For(EntityLookupKind kind) => kind switch
    {
        EntityLookupKind.Branch => new($"{B.Table} x", $"x.{B.Id}", $"x.{B.Code}", $"x.{B.Code}", $"x.{B.NameAr}", $"x.{B.NameEn}", "NULL::text", [$"x.{B.Code}", $"x.{B.NameAr}", $"x.{B.NameEn}"], "TRUE",
            r => Arr($"x.{B.Id}", "@primary") + " AND " + Br($"x.{B.Id}")),
        EntityLookupKind.Warehouse => new($"{W.Table} x", $"x.{W.Id}", $"x.{W.Code}", $"x.{W.Code}", $"x.{W.NameAr}", $"x.{W.NameEn}", "NULL::text", [$"x.{W.Code}", $"x.{W.NameAr}", $"x.{W.NameEn}"], "TRUE",
            r => Arr($"x.{W.Id}", "@primary") + " AND " + Br($"x.{W.BranchId}")),
        EntityLookupKind.Party => new($"{LP.Table} x", $"x.{LP.Id}", $"x.{LP.Code}", $"x.{LP.Code}", $"x.{LP.DisplayName}", $"x.{LP.DisplayName}", "NULL::text", [$"x.{LP.Code}", $"x.{LP.DisplayName}"], "TRUE", _ => "TRUE"),
        EntityLookupKind.Item => new($"{It.Table} x", $"x.{It.Id}", $"x.{It.Code}", $"x.{It.Code}", $"x.{It.NameAr}", $"x.{It.NameEn}", "NULL::text", [$"x.{It.Code}", $"x.{It.NameAr}", $"x.{It.NameEn}"], "TRUE", _ => "TRUE"),
        EntityLookupKind.ItemGroup => new($"{IG.Table} x", $"x.{IG.Id}", $"x.{IG.Code}", $"x.{IG.Code}", $"x.{IG.NameAr}", $"x.{IG.NameEn}", "NULL::text", [$"x.{IG.Code}", $"x.{IG.NameAr}", $"x.{IG.NameEn}"], "TRUE", _ => "TRUE"),
        EntityLookupKind.Account => new($"{Ac.Table} x", $"x.{Ac.Id}", $"x.{Ac.Code}", $"x.{Ac.Code}", $"x.{Ac.NameAr}", $"x.{Ac.NameEn}", "NULL::text", [$"x.{Ac.Code}", $"x.{Ac.NameAr}", $"x.{Ac.NameEn}"], "TRUE", _ => "TRUE"),
        EntityLookupKind.CostCenter => new($"{CCe.Table} x", $"x.{CCe.Id}", $"x.{CCe.Code}", $"x.{CCe.Code}", $"x.{CCe.NameAr}", $"x.{CCe.NameEn}", "NULL::text", [$"x.{CCe.Code}", $"x.{CCe.NameAr}", $"x.{CCe.NameEn}"], "TRUE", _ => "TRUE"),
        EntityLookupKind.FiscalYear => new($"{FY.Table} x", $"x.{FY.Id}", $"to_char(x.{FY.StartDate}, 'YYYY-MM-DD')", $"x.{FY.Name}", $"x.{FY.Name}", $"x.{FY.Name}", "NULL::text", [$"x.{FY.Name}"], "TRUE", _ => "TRUE"),
        // bank accounts (kind 2): the branches the caller holds the cash account view on, or all of them for the company-wide reconciliation viewer; the account NUMBER, bank name and cipher are never selected
        EntityLookupKind.BankAccount => new($"{CA.Table} x", $"x.{CA.Id}", $"x.{CA.Code}", $"x.{CA.Code}", $"x.{CA.NameAr}", $"x.{CA.NameEn}", "NULL::text", [$"x.{CA.Code}", $"x.{CA.NameAr}", $"x.{CA.NameEn}"], $"x.{CA.Kind} = 2",
            r => "(@recon OR " + Arr($"x.{CA.BranchId}", "@primary") + ") AND " + Br($"x.{CA.BranchId}")),
        EntityLookupKind.BankSession => new($"{BS.Table} x JOIN {CA.Table} a ON a.{CA.Id} = x.{BS.BankAccountId}", $"x.{BS.Id}", $"to_char(x.{BS.OpenedAtUtc} AT TIME ZONE 'UTC', 'YYYY-MM-DD\"T\"HH24:MI:SS.US')", $"a.{CA.Code}", $"a.{CA.NameAr}", $"a.{CA.NameEn}", $"to_char(x.{BS.OpenedAtUtc} AT TIME ZONE 'UTC', 'YYYY-MM-DD')",
            [$"a.{CA.Code}", $"a.{CA.NameAr}", $"a.{CA.NameEn}"], "TRUE", _ => "TRUE"),
        // documents: the same rule as the commercial document list (commercial view per branch, plus the purchasing or sales view per branch for those families)
        EntityLookupKind.Document => new($"{CD.Table} x", $"x.{CD.Id}", $"to_char(x.{CD.DocumentDate}, 'YYYY-MM-DD')", $"x.{CDA.OfficialNumber}", $"x.{CD.DocType}", $"x.{CD.DocType}", $"to_char(x.{CD.DocumentDate}, 'YYYY-MM-DD')", [$"x.{CDA.OfficialNumber}", $"x.{CD.DocType}"], "TRUE",
            r => Arr($"x.{CD.BranchId}", "@primary") + " AND " + Br($"x.{CD.BranchId}")
               + $" AND (NOT (x.{CD.DocType} = ANY(@ptypes)) OR @purchase::uuid[] IS NULL OR x.{CD.BranchId} = ANY(@purchase))"
               + $" AND (NOT (x.{CD.DocType} = ANY(@stypes)) OR @sales::uuid[] IS NULL OR x.{CD.BranchId} = ANY(@sales))"),
        _ => throw new NotSupportedException("kind has no lookup source"),
    };

    public async Task<IReadOnlyList<LookupRow>> QueryAsync(Guid companyId, LookupQuery q, CancellationToken ct)
    {
        var s = For(q.Kind);
        var desc = EntityLookupKinds.Descending(q.Kind);
        var dir = desc ? "DESC" : "ASC";
        var cmpOp = desc ? "<" : ">";
        var where = new List<string> { s.Fixed, s.Restrict(q.Restriction) };
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var cmd = new NpgsqlCommand { Connection = conn };
        cmd.Parameters.Add(new NpgsqlParameter("primary", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.Restriction.Primary is null ? DBNull.Value : q.Restriction.Primary.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("purchase", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.Restriction.Purchase is null ? DBNull.Value : q.Restriction.Purchase.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("sales", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.Restriction.Sales is null ? DBNull.Value : q.Restriction.Sales.ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("sb", NpgsqlDbType.Uuid) { Value = (object?)q.Restriction.ScopeBranch ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("recon", NpgsqlDbType.Boolean) { Value = q.Restriction.BankViaReconciliation });
        if (q.Kind == EntityLookupKind.Document)
        {
            cmd.Parameters.Add(new NpgsqlParameter("ptypes", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = PurchaseDocumentTypes.All.ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("stypes", NpgsqlDbType.Array | NpgsqlDbType.Varchar) { Value = SalesDocumentTypes.All.ToArray() });
        }
        if (!string.IsNullOrEmpty(q.Text))
        {
            where.Add(ListPaging.LikeClause("like", s.Search));
            cmd.Parameters.Add(new NpgsqlParameter("like", NpgsqlDbType.Text) { Value = ListPaging.LikePattern(q.Text) });
        }
        if (q.Ids is not null)
        {
            where.Add($"{s.Id} = ANY(@ids)");
            cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = q.Ids.ToArray() });
        }
        if (q.After is { } a)
        {
            where.Add($"({s.Sort}, {s.Id}) {cmpOp} (@ks, @ki)");
            cmd.Parameters.Add(new NpgsqlParameter("ks", NpgsqlDbType.Text) { Value = a.SortKey });
            cmd.Parameters.Add(new NpgsqlParameter("ki", NpgsqlDbType.Uuid) { Value = a.Id });
        }
        cmd.Parameters.Add(new NpgsqlParameter("lim", NpgsqlDbType.Integer) { Value = q.Limit });
        cmd.CommandText = $"SELECT {s.Id}, {s.Sort}::text, {s.Code}::text, {s.NameAr}::text, {s.NameEn}::text, {s.Detail}::text FROM {s.From} WHERE {string.Join(" AND ", where)} ORDER BY {s.Sort} {dir}, {s.Id} {dir} LIMIT @lim";
        var rows = new List<LookupRow>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            rows.Add(new LookupRow(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5)));
        return rows;
    }

    public async Task<bool> BranchExistsAsync(Guid companyId, Guid branchId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var cmd = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {B.Table} WHERE {B.Id} = @b)", conn);
        cmd.Parameters.AddWithValue("b", branchId);
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }
}
