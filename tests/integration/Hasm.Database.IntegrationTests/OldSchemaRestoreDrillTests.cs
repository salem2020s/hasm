using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// V-4 / B-4 drill: a backup taken at an OLDER company schema (the recorded prefix 0001..0050, i.e. before 0051) is restored into a clean database slot (the original database is dropped, the backup is
/// restored under the same registered physical name), then the ordinary migrator brings it to the latest embedded schema. Proven: the restored copy equals the source (content digest), the journal keeps the
/// recorded checksums and the migrator applies exactly the missing versions, every pre-existing table keeps its exact row count, the old rows are unchanged, the business audit chain verifies before and after,
/// the main-branch invariant holds, no trigger is switched off, a second run is UpToDate and the upgraded company accepts a new audited write. Test-side harness only (no production change); runs on the
/// disposable cluster only (never port 5432) and needs pg_dump and pg_restore of the server's major version on PATH.
/// </summary>
public abstract class OldSchemaRestoreDrillBase : BranchTestBase
{
    /// <summary>The recorded older schema: migrations up to and including this version are applied before the backup is taken.</summary>
    protected virtual int OldVersion => 50;

    protected readonly string Work = Path.Combine(Path.GetTempPath(), "hasm-oldrestore-" + Guid.NewGuid().ToString("N"));
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= OldVersion)];   // lazy; widened after the migration (the resolver reads this list at every schema check)
    protected static IReadOnlyList<MigrationScript> Latest => MigrationScript.LoadEmbeddedCompany();
    protected void WidenToLatest() { scripts!.Clear(); scripts.AddRange(Latest); }

    public override async Task DisposeAsync()
    {
        try { if (Directory.Exists(Work)) Directory.Delete(Work, true); } catch (IOException) { }
        await base.DisposeAsync();
    }

    protected string Conn(CompanyRecord c) => Options.BuildCompanyAdminConnectionString(c.PhysicalDatabaseName);

    protected async Task<List<(string Table, long Rows)>> RowCounts(CompanyRecord c)
    {
        await using var conn = new NpgsqlConnection(Conn(c));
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

    /// <summary>Exact row count and a hash of every row (all columns) of every public table: any change to data shows. Meaningful for equality of two copies at the SAME schema.</summary>
    protected async Task<string> ContentDigest(CompanyRecord c)
    {
        await using var conn = new NpgsqlConnection(Conn(c));
        await conn.OpenAsync();
        var sb = new StringBuilder();
        foreach (var (table, _) in await RowCounts(c))
        {
            await using var cmd = new NpgsqlCommand($"SELECT count(*)::text || ':' || coalesce(md5(string_agg(x::text, ',' ORDER BY x::text)), '') FROM {new NpgsqlCommandBuilder().QuoteIdentifier(table)} x", conn);
            sb.Append(table).Append('=').Append((string)(await cmd.ExecuteScalarAsync())!).Append(';');
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>Hash of the branch rows over columns that exist since migration 0004 and are never rewritten by a later migration.</summary>
    protected Task<string> BranchRows(CompanyRecord c) =>
        InCompany<string>(c.PhysicalDatabaseName, $"SELECT md5(string_agg(b.{Br.Id}::text || '|' || b.{Br.Code} || '|' || coalesce(b.{Br.NameEn}, '') || '|' || b.{Br.IsMain}::text || '|' || b.{Br.IsActive}::text, ',' ORDER BY b.{Br.Code})) FROM {Br.Table} b");

    protected Task<string> Journal(CompanyRecord c) =>
        InCompany<string>(c.PhysicalDatabaseName, $"SELECT coalesce(string_agg(version::text || ':' || checksum, ',' ORDER BY version), '') FROM {SystemSchema.MigrationJournalTable}");

    protected async Task<AuditVerificationReport> Chain(CompanyRecord c) =>
        await Verifier(c).VerifyAsync(AuditStream.ForBusiness(c.Id));

    /// <summary>Old schema, populated and audited; backed up; the database dropped; the backup restored under the same registered name. Returns the evidence taken BEFORE the backup.</summary>
    protected async Task<(string Digest, string BranchHash, string Journal, long AuditEvents, List<(string Table, long Rows)> Counts)> BackUpDropAndRestore()
    {
        await Prepare();
        Directory.CreateDirectory(Work);
        Assert.Equal((long)OldVersion, await Count(Company, SystemSchema.MigrationJournalTable));
        foreach (var n in new[] { 1, 2, 3 }) await AppendBusinessEvent($"old-schema event {n}");

        var report = await Chain(Company);
        AssertVerified(report);
        var before = (Digest: await ContentDigest(Company), BranchHash: await BranchRows(Company), Journal: await Journal(Company), report.Events, Counts: await RowCounts(Company));
        Assert.True(before.Events >= 3);

        var tool = new PgBackupTool(Options);
        var dump = Path.Combine(Work, "old.dump");
        var locale = await tool.DumpAsync(Company.PhysicalDatabaseName, dump);
        await tool.VerifyArchiveAsync(dump);
        await TestDatabaseDrop.ExecuteAsync(Options.BuildMaintenanceConnectionString(), Company.PhysicalDatabaseName);          // the clean slot: the database is gone, the registry row remains
        await tool.RestoreIntoNewDatabaseAsync(dump, Company.PhysicalDatabaseName, NewTestName(), locale);                      // the source name only has to be a valid test database name (the locale comes from the backup)

        // the restored copy at the OLD schema equals the source and still verifies, before any migration runs
        Assert.Equal(before.Digest, await ContentDigest(Company));
        Assert.Equal(before.Journal, await Journal(Company));
        Assert.Equal(before.Counts, await RowCounts(Company));
        await new CompanyProvisioner(Options, Registry).VerifyMappingAsync((await Registry.GetAsync(Company.Id))!);
        AssertVerified(await Chain(Company), before.Events);
        return before;
    }

    /// <summary>
    /// One authenticated business-audit event written as the OWNER account through the real audit trail (the same transaction, commit and anchoring path the services use). The services cannot be used on the old
    /// schema: the runtime schema gate of this build requires the tables of every later migration.
    /// </summary>
    protected async Task AppendBusinessEvent(string detail)
    {
        await using var conn = new NpgsqlConnection(Conn(Company));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var work = new CompanyAuditedWork(Company.Id, conn, tx, Audit, Clock);
        await work.AppendAuditAsync(new AuditEventData(ConfigAuditEvents.BranchUpdated, Admin.Id, null, Guid.NewGuid(), detail));
        await Audit.CommitAsync(tx, work.Receipts);
    }

    private static void AssertVerified(AuditVerificationReport r, long? events = null)
    {
        Assert.True(r.Verdict == AuditVerdict.Verified, $"audit chain not verified: {r.Verdict}: {string.Join(", ", r.Findings.Select(f => $"{f.Code}@{f.Seq}"))}");
        if (events is { } e) Assert.Equal(e, r.Events);
    }

    protected async Task AssertUpgraded((string Digest, string BranchHash, string Journal, long AuditEvents, List<(string Table, long Rows)> Counts) before)
    {
        var all = Latest;
        var missing = all.Where(s => s.Version > OldVersion).ToList();
        Assert.NotEmpty(missing);                                                                                       // the drill is meaningful only while newer migrations exist
        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry).MigrateAsync(Company.Id));
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([.. missing.Select(s => s.Version)], outcome.Applied);                                              // exactly the missing versions, in order
        WidenToLatest();

        // journal: the recorded old checksums are untouched and every embedded script is journalled with its checksum
        var journal = await Journal(Company);
        Assert.StartsWith(before.Journal + ",", journal);
        Assert.Equal(string.Join(",", all.OrderBy(s => s.Version).Select(s => $"{s.Version}:{s.Checksum}")), journal);
        // data: every table that existed keeps its exact row count (new tables may only add), old branch rows are unchanged
        var after = await RowCounts(Company);
        foreach (var (table, rows) in before.Counts.Where(c => c.Table != SystemSchema.MigrationJournalTable)) Assert.Contains((table, rows), after);   // the journal itself grows (asserted above)
        Assert.Equal(before.BranchHash, await BranchRows(Company));
        // audit chain and invariants
        AssertVerified(await Chain(Company), before.AuditEvents);
        Assert.Equal(1L, await MainCount());
        await MigrationRunner.EnsureNoSwitchedOffAsync(Conn(Company));
        // idempotent, and the upgraded company takes a new audited write that keeps the chain verified
        Assert.Equal(CompanyMigrationStatus.UpToDate, Assert.Single(await new CompanyMigrator(Options, Registry).MigrateAsync(Company.Id)).Status);
        await AppendBusinessEvent("after upgrade");
        Assert.Equal(before.AuditEvents + 1, (await Chain(Company)).Events);
        AssertVerified(await Chain(Company));
    }
}

