using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingSettings;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Inventory;

/// <summary>Business audit events of the tracking settings (Phase 3.8C S3a, D-486). 1193 (1190 and 1191 are the activation gate, 1192 the expiry correction).</summary>
public static class TrackingSettingsAuditEvents
{
    /// <summary>The "expiring soon" window was changed (detail: old and new number of days and the revision after the change).</summary>
    public const short ExpiringSoonWindowChanged = 1193;
}

/// <summary>The derived expiry states as they appear in the read model (never stored; computed from the EFFECTIVE expiry of S3b, D-483).</summary>
public static class TrackingExpiryStates
{
    public const string Valid = "valid";
    public const string ExpiringSoon = "expiring_soon";
    public const string Expired = "expired";
    internal static string Name(TrackingExpiryState s) => s switch { TrackingExpiryState.Expired => Expired, TrackingExpiryState.ExpiringSoon => ExpiringSoon, _ => Valid };
}

/// <summary>The company "expiring soon" window. <see cref="IsDefault"/> is true while it has never been changed (revision 0, the OQ-6 default of <see cref="TrackingSettingsService.DefaultExpiringSoonDays"/> days).</summary>
public sealed record TrackingSettingsView(int ExpiringSoonDays, long Revision, bool IsDefault, DateTimeOffset? UpdatedAtUtc, Guid? UpdatedBy);

/// <summary>
/// One row of the balance-by-lot/serial read. <see cref="Kind"/> is "lot" (a lot or date batch of an item in a warehouse with its on-hand base quantity) or "serial" (one serial number in stock in a warehouse, quantity 1).
/// <see cref="ExpiresOn"/> is the EFFECTIVE expiry (the latest S3b correction, otherwise the register date); <see cref="RegisteredExpiresOn"/> is the register date; <see cref="ExpiryCorrected"/> is true exactly when the effective expiry DIFFERS from the register date (it is false again when a chain of corrections returns to the register date; PR 624 L-3, contract wording "effective differs from register").
/// <see cref="State"/> is derived on every read ("valid", "expiring_soon", "expired"); an item without an expiry date is always valid. <see cref="DaysToExpiry"/> is negative or zero once expired. No reservation, no badge.
/// </summary>
public sealed record TrackingBalanceRow(string Kind, Guid ItemId, string ItemCode, Guid WarehouseId, string WarehouseCode, string? LotCode, string? Serial, decimal Quantity, DateOnly? ManufacturedOn,
    DateOnly? ExpiresOn, DateOnly? RegisteredExpiresOn, bool ExpiryCorrected, string State, int? DaysToExpiry);

/// <summary>The page of rows plus the window and the operative date the states were computed with.</summary>
public sealed record TrackingBalancePage(IReadOnlyList<TrackingBalanceRow> Items, long Total, int ExpiringSoonDays, DateOnly OperativeDate);

/// <summary>Filters of the read. All optional: item, warehouse, kind ("lot" | "serial"), state ("valid" | "expiring_soon" | "expired"), the date the states are shown for (never earlier than today, CQ-3: the operative date is the later of the two), paging.</summary>
public sealed record TrackingBalanceQuery(Guid? ItemId = null, Guid? WarehouseId = null, string? Kind = null, string? State = null, DateOnly? AsOf = null, int Skip = 0, int Take = 50);

