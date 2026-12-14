using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>Support bundle data source (LW-M12 M-D P3), unit level: no database needed. The database behaviour is covered by SupportBundleDataSourceDatabaseTests (PostgreSQL).</summary>
public sealed class SupportBundleDataSourceTests
{
    private sealed class Health(Exception? fail = null) : IBundleHealthSnapshot
    {
        public Task<IReadOnlyList<ComponentHealthInput>> GetAsync(CancellationToken ct) => fail is null ? Task.FromResult<IReadOnlyList<ComponentHealthInput>>([new("api", "ok", null, null)]) : throw fail;
    }

    private static string Source()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        return File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Diagnostics", "SupportBundleDataSource.cs"));
    }

    [Fact]
    public void The_source_reads_one_table_in_a_read_only_transaction_and_selects_only_the_version_number()
    {
        var src = Source();
        Assert.Contains("SET TRANSACTION READ ONLY", src);
        Assert.Contains("SELECT version FROM", src);
        foreach (var banned in new[] { "INSERT", "UPDATE ", "DELETE", "DROP", "ALTER", "CREATE", "SELECT *", "HttpClient", "Process.", "File.", "Console." }) Assert.DoesNotContain(banned, src);
        Assert.Equal(2, src.Split("new NpgsqlCommand(", StringSplitOptions.None).Length - 1);   // exactly two commands: the SET and the SELECT
    }

    [Fact]
    public async Task An_unreachable_database_becomes_a_fixed_code_never_the_connection_string_or_error_text()
    {
        const string canary = "pw-canary-Zq81-never-print";
        var cs = $"Host=127.0.0.1;Port=1;Database=x;Username=u;Password={canary};Timeout=2;Pooling=false";
        var data = await new SupportBundleDataSource(new Health(), cs, _ => Task.FromResult<IReadOnlyList<BundleScope>>([new("company:a b!", cs)])).CollectAsync(CancellationToken.None);
        Assert.Empty(data.Schema);
        Assert.Contains(data.Health, h => h.Component == "schema-system" && h.Detail == "journal_unreadable");
        Assert.Contains(data.Health, h => h.Component == "schema-company-a-b-" && h.Detail == "journal_unreadable");
        Assert.DoesNotContain(canary, SupportBundleSections.RenderHealth(data.Health));
    }

    [Fact]
    public async Task A_malformed_scope_connection_string_is_one_failed_scope_and_the_others_still_run()   // review L-4 of LW-M12
    {
        var ok = "Host=127.0.0.1;Port=1;Database=x;Username=u;Password=p;Timeout=2;Pooling=false";
        var data = await new SupportBundleDataSource(new Health(), ok, _ => Task.FromResult<IReadOnlyList<BundleScope>>([new("company:bad", "this is not a connection string;;=="), new("company:next", ok)])).CollectAsync(CancellationToken.None);
        Assert.Contains(data.Health, h => h.Component == "schema-company-bad" && h.Detail == "journal_unreadable");
        Assert.Contains(data.Health, h => h.Component == "schema-company-next" && h.Detail == "journal_unreadable");   // the scope after the bad one was still attempted
        Assert.Contains(data.Health, h => h.Component == "schema-system");
    }

    [Fact]
    public async Task A_failing_health_snapshot_is_a_health_row_not_an_exception()
    {
        var cs = "Host=127.0.0.1;Port=1;Database=x;Username=u;Password=p;Timeout=2;Pooling=false";
        var data = await new SupportBundleDataSource(new Health(new IOException("secret-in-exception")), cs, _ => Task.FromResult<IReadOnlyList<BundleScope>>([])).CollectAsync(CancellationToken.None);
        Assert.Contains(data.Health, h => h.Component == "health-snapshot" && h.Detail == "snapshot_failed");
        Assert.DoesNotContain("secret-in-exception", SupportBundleSections.RenderHealth(data.Health));
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SupportBundleDataSource(new Health(), "Host=127.0.0.1;Port=1;Database=x;Timeout=2", _ => Task.FromResult<IReadOnlyList<BundleScope>>([])).CollectAsync(cts.Token));
    }
}
