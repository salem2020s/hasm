using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using B = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using IAG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingGroup;
using IAV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;
using IG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemGroup;
using It = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using U = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Unit;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.DataMigration.Reader;

/// <summary>
/// LW-M19 M-A: fills the M2a <see cref="MigrationReferenceData"/> (chart, party, branch, warehouse, unit codes and the inventory account each item would use) from EXISTING company tables in one READ ONLY repeatable-read
/// transaction. No write, no audit row, no permission check (the caller authorizes). Codes are returned exactly as stored (compared ordinally later, never trimmed or case-folded). The item inventory account is derived with the
/// existing <see cref="InventoryAccountResolver"/> from the CURRENT (highest) inventory accounting version: nearest item-group account along the group chain, else the company default; null when none (the analysis then reports it).
/// </summary>
public sealed class MigrationReferenceDataReader(CompanyDatabaseResolver resolver) : IReferenceDataSource
{
    private const int MaxChain = 64;   // a group tree deeper than this is treated as broken: the chain stops (fail closed: the item then falls to the company default or null)

    public async Task<MigrationReferenceData> ReadAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);

        async Task<List<string>> Codes(string table, string col)
        {
            var list = new List<string>();
            await using var c = new NpgsqlCommand($"SELECT {col} FROM {table}", conn, tx);
            await using var r = await c.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) list.Add(r.GetString(0));
            return list;
        }
        var accounts = await Codes(A.Table, A.Code);
        var parties = await Codes(LP.Table, LP.Code);
        var branches = await Codes(B.Table, B.Code);
        var warehouses = await Codes(W.Table, W.Code);
        var units = await Codes(U.Table, U.Code);

        var accountById = new Dictionary<Guid, string>();
        await using (var c = new NpgsqlCommand($"SELECT {A.Id}, {A.Code} FROM {A.Table}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct)) while (await r.ReadAsync(ct)) accountById[r.GetGuid(0)] = r.GetString(1);

        Guid? currentVersion = null; Guid? companyDefault = null;
        await using (var c = new NpgsqlCommand($"SELECT {IAV.Id}, {IAV.DefaultAccountId} FROM {IAV.Table} ORDER BY {IAV.VersionNo} DESC LIMIT 1", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) { currentVersion = r.GetGuid(0); companyDefault = r.IsDBNull(1) ? null : r.GetGuid(1); }

        var groupAccounts = new Dictionary<Guid, Guid>();
        if (currentVersion is { } v)
        {
            await using var c = new NpgsqlCommand($"SELECT {IAG.GroupId}, {IAG.AccountId} FROM {IAG.Table} WHERE {IAG.VersionId} = @v", conn, tx);
            c.Parameters.AddWithValue("v", v);
            await using var r = await c.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) groupAccounts[r.GetGuid(0)] = r.GetGuid(1);
        }

        var parent = new Dictionary<Guid, Guid?>();
        await using (var c = new NpgsqlCommand($"SELECT {IG.Id}, {IG.ParentId} FROM {IG.Table}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct)) while (await r.ReadAsync(ct)) parent[r.GetGuid(0)] = r.IsDBNull(1) ? null : r.GetGuid(1);

        var itemAccount = new Dictionary<string, string?>(StringComparer.Ordinal);
        await using (var c = new NpgsqlCommand($"SELECT {It.Code}, {It.GroupId} FROM {It.Table}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var code = r.GetString(0);
                var chain = new List<Guid>();
                for (Guid? g = r.IsDBNull(1) ? null : r.GetGuid(1); g is { } id && chain.Count < MaxChain && !chain.Contains(id); g = parent.TryGetValue(id, out var p) ? p : null) chain.Add(id);
                var acc = InventoryAccountResolver.Resolve(groupAccounts, chain, companyDefault);
                itemAccount[code] = acc is { } a && accountById.TryGetValue(a, out var ac) ? ac : null;
            }

        await tx.RollbackAsync(ct);
        return new MigrationReferenceData(accounts, parties, branches, warehouses, units, itemAccount);
    }
}
