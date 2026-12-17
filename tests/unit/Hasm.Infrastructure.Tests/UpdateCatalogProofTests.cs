using Hasm.Infrastructure.Updates;
using Npgsql;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C09: the new tool's catalog privilege proof (decision logic and command shape; the catalog readers are the existing reviewed ones, their PostgreSQL behaviour is the lead's PG validation).</summary>
public sealed class UpdateCatalogProofTests
{
    private static readonly Guid A = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public void Parse_accepts_exactly_system_or_a_company_id()
    {
        Assert.Equal("system", UpdateCatalogProof.ParseTag(["update-health", "--catalog", "system"]));
        Assert.Equal(A.ToString("D"), UpdateCatalogProof.ParseTag(["update-health", "--catalog", A.ToString("D")]));
        Assert.Null(UpdateCatalogProof.ParseTag(["update-health"]));
        Assert.Null(UpdateCatalogProof.ParseTag(["update-health", "--catalog", Guid.Empty.ToString("D")]));
        Assert.Null(UpdateCatalogProof.ParseTag(["update-health", "--catalog", "hasm_company_x"]));
        Assert.Null(UpdateCatalogProof.ParseTag(["update-health", "--other", "system"]));
        Assert.Null(UpdateCatalogProof.ParseTag(["update-health", "--catalog", "system", "x"]));
        Assert.Equal(["update-health", "--catalog", "system"], UpdateCatalogProof.ArgumentsFor("system"));
    }

    [Fact]
    public async Task A_violation_or_a_missing_required_privilege_differs_a_clean_catalog_passes_and_a_read_error_is_unreadable_never_a_pass()
    {
        Task<IReadOnlyList<string>> None() => Task.FromResult<IReadOnlyList<string>>([]);
        Assert.Equal(UpdateCatalogProof.Passed, await UpdateCatalogProof.DecideAsync(None, () => Task.FromResult(true)));
        Assert.Equal(UpdateCatalogProof.Differs, await UpdateCatalogProof.DecideAsync(() => Task.FromResult<IReadOnlyList<string>>(["audit_update"]), () => Task.FromResult(true)));
        Assert.Equal(UpdateCatalogProof.Differs, await UpdateCatalogProof.DecideAsync(None, () => Task.FromResult(false)));                     // a table added without a grant
        Assert.Equal(UpdateCatalogProof.Unreadable, await UpdateCatalogProof.DecideAsync(() => throw new InvalidOperationException("x"), () => Task.FromResult(true)));
        Assert.Equal(UpdateCatalogProof.Unreadable, await UpdateCatalogProof.DecideAsync(None, () => throw new NpgsqlException("down")));
    }

    [Fact]
    public void The_command_is_read_only_in_every_register_and_dispatched_before_the_probe()
    {
        var root = RepositoryRoot();
        var program = File.ReadAllText(Path.Combine(root, "src", "backend", "Hasm.Admin", "Program.cs"));
        Assert.True(program.IndexOf("case \"update-health\" when args.Length == 3:", StringComparison.Ordinal) < program.IndexOf("case \"update-health\":", StringComparison.Ordinal));
        var src = File.ReadAllText(Path.Combine(root, "src", "backend", "Hasm.Infrastructure", "Updates", "UpdateCatalogProof.cs"));
        foreach (var w in new[] { "GRANT ", "REVOKE ", "ALTER ", "INSERT ", "UPDATE ", "DELETE ", "CREATE ", "DROP " }) Assert.DoesNotContain("\"" + w, src, StringComparison.OrdinalIgnoreCase);
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
