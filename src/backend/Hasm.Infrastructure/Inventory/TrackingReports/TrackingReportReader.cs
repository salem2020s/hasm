using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Inventory.TrackingReports;

/// <summary>Filters of the report read. <see cref="Warehouses"/> null = every warehouse; an EMPTY set matches nothing. <see cref="States"/> uses the existing vocabulary only (valid, expiring_soon, expired). <see cref="ByExpiry"/> orders by the effective expiry (the register) instead of by item.</summary>
public sealed record TrackingReportQuery(Guid? ItemId, IReadOnlyCollection<Guid>? Warehouses, string? Kind, IReadOnlyCollection<string>? States, bool RequireExpiry, DateOnly? AsOf, bool ByExpiry, int? Skip, int? Take);

/// <summary>The rows with the window and operative date the states were derived with, all from ONE snapshot.</summary>
public sealed record TrackingBalanceReportData(IReadOnlyList<TrackingBalanceRow> Rows, long Total, int ExpiringSoonDays, DateOnly OperativeDate);

public sealed record TrackingWarehouseRef(Guid Id, string Code);

/// <summary>
/// The report read of the lot and serial balances: the SAME rows, filters, effective expiry and state derivation as <see cref="TrackingBalanceService"/> (it calls <see cref="ExpiryCorrections"/> and <see cref="TrackingExpiry"/>, so no expiry rule is re-implemented), but over a SET of warehouses and without the 200-row page cap,
/// in ONE repeatable-read snapshot (window, count and rows agree). Without paging the whole result is returned and a result above <see cref="HardCap"/> rows is refused with <c>export_too_large</c> (never truncated). No authorization here: <see cref="TrackingReportManagementService"/> wraps it. Read only.
/// </summary>
public sealed class TrackingReportReader(CompanyDatabaseResolver resolver, TimeProvider clock)
{
    public const int HardCap = 50_000;
    public const int MaxPage = 1000;

