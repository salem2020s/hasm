using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPostingReversal;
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

    /// <summary>The outbound (kind 1) event lines of a commercial document with the delivery line each names and its quantity, ordered by event ordinal and line number (S4d-5b: the kind 1 record names the event line of a stock-bearing line). Read only.</summary>
    internal static async Task<IReadOnlyList<(Guid DocumentLineId, Guid EventId, int LineNo, decimal Quantity)>> OutboundEventLinesAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        var rows = new List<(Guid, Guid, int, decimal)>();
        await using var q = new NpgsqlCommand($"SELECT l.{PEL.DocumentLineId}, l.{PEL.EventId}, l.{PEL.LineNo}, l.{PEL.Quantity} FROM {PE.Table} e JOIN {PEL.Table} l ON l.{PEL.EventId} = e.{PE.Id} WHERE e.{PE.DocumentId} = @d AND e.{PE.Kind} = 1 ORDER BY e.{PE.Ordinal}, l.{PEL.LineNo}", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add((r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetDecimal(3)));
        return rows;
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

/// <summary>The checks of the physical-track reconciliation report (Phase 3.13 S4-R1, D-318): one finding per check, a total and a bounded, deterministic sample of ids.</summary>
public sealed record ReconciliationFinding(string Check, long Count, IReadOnlyList<Guid> Sample);

/// <summary>Stable names of the physical-track checks (data, not error codes).</summary>
public static class PhysicalTrackChecks
{
    public const string LineOverExecuted = "line_over_executed";
    public const string ExecutingLineNotExecuted = "executing_line_not_executed";
    public const string EventOnNonExecutingDocument = "event_on_non_executing_document";
    public const string EventLineCountMismatch = "event_line_count_mismatch";
    public const string EventStockDocumentNotPosted = "event_stock_document_not_posted";
    public const string EventStockPostingReversed = "event_stock_posting_reversed";
    public const string EventLedgerEffectPending = "event_ledger_effect_pending";
    public const string EventLedgerEffectFailed = "event_ledger_effect_failed";
    public static IReadOnlyList<string> All { get; } = [LineOverExecuted, ExecutingLineNotExecuted, EventOnNonExecutingDocument, EventLineCountMismatch, EventStockDocumentNotPosted, EventStockPostingReversed, EventLedgerEffectPending, EventLedgerEffectFailed];
}

/// <summary>
/// The READ-ONLY queries of the physical-track reconciliation (D-318; it lives in this file so that the read-only exemption of the source-scan guard covers it). Every check restates a rule of the approved invariant design
/// (docs/PHASE-3.13-D272-INVARIANT-DESIGN.md I1, I2, I4/I8 and the journal states of D-216) as a query over what is stored; none is a new accounting rule. The journal states follow <c>StockPostingService.DeriveState</c> (reversed first, then NO journal = "no journal required" (never pending: a zero-value issue creates none), then status 1, 2, 3 pending, 4 posted, 5 and 6 failed) except for the F-352 Failed case of D-465 (a draft reversal entry cancelled while the original entry is still posted), which this report does not derive: a commercial-owned stock posting cannot be reversed by the generic route, and any reversal of one is already flagged by <c>EventStockPostingReversed</c>, so no case is hidden; the inventory valuation close probe carries the F-352 check. The report reads the CURRENT state (it is not dated); only the stock valuation section honours the as-of date. The caller owns the (read-only) transaction.
/// </summary>
internal static class PhysicalTrackReconciliation
{
    private const int SampleSize = 20;
    private static readonly string Executed = $"COALESCE((SELECT sum(el.{PEL.Quantity}) FROM {PEL.Table} el JOIN {PE.Table} e ON e.{PE.Id} = el.{PEL.EventId} WHERE el.{PEL.DocumentLineId} = l.{CL.Id} AND e.{PE.Kind} IN (1, 2)), 0)";
    // an executing document by its STORED role and mode (I2): role 2 always, role 1 in direct mode (mode 1); the status must be Approved (3)
    private static readonly string ExecutingDocument = $"d.{CD.Status} = 3 AND (d.{Role.PhysicalRole} = 2 OR (d.{Role.PhysicalRole} = 1 AND d.{CD.Mode} = 1))";
    private static readonly string PostingOf = $"FROM {SP.Table} p WHERE p.{SP.DocumentId} = e.{PE.StockDocumentId}";
    private static readonly string NotReversed = $"NOT EXISTS (SELECT 1 FROM {RV.Table} r WHERE r.{RV.PostingId} = p.{SP.Id})";

    private static IReadOnlyList<(string Check, string IdQuery)> Queries { get; } =
    [
        (PhysicalTrackChecks.LineOverExecuted, $"SELECT l.{CL.Id} FROM {CL.Table} l WHERE {Executed} > l.{CL.Quantity}"),
        (PhysicalTrackChecks.ExecutingLineNotExecuted, $"SELECT l.{CL.Id} FROM {CL.Table} l JOIN {CD.Table} d ON d.{CD.Id} = l.{CL.DocumentId} WHERE d.{CD.DocType} = ANY(@types) AND {ExecutingDocument} AND {Executed} < l.{CL.Quantity}"),
        (PhysicalTrackChecks.EventOnNonExecutingDocument, $"SELECT e.{PE.Id} FROM {PE.Table} e JOIN {CD.Table} d ON d.{CD.Id} = e.{PE.DocumentId} WHERE e.{PE.Kind} IN (1, 2) AND NOT ({ExecutingDocument})"),
        (PhysicalTrackChecks.EventLineCountMismatch, $"SELECT e.{PE.Id} FROM {PE.Table} e WHERE e.{PE.LineCount} <> (SELECT count(*) FROM {PEL.Table} el WHERE el.{PEL.EventId} = e.{PE.Id})"),
        (PhysicalTrackChecks.EventStockDocumentNotPosted, $"SELECT e.{PE.Id} FROM {PE.Table} e WHERE NOT EXISTS (SELECT 1 {PostingOf})"),
        (PhysicalTrackChecks.EventStockPostingReversed, $"SELECT e.{PE.Id} FROM {PE.Table} e WHERE EXISTS (SELECT 1 {PostingOf} AND NOT {NotReversed})"),
        (PhysicalTrackChecks.EventLedgerEffectPending, $"SELECT e.{PE.Id} FROM {PE.Table} e WHERE EXISTS (SELECT 1 {PostingOf} AND {NotReversed} AND EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.Id} = p.{SP.JournalEntryId} AND j.{JE.Status} IN (1, 2, 3)))"),
        (PhysicalTrackChecks.EventLedgerEffectFailed, $"SELECT e.{PE.Id} FROM {PE.Table} e WHERE EXISTS (SELECT 1 {PostingOf} AND {NotReversed} AND EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.Id} = p.{SP.JournalEntryId} AND j.{JE.Status} IN (5, 6)))"),
    ];

    /// <summary>Runs every check in the order of <see cref="PhysicalTrackChecks.All"/>; <paramref name="executingTypes"/> are the document types that have a physical effect (the registry's, static data).</summary>
    internal static async Task<IReadOnlyList<ReconciliationFinding>> RunAsync(NpgsqlConnection conn, NpgsqlTransaction tx, IReadOnlyCollection<string> executingTypes, CancellationToken ct)
    {
        var list = new List<ReconciliationFinding>(Queries.Count);
        foreach (var (check, ids) in Queries)
        {
            await using var q = new NpgsqlCommand($"SELECT (SELECT count(*) FROM ({ids}) a), ARRAY(SELECT b.id FROM ({ids}) b(id) ORDER BY b.id LIMIT {SampleSize})", conn, tx);
            q.Parameters.Add(new NpgsqlParameter("types", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = executingTypes.ToArray() });
            await using var r = await q.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            list.Add(new ReconciliationFinding(check, r.GetInt64(0), r.GetFieldValue<Guid[]>(1)));
        }
        return list;
    }
}