/// <summary>
/// The company "expiring soon" window (Phase 3.8C S3a, OQ-6, D-486): a company-wide setting stored in the singleton row of company migration 0060 (default 30 days, 0 switches the state off), DISPLAY ONLY: it never changes a posting
/// or a refusal. A change is optimistic (expected revision), audited (1193) and committed with its audit event.
/// </summary>
public sealed class TrackingSettingsService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    public const int DefaultExpiringSoonDays = 30;
    public const int MaxExpiringSoonDays = 365;

    private sealed class Unchanged(TrackingSettingsView value) : Exception("unchanged") { public TrackingSettingsView Value { get; } = value; }
    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }

    private static string Select => $"SELECT {TS.ExpiringSoonDays}, {TS.Revision}, {TS.UpdatedAtUtc}, {TS.UpdatedBy} FROM {TS.Table} WHERE {TS.Id} = 1";

    private static TrackingSettingsView Read(NpgsqlDataReader r) => new(r.GetInt32(0), r.GetInt64(1), r.GetInt64(1) == 0,
        r.IsDBNull(2) ? null : new DateTimeOffset(DateTime.SpecifyKind(r.GetDateTime(2), DateTimeKind.Utc)), r.IsDBNull(3) ? null : r.GetGuid(3));

    internal static async Task<TrackingSettingsView> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, bool forUpdate, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(Select + (forUpdate ? " FOR UPDATE" : ""), conn, tx);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException("The tracking settings row is missing (company migration 0060).");
        return Read(r);
    }

    public async Task<TrackingSettingsView> GetAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadAsync(conn, null, false, ct);
    }

    public async Task<ConfigResult<TrackingSettingsView>> SetAsync(Guid actor, Guid companyId, long? expectedRevision, int? expiringSoonDays, CancellationToken ct = default)
    {
        if (expiringSoonDays is not { } days) return ConfigResult<TrackingSettingsView>.Invalid([new("expiringSoonDays", "required")]);
        if (days < 0 || days > MaxExpiringSoonDays) return ConfigResult<TrackingSettingsView>.Invalid([new("expiringSoonDays", "out_of_range")]);
        try
        {
            return ConfigResult<TrackingSettingsView>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                var cur = await LoadAsync(work.Connection, work.Transaction, true, ct);
                if (expectedRevision is null) throw new Abort(ConfigStatus.PreconditionRequired, "precondition_required", null, cur.Revision);
                if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
                if (cur.ExpiringSoonDays == days) throw new Unchanged(cur);   // nothing changes: no revision bump and no audit event
                await using (var upd = new NpgsqlCommand($"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = @d, {TS.Revision} = {TS.Revision} + 1, {TS.UpdatedBy} = @a, {TS.UpdatedAtUtc} = @now WHERE {TS.Id} = 1", work.Connection, work.Transaction))
                {
                    upd.Parameters.AddWithValue("d", days); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", clock.GetUtcNow().UtcDateTime);
                    await upd.ExecuteNonQueryAsync(ct);
                }
                await work.AppendAuditAsync(new AuditEventData(TrackingSettingsAuditEvents.ExpiringSoonWindowChanged, ActorUserId: actor, Detail: $"expiring soon window {cur.ExpiringSoonDays} -> {days} days r{cur.Revision + 1}"), ct);
                return await LoadAsync(work.Connection, work.Transaction, false, ct);
            }, ct));
        }
        catch (Abort a) { return a.To<TrackingSettingsView>(); }
        catch (Unchanged u) { return ConfigResult<TrackingSettingsView>.Ok(u.Value); }
    }
}

/// <summary>
/// The balance-by-lot/serial read with the DERIVED expiry state (Phase 3.8C S3a; D-483 for the effective expiry, D-486). Lots come from the tracking balances (non-zero quantity), serials from the serial register (in stock). The state is never stored:
/// it is computed on every read from the EFFECTIVE expiry (a S3b correction is honoured at once) with the same rule as the dispatch refusal (<see cref="TrackingExpiry"/>): expired when the operative date (the later of the requested date and
/// today) is on or after the expiry date; expiring soon when the expiry date is after the operative date but within the company window; otherwise valid. Display only: nothing here posts or refuses anything. No authorization here by design:
/// <see cref="TrackingBalanceManagementService"/> wraps it.
/// </summary>
public sealed class TrackingBalanceService(CompanyDatabaseResolver resolver, TimeProvider clock)
{
    public const int MaxTake = 200;

