using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using XC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemExpiryCorrection;

namespace Hasm.Infrastructure.Inventory;

/// <summary>Business audit events of the expiry correction (Phase 3.8C S3b, D-483). 1192 (1190 and 1191 are the activation gate, 1180-1189 the negative-stock block).</summary>
public static class ExpiryCorrectionAuditEvents
{
    /// <summary>The expiry date of a lot or serial was corrected (detail: item, lot or serial, the old and the new effective date and the reason; subject: the lot or serial id).</summary>
    public const short Corrected = 1192;
}

/// <summary>What the caller supplies: the item, exactly one of the lot code or the serial number, the new date, the mandatory reason, and optionally the date the caller saw (a stale view is refused).</summary>
public sealed record ExpiryCorrectionInput(Guid? ItemId, string? LotCode, string? Serial, DateOnly? NewExpiry, string? Reason, DateOnly? ExpectedExpiry);

/// <summary>One correction as stored (append-only history of a lot or serial).</summary>
public sealed record ExpiryCorrectionView(Guid Id, long Seq, Guid ItemId, string ItemCode, string? LotCode, string? Serial, DateOnly OldExpiry, DateOnly NewExpiry, string Reason, Guid CorrectedBy, DateTime CreatedAtUtc);

/// <summary>SQL fragments of the EFFECTIVE expiry (D-483): the new date of the latest correction of the lot or serial, otherwise the register date, which never changes.</summary>
internal static class ExpiryCorrections
{
    internal static string LotEffective(string alias) =>
        $"coalesce((SELECT x.{XC.NewExpiresOn} FROM {XC.Table} x WHERE x.{XC.LotId} = {alias}.{LOT.Id} ORDER BY x.{XC.Seq} DESC LIMIT 1), {alias}.{LOT.ExpiresOn})";

    internal static string SerialEffective(string alias) =>
        $"coalesce((SELECT x.{XC.NewExpiresOn} FROM {XC.Table} x WHERE x.{XC.SerialId} = {alias}.{SER.Id} ORDER BY x.{XC.Seq} DESC LIMIT 1), {alias}.{SER.ExpiresOn})";
}

