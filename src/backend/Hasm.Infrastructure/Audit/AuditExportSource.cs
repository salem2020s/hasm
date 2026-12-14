using System.Runtime.CompilerServices;
using Npgsql;

namespace Hasm.Infrastructure.Audit;

// Phase 4.6 S3b/S4: the READ side of audit export and retention reporting. Every statement here is a SELECT inside a READ ONLY, snapshot-consistent transaction on ONE stream (selected by the stream key, never by caller text).
// The table and column names come from AuditTableMap (compile-time constants). A source-scan test pins that this file contains no write statement.

public interface IAuditRecordSource
{
    /// <summary>The stored records of ONE stream within the optional inclusive sequence range, ascending. Another stream's rows are never returned.</summary>
    Task<IReadOnlyList<AuditRecord>> ReadRangeAsync(AuditStream stream, long? fromSeq, long? toSeq, CancellationToken ct);

    /// <summary>Sequence, time and approximate size of every row of the stream, ascending (retention reporting; no content leaves the database layer).</summary>
    IAsyncEnumerable<AuditRowInfo> ReadRowInfoAsync(AuditStream stream, CancellationToken ct);
}

public sealed class PostgresAuditRecordSource(string connectionString) : IAuditRecordSource
{
    private async Task<(NpgsqlConnection Conn, NpgsqlTransaction Tx)> OpenReadOnlyAsync(CancellationToken ct)
    {
        var conn = new NpgsqlConnection(connectionString);
        try
        {
            await conn.OpenAsync(ct);
            var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
            await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);
            return (conn, tx);
        }
        catch { await conn.DisposeAsync(); throw; }
    }

    public async Task<IReadOnlyList<AuditRecord>> ReadRangeAsync(AuditStream stream, long? fromSeq, long? toSeq, CancellationToken ct)
    {
        var map = AuditTableMap.For(stream);
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using (conn) await using (tx)
        {
            var sql = $"SELECT {map.SelectColumns} FROM {map.Table} WHERE {map.StreamKey} = @s"
                + (fromSeq is null ? "" : $" AND {map.Seq} >= @f") + (toSeq is null ? "" : $" AND {map.Seq} <= @t") + $" ORDER BY {map.Seq}";
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("s", stream.Key);
            if (fromSeq is { } f) cmd.Parameters.AddWithValue("f", f);
            if (toSeq is { } t) cmd.Parameters.AddWithValue("t", t);
            var list = new List<AuditRecord>();
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) list.Add(AuditStorage.Read(rd));
            return list;
        }
    }

    public async IAsyncEnumerable<AuditRowInfo> ReadRowInfoAsync(AuditStream stream, [EnumeratorCancellation] CancellationToken ct)
    {
        var map = AuditTableMap.For(stream);
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using (conn) await using (tx)
        {
            await using var cmd = new NpgsqlCommand($"SELECT {map.Seq}, {map.OccurredAtUtc}, COALESCE(octet_length({map.Detail}), 0) FROM {map.Table} WHERE {map.StreamKey} = @s ORDER BY {map.Seq}", conn, tx);
            cmd.Parameters.AddWithValue("s", stream.Key);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct))
                yield return new AuditRowInfo(rd.GetInt64(0), AuditCanonical.ToMicros(rd.GetFieldValue<DateTimeOffset>(1)), AuditRetentionAccumulator.FixedRowBytes + (int)Math.Min(int.MaxValue / 2, rd.GetInt32(2)));
        }
    }
}