public class OldSchemaRestoreDrillTests : OldSchemaRestoreDrillBase
{
    [PostgresFact]
    public async Task A_backup_taken_before_migration_0051_restores_into_a_clean_slot_and_the_migrator_brings_it_to_the_latest_schema_intact()
    {
        var before = await BackUpDropAndRestore();
        await AssertUpgraded(before);
    }
}

/// <summary>V-4 remainder: the same drill for a backup taken at company schema 0051 (before 0052).</summary>
public class OldSchemaRestore0051DrillTests : OldSchemaRestoreDrillBase
{
    protected override int OldVersion => 51;

    [PostgresFact]
    public async Task A_backup_taken_before_migration_0052_restores_into_a_clean_slot_and_the_migrator_brings_it_to_the_latest_schema_intact()
    {
        var before = await BackUpDropAndRestore();
        await AssertUpgraded(before);
    }
}

/// <summary>V-4 remainder: the same drill for a backup taken at company schema 0049 (before 0050).</summary>
public class OldSchemaRestore0049DrillTests : OldSchemaRestoreDrillBase
{
    protected override int OldVersion => 49;

    [PostgresFact]
    public async Task A_backup_taken_before_migration_0050_restores_into_a_clean_slot_and_the_migrator_brings_it_to_the_latest_schema_intact()
    {
        var before = await BackUpDropAndRestore();
        await AssertUpgraded(before);
    }
}

/// <summary>The same drill followed by <c>grant-company-runtime</c> (needs the isolated role-capable service, like every role test).</summary>
public class OldSchemaRestoreGrantDrillTests : OldSchemaRestoreDrillBase
{
    protected override bool RolesRequired => true;

    [PostgresRoleFact]
    public async Task After_the_old_schema_restore_and_migration_the_runtime_grant_succeeds_and_the_company_login_works()
    {
        var before = await BackUpDropAndRestore();
        await AssertUpgraded(before);
        var grant = await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        Assert.Equal(RuntimeGrantOutcome.Applied, grant.Outcome);
        Assert.True(grant.LoginVerified);
        Assert.True(grant.CredentialPresent);
    }
}
