using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using Ro = Hasm.Infrastructure.SystemDatabase.SystemSchema.Role;
using Rp = Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// System migration 0046 (the Cash Approver preset, owner-authorized 2026-12-11; protected change A, its ApprovedTriggerSwitches entry): the entry binds the exact checksum, and BOTH immutability triggers it pauses
/// (roles and role permissions) are enabled again after the migration, after a failing run (transactional restoration) and after a refused, edited copy of the file. Disposable cluster only.
/// </summary>
public class CashApproverMigrationTests : PostgresTestBase
{
    private const string AuthorizedChecksum = "a92baf0b0f7c271afe555cf9c35d2f9d8eca425152fa88fe4f74e0f93c2d8a6b";
    private static readonly IReadOnlyList<MigrationScript> All = MigrationScript.LoadEmbedded();
    private static readonly MigrationScript Approver = All.Single(s => s.Name == "0046_cash_approver_preset.sql");
    private static readonly (string Table, string Trigger)[] Triggers = [(Ro.Table, Ro.GuardTrigger), (Rp.Table, Rp.GuardTrigger)];

    private Task<string> State(string table, string trigger) =>
        Scalar<string>($"SELECT t.tgenabled::text FROM pg_trigger t WHERE t.tgrelid = '{table}'::regclass AND t.tgname = '{trigger}'");

    private async Task AssertBothEnabledAndNothingOff()
    {
        foreach (var (table, trigger) in Triggers) Assert.Equal("O", await State(table, trigger));
        Assert.Equal(0L, await Scalar<long>("SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgenabled <> 'O'"));
    }

    private async Task<MigrationRunner> InstallationBeforeTheMigration()
    {
        await using (var maintenance = new NpgsqlConnection(Options.BuildMaintenanceConnectionString()))
        {
            await maintenance.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {new NpgsqlCommandBuilder().QuoteIdentifier(Options.SystemDatabaseName!)}", maintenance);
            await create.ExecuteNonQueryAsync();
        }
        var runner = new MigrationRunner(Options.BuildSystemConnectionString(admin: true));
        var before = All.Where(s => s.Version < Approver.Version).ToList();
        Assert.Equal(before.Count, (await runner.ApplyAsync(before)).Applied.Count);
        return runner;
    }

    [Fact]
    public void The_allowlist_entry_binds_the_authorized_checksum_the_file_and_exactly_the_two_triggers()
    {
        var entry = Assert.Single(MigrationGuard.ApprovedTriggerSwitches, e => e.Set == MigrationSet.System && e.Version == 46);
        Assert.Equal("0046_cash_approver_preset.sql", entry.Name);
        Assert.Equal(AuthorizedChecksum, entry.Checksum);
        Assert.Equal(AuthorizedChecksum, Approver.Checksum);                                        // the embedded file IS the authorized file
        Assert.Equal(new[] { "t_359332ac/r_d3408f58", "t_3e3d4119/r_2601e368" }, entry.Triggers.Order(StringComparer.Ordinal));
        Assert.Equal(new[] { $"{Ro.Table}/{Ro.GuardTrigger}", $"{Rp.Table}/{Rp.GuardTrigger}" }.Order(StringComparer.Ordinal), entry.Triggers.Order(StringComparer.Ordinal));
    }

    [PostgresFact]
    public async Task After_the_migration_both_triggers_are_enabled_again_and_the_preset_is_immutable()
    {
        var runner = await InstallationBeforeTheMigration();
        var result = await runner.ApplyAsync(All.Where(s => s.Version <= Approver.Version).ToList());
        Assert.Equal([Approver.Version], result.Applied);
        Assert.Equal(AuthorizedChecksum, await Scalar<string>($"SELECT checksum FROM {SystemSchema.MigrationJournalTable} WHERE version = {Approver.Version}"));
        await AssertBothEnabledAndNothingOff();
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Ro.Table} WHERE {Ro.PresetKey} = 'cash-approver'"));
        Assert.Equal(6L, await Scalar<long>($"SELECT count(*) FROM {Rp.Table} WHERE {Rp.RoleId} = '5c1b0f6e-0000-4a00-8000-00000000000d'"));
        // the immutability is back: a later change of the preset is refused
        await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {Rp.Table} ({Rp.RoleId},{Rp.Permission}) VALUES ('5c1b0f6e-0000-4a00-8000-00000000000d','company.cashvouchers.create')"));
    }

    [PostgresFact]
    public async Task A_failing_run_of_the_migration_rolls_back_and_leaves_both_triggers_enabled()
    {
        var runner = await InstallationBeforeTheMigration();
        // plant a role with the id of the preset (the test pauses the guard for exactly this insert and restores it), so the INSERT of 0046 fails AFTER it has paused both triggers
        await Exec($"ALTER TABLE {Ro.Table} DISABLE TRIGGER {Ro.GuardTrigger}");
        await Exec($"INSERT INTO {Ro.Table} ({Ro.Id},{Ro.CompanyId},{Ro.PresetKey},{Ro.Name},{Ro.IsActive},{Ro.CreatedAtUtc},{Ro.UpdatedAtUtc}) VALUES ('5c1b0f6e-0000-4a00-8000-00000000000d', NULL, 'zz-planted', 'Planted', true, now(), now())");
        await Exec($"ALTER TABLE {Ro.Table} ENABLE TRIGGER {Ro.GuardTrigger}");

        var failure = await Assert.ThrowsAnyAsync<Exception>(() => runner.ApplyAsync(All.Where(s => s.Version <= Approver.Version).ToList()));
        var pg = Assert.IsType<PostgresException>(failure is PostgresException ? failure : failure.InnerException);
        Assert.Equal("23505", pg.SqlState);                                                            // the planted primary key, not any other failure

        await AssertBothEnabledAndNothingOff();                                                        // the pause was inside the failed transaction
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable} WHERE version = {Approver.Version}"));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Rp.Table} WHERE {Rp.RoleId} = '5c1b0f6e-0000-4a00-8000-00000000000d'"));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Ro.Table} WHERE {Ro.PresetKey} = 'zz-planted'"));   // only the planted row is there
    }

    [PostgresFact]
    public async Task An_edited_copy_of_the_file_is_refused_and_changes_nothing()
    {
        var runner = await InstallationBeforeTheMigration();
        var edited = MigrationScript.Parse(Approver.Name, Approver.Sql + "\n-- edited\n");
        Assert.NotEqual(AuthorizedChecksum, edited.Checksum);

        await Assert.ThrowsAsync<MigrationException>(() => runner.ApplyAsync([.. All.Where(s => s.Version < Approver.Version), edited]));

        await AssertBothEnabledAndNothingOff();
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ro.Table} WHERE {Ro.PresetKey} = 'cash-approver'"));
    }
}
