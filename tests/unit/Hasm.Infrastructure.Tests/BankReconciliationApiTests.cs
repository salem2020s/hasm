using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Api;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M12 M-B P1: the API layer can never exercise close or decide, and import is unconfigured without a real store.</summary>
public class BankReconciliationApiTests
{
    private sealed class Store : IStatementSourceStore
    {
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) => Task.FromResult(sha256);
    }

    [Fact]
    public void Served_permissions_exclude_close_and_decide_and_registration_list_is_the_new_codes()
    {
        Assert.DoesNotContain(ReconciliationPermissions.Close, ReconciliationApiPermissions.Served);
        Assert.DoesNotContain(ReconciliationPermissions.DecideLine, ReconciliationApiPermissions.Served);
        Assert.DoesNotContain(ReconciliationPermissions.View, ReconciliationApiPermissions.MustBeRegistered);   // already catalogued
        Assert.Equal(4, ReconciliationApiPermissions.MustBeRegistered.Length);
    }

    [Fact]
    public void Source_store_probe_is_false_for_none_and_for_the_no_op_store()
    {
        Assert.False(StatementSourceStoreProbe.IsConfigured(null));
        Assert.False(StatementSourceStoreProbe.IsConfigured(new NoStatementSourceStore()));
        Assert.True(StatementSourceStoreProbe.IsConfigured(new Store()));
    }

    [Fact]
    public void Principal_source_is_empty_until_the_gate_fills_it()
    {
        Assert.Null(new HttpReconciliationPrincipalSource().Current);
    }

    [Fact]
    public void Endpoint_sources_contain_no_close_decide_or_force_route()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src", "backend", "Hasm.Api"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!, "src", "backend", "Hasm.Api", "Company", "BankReconciliationEndpoints.cs"));
        foreach (var bad in new[] { "CloseAsync", "DecideLine", "ReconciliationPermissions.Close", "force" })
            Assert.DoesNotContain(bad, text.Replace("NO close route", ""), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_manager_reaches_the_ports_ImportAsync_so_no_import_path_skips_the_V36_guards()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src", "backend", "Hasm.Api"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var callers = Directory.EnumerateFiles(Path.Combine(dir!, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\b(port|ports|reconciliation|service|s)\s*\.\s*ImportAsync\s*\("))
            .Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        // only ReconciliationSessionManager.cs (the guarded manager, plus the thin port adapter declared in the same file) may call it; an endpoint or any other class calling the port or the service directly would bypass condition 1, 2 and 3
        Assert.Equal(["ReconciliationSessionManager.cs"], callers.Distinct().ToArray());
    }
}
