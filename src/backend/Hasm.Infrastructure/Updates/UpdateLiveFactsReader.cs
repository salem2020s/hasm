using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// Phase 4.4 read-only reader of the live migration journals (D-173 check 3 facts). Every connection runs a READ ONLY transaction; nothing is written or created; no connection string, host,
/// physical database name or credential is ever put in the facts (the TAG is <c>system</c> or the company id). A journal that is absent, unreadable, has a gap or a duplicate version, or
/// does not start at version 1 is reported as missing (<c>Journal = null</c>), never as an empty valid journal. The journal names are compared with the manifest names verbatim, so a package must list
/// migrations under the exact journal names (file names such as <c>0045_admin_approval.sql</c>).
/// </summary>
public static class UpdateLiveFactsReader
{
    public static async Task<IReadOnlyList<LiveDatabaseFacts>> ReadAsync(HasmDatabaseOptions options, CompanyRegistry registry, CancellationToken ct)
    {
        var facts = new List<LiveDatabaseFacts>
        {
            new("system", false, null, await ReadJournalAsync(options.BuildSystemConnectionString(admin: true), ct)),
        };
        foreach (var c in await registry.ListAsync(ct))
        {
            var state = c.State.ToString();
            // A company that is not Ready is refused by the evaluator without opening its database.
            var journal = c.State == ProvisioningState.Ready ? await ReadJournalAsync(options.BuildCompanyAdminConnectionString(c.PhysicalDatabaseName), ct) : null;
            facts.Add(new(c.Id.ToString("D"), true, state, journal));
        }
        return facts;
    }

    public static async Task<IReadOnlyList<AppliedMigration>?> ReadJournalAsync(string connectionString, CancellationToken ct)
    {
        try
        {
            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
            await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);
            await using var cmd = new NpgsqlCommand($"SELECT version, name, checksum FROM {SystemSchema.MigrationJournalTable} ORDER BY version", conn, tx);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var list = new List<AppliedMigration>();
            var expected = 1;
            while (await r.ReadAsync(ct))
            {
                if (r.GetInt32(0) != expected++) return null; // gap, duplicate or not starting at 1
                list.Add(new AppliedMigration(r.GetString(1), r.GetString(2)));
            }
            return list;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or InvalidCastException) { return null; }
    }
}
