using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// V-4 remainder: a SYSTEM database backed up at an OLDER system schema (recorded prefix 0001..0040, before 0041) is restored into a new database (the restore never overwrites the source; the system copy path of the
/// recovery test), then the ordinary system migrator brings the restored copy to the latest embedded system schema. Proven: the restored copy equals the source (content digest, row counts and journal), the migrator
/// applies exactly the missing versions in order, the journal keeps the recorded checksums and holds every embedded script's checksum, no pre-existing table loses rows (later migrations may seed more), no trigger is switched off
/// and a second run applies nothing. Test-side harness only (no production change); runs on the disposable cluster only (never port 5432) and needs pg_dump and pg_restore of the server's major version on PATH.
/// </summary>
public class SystemSchemaRestoreDrillTests : PostgresTestBase
{
    private const int OldVersion = 40;
    private readonly string work = Path.Combine(Path.GetTempPath(), "hasm-sysrestore-" + Guid.NewGuid().ToString("N"));

    public override async Task DisposeAsync()
    {
        try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (IOException) { }
        await base.DisposeAsync();
    }

    private static async Task<List<(string Table, long Rows)>> RowCounts(string connectionString)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        var tables = new List<string>();
        await using (var list = new NpgsqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY 1", conn))
        await using (var r = await list.ExecuteReaderAsync()) while (await r.ReadAsync()) tables.Add(r.GetString(0));
        var result = new List<(string, long)>();
        foreach (var t in tables)
        {
            await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {new NpgsqlCommandBuilder().QuoteIdentifier(t)}", conn);
            result.Add((t, (long)(await cmd.ExecuteScalarAsync())!));
        }
        return result;
    }

    private static async Task<string> ContentDigest(string connectionString)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        var sb = new StringBuilder();
        foreach (var (table, _) in await RowCounts(connectionString))
        {
            await using var cmd = new NpgsqlCommand($"SELECT count(*)::text || ':' || coalesce(md5(string_agg(x::text, ',' ORDER BY x::text)), '') FROM {new NpgsqlCommandBuilder().QuoteIdentifier(table)} x", conn);
            sb.Append(table).Append('=').Append((string)(await cmd.ExecuteScalarAsync())!).Append(';');
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static async Task<string> Journal(string connectionString)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT coalesce(string_agg(version::text || ':' || checksum, ',' ORDER BY version), '') FROM {SystemSchema.MigrationJournalTable}", conn);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    [PostgresFact]
    public async Task A_system_backup_taken_before_migration_0041_restores_into_a_new_database_and_the_migrator_brings_it_to_the_latest_schema_intact()
    {
        Directory.CreateDirectory(work);
        var all = MigrationScript.LoadEmbedded();
        var old = all.Where(s => s.Version <= OldVersion).ToList();
        var missing = all.Where(s => s.Version > OldVersion).ToList();
        Assert.NotEmpty(missing);                                                                       // meaningful only while newer system migrations exist

        // the source: a system database at the OLD schema (created like the initializer does, then only the recorded prefix applied)
        await using (var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString()))
        {
            await conn.OpenAsync();
            var quoted = new NpgsqlCommandBuilder().QuoteIdentifier(DatabaseName);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {quoted}", conn);
            await create.ExecuteNonQueryAsync();
            await using var restrict = new NpgsqlCommand($"REVOKE ALL ON DATABASE {quoted} FROM PUBLIC", conn);
            await restrict.ExecuteNonQueryAsync();
        }
        var source = Options.BuildSystemConnectionString(admin: true);
        var applied = await new MigrationRunner(source) { AllowSuperuser = Options.AllowSuperuserMigrationAccount }.ApplyAsync(old);
        Assert.Equal([.. old.Select(s => s.Version)], applied.Applied);

        var beforeDigest = await ContentDigest(source);
        var beforeJournal = await Journal(source);
        var beforeCounts = await RowCounts(source);
        Assert.Equal((long)old.Count, beforeCounts.Single(c => c.Table == SystemSchema.MigrationJournalTable).Rows);

        // backup (the exclusion rule of an unencrypted run), archive check, restore into a NEW database
        var tool = new PgBackupTool(Options);
        var dump = Path.Combine(work, "system-old.dump");
        var locale = await tool.DumpSystemAsync(dump, [.. BackupRunService.SystemDumpExclusionsFor(encrypted: false).Select(e => SystemSchema.Resolve(e.LogicalTable))]);
        await tool.VerifyArchiveAsync(dump);
        var copy = NewTestName();
        await tool.RestoreSystemCopyFromStreamAsync(async (stdin, ct) => { await using var f = File.OpenRead(dump); await f.CopyToAsync(stdin, ct); }, copy, locale);
        var restored = new NpgsqlConnectionStringBuilder(source) { Database = copy }.ConnectionString;

        // the restored copy equals the source at the old schema, before any migration runs
        Assert.Equal(beforeJournal, await Journal(restored));
        Assert.Equal(beforeCounts, await RowCounts(restored));
        Assert.Equal(beforeDigest, await ContentDigest(restored));

        // the ordinary migrator applies exactly the missing versions, in order
        var runner = new MigrationRunner(restored) { AllowSuperuser = Options.AllowSuperuserMigrationAccount };
        var result = await runner.ApplyAsync(all);
        Assert.Equal([.. missing.Select(s => s.Version)], result.Applied);
        Assert.Equal(old.Count, result.AlreadyApplied);

        // journal keeps the old checksums and holds every embedded script's checksum
        var journal = await Journal(restored);
        Assert.StartsWith(beforeJournal + ",", journal);
        Assert.Equal(string.Join(",", all.OrderBy(s => s.Version).Select(s => $"{s.Version}:{s.Checksum}")), journal);

        // every table that existed keeps its exact row count (new tables may only add; the journal grows)
        var after = await RowCounts(restored);
        // (a later system migration may legitimately SEED rows, e.g. a new permission or role mapping, so existing tables may only grow, never shrink or vanish)
        foreach (var (table, rows) in beforeCounts.Where(c => c.Table != SystemSchema.MigrationJournalTable))
            Assert.True(after.Any(a => a.Table == table && a.Rows >= rows), $"table {table} lost rows or vanished: before {rows}, after {after.FirstOrDefault(a => a.Table == table).Rows}");
        await MigrationRunner.EnsureNoSwitchedOffAsync(restored);

        // idempotent
        var again = await runner.ApplyAsync(all);
        Assert.Empty(again.Applied);
        Assert.Equal(all.Count, again.AlreadyApplied);
    }
}
