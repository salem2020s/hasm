using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// The READ-ONLY access of the link service to the physical event tables (3.13-S3d, review M1 of PR 271). This file is the ONLY exemption of the source-scan guard besides the effect and the schema dictionary, and that guard
/// asserts that this file contains no write statement of any kind. It runs inside the caller's transaction and takes no lock.
/// </summary>
internal static class PhysicalEventReader
{
    /// <summary>Whether the commercial document line has a line of an outbound (kind 1) physical event.</summary>
    internal static async Task<bool> HasOutboundEventAsync(CompanyAuditedWork work, Guid documentLineId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {PEL.Table} l JOIN {PE.Table} e ON e.{PE.Id} = l.{PEL.EventId} WHERE l.{PEL.DocumentLineId} = @a AND e.{PE.Kind} = 1)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("a", documentLineId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>The executed quantity of a document line: the sum of its outbound and inbound (kinds 1 and 2) physical event lines (the quantity of rule G4 and of the derived delivered quantity; zero when none).</summary>
    internal static async Task<decimal> ExecutedQuantityAsync(CompanyAuditedWork work, Guid documentLineId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT COALESCE(sum(l.{PEL.Quantity}), 0) FROM {PEL.Table} l JOIN {PE.Table} e ON e.{PE.Id} = l.{PEL.EventId} WHERE l.{PEL.DocumentLineId} = @a AND e.{PE.Kind} IN (1, 2)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("a", documentLineId);
        return (decimal)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Whether the document has any physical event (the service mirror of the 0044 guard: a document with an event can never be cancelled or changed, I-HasEffects).</summary>
    internal static async Task<bool> HasEventAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        // the same old-schema tolerance as the other readers (PR 336 review L-3): a database below migration 0044 has no physical event table, so no document has an event
        if (!await ColumnExistsAsync(work.Connection, work.Transaction, PE.Table, PE.DocumentId, ct)) return false;
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {PE.Table} WHERE {PE.DocumentId} = @d)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> KnownColumns = new();

    /// <summary>
    /// Whether a column exists (the old-schema compatibility paths: a database below the migration that adds it). Only a POSITIVE answer is remembered, per host, port, database, table and column of the connection (the schema is the connection's current schema; a column is never dropped by a migration, the loader
    /// refuses DROP), so the hot paths (every approval, every generic stock reversal, every link) pay the catalog query once per database; a negative answer is asked again, so a database migrated later is seen at once (PR 336 review L-3).
    /// </summary>
    internal static async Task<bool> ColumnExistsAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string table, string column, CancellationToken ct)
    {
        var key = $"{conn.Host}:{conn.Port}/{conn.Database}/{table}.{column}";
        if (KnownColumns.ContainsKey(key)) return true;
        await using var q = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = @t AND column_name = @c)", conn, tx);
        q.Parameters.AddWithValue("t", table); q.Parameters.AddWithValue("c", column);
        var found = (bool)(await q.ExecuteScalarAsync(ct))!;
        if (found) KnownColumns[key] = true;
        return found;
    }

    /// <summary>Whether the stock document is the stock document of a physical event of a commercial document (I8, F-1: such a stock document is reversed only through its commercial document, never by the generic stock reversal).</summary>
    internal static async Task<bool> OwnsStockDocumentAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid stockDocumentId, CancellationToken ct)
    {
        // a company database below migration 0044 has no physical event table (the old-schema compatibility tests drive the stock services there): nothing can own the document
        if (!await ColumnExistsAsync(conn, tx, PE.Table, PE.StockDocumentId, ct)) return false;
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {PE.Table} WHERE {PE.StockDocumentId} = @s)", conn, tx);
        q.Parameters.AddWithValue("s", stockDocumentId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>
    /// The DELIVERED (executed) quantity of every line of a document, DERIVED, never stored: the sum of the kind-1 (outbound) physical event lines per line number (zero for a line without one). Lines are returned in line order, so a document
    /// without events returns every line with 0. This is the production query behind "delivered" (S3h; the S3d tests used a private copy).
    /// </summary>
    internal static async Task<IReadOnlyList<(int LineNo, decimal Quantity, decimal Delivered)>> DeliveredByLineAsync(NpgsqlConnection conn, Guid documentId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT l.{CL.LineNo}, l.{CL.Quantity}, COALESCE((SELECT sum(el.{PEL.Quantity}) FROM {PEL.Table} el JOIN {PE.Table} e ON e.{PE.Id} = el.{PEL.EventId} WHERE el.{PEL.DocumentLineId} = l.{CL.Id} AND e.{PE.Kind} = 1), 0) " +
            $"FROM {CL.Table} l WHERE l.{CL.DocumentId} = @d ORDER BY l.{CL.LineNo}", conn);
        q.Parameters.AddWithValue("d", documentId);
        var list = new List<(int, decimal, decimal)>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add((r.GetInt32(0), r.GetDecimal(1), r.GetDecimal(2)));
        return list;
    }
}
