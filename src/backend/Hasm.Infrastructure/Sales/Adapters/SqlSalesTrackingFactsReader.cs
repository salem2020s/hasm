using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using NpgsqlTypes;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;

namespace Hasm.Infrastructure.Sales;

/// <summary>
/// Production READ adapter of <see cref="ISalesTrackingFactsReader"/> over the existing 3.8C tracking registers (lot register, tracking balances, serial register, append-only expiry corrections). Read only: no row is written and no
/// policy is decided. The expiry of a fact is the EFFECTIVE expiry (the latest correction, otherwise the register date: D-483), exactly the date the dispatch refusal uses (D-481, <c>ExpiryCorrections</c>). Expiry is nullable: <c>null</c> means "the
/// item carries no expiry". Fail closed (the contract answers <c>null</c> when the facts cannot be read): any database failure, and any fact of an item that carries the expiry flag but has NO effective expiry date (contradictory data: an unknown
/// expiry is never read as "no expiry"), makes the WHOLE answer <c>null</c>. Lots are the balance rows of the SOURCE warehouse only; serials are every register row of the named items (in stock or out), with the warehouse only while in stock.
/// </summary>
public sealed class SqlSalesTrackingFactsReader(CompanyDatabaseResolver resolver) : ISalesTrackingFactsReader
{
    public async Task<IReadOnlyList<SalesLotFact>?> ReadLotsAsync(Guid companyId, Guid warehouseId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty || warehouseId == Guid.Empty || itemIds is null) return null;
        if (itemIds.Count == 0) return [];
        try
        {
            await using var conn = await resolver.OpenAsync(companyId, ct);
            return await ReadLotsAsync(conn, null, warehouseId, itemIds, ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { return null; }
    }

    public async Task<IReadOnlyList<SalesSerialFact>?> ReadSerialsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty || itemIds is null) return null;
        if (itemIds.Count == 0) return [];
        try
        {
            await using var conn = await resolver.OpenAsync(companyId, ct);
            return await ReadSerialsAsync(conn, null, itemIds, ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { return null; }
    }

    /// <summary>Lot facts of the named items in one warehouse (zero-quantity balance rows included so an exhausted lot is reported as exhausted). Null on contradictory expiry data.</summary>
    internal static async Task<IReadOnlyList<SalesLotFact>?> ReadLotsAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid warehouseId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT l.{LOT.ItemId}, l.{LOT.LotCode}, {ExpiryCorrections.LotEffective("l")}, b.{TB.Quantity}, it.{I.HasExpiry} " +
            $"FROM {TB.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{TB.LotId} JOIN {I.Table} it ON it.{I.Id} = b.{TB.ItemId} " +
            $"WHERE b.{TB.WarehouseId} = @w AND b.{TB.ItemId} = ANY(@items) ORDER BY l.{LOT.ItemId}, l.{LOT.LotCode}", conn, tx);
        q.Parameters.Add(new NpgsqlParameter("w", NpgsqlDbType.Uuid) { Value = warehouseId });
        q.Parameters.Add(new NpgsqlParameter("items", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = itemIds.ToArray() });
        var list = new List<SalesLotFact>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var expiry = r.IsDBNull(2) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(2);
            if (r.GetBoolean(4) && expiry is null) return null;
            list.Add(new SalesLotFact(r.GetGuid(0), r.GetString(1), expiry, r.GetDecimal(3)));
        }
        return list;
    }

    /// <summary>Lot register facts of ONE item for a sales return: a returned lot is identified by item and code and its expiry is a property of the lot, so OnHand is the total over all warehouses (it is not used by the return decision).</summary>
    internal static async Task<IReadOnlyList<SalesLotFact>?> ReadLotRegisterAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid itemId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT l.{LOT.LotCode}, {ExpiryCorrections.LotEffective("l")}, coalesce((SELECT sum(b.{TB.Quantity}) FROM {TB.Table} b WHERE b.{TB.LotId} = l.{LOT.Id}), 0), it.{I.HasExpiry} " +
            $"FROM {LOT.Table} l JOIN {I.Table} it ON it.{I.Id} = l.{LOT.ItemId} WHERE l.{LOT.ItemId} = @i ORDER BY l.{LOT.LotCode}", conn, tx);
        q.Parameters.Add(new NpgsqlParameter("i", NpgsqlDbType.Uuid) { Value = itemId });
        var list = new List<SalesLotFact>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var expiry = r.IsDBNull(1) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(1);
            if (r.GetBoolean(3) && expiry is null) return null;
            list.Add(new SalesLotFact(itemId, r.GetString(0), expiry, r.GetDecimal(2)));
        }
        return list;
    }

    internal static async Task<IReadOnlyList<SalesSerialFact>?> ReadSerialsAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT s.{SER.ItemId}, s.{SER.SerialNo}, s.{SER.State}, s.{SER.WarehouseId}, {ExpiryCorrections.SerialEffective("s")}, it.{I.HasExpiry} " +
            $"FROM {SER.Table} s JOIN {I.Table} it ON it.{I.Id} = s.{SER.ItemId} WHERE s.{SER.ItemId} = ANY(@items) ORDER BY s.{SER.ItemId}, s.{SER.SerialNo}", conn, tx);
        q.Parameters.Add(new NpgsqlParameter("items", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = itemIds.ToArray() });
        var list = new List<SalesSerialFact>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var expiry = r.IsDBNull(4) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(4);
            if (r.GetBoolean(5) && expiry is null) return null;
            var inStock = r.GetInt16(2) == 1;
            list.Add(new SalesSerialFact(r.GetGuid(0), r.GetString(1), inStock, inStock && !r.IsDBNull(3) ? r.GetGuid(3) : null, expiry));
        }
        return list;
    }
}
