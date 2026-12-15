using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory.Reservations;
using Npgsql;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// Q-R7 posting guard (D-646, D-647, D-662; review resv-qr7-accounting-review-2026-12-15, M-2). Reads the ACTIVE reservation sum of one cost position (item, warehouse) from the database, inside the caller's unit of work and
/// AFTER the engine's position-row lock. <c>null</c> means the reservations table does not exist (the migration is not applied: the guard is then a no-op and nothing changes for any existing costing path); once the table
/// exists the guard is enforced independently of the reservations API gate. The sum is ALWAYS recomputed from the database; there is no caller-supplied value that could be subtracted (no bypass vector).
/// </summary>
public interface IReservedStockReader
{
    /// <summary>The sum of the reservations that hold stock now (status active and expiry strictly after the transaction instant), or null while the table is absent.</summary>
    Task<decimal?> ActiveSumAsync(CompanyAuditedWork work, Guid itemId, Guid warehouseId, CancellationToken ct);
    /// <summary>The ids of the holding reservations of the pair (for the refusal detail; at most <paramref name="max"/>), empty when none or the table is absent.</summary>
    Task<IReadOnlyList<Guid>> ActiveIdsAsync(CompanyAuditedWork work, Guid itemId, Guid warehouseId, int max, CancellationToken ct);
}

/// <summary>The pure rule of the guard (unit-testable without a database).</summary>
internal static class ReservationPostingRule
{
    public const string RefusalCode = "stock_reserved";
    public const string UnavailableCode = "reservation_check_unavailable";
    public const int DetailIdLimit = 20;

    /// <summary>True when the quantity left on the position after an outflow no longer covers the active reservations.</summary>
    public static bool Violates(decimal quantityAfter, decimal? activeSum) => activeSum is { } s && quantityAfter < s;

    public static string Detail(Guid item, Guid warehouse, decimal quantityAfter, decimal activeSum, IReadOnlyList<Guid> ids) =>
        $"{item}/{warehouse} after={quantityAfter.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture)} reserved={activeSum.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture)} reservations={string.Join(",", ids)}";

    /// <summary>The single check used by the per-entry path and the end-of-plan path: refuses <c>stock_reserved</c> (naming the reservations) when the position would not cover its active sum; a no-op while the table is absent.</summary>
    public static async Task EnsureCoveredAsync(IReservedStockReader reader, CompanyAuditedWork work, Guid item, Guid warehouse, decimal quantityAfter, CancellationToken ct)
    {
        decimal? sum;
        try { sum = await reader.ActiveSumAsync(work, item, warehouse, ct); }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            // to_regclass succeeds without privilege: the table exists but the runtime role cannot read it. Fail closed inside the costing error domain; never skip the check.
            throw new CostingException(UnavailableCode, $"{item}/{warehouse} sqlstate={e.SqlState}");
        }
        if (!Violates(quantityAfter, sum)) return;
        var ids = await reader.ActiveIdsAsync(work, item, warehouse, DetailIdLimit, ct);
        throw new CostingException(RefusalCode, Detail(item, warehouse, quantityAfter, sum!.Value, ids));
    }
}

/// <summary>
/// Production reader. The physical names are those of the FINAL CANDIDATE company 0079 (opaque, deterministic from the logical tokens, so a reworked 0079 keeps them); they move to <c>CompanySchema.StockReservation</c> when the
/// migration is merged (the generated class does not exist yet: nothing here compiles against it). The active status literal is derived from <see cref="ReservationStatus.Active"/> (the reworked 0079 stores the numbers of the code: 0 active, 1 released, 2 expired, 3 consumed), so code and SQL cannot drift. The expiry test uses
/// <c>transaction_timestamp()</c>, the ONE shared expression of the reservations backend.
/// </summary>
internal sealed class SqlReservedStockReader : IReservedStockReader
{
    internal const string Table = "t_b28f67a5", Item = "c_81d57a41", Warehouse = "c_01c066fb", Quantity = "c_dc933a56", Status = "c_0ecd553e", Expires = "c_283c196a", Id = "c_ca5ef27b";
    internal const int ActiveLiteral = (int)ReservationStatus.Active;
    internal static readonly string ActivePredicate = $"{Status} = {ActiveLiteral} AND {Expires} > transaction_timestamp()";

    private static async Task<bool> TableExistsAsync(CompanyAuditedWork work, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT to_regclass('{Table}') IS NOT NULL", work.Connection, work.Transaction);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    public async Task<decimal?> ActiveSumAsync(CompanyAuditedWork work, Guid itemId, Guid warehouseId, CancellationToken ct)
    {
        if (!await TableExistsAsync(work, ct)) return null;
        await using var q = new NpgsqlCommand($"SELECT coalesce(sum({Quantity}), 0) FROM {Table} WHERE {Item} = @i AND {Warehouse} = @w AND {ActivePredicate}", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("i", itemId); q.Parameters.AddWithValue("w", warehouseId);
        return (decimal)(await q.ExecuteScalarAsync(ct))!;
    }

    public async Task<IReadOnlyList<Guid>> ActiveIdsAsync(CompanyAuditedWork work, Guid itemId, Guid warehouseId, int max, CancellationToken ct)
    {
        var ids = new List<Guid>();
        if (!await TableExistsAsync(work, ct)) return ids;
        await using var q = new NpgsqlCommand($"SELECT {Id} FROM {Table} WHERE {Item} = @i AND {Warehouse} = @w AND {ActivePredicate} ORDER BY {Id} LIMIT @m", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("i", itemId); q.Parameters.AddWithValue("w", warehouseId); q.Parameters.AddWithValue("m", max);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetGuid(0));
        return ids;
    }
}
