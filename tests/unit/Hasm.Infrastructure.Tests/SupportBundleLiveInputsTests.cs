using Hasm.Infrastructure.Diagnostics;
using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class SupportBundleLiveInputsTests
{
    private const string Canary = "Server=db.internal;Password=hunter2secret";
    private static readonly DateTimeOffset T = new(2026, 12, 16, 1, 0, 0, TimeSpan.Zero);
    private static readonly Guid C1 = Guid.Parse("11111111-1111-1111-1111-111111111111"), C2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static IReadOnlyList<LiveDatabaseFacts> Facts() =>
    [
        new("system", false, null, [new("0001_init.sql", "a"), new("0002_users.sql", "b")]),
        new(C1.ToString("D"), true, "Ready", [new("0001_init.sql", "a")]),
        new(C2.ToString("D"), true, "Provisioning", null),
    ];

    [Fact]
    public void Entries_describe_health_and_schema_levels_without_names_or_row_data()
    {
        var e = SupportBundleLiveInputs.Entries(Facts(), T);
        Assert.Equal(["health.txt", "schema-levels.txt"], e.Select(x => x.Name));
        var health = e[0].Content; var schema = e[1].Content;
        Assert.Contains("system-db status=ok", health);
        Assert.Contains($"company-db-{C1:D} status=ok", health);
        Assert.Contains($"company-db-{C2:D} status=down", health);
        Assert.Contains("detail=journal_unreadable", health);
        Assert.Contains("system applied=2 latest=0002", schema);
        Assert.Contains($"company:{C1:D} applied=1 latest=0001", schema);
        Assert.DoesNotContain("users", schema);                                         // only leading numbers, never migration names
    }

    [Fact]
    public void A_not_ready_company_is_degraded_with_its_state_word_and_unknown_state_text_cannot_leak_a_secret()
    {
        var f = new List<LiveDatabaseFacts> { new(C1.ToString("D"), true, Canary, [new("0001_x.sql", "a")]) };
        var health = SupportBundleLiveInputs.Entries(f, T)[0].Content;
        Assert.Contains("status=degraded", health);
        Assert.DoesNotContain("hunter2secret", health);                                  // redactor on the detail
    }

    [Fact]
    public void The_mapper_is_pure_no_io_in_the_source()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        var src = File.ReadAllText(Path.Combine(d!.FullName, "src", "backend", "Hasm.Infrastructure", "Diagnostics", "SupportBundleLiveInputs.cs"));
        foreach (var banned in new[] { "Npgsql", "File.", "Directory.", "HttpClient", "Process" }) Assert.DoesNotContain(banned, src);
    }
}
