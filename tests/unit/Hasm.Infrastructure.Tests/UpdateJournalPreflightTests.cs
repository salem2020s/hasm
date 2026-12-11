using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.4 preflight check 3: applied migrations must be an exact prefix of the package list (pure, no database).</summary>
public sealed class UpdateJournalPreflightTests
{
    private static UpdateManifest Manifest() => new(1, "hasm", "1.2.0", "b1", DateTimeOffset.UnixEpoch, "uk-x", new("1.0.0", "1.1.9"), ["win-x64"],
        new(2, 2, [new("system", "s1", "a1"), new("system", "s2", "a2"), new("company", "c1", "b1"), new("company", "c2", "b2")]), [16],
        new(3, new("1.0.0", "1.2.0")), new(2, []), []);

    private static AppliedMigration[] S(int n) => new[] { new AppliedMigration("s1", "a1"), new AppliedMigration("s2", "a2") }.Take(n).ToArray();
    private static AppliedMigration[] C(int n) => new[] { new AppliedMigration("c1", "b1"), new AppliedMigration("c2", "b2") }.Take(n).ToArray();
    private static LiveDatabaseFacts Sys(AppliedMigration[]? j) => new("system", false, null, j);
    private static LiveDatabaseFacts Co(string tag, AppliedMigration[]? j, string state = "Ready") => new(tag, true, state, j);
    private static string[] Codes(UpdatePreflightReport r) => r.Findings.Select(f => f.Code + ":" + f.Tag).ToArray();

    [Fact]
    public void Exact_prefixes_and_empty_journals_pass() =>
        Assert.True(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(S(1)), Co("c-1", C(2)), Co("c-2", C(0))]).Ok);

    [Fact]
    public void Edited_checksum_or_name_or_order_is_refused()
    {
        Assert.Equal(["migration_journal_incompatible:system"], Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys([new("s1", "zz")])])));
        Assert.Equal(["migration_journal_incompatible:c-1"], Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(S(2)), Co("c-1", [new("cX", "b1")])])));
        Assert.Equal(["migration_journal_incompatible:system"], Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys([S(2)[1], S(2)[0]])])));
    }

    [Fact]
    public void Unknown_extra_applied_migration_is_refused() =>
        Assert.Equal(["migration_journal_incompatible:c-1"], Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(S(2)), Co("c-1", [.. C(2), new("c3", "b3")])])));

    [Fact]
    public void Gap_is_not_a_prefix() =>
        Assert.Equal(["migration_journal_incompatible:system"], Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys([S(2)[1]])])));

    [Theory]
    [InlineData("Provisioning")] [InlineData("Failed")] [InlineData("Restoring")] [InlineData("ready")] [InlineData("")] 
    public void Company_not_exactly_ready_is_refused(string state) =>
        Assert.Equal(["company_not_ready:c-1"], Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(S(2)), Co("c-1", C(2), state)])));

    [Fact]
    public void Missing_journal_is_refused() =>
        Assert.Equal(["migration_journal_missing:system", "migration_journal_missing:c-1"], Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(null), Co("c-1", null)])));

    [Fact]
    public void Missing_or_duplicate_system_and_duplicate_or_blank_tags_are_refused()
    {
        Assert.Contains("system_database_facts_invalid:system", Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Co("c-1", C(1))])));
        Assert.Contains("system_database_facts_invalid:system", Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(S(1)), new("system2", false, null, S(1))])));
        Assert.Contains("database_tag_invalid:c-1", Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(S(1)), Co("c-1", C(1)), Co("c-1", C(1))])));
        Assert.Contains("database_tag_invalid:unknown", Codes(UpdateJournalPreflight.Evaluate(Manifest(), [Sys(S(1)), Co(" ", C(1))])));
    }

    [Fact]
    public void Every_database_is_reported_not_just_the_first() =>
        Assert.Equal(2, UpdateJournalPreflight.Evaluate(Manifest(), [Sys([new("s1", "x")]), Co("c-1", C(1), "Failed")]).Findings.Count);
}