    public async Task<ConfigResult<TrackingBalancePage>> ListAsync(Guid companyId, TrackingBalanceQuery? query, CancellationToken ct = default)
    {
        query ??= new TrackingBalanceQuery();
        var errors = new List<FieldError>();
        if (query.Kind is not null and not ("lot" or "serial")) errors.Add(new("kind", "invalid_value"));
        if (query.State is not null and not (TrackingExpiryStates.Valid or TrackingExpiryStates.ExpiringSoon or TrackingExpiryStates.Expired)) errors.Add(new("state", "invalid_value"));
        if (query.Skip < 0) errors.Add(new("skip", "out_of_range"));
        if (query.Take < 1 || query.Take > MaxTake) errors.Add(new("take", "out_of_range"));
        if (errors.Count > 0) return ConfigResult<TrackingBalancePage>.Invalid(errors);

        var now = clock.GetUtcNow().UtcDateTime;
        var operative = TrackingExpiry.OperativeDate(query.AsOf ?? DateOnly.FromDateTime(now), now);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        // one REPEATABLE READ snapshot for the window, the count and the page, so `total` always agrees with the page under concurrent postings (PR 624 L-4); read only, nothing is written
        await using var snapshot = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var window = (await TrackingSettingsService.LoadAsync(conn, snapshot, false, ct)).ExpiringSoonDays;

        var lots =
            $"SELECT 'lot' kind, it.{I.Id} item_id, it.{I.Code} item_code, w.{W.Id} wh_id, w.{W.Code} wh_code, l.{LOT.LotCode} lot_code, NULL::varchar serial_no, b.{TB.Quantity} qty, l.{LOT.ManufacturedOn} mfg, l.{LOT.ExpiresOn} reg_exp, {ExpiryCorrections.LotEffective("l")} eff_exp " +
            $"FROM {TB.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{TB.LotId} JOIN {I.Table} it ON it.{I.Id} = b.{TB.ItemId} JOIN {W.Table} w ON w.{W.Id} = b.{TB.WarehouseId} WHERE b.{TB.Quantity} <> 0";
        var serials =
            $"SELECT 'serial' kind, it.{I.Id} item_id, it.{I.Code} item_code, w.{W.Id} wh_id, w.{W.Code} wh_code, l.{LOT.LotCode} lot_code, s.{SER.SerialNo} serial_no, 1::numeric qty, l.{LOT.ManufacturedOn} mfg, s.{SER.ExpiresOn} reg_exp, {ExpiryCorrections.SerialEffective("s")} eff_exp " +
            $"FROM {SER.Table} s JOIN {I.Table} it ON it.{I.Id} = s.{SER.ItemId} JOIN {W.Table} w ON w.{W.Id} = s.{SER.WarehouseId} LEFT JOIN {LOT.Table} l ON l.{LOT.Id} = s.{SER.LotId} WHERE s.{SER.State} = 1";
        var source = query.Kind switch { "lot" => lots, "serial" => serials, _ => $"{lots} UNION ALL {serials}" };
        var where = "WHERE (@i::uuid IS NULL OR item_id = @i) AND (@w::uuid IS NULL OR wh_id = @w) AND (@st::text IS NULL" +
            " OR (@st = 'expired' AND eff_exp IS NOT NULL AND eff_exp <= @op)" +
            " OR (@st = 'expiring_soon' AND eff_exp IS NOT NULL AND eff_exp > @op AND @win > 0 AND eff_exp <= @op + @win)" +
            " OR (@st = 'valid' AND (eff_exp IS NULL OR (eff_exp > @op AND (@win <= 0 OR eff_exp > @op + @win)))))";

        NpgsqlCommand Cmd(string sql)
        {
            var c = new NpgsqlCommand(sql, conn, snapshot);
            c.Parameters.Add(new NpgsqlParameter("i", NpgsqlDbType.Uuid) { Value = (object?)query.ItemId ?? DBNull.Value });
            c.Parameters.Add(new NpgsqlParameter("w", NpgsqlDbType.Uuid) { Value = (object?)query.WarehouseId ?? DBNull.Value });
            c.Parameters.Add(new NpgsqlParameter("st", NpgsqlDbType.Text) { Value = (object?)query.State ?? DBNull.Value });
            c.Parameters.Add(new NpgsqlParameter("op", NpgsqlDbType.Date) { Value = operative });
            c.Parameters.Add(new NpgsqlParameter("win", NpgsqlDbType.Integer) { Value = window });
            return c;
        }

        long total;
        await using (var cq = Cmd($"SELECT count(*) FROM ({source}) x {where}")) total = (long)(await cq.ExecuteScalarAsync(ct))!;
        var items = new List<TrackingBalanceRow>();
        await using (var q = Cmd($"SELECT * FROM ({source}) x {where} ORDER BY item_code, wh_code, kind, eff_exp NULLS LAST, lot_code NULLS LAST, serial_no NULLS LAST OFFSET @skip LIMIT @take"))
        {
            q.Parameters.AddWithValue("skip", query.Skip); q.Parameters.AddWithValue("take", query.Take);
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
        return ConfigResult<TrackingBalancePage>.Ok(new TrackingBalancePage(items, total, window, operative));
    }
}

/// <summary>Authorization in front of the tracking settings and the balance read: the company-wide permissions <c>company.stocktracking.view</c> (read) and <c>company.stocktracking.configure</c> (change the window), both privileged and in no preset role.</summary>
public sealed class TrackingBalanceManagementService(AccessService access, TrackingBalanceService balances, TrackingSettingsService settings)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Allowed(Guid user, Guid company, string code, CancellationToken ct) => access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct);

    public async Task<ConfigResult<TrackingBalancePage>> ListAsync(Guid user, Guid company, TrackingBalanceQuery? query, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockTrackingView, ct) ? await balances.ListAsync(company, query, ct) : Denied<TrackingBalancePage>();

    public async Task<ConfigResult<TrackingSettingsView>> GetSettingsAsync(Guid user, Guid company, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockTrackingView, ct) ? ConfigResult<TrackingSettingsView>.Ok(await settings.GetAsync(company, ct)) : Denied<TrackingSettingsView>();

    public async Task<ConfigResult<TrackingSettingsView>> SetSettingsAsync(Guid user, Guid company, long? expectedRevision, int? expiringSoonDays, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockTrackingConfigure, ct) ? await settings.SetAsync(user, company, expectedRevision, expiringSoonDays, ct) : Denied<TrackingSettingsView>();
}
