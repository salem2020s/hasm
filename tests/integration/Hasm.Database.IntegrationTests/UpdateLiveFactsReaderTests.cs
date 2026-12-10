using Hasm.Infrastructure.SystemDatabase;
using Hasm.Infrastructure.Updates;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 4.4: the read-only live journal reader against a real system database (isolated test cluster only).</summary>
public class UpdateLiveFactsReaderTests : PostgresTestBase
{
    [PostgresFact]
    public async Task Reads_the_applied_journal_in_order_without_changing_it()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var before = await Scalar<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}");
        var journal = await UpdateLiveFactsReader.ReadJournalAsync(Options.BuildSystemConnectionString(admin: true), CancellationToken.None);
        Assert.NotNull(journal);
        Assert.Equal((int)before, journal!.Count);
        var embedded = MigrationScript.LoadEmbedded();
        Assert.Equal(embedded.Select(s => (s.Name, s.Checksum)), journal.Select(j => (j.Name, j.Checksum)));
        Assert.Equal(before, await Scalar<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
    }

    [PostgresFact]
    public async Task A_gap_in_the_journal_is_reported_as_missing_never_as_valid()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        await Exec($"DELETE FROM {SystemSchema.MigrationJournalTable} WHERE version = 3");
        Assert.Null(await UpdateLiveFactsReader.ReadJournalAsync(Options.BuildSystemConnectionString(admin: true), CancellationToken.None));
    }

    [PostgresFact]
    public async Task An_unreachable_or_absent_journal_is_reported_as_missing()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        await Exec($"DROP TABLE {SystemSchema.MigrationJournalTable}");
        Assert.Null(await UpdateLiveFactsReader.ReadJournalAsync(Options.BuildSystemConnectionString(admin: true), CancellationToken.None));
    }
}