    public async Task<IReadOnlyList<TrackingWarehouseRef>> WarehousesAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {W.Id}, {W.Code} FROM {W.Table} ORDER BY {W.Code}, {W.Id}", conn);
        var list = new List<TrackingWarehouseRef>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new TrackingWarehouseRef(r.GetGuid(0), r.GetString(1)));
        return list;
    }

    private static string StatePredicate(string state) => state switch
    {
        TrackingExpiryStates.Expired => "(eff_exp IS NOT NULL AND eff_exp <= @op)",
        TrackingExpiryStates.ExpiringSoon => "(eff_exp IS NOT NULL AND eff_exp > @op AND @win > 0 AND eff_exp <= @op + @win)",
        _ => "(eff_exp IS NULL OR (eff_exp > @op AND (@win <= 0 OR eff_exp > @op + @win)))",
    };

    public async Task<ConfigResult<TrackingBalanceReportData>> ReadAsync(Guid companyId, TrackingReportQuery query, CancellationToken ct = default)
    {
        var errors = new List<FieldError>();
        if (query.Kind is not null and not ("lot" or "serial")) errors.Add(new("kind", "invalid_value"));
        if (query.States is { } states && states.Any(s => s is not (TrackingExpiryStates.Valid or TrackingExpiryStates.ExpiringSoon or TrackingExpiryStates.Expired))) errors.Add(new("state", "invalid_value"));
        if (query.Skip is < 0) errors.Add(new("skip", "out_of_range"));
        if (query.Take is < 1 or > MaxPage) errors.Add(new("take", "out_of_range"));
        if (errors.Count > 0) return ConfigResult<TrackingBalanceReportData>.Invalid(errors);

        var now = clock.GetUtcNow().UtcDateTime;
        var operative = TrackingExpiry.OperativeDate(query.AsOf ?? DateOnly.FromDateTime(now), now);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var snapshot = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var window = (await TrackingSettingsService.LoadAsync(conn, snapshot, false, ct)).ExpiringSoonDays;

        var lots =
            $"SELECT 'lot' kind, it.{I.Id} item_id, it.{I.Code} item_code, w.{W.Id} wh_id, w.{W.Code} wh_code, l.{LOT.LotCode} lot_code, NULL::varchar serial_no, b.{TB.Quantity} qty, l.{LOT.ManufacturedOn} mfg, l.{LOT.ExpiresOn} reg_exp, {ExpiryCorrections.LotEffective("l")} eff_exp " +
            $"FROM {TB.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{TB.LotId} JOIN {I.Table} it ON it.{I.Id} = b.{TB.ItemId} JOIN {W.Table} w ON w.{W.Id} = b.{TB.WarehouseId} WHERE b.{TB.Quantity} <> 0";
        var serials =
            $"SELECT 'serial' kind, it.{I.Id} item_id, it.{I.Code} item_code, w.{W.Id} wh_id, w.{W.Code} wh_code, l.{LOT.LotCode} lot_code, s.{SER.SerialNo} serial_no, 1::numeric qty, l.{LOT.ManufacturedOn} mfg, s.{SER.ExpiresOn} reg_exp, {ExpiryCorrections.SerialEffective("s")} eff_exp " +
            $"FROM {SER.Table} s JOIN {I.Table} it ON it.{I.Id} = s.{SER.ItemId} JOIN {W.Table} w ON w.{W.Id} = s.{SER.WarehouseId} LEFT JOIN {LOT.Table} l ON l.{LOT.Id} = s.{SER.LotId} WHERE s.{SER.State} = 1";
        var source = query.Kind switch { "lot" => lots, "serial" => serials, _ => $"{lots} UNION ALL {serials}" };
        var where = "WHERE (@i::uuid IS NULL OR item_id = @i) AND (@ws::uuid[] IS NULL OR wh_id = ANY(@ws))";
        if (query.RequireExpiry) where += " AND eff_exp IS NOT NULL";
        if (query.States is { Count: > 0 } sel) where += " AND (" + string.Join(" OR ", sel.Distinct().Select(StatePredicate)) + ")";
        var order = query.ByExpiry
            ? "ORDER BY eff_exp NULLS LAST, item_code, wh_code, kind, lot_code NULLS LAST, serial_no NULLS LAST"
            : "ORDER BY item_code, wh_code, kind, eff_exp NULLS LAST, lot_code NULLS LAST, serial_no NULLS LAST";

        NpgsqlCommand Cmd(string sql)
        {
            var c = new NpgsqlCommand(sql, conn, snapshot);
            c.Parameters.Add(new NpgsqlParameter("i", NpgsqlDbType.Uuid) { Value = (object?)query.ItemId ?? DBNull.Value });
            c.Parameters.Add(new NpgsqlParameter("ws", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = query.Warehouses is null ? DBNull.Value : query.Warehouses.Distinct().ToArray() });
            c.Parameters.Add(new NpgsqlParameter("op", NpgsqlDbType.Date) { Value = operative });
            c.Parameters.Add(new NpgsqlParameter("win", NpgsqlDbType.Integer) { Value = window });
            return c;
        }

        long total;
        await using (var cq = Cmd($"SELECT count(*) FROM ({source}) x {where}")) total = (long)(await cq.ExecuteScalarAsync(ct))!;
        var paged = query.Take is not null;
        if (!paged && total > HardCap) return ConfigResult<TrackingBalanceReportData>.Fail(ConfigStatus.Conflict, "export_too_large");
        var items = new List<TrackingBalanceRow>();
        await using (var q = Cmd($"SELECT * FROM ({source}) x {where} {order}" + (paged ? " OFFSET @skip LIMIT @take" : "")))
        {
            if (paged) { q.Parameters.AddWithValue("skip", query.Skip ?? 0); q.Parameters.AddWithValue("take", query.Take!.Value); }
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var reg = r.IsDBNull(9) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(9);
                var eff = r.IsDBNull(10) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(10);
                items.Add(new TrackingBalanceRow(r.GetString(0), r.GetGuid(1), r.GetString(2), r.GetGuid(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetDecimal(7),
                    r.IsDBNull(8) ? null : r.GetFieldValue<DateOnly>(8), eff, reg, reg != eff, TrackingExpiryStates.Name(TrackingExpiry.StateOf(eff, operative, window)), eff is { } e ? e.DayNumber - operative.DayNumber : null));
            }
        }
        await snapshot.CommitAsync(ct);
        return ConfigResult<TrackingBalanceReportData>.Ok(new TrackingBalanceReportData(items, total, window, operative));
    }
}
