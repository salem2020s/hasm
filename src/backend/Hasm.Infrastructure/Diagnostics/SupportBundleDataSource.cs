using Npgsql;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Diagnostics;

/// <summary>Where component health comes from. Supplied by the host (never probed here); detail text must carry no secret (it is redacted again on rendering).</summary>
public interface IBundleHealthSnapshot
{
    Task<IReadOnlyList<ComponentHealthInput>> GetAsync(CancellationToken ct);
}

/// <summary>A schema scope to read: <c>system</c> or <c>company:&lt;token&gt;</c>, with the connection string of its database (the caller chooses the credential; a read-only role is enough).</summary>
public sealed record BundleScope(string Name, string ConnectionString);

public sealed record SupportBundleData(IReadOnlyList<ComponentHealthInput> Health, IReadOnlyList<SchemaLevelInput> Schema);

/// <summary>
/// Phase 4.6 TR-4.6-BUNDLE-CONTENTS, data source (LW-M12 M-D P3). Collects what <see cref="SupportBundleSections"/> renders: component health through an injected snapshot port, and per scope (the system database and each company) the applied migration
/// versions and the number of journal rows from the migration journal table. Every scope is read in ONE READ ONLY transaction; only integers (versions, count) are selected, never row data, names, checksums or business tables.
/// A scope that cannot be read is reported as a health row (status unknown, fixed code, never the exception text) and omitted from the schema section; one failing scope never stops the others. INERT: not wired into Hasm.Admin (see the patch request).
/// </summary>
public sealed class SupportBundleDataSource(IBundleHealthSnapshot health, string systemConnectionString, Func<CancellationToken, Task<IReadOnlyList<BundleScope>>> companies)
{
    public const int CommandTimeoutSeconds = 15;

    private sealed class FuncHealth(Func<CancellationToken, Task<IReadOnlyList<ComponentHealthInput>>> f) : IBundleHealthSnapshot
    {
        public Task<IReadOnlyList<ComponentHealthInput>> GetAsync(CancellationToken ct) => f(ct);
    }

    /// <summary>Adapter for a host that has a delegate instead of a class.</summary>
    public static IBundleHealthSnapshot FromFunc(Func<CancellationToken, Task<IReadOnlyList<ComponentHealthInput>>> snapshot) => new FuncHealth(snapshot);

    public async Task<SupportBundleData> CollectAsync(CancellationToken ct)
    {
        var rows = new List<ComponentHealthInput>(); var levels = new List<SchemaLevelInput>();
        try { rows.AddRange(await health.GetAsync(ct)); }
        catch (Exception ex) when (ex is not OperationCanceledException) { rows.Add(new ComponentHealthInput("health-snapshot", "unknown", "snapshot_failed", null)); }

        var scopes = new List<BundleScope> { new("system", systemConnectionString) };
        try { scopes.AddRange(await companies(ct)); }
        catch (Exception ex) when (ex is not OperationCanceledException) { rows.Add(new ComponentHealthInput("company-list", "unknown", "company_list_failed", null)); }

        foreach (var scope in scopes)
        {
            ct.ThrowIfCancellationRequested();
            var level = await ReadScopeAsync(scope, ct);
            if (level is null) rows.Add(new ComponentHealthInput("schema-" + Token(scope.Name), "unknown", "journal_unreadable", null));
            else levels.Add(level);
        }
        return new SupportBundleData(rows, levels);
    }

    /// <summary>The two entries ready for <see cref="SupportBundle.BuildPlainWithSections"/>.</summary>
    public async Task<IReadOnlyList<SupportBundleEntry>> BuildEntriesAsync(CancellationToken ct)
    {
        var d = await CollectAsync(ct);
        return SupportBundleSections.BuildEntries(d.Health, d.Schema);
    }

    private static string Token(string scope) => new(scope.Select(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_' ? c : '-').Take(56).ToArray());

    private static async Task<SchemaLevelInput?> ReadScopeAsync(BundleScope scope, CancellationToken ct)
    {
        try
        {
            await using var conn = new NpgsqlConnection(scope.ConnectionString);
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx) { CommandTimeout = CommandTimeoutSeconds }) await ro.ExecuteNonQueryAsync(ct);
            var versions = new List<string>();
            await using (var cmd = new NpgsqlCommand($"SELECT version FROM {SystemSchema.MigrationJournalTable} ORDER BY version", conn, tx) { CommandTimeout = CommandTimeoutSeconds })
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct)) versions.Add(r.GetInt32(0).ToString("D4", System.Globalization.CultureInfo.InvariantCulture));
            await tx.RollbackAsync(ct);
            return new SchemaLevelInput(scope.Name, versions, versions.Count);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException or System.Net.Sockets.SocketException or InvalidCastException or ArgumentException) { return null; }   // ArgumentException: a malformed scope connection string must not abort the other scopes (review L-4 of LW-M12)
    }
}