/// <summary>
/// The privileged, reasoned, audited correction of the expiry date of a lot or serial (Phase 3.8C slice S3b; design 5.3; D-256 CQ-5 and CQ-17; D-483). It is the ONLY way an expiry date changes: the lot and serial registers stay append-only and
/// untouched, a correction is a new row of the append-only correction register (company migration 0059) and every expiry decision reads the effective date (the latest correction, otherwise the register date). A correction that makes expired stock
/// valid again is therefore ordinary evidence in the register and the audit trail and is the only thing that lets that stock be dispatched (no dispatch override exists); one that makes stock expired refuses its dispatch from then on.
/// Contradictory attributes on a RECEIPT stay refused (CQ-17): a receipt that names an existing lot must state the register date or the EFFECTIVE expiry date (<c>lot_attribute_mismatch</c> for any other date; D-483); nothing here replaces a date silently.
/// Refusals (stable codes): <c>item_not_found</c>, <c>lot_not_found</c>, <c>serial_not_found</c>, <c>expiry_correction_item_not_expiry</c>, <c>expiry_correction_no_expiry</c>, <c>expiry_correction_unchanged</c>, <c>expiry_correction_stale</c>,
/// <c>expiry_correction_before_manufacture</c>; validation of the body: <c>required</c>, <c>lot_or_serial_required</c>, <c>too_long</c>, <c>invalid_characters</c>.
/// </summary>
public sealed class ExpiryCorrectionService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    private const int MaxReason = 500;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ConfigResult<ExpiryCorrectionView>> CorrectAsync(Guid actor, Guid companyId, ExpiryCorrectionInput? input, CancellationToken ct = default)
    {
        var errors = new List<FieldError>();
        if (input?.ItemId is null) errors.Add(new("itemId", "required"));
        var lot = string.IsNullOrWhiteSpace(input?.LotCode) ? null : input!.LotCode!.Trim().ToUpperInvariant();
        var serial = string.IsNullOrWhiteSpace(input?.Serial) ? null : input!.Serial!.Trim().ToUpperInvariant();
        if ((lot is null) == (serial is null)) errors.Add(new(lot is null ? "lotCode" : "serial", "lot_or_serial_required"));
        if (input?.NewExpiry is null) errors.Add(new("newExpiry", "required"));
        var reason = input?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) errors.Add(new("reason", "required"));
        else if (reason.Length > MaxReason) errors.Add(new("reason", "too_long"));
        else if (reason.Any(char.IsControl)) errors.Add(new("reason", "invalid_characters"));
        if (errors.Count > 0) return ConfigResult<ExpiryCorrectionView>.Invalid(errors);
        var newExpiry = input!.NewExpiry!.Value;
        try
        {
            return ConfigResult<ExpiryCorrectionView>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                string itemCode; bool hasExpiry;
                await using (var q = new NpgsqlCommand($"SELECT {I.Code}, {I.HasExpiry} FROM {I.Table} WHERE {I.Id} = @i", work.Connection, work.Transaction))
                {
                    q.Parameters.AddWithValue("i", input.ItemId!.Value);
                    await using var r = await q.ExecuteReaderAsync(ct);
                    if (!await r.ReadAsync(ct)) throw new StockDocumentService.Abort(ConfigStatus.NotFound, "item_not_found");
                    itemCode = r.GetString(0); hasExpiry = r.GetBoolean(1);
                }
                if (!hasExpiry) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "expiry_correction_item_not_expiry");

                // the target and its CURRENT effective date; the guard function of migration 0059 re-checks everything and the unique chain index lets only one of two concurrent corrections of the same target commit (the other is stale)
                Guid targetId; DateOnly? registered; DateOnly? effective; DateOnly? manufactured = null;
                var sql = lot is not null
                    ? $"SELECT l.{LOT.Id}, l.{LOT.ExpiresOn}, {ExpiryCorrections.LotEffective("l")}, l.{LOT.ManufacturedOn} FROM {LOT.Table} l WHERE l.{LOT.ItemId} = @i AND l.{LOT.LotCode} = @c"
                    : $"SELECT s.{SER.Id}, s.{SER.ExpiresOn}, {ExpiryCorrections.SerialEffective("s")}, NULL::date FROM {SER.Table} s WHERE s.{SER.ItemId} = @i AND s.{SER.SerialNo} = @c";
                await using (var q = new NpgsqlCommand(sql, work.Connection, work.Transaction))
                {
                    q.Parameters.AddWithValue("i", input.ItemId!.Value); q.Parameters.AddWithValue("c", (lot ?? serial)!);
                    await using var r = await q.ExecuteReaderAsync(ct);
                    if (!await r.ReadAsync(ct)) throw new StockDocumentService.Abort(ConfigStatus.NotFound, lot is not null ? "lot_not_found" : "serial_not_found");
                    targetId = r.GetGuid(0);
                    registered = r.IsDBNull(1) ? null : r.GetFieldValue<DateOnly>(1);
                    effective = r.IsDBNull(2) ? null : r.GetFieldValue<DateOnly>(2);
                    manufactured = r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3);
                }
                if (registered is null || effective is null) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "expiry_correction_no_expiry");
                if (input.ExpectedExpiry is { } seen && seen != effective) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "expiry_correction_stale");
                if (newExpiry == effective) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "expiry_correction_unchanged");
                if (manufactured is { } m && newExpiry < m) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "expiry_correction_before_manufacture");

                var id = Guid.NewGuid(); var now = Now; long seq;
                await using (var ins = new NpgsqlCommand(
                    $"INSERT INTO {XC.Table} ({XC.Id}, {XC.ItemId}, {XC.LotId}, {XC.SerialId}, {XC.OldExpiresOn}, {XC.NewExpiresOn}, {XC.Reason}, {XC.CorrectedBy}, {XC.CreatedAtUtc}) VALUES (@id, @i, @l, @s, @o, @n, @r, @by, @at) RETURNING {XC.Seq}", work.Connection, work.Transaction))
                {
                    ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("i", input.ItemId!.Value);
                    ins.Parameters.Add(new NpgsqlParameter("l", NpgsqlDbType.Uuid) { Value = lot is not null ? targetId : DBNull.Value });
                    ins.Parameters.Add(new NpgsqlParameter("s", NpgsqlDbType.Uuid) { Value = serial is not null ? targetId : DBNull.Value });
                    ins.Parameters.AddWithValue("o", effective.Value); ins.Parameters.AddWithValue("n", newExpiry);
                    ins.Parameters.Add(new NpgsqlParameter("r", NpgsqlDbType.Varchar) { Value = reason! });
                    ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("at", now);
                    seq = (long)(await ins.ExecuteScalarAsync(ct))!;
                }
                var detail = $"expiry correction item={itemCode}; {(lot is not null ? "lot=" + lot : "serial=" + serial)}; old={effective:yyyy-MM-dd}; new={newExpiry:yyyy-MM-dd}; reason={reason}";
                if (detail.Length > AuditEventData.MaxDetailLength) detail = detail[..AuditEventData.MaxDetailLength];
                await work.AppendAuditAsync(new AuditEventData(ExpiryCorrectionAuditEvents.Corrected, ActorUserId: actor, SubjectId: targetId, Detail: detail), ct);
                return new ExpiryCorrectionView(id, seq, input.ItemId!.Value, itemCode, lot, serial, effective.Value, newExpiry, reason!, actor, now);
            }, ct));
        }
        catch (StockDocumentService.Abort a) { return a.To<ExpiryCorrectionView>(); }
        catch (PostgresException p) when (p.SqlState == "23505" && p.ConstraintName is XC.UqLotChain or XC.UqSerialChain)   // a concurrent correction of the same target committed first (the unique chain index of migration 0059)
        { return ConfigResult<ExpiryCorrectionView>.Fail(ConfigStatus.Conflict, "expiry_correction_stale"); }
        catch (PostgresException p) when (p.MessageText.StartsWith("expiry_correction_", StringComparison.Ordinal)) { return ConfigResult<ExpiryCorrectionView>.Fail(ConfigStatus.Conflict, p.MessageText.Split(':')[0]); }
    }

    /// <summary>The correction history of an item (optionally of one lot or serial), oldest first.</summary>
    public async Task<ConfigResult<IReadOnlyList<ExpiryCorrectionView>>> ListAsync(Guid companyId, Guid? itemId, string? lotCode, string? serial, CancellationToken ct = default)
    {
        var lot = string.IsNullOrWhiteSpace(lotCode) ? null : lotCode.Trim().ToUpperInvariant();
        var ser = string.IsNullOrWhiteSpace(serial) ? null : serial.Trim().ToUpperInvariant();
        if (itemId is null) return ConfigResult<IReadOnlyList<ExpiryCorrectionView>>.Invalid([new("itemId", "required")]);
        if (lot is not null && ser is not null) return ConfigResult<IReadOnlyList<ExpiryCorrectionView>>.Invalid([new("serial", "lot_or_serial_required")]);
        var list = new List<ExpiryCorrectionView>();
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand(
            $"SELECT x.{XC.Id}, x.{XC.Seq}, x.{XC.ItemId}, it.{I.Code}, l.{LOT.LotCode}, s.{SER.SerialNo}, x.{XC.OldExpiresOn}, x.{XC.NewExpiresOn}, x.{XC.Reason}, x.{XC.CorrectedBy}, x.{XC.CreatedAtUtc} " +
            $"FROM {XC.Table} x JOIN {I.Table} it ON it.{I.Id} = x.{XC.ItemId} LEFT JOIN {LOT.Table} l ON l.{LOT.Id} = x.{XC.LotId} LEFT JOIN {SER.Table} s ON s.{SER.Id} = x.{XC.SerialId} " +
            $"WHERE x.{XC.ItemId} = @i AND (@l::text IS NULL OR l.{LOT.LotCode} = @l) AND (@s::text IS NULL OR s.{SER.SerialNo} = @s) ORDER BY x.{XC.CreatedAtUtc}, x.{XC.Seq}", conn);
        q.Parameters.AddWithValue("i", itemId.Value);
        q.Parameters.Add(new NpgsqlParameter("l", NpgsqlDbType.Varchar) { Value = (object?)lot ?? DBNull.Value });
        q.Parameters.Add(new NpgsqlParameter("s", NpgsqlDbType.Varchar) { Value = (object?)ser ?? DBNull.Value });
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new ExpiryCorrectionView(r.GetGuid(0), r.GetInt64(1), r.GetGuid(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5),
                r.GetFieldValue<DateOnly>(6), r.GetFieldValue<DateOnly>(7), r.GetString(8), r.GetGuid(9), r.GetDateTime(10)));
        return ConfigResult<IReadOnlyList<ExpiryCorrectionView>>.Ok(list);
    }
}

/// <summary>Authorization in front of <see cref="ExpiryCorrectionService"/>: the company-wide permission <c>company.stockexpiry.correct</c> (privileged, in no preset role) is required for every call, the history included.</summary>
public sealed class ExpiryCorrectionManagementService(AccessService access, ExpiryCorrectionService corrections)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Allowed(Guid user, Guid company, CancellationToken ct) => access.IsAllowedAsync(user, company, PermissionCatalog.Codes.StockExpiryCorrect, ScopeTarget.Company, ct);

    public async Task<ConfigResult<ExpiryCorrectionView>> CorrectAsync(Guid user, Guid company, ExpiryCorrectionInput? input, CancellationToken ct = default) =>
        await Allowed(user, company, ct) ? await corrections.CorrectAsync(user, company, input, ct) : Denied<ExpiryCorrectionView>();

    public async Task<ConfigResult<IReadOnlyList<ExpiryCorrectionView>>> ListAsync(Guid user, Guid company, Guid? itemId, string? lotCode, string? serial, CancellationToken ct = default) =>
        await Allowed(user, company, ct) ? await corrections.ListAsync(company, itemId, lotCode, serial, ct) : Denied<IReadOnlyList<ExpiryCorrectionView>>();
}
