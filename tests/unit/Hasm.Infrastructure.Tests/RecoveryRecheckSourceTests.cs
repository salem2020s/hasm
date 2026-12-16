namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 S4d-8 slice R2: source-level guards of the INERT read-only recheck (the behaviour is covered by the PostgreSQL class RecoveryRecheckTests, which these unit tests do not replace).</summary>
public class RecoveryRecheckSourceTests
{
    private static (string Own, List<string> Others) Sources()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        var own = files.Single(f => f.EndsWith("RecoveryRecheck.cs", StringComparison.Ordinal));
        return (File.ReadAllText(own), [.. files.Where(f => f != own).Select(File.ReadAllText)]);
    }

    [Fact]
    public void TheRecheckNeverCommitsOrAuditsAndAlwaysRollsBack()
    {
        var (own, _) = Sources();
        foreach (var banned in new[] { "CommitAsync", ".Commit(", "AppendAuditAsync", "CompanyAuditedTransactions", "SET TRANSACTION READ ONLY", "INSERT ", "UPDATE ", "DELETE ", "new CommercialRevenueAccountingEffect" })
            Assert.DoesNotContain(banned, own, StringComparison.Ordinal);
        var begin = own.IndexOf("BeginTransactionAsync", StringComparison.Ordinal);
        var apply = own.IndexOf("effect.ApplyAsync", StringComparison.Ordinal);
        var rollback = own.IndexOf("finally { await tx.RollbackAsync(", StringComparison.Ordinal);
        Assert.True(begin > 0 && begin < apply && apply < rollback, "the effect runs inside a transaction that a finally block rolls back");
        Assert.Contains("lock_timeout", own, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingCallsTheRecheckYetAndNoProductionSourceRegistersOne()
    {
        var (_, others) = Sources();
        foreach (var s in others) Assert.DoesNotContain("RecoveryRecheck", s, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSealedQuoteReaderIsReadOnlyAndOnlyTheSalesReturnAdaptersUseIt()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        var own = files.Single(f => f.EndsWith("SealedQuoteReader.cs", StringComparison.Ordinal));
        var text = File.ReadAllText(own);
        foreach (var banned in new[] { "INSERT ", "UPDATE ", "DELETE ", "FOR UPDATE", "Commit", "AppendAudit", "QuoteInWorkAsync", "ResolveInWorkAsync" }) Assert.DoesNotContain(banned, text, StringComparison.Ordinal);
        Assert.Contains("TaxSnapshots.Verify", text, StringComparison.Ordinal); Assert.Contains("PricingSnapshots.Verify", text, StringComparison.Ordinal);
        // N-8: the ONLY allowed users are the read-only sales return adapters (loader and pure mapper) (it only reads and verifies the sealed snapshots)
        string[] allowed = ["src/backend/Hasm.Infrastructure/Sales/Adapters/SalesReturnFactsSource.cs", "src/backend/Hasm.Infrastructure/Sales/Adapters/SalesReturnSnapshotMapper.cs"];
        string Rel(string f) => Path.GetRelativePath(dir!.FullName, f).Replace('\\', '/');
        foreach (var f in files.Where(f => f != own && !allowed.Contains(Rel(f), StringComparer.Ordinal))) Assert.DoesNotContain("SealedQuoteReader", File.ReadAllText(f), StringComparison.Ordinal);
    }
}
