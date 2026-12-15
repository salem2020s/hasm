using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Purchasing;
using Hasm.TestSupport.D214;
using Npgsql;

namespace Hasm.Infrastructure.Tests;

/// <summary>CU-6 / D-644: the test-only D-214 composition cannot reach production, and default production composition keeps every gate closed. Unit level, no database (PostgreSQL facts are NOT part of this class).</summary>
public class D214TestCompositionIsolationTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static IEnumerable<string> Files(string sub, params string[] patterns)
    {
        var sep = Path.DirectorySeparatorChar;
        return patterns.SelectMany(p => Directory.GetFiles(Path.Combine(Root(), sub), p, SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"));
    }

    [Fact]
    public void No_source_or_project_file_under_src_references_the_test_composition()
    {
        var banned = new[] { "D214TestComposition", "Hasm.TestSupport", "D214Gate" };
        foreach (var f in Files("src", "*.cs", "*.csproj", "*.props", "*.targets", "*.json"))
        {
            var text = File.ReadAllText(f);
            foreach (var b in banned) Assert.False(text.Contains(b, StringComparison.Ordinal), $"{f} must not reference {b}");
        }
        Assert.True(Files(Path.Combine("src", "backend", "Hasm.Api"), "Program.cs").Any());
    }

    [Fact]
    public void The_helper_project_is_test_only_and_references_nothing_but_infrastructure()
    {
        var proj = File.ReadAllText(Path.Combine(Root(), "tests", "support", "Hasm.D214TestComposition", "Hasm.D214TestComposition.csproj"));
        Assert.Contains("<IsPackable>false</IsPackable>", proj, StringComparison.Ordinal);
        Assert.Contains("<IsPublishable>false</IsPublishable>", proj, StringComparison.Ordinal);
        Assert.Equal(1, proj.Split("<ProjectReference", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("Hasm.Api", proj, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_test_projects_reference_the_helper_project()
    {
        var sep = Path.DirectorySeparatorChar;
        foreach (var f in Directory.GetFiles(Root(), "*.csproj", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}node_modules{sep}")))
            if (File.ReadAllText(f).Contains("Hasm.D214TestComposition", StringComparison.Ordinal))
                Assert.True(f.Contains($"{sep}tests{sep}", StringComparison.Ordinal), $"{f} is not under tests/");
    }

    [Fact]
    public void Production_composition_keeps_the_cogs_clearing_gate_closed()
    {
        Assert.False(CommercialClearingOptions.Production.ClearingEnabled);
        Assert.False(new CommercialClearingOptions().ClearingEnabled);
        var opened = D214TestComposition.OpenCogsClearing();
        Assert.True(opened.ClearingEnabled);
        Assert.False(CommercialClearingOptions.Production.ClearingEnabled);   // opening a test value never mutates the production singleton
        foreach (var f in Files("src", "*.cs"))
        {
            var text = File.ReadAllText(f);
            Assert.DoesNotContain("new CommercialClearingOptions(true", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ClearingEnabled: true", text, StringComparison.Ordinal);
        }
        var registrations = Files(Path.Combine("src", "backend", "Hasm.Api"), "*.cs").SelectMany(f => File.ReadAllLines(f)).Where(l => l.Contains("CommercialClearingOptions", StringComparison.Ordinal) && l.Contains("AddSingleton(CommercialClearingOptions", StringComparison.Ordinal) || l.Contains("AddSingleton<CommercialClearingOptions", StringComparison.Ordinal)).ToList();
        Assert.Single(registrations);
        Assert.Contains("CommercialClearingOptions.Production", registrations[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Production_composition_keeps_the_rounding_tolerance_closed()
    {
        Assert.False(InvoiceRoundingTolerance.Enabled);
        Assert.False(InvoiceRoundingTolerance.Accepts(10.00m, 10.01m, 2));
    }

    [Fact]
    public void No_production_source_writes_the_cash_posting_review_rows_that_open_the_cash_gate()
    {
        foreach (var f in Files("src", "*.cs"))
            foreach (var line in File.ReadAllLines(f))
                Assert.False(line.Contains("INSERT INTO", StringComparison.Ordinal) && (line.Contains("CashPostingReview", StringComparison.Ordinal) || line.Contains("{RV.Table}", StringComparison.Ordinal) && line.Contains("{RV.Kind}", StringComparison.Ordinal)), $"{f}: production code must not insert the review rows");
    }

    [Fact]
    public void Every_cash_posting_entry_point_checks_the_gate_first()
    {
        var root = Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Cash");
        foreach (var file in new[] { "CashVoucherPostingService.cs", "CashTransferPostingService.cs" })
            Assert.Contains("CashPostingGate.IsOpenAsync", File.ReadAllText(Path.Combine(root, file)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host=127.0.0.1;Port=5432;Database=x", false)]
    [InlineData("Host=db.example.com;Port=5433;Database=x", false)]
    [InlineData("Host=127.0.0.1,db.example.com;Port=5433;Database=x", false)]
    [InlineData("Host=127.0.0.1;Database=x", false)]
    [InlineData("Host=127.0.0.1;Port=5433;Database=x", true)]
    [InlineData("Host=localhost;Port=5433;Database=x", true)]
    public void The_helper_refuses_anything_but_the_loopback_disposable_cluster(string cs, bool allowed)
    {
        using var conn = new NpgsqlConnection(cs);
        if (allowed) D214TestComposition.RequireDisposableCluster(conn);
        else Assert.Throws<InvalidOperationException>(() => D214TestComposition.RequireDisposableCluster(conn));
    }

    [Fact]
    public async Task Opening_the_cash_gate_on_a_non_disposable_connection_is_refused_before_any_connection_attempt()
    {
        using var conn = new NpgsqlConnection("Host=127.0.0.1;Port=5432;Database=x");
        await Assert.ThrowsAsync<InvalidOperationException>(() => D214TestComposition.OpenCashPostingAsync(conn));
        Assert.Equal(System.Data.ConnectionState.Closed, conn.State);
    }

    [Fact]
    public void Gates_are_opened_one_at_a_time_by_explicit_name()
    {
        Assert.False(typeof(D214Gate).IsDefined(typeof(FlagsAttribute), false));
        Assert.DoesNotContain(Enum.GetNames<D214Gate>(), n => n.Contains("All", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["CashPosting", "CommercialCogsClearing", "InvoiceRoundingTolerance"], Enum.GetNames<D214Gate>());
        Assert.NotEmpty(D214TestComposition.GatesWithoutTestOpening);
    }

    private static readonly Guid Sup = Guid.NewGuid(), Rcpt = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid();

    private static SupplierInvoiceMatchResult Match(decimal net, InvoiceRoundingToleranceOptions? rounding)
    {
        var receipt = new ReceiptLineFacts(Rcpt, 1, Sup, "USD", null, 10m, 100m, 0m, null, 0m, 0m, 0m);
        var invoice = new SupplierInvoiceInput(Sup, "USD", null, 2, [new(Rcpt, 1, 10m, net, 0m)]);
        return SupplierInvoiceMatcher.Match(invoice, [receipt], new Dictionary<Guid, TaxDeclaration>(), Grni, new ValidatedSupplierLiabilityAccount(Ctl, Sup, Guid.NewGuid()), "USD", rounding);
    }

    [Fact]
    public void Rounding_tolerance_is_closed_by_default_and_in_the_production_call()
    {
        Assert.False(InvoiceRoundingToleranceOptions.Closed.Enabled);
        Assert.False(new InvoiceRoundingToleranceOptions().Enabled);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(100.01m, null).RefusalCode);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(100.01m, InvoiceRoundingToleranceOptions.Closed).RefusalCode);
        var production = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Purchasing", "SupplierInvoiceClearingService.cs"));
        Assert.Contains("q.BaseCurrency);", production, StringComparison.Ordinal);   // the only production call passes no rounding options
        foreach (var f in Files("src", "*.cs"))
            Assert.DoesNotContain("new InvoiceRoundingToleranceOptions(true", File.ReadAllText(f), StringComparison.Ordinal);
    }

    [Fact]
    public void Opened_rounding_tolerance_accepts_at_most_one_minor_unit_and_leaves_the_constant_closed()
    {
        var open = D214TestComposition.OpenRoundingTolerance();
        Assert.True(open.Enabled);
        var near = Match(100.01m, open);
        Assert.True(near.Accepted);
        Assert.Equal(100m, near.Clearing!.Journal.Single(l => l.AccountId == Grni).Debit);   // the retained valuation is cleared, no difference posted
        Assert.Equal(near.Clearing.Journal.Sum(l => l.Debit), near.Clearing.Journal.Sum(l => l.Credit));
        Assert.True(Match(99.99m, open).Accepted);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(100.02m, open).RefusalCode);
        Assert.False(InvoiceRoundingTolerance.Enabled);
        Assert.False(InvoiceRoundingTolerance.Accepts(100.01m, 100m, 2));
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, Match(100.01m, null).RefusalCode);   // opening one value never opens the default
    }
}
