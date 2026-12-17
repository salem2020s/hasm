using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Reports;

namespace Hasm.Infrastructure.Tests.BankReconciliation;

/// <summary>FIN-12 (LW-M14 N-E-1): the report states honestly whether matches were read.</summary>
public class ReconciliationReportMatchesTests
{
    private static readonly Guid Company = Guid.NewGuid(), User = Guid.NewGuid(), Account = Guid.NewGuid(), Sess = Guid.NewGuid();

    private sealed class Principals(ReconciliationPrincipal? p) : IReconciliationPrincipalSource { public ReconciliationPrincipal? Current { get; } = p; }

    private sealed class Port : IReconciliationPort
    {
        public Task<StatementImportRef?> FindImportByFileAsync(Guid c, Guid a, string h, CancellationToken ct) => Task.FromResult<StatementImportRef?>(null);
        public Task<Guid?> FindOpenSessionIdAsync(Guid c, Guid a, CancellationToken ct) => Task.FromResult<Guid?>(null);
        public Task<IReadOnlyList<MatchLineInfo>> ListMatchLinesAsync(Guid c, Guid a, Guid s, CancellationToken ct) => Task.FromResult<IReadOnlyList<MatchLineInfo>>([]);
        public ReconciliationSessionView? Session; public List<BankMatchView> Matches = []; public List<(Guid Account, Guid Session)> Listed = [];
        public Task<ReconciliationSessionView?> GetSessionAsync(Guid c, Guid s, CancellationToken ct) => Task.FromResult(Session);
        public Task<IReadOnlyList<BankMatchView>> ListMatchesAsync(Guid c, Guid a, Guid s, CancellationToken ct) { Listed.Add((a, s)); return Task.FromResult<IReadOnlyList<BankMatchView>>(Matches); }
        public Task<IReadOnlyList<StatementLine>> UnmatchedStatementLinesAsync(Guid c, Guid a, CancellationToken ct) => Task.FromResult<IReadOnlyList<StatementLine>>([]);
        public Task<IReadOnlyList<LedgerCandidate>> UnmatchedLedgerLinesAsync(Guid c, Guid a, CancellationToken ct) => Task.FromResult<IReadOnlyList<LedgerCandidate>>([]);
        public Task<IReadOnlyList<BankMatchFlagView>> ListFlagsAsync(Guid c, Guid? a, bool o, CancellationToken ct) => Task.FromResult<IReadOnlyList<BankMatchFlagView>>([]);
        public Task<BankMatchView?> GetMatchAsync(Guid c, Guid m, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<ReconciliationSessionView>> OpenSessionAsync(Guid a, Guid c, Guid b, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<StatementImportResult>> ImportAsync(Guid a, Guid c, Guid b, string h, IReadOnlyList<StatementLineInput> l, string? n, short f, string v, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<BankMatchView>> MatchAsync(Guid a, Guid c, Guid s, Guid l, Guid j, decimal m, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<BankMatchView>> VoidMatchAsync(Guid a, Guid c, Guid m, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<int>> RecordReversalFlagsAsync(Guid a, Guid c, Guid? b, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<BankMatchFlagView>> AcknowledgeReversalAsync(Guid a, Guid c, Guid f, string n, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<ReconciliationSessionView>> ReviewSessionAsync(Guid a, Guid c, Guid s, long r, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<ReconciliationSessionView>> CloseSessionAsync(Guid a, Guid c, Guid s, long r, CancellationToken ct) => throw new NotSupportedException();
    }

    private static ReconciliationSessionView Session(Guid account) => new(Sess, account, true, User, DateTimeOffset.UnixEpoch, null, null, 1, null);
    private static ReconciliationPrincipal P(params string[] perms) => new(User, Company, new HashSet<string>(perms));
    private static BankMatchView M(DateTimeOffset at, Guid id) => new(id, Sess, Guid.NewGuid(), Guid.NewGuid(), 1m, User, at, null, null);
    private static BankReconciliationReportService Svc(Port port, bool isBank = true) =>
        new(port, new Principals(P(ReconciliationPermissions.View)), (_, _, _) => Task.FromResult(isBank));

    [Fact]
    public async Task Read_with_session_lists_matches_once_with_account_and_session_in_deterministic_order()
    {
        var t = DateTimeOffset.UnixEpoch; var lo = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1); var hi = new Guid(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
        var port = new Port { Session = Session(Account), Matches = [M(t.AddHours(2), lo), M(t, hi), M(t, lo)] };
        var r = await Svc(port).ReadAsync(Account, Sess);
        Assert.True(r.IsOk); Assert.True(r.Value!.MatchesIncluded);
        Assert.Equal([(Account, Sess)], port.Listed);
        Assert.Equal([(t, lo), (t, hi), (t.AddHours(2), lo)], r.Value.Matches!.Select(m => (m.MatchedAtUtc, m.Id)).ToArray());
    }

    [Fact]
    public async Task Read_without_session_never_lists_matches()
    {
        var port = new Port { Session = Session(Account) };
        var r = await Svc(port).ReadAsync(Account, null);
        Assert.True(r.IsOk); Assert.False(r.Value!.MatchesIncluded); Assert.Null(r.Value.Matches); Assert.Empty(port.Listed);
    }

    [Fact]
    public async Task Session_of_another_account_is_404_before_any_match_is_listed()
    {
        var port = new Port { Session = Session(Guid.NewGuid()), Matches = [M(DateTimeOffset.UnixEpoch, Guid.NewGuid())] };
        var r = await Svc(port).ReadAsync(Account, Sess);
        Assert.False(r.IsOk); Assert.Equal(ConfigStatus.NotFound, r.Status); Assert.Equal("session_not_found", r.Code); Assert.Empty(port.Listed);
    }

    [Fact]
    public async Task Missing_session_and_non_bank_account_list_nothing()
    {
        var none = new Port();
        Assert.Equal("session_not_found", (await Svc(none).ReadAsync(Account, Sess)).Code); Assert.Empty(none.Listed);
        var port = new Port { Session = Session(Account) };
        Assert.Equal("bank_account_not_found", (await Svc(port, isBank: false).ReadAsync(Account, Sess)).Code); Assert.Empty(port.Listed);
    }

    [Fact]
    public async Task View_permission_is_required_before_any_read()
    {
        var port = new Port { Session = Session(Account) };
        var svc = new BankReconciliationReportService(port, new Principals(P()), (_, _, _) => Task.FromResult(true));
        Assert.Equal("permission_denied", (await svc.ReadAsync(Account, Sess)).Code); Assert.Empty(port.Listed);
    }

    [Fact]
    public void Listing_sql_scopes_by_session_and_bank_account_and_excludes_voided_in_the_where_clause()
    {
        // source-level guard of the new SQL (a cross-account session id yields nothing because both predicates are in the WHERE); the PostgreSQL execution is a lead-run PG fact
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var src = File.ReadAllText(Path.Combine(dir!.FullName, "src/backend/Hasm.Infrastructure/BankReconciliation/BankReconciliationService.cs"));
        var at = src.IndexOf("ListMatchesAsync(Guid companyId", StringComparison.Ordinal); Assert.True(at > 0);
        var body = src[at..src.IndexOf("return list;", at, StringComparison.Ordinal)];
        Assert.Contains("WHERE {Mat.SessionId} = @s AND {Mat.BankAccountId} = @a AND {Mat.VoidedAtUtc} IS NULL", body);
    }

    private static BankReconciliationReportView View(IReadOnlyList<BankMatchView>? matches) =>
        new(Guid.NewGuid(), null, null, false, [], [], [], [], matches);

    [Fact]
    public void No_matches_read_means_matches_are_not_included()
        => Assert.False(View(null).MatchesIncluded);

    [Fact]
    public void A_read_that_found_no_match_is_included_and_empty_not_misleading()
    {
        var v = View([]);
        Assert.True(v.MatchesIncluded);
        Assert.Empty(v.Matches!);
    }

    [Fact]
    public void Port_exposes_a_scoped_match_listing_that_needs_account_and_session()
    {
        var m = typeof(IReconciliationPort).GetMethod(nameof(IReconciliationPort.ListMatchesAsync))!;
        var names = m.GetParameters().Select(p => p.Name).ToArray();
        Assert.Equal(["companyId", "bankAccountId", "sessionId", "ct"], names);
        Assert.Equal(typeof(Task<IReadOnlyList<BankMatchView>>), m.ReturnType);
    }
}
