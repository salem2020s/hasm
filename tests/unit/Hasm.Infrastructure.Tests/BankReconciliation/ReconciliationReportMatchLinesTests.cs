using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Reports;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Tests.BankReconciliation;

/// <summary>CLEARANCE-C2 R-2: the report composition reads the date and reference of the matched lines with the SAME scope as the match list (bank account and named session), never without a session, never for another account's session.</summary>
public class ReconciliationReportMatchLinesTests
{
    private static readonly Guid Company = Guid.NewGuid(), User = Guid.NewGuid(), Account = Guid.NewGuid(), Sess = Guid.NewGuid();

    private sealed class Principals(ReconciliationPrincipal? p) : IReconciliationPrincipalSource { public ReconciliationPrincipal? Current { get; } = p; }

    private sealed class Port : IReconciliationPort
    {
        public ReconciliationSessionView? Session; public List<BankMatchView> Matches = []; public List<MatchLineInfo> Lines = []; public List<(Guid Account, Guid Session)> LinesRead = [];
        public Task<ReconciliationSessionView?> GetSessionAsync(Guid c, Guid s, CancellationToken ct) => Task.FromResult(Session);
        public Task<IReadOnlyList<BankMatchView>> ListMatchesAsync(Guid c, Guid a, Guid s, CancellationToken ct) => Task.FromResult<IReadOnlyList<BankMatchView>>(Matches);
        public Task<IReadOnlyList<MatchLineInfo>> ListMatchLinesAsync(Guid c, Guid a, Guid s, CancellationToken ct) { LinesRead.Add((a, s)); return Task.FromResult<IReadOnlyList<MatchLineInfo>>(Lines); }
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
    private static BankReconciliationReportService Svc(Port port, params string[] perms) =>
        new(port, new Principals(new ReconciliationPrincipal(User, Company, new HashSet<string>(perms.Length == 0 ? [ReconciliationPermissions.View] : perms))), (_, _, _) => Task.FromResult(true));

    [Fact]
    public async Task A_named_session_reads_the_line_details_once_with_account_and_session()
    {
        var info = new MatchLineInfo(Guid.NewGuid(), new DateOnly(2026, 3, 10), "INV-7", new DateOnly(2026, 3, 11), "JE-1");
        var port = new Port { Session = Session(Account), Lines = [info] };
        var r = await Svc(port).ReadAsync(Account, Sess);
        Assert.True(r.IsOk);
        Assert.Equal([(Account, Sess)], port.LinesRead);
        Assert.Equal([info], r.Value!.MatchLines);
    }

    [Fact]
    public async Task Without_a_session_no_details_are_read()
    {
        var port = new Port { Session = Session(Account), Lines = [new MatchLineInfo(Guid.NewGuid(), new DateOnly(2026, 3, 10), null, new DateOnly(2026, 3, 11), null)] };
        var r = await Svc(port).ReadAsync(Account, null);
        Assert.True(r.IsOk);
        Assert.Null(r.Value!.MatchLines);
        Assert.Empty(port.LinesRead);
    }

    [Fact]
    public async Task A_session_of_another_account_or_a_missing_permission_reads_no_details()
    {
        var other = new Port { Session = Session(Guid.NewGuid()) };
        Assert.Equal("session_not_found", (await Svc(other).ReadAsync(Account, Sess)).Code);
        Assert.Empty(other.LinesRead);
        var none = new Port { Session = Session(Account) };
        Assert.Equal("permission_denied", (await Svc(none, ReconciliationPermissions.Match).ReadAsync(Account, Sess)).Code);
        Assert.Empty(none.LinesRead);
    }

    [Fact]
    public async Task The_new_port_reads_default_to_nothing_so_older_doubles_keep_working()
    {
        IReconciliationPort port = new DefaultsOnly();
        Assert.Null(await port.FindImportByFileAsync(Company, Account, new string('a', 64), default));
        Assert.Null(await port.FindOpenSessionIdAsync(Company, Account, default));
        Assert.Empty(await port.ListMatchLinesAsync(Company, Account, Sess, default));
    }

    private sealed class DefaultsOnly : IReconciliationPort
    {
        public Task<ReconciliationSessionView?> GetSessionAsync(Guid c, Guid s, CancellationToken ct) => throw new NotSupportedException();
        public Task<BankMatchView?> GetMatchAsync(Guid c, Guid m, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<ReconciliationSessionView>> OpenSessionAsync(Guid a, Guid c, Guid b, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<StatementImportResult>> ImportAsync(Guid a, Guid c, Guid b, string h, IReadOnlyList<StatementLineInput> l, string? n, short f, string v, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<BankMatchView>> MatchAsync(Guid a, Guid c, Guid s, Guid l, Guid j, decimal m, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<BankMatchView>> VoidMatchAsync(Guid a, Guid c, Guid m, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<int>> RecordReversalFlagsAsync(Guid a, Guid c, Guid? b, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<BankMatchFlagView>> ListFlagsAsync(Guid c, Guid? a, bool o, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<BankMatchFlagView>> AcknowledgeReversalAsync(Guid a, Guid c, Guid f, string n, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<ReconciliationSessionView>> ReviewSessionAsync(Guid a, Guid c, Guid s, long r, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<ReconciliationSessionView>> CloseSessionAsync(Guid a, Guid c, Guid s, long r, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StatementLine>> UnmatchedStatementLinesAsync(Guid c, Guid a, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<LedgerCandidate>> UnmatchedLedgerLinesAsync(Guid c, Guid a, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<BankMatchView>> ListMatchesAsync(Guid c, Guid a, Guid s, CancellationToken ct) => throw new NotSupportedException();
    }
}
