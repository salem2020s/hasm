using System.Reflection;
using System.Text;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.CompanyConfiguration;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.20 / V-36 B.8: one group of tests per activation condition, plus the state machine and exact-decimal difference. No PostgreSQL: a fake port records every call.</summary>
public class ReconciliationSessionManagerTests
{
    private static readonly Guid Company = new(9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9), Account = new(8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8);
    private static readonly Guid Opener = new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), Reviewer = new(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2), Closer = new(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3);
    private static readonly Guid Sess = new(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7);

    private sealed class Principals : IReconciliationPrincipalSource { public ReconciliationPrincipal? Current { get; set; } }
    private sealed class Store : IStatementSourceStore
    {
        public List<(string Hash, byte[] Bytes, short Format, string Parser)> Kept { get; } = [];
        public bool Fail; public string? ReturnHash;
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct)
        {
            if (Fail) throw new IOException("disk full");
            Kept.Add((sha256, source, sourceFormat, parserVersion));
            return Task.FromResult(ReturnHash ?? sha256);
        }
    }

    private sealed class Port : IReconciliationPort
    {
        public Task<StatementImportRef?> FindImportByFileAsync(Guid c, Guid a, string h, CancellationToken ct) => Task.FromResult<StatementImportRef?>(null);
        public Task<Guid?> FindOpenSessionIdAsync(Guid c, Guid a, CancellationToken ct) => Task.FromResult<Guid?>(null);
        public Task<IReadOnlyList<MatchLineInfo>> ListMatchLinesAsync(Guid c, Guid a, Guid s, CancellationToken ct) => Task.FromResult<IReadOnlyList<MatchLineInfo>>([]);
        public List<string> Calls { get; } = [];
        public ReconciliationSessionView? Session;
        public BankMatchView? Match;
        public ConfigResult<int> Scan = ConfigResult<int>.Ok(0);
        public int OpenFlags;
        public (Guid Actor, Guid Company)? LastActor;
        public string? ImportedStatementNo; public string? ImportedHash; public IReadOnlyList<StatementLineInput>? ImportedLines;
        public IReadOnlyList<StatementLine> StatementLines = []; public IReadOnlyList<LedgerCandidate> LedgerLines = [];

        public Task<ReconciliationSessionView?> GetSessionAsync(Guid companyId, Guid sessionId, CancellationToken ct) { Calls.Add("GetSession"); return Task.FromResult(Session); }
        public Task<BankMatchView?> GetMatchAsync(Guid companyId, Guid matchId, CancellationToken ct) { Calls.Add("GetMatch"); return Task.FromResult(Match); }
        public Task<ConfigResult<ReconciliationSessionView>> OpenSessionAsync(Guid actor, Guid companyId, Guid bankAccountId, CancellationToken ct) { Calls.Add("OpenSession"); LastActor = (actor, companyId); return Task.FromResult(ConfigResult<ReconciliationSessionView>.Ok(Session!)); }
        public Task<ConfigResult<StatementImportResult>> ImportAsync(Guid actor, Guid companyId, Guid bankAccountId, string fileSha256, IReadOnlyList<StatementLineInput> lines, string? statementNo, short sourceFormat, string parserVersion, CancellationToken ct)
        { Calls.Add("Import"); LastActor = (actor, companyId); ImportedHash = fileSha256; ImportedStatementNo = statementNo; ImportedLines = lines; return Task.FromResult(ConfigResult<StatementImportResult>.Ok(new StatementImportResult(Guid.NewGuid(), lines.Count, lines.Count, lines.Count, 0, 0, []))); }
        public Task<ConfigResult<BankMatchView>> MatchAsync(Guid actor, Guid companyId, Guid sessionId, Guid statementLineId, Guid journalLineId, decimal amount, CancellationToken ct) { Calls.Add("Match"); LastActor = (actor, companyId); return Task.FromResult(ConfigResult<BankMatchView>.Ok(new BankMatchView(Guid.NewGuid(), sessionId, statementLineId, journalLineId, amount, actor, DateTimeOffset.UnixEpoch, null, null))); }
        public Task<ConfigResult<BankMatchView>> VoidMatchAsync(Guid actor, Guid companyId, Guid matchId, CancellationToken ct) { Calls.Add("VoidMatch"); return Task.FromResult(ConfigResult<BankMatchView>.Ok(Match!)); }
        public Task<ConfigResult<int>> RecordReversalFlagsAsync(Guid actor, Guid companyId, Guid? bankAccountId, CancellationToken ct) { Calls.Add("Scan"); return Task.FromResult(Scan); }
        public Task<IReadOnlyList<BankMatchFlagView>> ListFlagsAsync(Guid companyId, Guid? bankAccountId, bool onlyOpen, CancellationToken ct)
        { Calls.Add("ListFlags"); return Task.FromResult<IReadOnlyList<BankMatchFlagView>>(Enumerable.Range(0, OpenFlags).Select(_ => new BankMatchFlagView(Guid.NewGuid(), Guid.NewGuid(), Sess, Guid.NewGuid(), true, Opener, DateTimeOffset.UnixEpoch, null, null, null)).ToList()); }
        public Task<ConfigResult<BankMatchFlagView>> AcknowledgeReversalAsync(Guid actor, Guid companyId, Guid flagId, string note, CancellationToken ct) { Calls.Add("Acknowledge"); LastActor = (actor, companyId); return Task.FromResult(ConfigResult<BankMatchFlagView>.Ok(new BankMatchFlagView(flagId, Guid.NewGuid(), Sess, Guid.NewGuid(), false, Opener, DateTimeOffset.UnixEpoch, actor, DateTimeOffset.UnixEpoch, note))); }
        public Task<ConfigResult<ReconciliationSessionView>> ReviewSessionAsync(Guid actor, Guid companyId, Guid sessionId, long rev, CancellationToken ct) { Calls.Add("Review"); LastActor = (actor, companyId); return Task.FromResult(ConfigResult<ReconciliationSessionView>.Ok(Session! with { ReviewedBy = actor, Revision = rev + 1 })); }
        public Task<ConfigResult<ReconciliationSessionView>> CloseSessionAsync(Guid actor, Guid companyId, Guid sessionId, long rev, CancellationToken ct) { Calls.Add("Close"); LastActor = (actor, companyId); return Task.FromResult(ConfigResult<ReconciliationSessionView>.Ok(Session! with { IsOpen = false, ClosedBy = actor })); }
        public Task<IReadOnlyList<StatementLine>> UnmatchedStatementLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct) { Calls.Add("StmtLines"); return Task.FromResult(StatementLines); }
        public Task<IReadOnlyList<LedgerCandidate>> UnmatchedLedgerLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct) { Calls.Add("LedgerLines"); return Task.FromResult(LedgerLines); }
        public Task<IReadOnlyList<BankMatchView>> ListMatchesAsync(Guid companyId, Guid bankAccountId, Guid sessionId, CancellationToken ct) { Calls.Add("ListMatches"); return Task.FromResult<IReadOnlyList<BankMatchView>>([]); }
    }

    private static ReconciliationSessionView OpenSession(Guid? reviewedBy = null, bool open = true) =>
        new(Sess, Account, open, Opener, DateTimeOffset.UnixEpoch, open ? null : Closer, null, 3, reviewedBy);

    private static ReconciliationPrincipal P(Guid user, params string[] perms) => new(user, Company, new HashSet<string>(perms));

    private static (ReconciliationSessionManager m, Port port, Principals pr, Store store) Build(ReconciliationPrincipal? p, ReconciliationSessionView? session = null)
    {
        var port = new Port { Session = session ?? OpenSession() }; var pr = new Principals { Current = p }; var store = new Store();
        return (new ReconciliationSessionManager(port, pr, store), port, pr, store);
    }

    private static byte[] Csv(string statementNo = "ST-7", string extra = "") =>
        Encoding.UTF8.GetBytes("date,amount,currency,reference,statement_no\n2026-03-01,100.5000,USD,INV-1," + statementNo + "\n2026-03-02,-20,USD,FEE," + statementNo + "\n" + extra);

    // ================= Condition 1: authenticated principal and permission binding

    [Fact]
    public async Task C1_NoPrincipalRefusesEveryOperationAndCallsNothing()
    {
        var (m, port, _, store) = Build(null);
        var results = new List<(ConfigStatus, string?)>
        {
            Pair(await m.OpenSessionAsync(Account)), Pair(await m.ImportStatementAsync(Account, Csv())), Pair(await m.SuggestAsync(Account, new MatchParameters(1, 2, false))),
            Pair(await m.DifferenceAsync(Account)), Pair(await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 1m)), Pair(await m.UnmatchAsync(Guid.NewGuid())),
            Pair(await m.ReviewAsync(Sess, 3)), Pair(await m.CloseAsync(Sess, 3)), Pair(await m.AcknowledgeReversalAsync(Guid.NewGuid(), "n")),
        };
        Assert.All(results, r => Assert.Equal((ConfigStatus.Forbidden, "principal_required"), r));
        Assert.Empty(port.Calls); Assert.Empty(store.Kept);
    }

    private static (ConfigStatus, string?) Pair<T>(ConfigResult<T> r) => (r.Status, r.Code);

    [Fact]
    public void C1_DefaultPrincipalSourceIsAnonymous() =>
        Assert.Null(new NoReconciliationPrincipalSource().Current);

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000", false)]
    [InlineData("00000000-0000-0000-0000-000000000001", true)]
    public async Task C1_EmptyUserOrCompanyIsNotAPrincipal(string user, bool emptyCompany)
    {
        var p = new ReconciliationPrincipal(Guid.Parse(user), emptyCompany ? Guid.Empty : Company, new HashSet<string> { ReconciliationPermissions.Match });
        var (m, port, _, _) = Build(p);
        var r = await m.OpenSessionAsync(Account);
        Assert.Equal("principal_required", r.Code);
        Assert.Empty(port.Calls);
    }

    [Fact]
    public async Task C1_EachOperationNeedsItsOwnPermission()
    {
        // the principal holds every code EXCEPT the one under test
        var all = new[] { ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.Close, ReconciliationPermissions.AcknowledgeFlag };
        async Task<string?> Without(string perm, Func<ReconciliationSessionManager, Task<string?>> op)
        {
            var (m, port, _, _) = Build(P(Reviewer, all.Where(x => x != perm).ToArray()));
            var code = await op(m);
            Assert.Empty(port.Calls);
            return code;
        }
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.Import, async m => (await m.ImportStatementAsync(Account, Csv())).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.Match, async m => (await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 1m)).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.Match, async m => (await m.UnmatchAsync(Guid.NewGuid())).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.Match, async m => (await m.OpenSessionAsync(Account)).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.Review, async m => (await m.ReviewAsync(Sess, 3)).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.Close, async m => (await m.CloseAsync(Sess, 3)).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.AcknowledgeFlag, async m => (await m.AcknowledgeReversalAsync(Guid.NewGuid(), "n")).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.View, async m => (await m.SuggestAsync(Account, new MatchParameters(1, 2, false))).Code));
        Assert.Equal("permission_denied", await Without(ReconciliationPermissions.View, async m => (await m.DifferenceAsync(Account)).Code));
    }

    [Fact]
    public async Task C1_ActorAndCompanyComeFromThePrincipalOnly()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.Match, ReconciliationPermissions.Import));
        await m.OpenSessionAsync(Account);
        Assert.Equal((Opener, Company), port.LastActor);
        await m.ImportStatementAsync(Account, Csv());
        Assert.Equal((Opener, Company), port.LastActor);
        await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 5m);
        Assert.Equal((Opener, Company), port.LastActor);
    }

    [Fact]
    public void C1_NoPublicMethodAcceptsAnActorOrCompanyArgument()
    {
        foreach (var method in typeof(ReconciliationSessionManager).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            var names = method.GetParameters().Select(p => p.Name!.ToLowerInvariant()).ToArray();
            Assert.DoesNotContain(names, n => n is "actor" or "userid" or "companyid" or "user" or "by");
        }
    }

    [Fact]
    public void ReconciliationPermissionCodesAreDistinctAndOutsideAnyPreset()
    {
        var codes = typeof(ReconciliationPermissions).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).ToArray();
        Assert.Equal(codes.Length, codes.Distinct().Count());
        Assert.All(codes, c => Assert.StartsWith("company.reconciliation.", c));
    }

    // ================= Condition 2: hash and retain the original source bytes

    [Fact]
    public async Task C2_HashIsComputedFromTheBytesAndTheBytesAreRetainedBeforeImport()
    {
        var (m, port, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        var bytes = Csv();
        var r = await m.ImportStatementAsync(Account, bytes);
        Assert.True(r.IsOk);
        var expected = BankReconciliationService.FileHash(bytes);
        Assert.Equal(expected, port.ImportedHash);
        var kept = Assert.Single(store.Kept);
        Assert.Equal(expected, kept.Hash);
        Assert.Equal(bytes, kept.Bytes);                       // the ORIGINAL bytes, not a re-serialisation
        Assert.Equal((SourceFormats.Csv, CanonicalCsvParser.Version), (kept.Format, kept.Parser));
    }

    [Fact]
    public async Task C2_FailedRetentionRefusesTheImport()
    {
        var (m, port, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        store.Fail = true;
        var r = await m.ImportStatementAsync(Account, Csv());
        Assert.Equal((ConfigStatus.PreconditionFailed, "source_retention_failed"), Pair(r));
        Assert.DoesNotContain("Import", port.Calls);
    }

    [Fact]
    public async Task C2_RetentionThatReportsAnotherHashRefusesTheImport()
    {
        var (m, port, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        store.ReturnHash = new string('a', 64);
        var r = await m.ImportStatementAsync(Account, Csv());
        Assert.Equal("source_retention_mismatch", r.Code);
        Assert.DoesNotContain("Import", port.Calls);
    }

    [Fact]
    public async Task C2_NoStoreRegisteredRefusesTheImport()
    {
        var port = new Port { Session = OpenSession() };
        var m = new ReconciliationSessionManager(port, new Principals { Current = P(Opener, ReconciliationPermissions.Import) }, new NoStatementSourceStore());
        Assert.Equal("source_retention_failed", (await m.ImportStatementAsync(Account, Csv())).Code);
        Assert.Empty(port.Calls);
    }

    [Fact]
    public async Task C2_DifferentBytesGiveADifferentRetainedHash()
    {
        var (m, _, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        await m.ImportStatementAsync(Account, Csv("ST-1"));
        await m.ImportStatementAsync(Account, Csv("ST-2"));
        Assert.NotEqual(store.Kept[0].Hash, store.Kept[1].Hash);
    }

    [Theory]
    [InlineData(0)]
    public async Task C2_EmptyAndOversizedSourcesAreRefusedBeforeAnything(int size)
    {
        var (m, port, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        Assert.Equal("statement_invalid", (await m.ImportStatementAsync(Account, new byte[size])).Code);
        Assert.Equal("statement_invalid", (await m.ImportStatementAsync(Account, new byte[ReconciliationSessionManager.MaxSourceBytes + 1])).Code);
        Assert.Equal("statement_invalid", (await m.ImportStatementAsync(Account, null!)).Code);
        Assert.Equal("statement_invalid", (await m.ImportStatementAsync(Guid.Empty, Csv())).Code);
        Assert.Empty(port.Calls); Assert.Empty(store.Kept);
    }

    [Fact]
    public async Task C2_UnparsableSourceIsRefusedAndNotRetained()
    {
        var (m, port, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        var r = await m.ImportStatementAsync(Account, Encoding.UTF8.GetBytes("date,amount\n2026-03-01,5"));
        Assert.Equal("statement_unparsable", r.Code);
        Assert.Empty(port.Calls); Assert.Empty(store.Kept);
    }

    [Fact]
    public void C2_ManagerCannotBeGivenAHashOrParsedLinesByACaller()
    {
        var import = typeof(ReconciliationSessionManager).GetMethod(nameof(ReconciliationSessionManager.ImportStatementAsync))!;
        Assert.Equal([typeof(Guid), typeof(byte[]), typeof(CancellationToken)], import.GetParameters().Select(p => p.ParameterType).ToArray());
    }

    // ================= Condition 3: statement number only from source evidence

    [Fact]
    public async Task C3_StatementNumberComesFromTheSourceColumn()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.Import));
        Assert.True((await m.ImportStatementAsync(Account, Csv("2026/003"))).IsOk);
        Assert.Equal("2026/003", port.ImportedStatementNo);
    }

    [Fact]
    public async Task C3_SourceWithoutAStatementNumberImportsWithNone()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.Import));
        var r = await m.ImportStatementAsync(Account, Encoding.UTF8.GetBytes("date,amount,currency\n2026-03-01,10,USD\n"));
        Assert.True(r.IsOk);
        Assert.Null(port.ImportedStatementNo);               // never invented, never defaulted
    }

    [Fact]
    public async Task C3_InconsistentNumbersInTheSourceAreRefused()
    {
        var (m, port, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        var bytes = Encoding.UTF8.GetBytes("date,amount,currency,statement_no\n2026-03-01,10,USD,A1\n2026-03-02,10,USD,A2\n");
        Assert.Equal("statement_unparsable", (await m.ImportStatementAsync(Account, bytes)).Code);
        Assert.Empty(port.Calls); Assert.Empty(store.Kept);
    }

    [Fact]
    public async Task C3_NumberThatIsNotVerbatimInEveryRawRecordIsRefusedBeforeRetention()
    {
        // the quoted CSV field A"B parses to A"B but the raw record carries A""B: the number is not evidenced verbatim, so nothing is retained or imported
        var (m, port, _, store) = Build(P(Opener, ReconciliationPermissions.Import));
        var bytes = Encoding.UTF8.GetBytes("date,amount,currency,statement_no\n2026-03-01,10,USD,\"A\"\"B\"\n");
        var r = await m.ImportStatementAsync(Account, bytes);
        Assert.Equal("statement_number_not_evidenced", r.Code);
        Assert.Empty(port.Calls); Assert.Empty(store.Kept);
    }

    [Fact]
    public async Task C3_MixOfFilledAndBlankNumbersIsRefused()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.Import));
        var bytes = Encoding.UTF8.GetBytes("date,amount,currency,statement_no\n2026-03-01,10,USD,A1\n2026-03-02,10,USD,\n");
        Assert.Equal("statement_unparsable", (await m.ImportStatementAsync(Account, bytes)).Code);
        Assert.Empty(port.Calls);
    }

    [Fact]
    public void C3_ManagerHasNoStatementNumberParameterAnywhere()
    {
        foreach (var method in typeof(ReconciliationSessionManager).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            Assert.DoesNotContain(method.GetParameters(), p => p.Name!.Contains("statementNo", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("statementNumber", StringComparison.OrdinalIgnoreCase));
    }

    // ================= Condition 4: frozen reviewed sessions, no forced closure

    [Theory]
    [InlineData(ReconciliationSessionState.Open, ReconciliationAction.Match, null)]
    [InlineData(ReconciliationSessionState.Open, ReconciliationAction.VoidMatch, null)]
    [InlineData(ReconciliationSessionState.Open, ReconciliationAction.Review, null)]
    [InlineData(ReconciliationSessionState.Open, ReconciliationAction.Close, "session_not_reviewed")]
    [InlineData(ReconciliationSessionState.Reviewed, ReconciliationAction.Match, "session_reviewed")]
    [InlineData(ReconciliationSessionState.Reviewed, ReconciliationAction.VoidMatch, "session_reviewed")]
    [InlineData(ReconciliationSessionState.Reviewed, ReconciliationAction.Review, "session_already_reviewed")]
    [InlineData(ReconciliationSessionState.Reviewed, ReconciliationAction.Close, null)]
    [InlineData(ReconciliationSessionState.Closed, ReconciliationAction.Match, "session_closed")]
    [InlineData(ReconciliationSessionState.Closed, ReconciliationAction.VoidMatch, "session_closed")]
    [InlineData(ReconciliationSessionState.Closed, ReconciliationAction.Review, "session_closed")]
    [InlineData(ReconciliationSessionState.Closed, ReconciliationAction.Close, "session_closed")]
    public void C4_TransitionMatrixIsExplicit(ReconciliationSessionState state, ReconciliationAction action, string? expected) =>
        Assert.Equal(expected, ReconciliationStateMachine.Refusal(state, action));

    [Fact]
    public void C4_EveryStateActionPairHasAnExplicitAnswerAndNoPathLeadsFromOpenToClosedDirectly()
    {
        foreach (var s in Enum.GetValues<ReconciliationSessionState>())
            foreach (var a in Enum.GetValues<ReconciliationAction>())
                _ = ReconciliationStateMachine.Refusal(s, a);       // total: never throws
        Assert.NotNull(ReconciliationStateMachine.Refusal(ReconciliationSessionState.Open, ReconciliationAction.Close));
        Assert.Equal(ReconciliationSessionState.Open, ReconciliationStateMachine.StateOf(OpenSession()));
        Assert.Equal(ReconciliationSessionState.Reviewed, ReconciliationStateMachine.StateOf(OpenSession(Reviewer)));
        Assert.Equal(ReconciliationSessionState.Closed, ReconciliationStateMachine.StateOf(OpenSession(Reviewer, open: false)));
    }

    [Fact]
    public async Task C4_ReviewedSessionRefusesMatchAndUnmatchWithoutTouchingThePort()
    {
        var (m, port, _, _) = Build(P(Closer, ReconciliationPermissions.Match), OpenSession(Reviewer));
        port.Match = new BankMatchView(Guid.NewGuid(), Sess, Guid.NewGuid(), Guid.NewGuid(), 1m, Opener, DateTimeOffset.UnixEpoch, null, null);
        Assert.Equal("session_reviewed", (await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 1m)).Code);
        Assert.Equal("session_reviewed", (await m.UnmatchAsync(port.Match.Id)).Code);
        Assert.DoesNotContain("Match", port.Calls); Assert.DoesNotContain("VoidMatch", port.Calls);
    }

    [Fact]
    public async Task C4_ClosingAnUnreviewedSessionIsRefusedWhoeverAsks()
    {
        var (m, port, _, _) = Build(P(Closer, ReconciliationPermissions.Close));
        var r = await m.CloseAsync(Sess, 3);
        Assert.Equal((ConfigStatus.Conflict, "session_not_reviewed"), Pair(r));
        Assert.DoesNotContain("Close", port.Calls);
        Assert.DoesNotContain("Scan", port.Calls);
    }

    [Fact]
    public async Task C4_ReviewerCannotCloseAndOpenerCannotReview()
    {
        var (m1, port1, _, _) = Build(P(Reviewer, ReconciliationPermissions.Close), OpenSession(Reviewer));
        Assert.Equal("closer_must_differ", (await m1.CloseAsync(Sess, 3)).Code);
        Assert.DoesNotContain("Close", port1.Calls);
        var (m2, port2, _, _) = Build(P(Opener, ReconciliationPermissions.Review));
        Assert.Equal("reviewer_not_independent", (await m2.ReviewAsync(Sess, 3)).Code);
        Assert.DoesNotContain("Review", port2.Calls);
    }

    [Fact]
    public async Task C4_ClosedSessionAcceptsNothing()
    {
        var closed = OpenSession(Reviewer, open: false);
        var (m, port, _, _) = Build(P(Closer, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.Close), closed);
        Assert.Equal("session_closed", (await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 1m)).Code);
        Assert.Equal("session_closed", (await m.ReviewAsync(Sess, 3)).Code);
        Assert.Equal("session_closed", (await m.CloseAsync(Sess, 3)).Code);
        Assert.DoesNotContain(port.Calls, c => c is "Match" or "Review" or "Close" or "Scan");
    }

    [Fact]
    public void C4_NoForcedClosureSurface()
    {
        var banned = new[] { "force", "override", "skip", "bypass", "ignore", "waive", "writeoff", "autoclose" };
        foreach (var t in new[] { typeof(ReconciliationSessionManager), typeof(IReconciliationPort) })
            foreach (var method in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                Assert.DoesNotContain(banned, b => method.Name.Contains(b, StringComparison.OrdinalIgnoreCase));
                Assert.DoesNotContain(method.GetParameters(), p => banned.Any(b => p.Name!.Contains(b, StringComparison.OrdinalIgnoreCase)));
                Assert.DoesNotContain(method.GetParameters(), p => p.ParameterType == typeof(bool) && method.Name is "CloseAsync" or "CloseSessionAsync");
            }
    }

    // ================= Condition 5: reversal-flag scans at review and at close

    [Fact]
    public async Task C5_ScanRunsBeforeTheReview()
    {
        var (m, port, _, _) = Build(P(Reviewer, ReconciliationPermissions.Review));
        port.Scan = ConfigResult<int>.Ok(2);
        var r = await m.ReviewAsync(Sess, 3);
        Assert.True(r.IsOk);
        Assert.Equal(2, r.Value!.NewFlags);
        Assert.True(port.Calls.IndexOf("Scan") < port.Calls.IndexOf("Review"));
    }

    [Fact]
    public async Task C5_FailedScanRefusesTheReview()
    {
        var (m, port, _, _) = Build(P(Reviewer, ReconciliationPermissions.Review));
        port.Scan = ConfigResult<int>.Fail(ConfigStatus.Conflict, "bank_reconciliation_refused");
        var r = await m.ReviewAsync(Sess, 3);
        Assert.Equal("bank_reconciliation_refused", r.Code);
        Assert.DoesNotContain("Review", port.Calls);
    }

    [Fact]
    public async Task C5_ScanRunsBeforeTheCloseAndAFailedScanRefusesIt()
    {
        var (m, port, _, _) = Build(P(Closer, ReconciliationPermissions.Close), OpenSession(Reviewer));
        Assert.True((await m.CloseAsync(Sess, 3)).IsOk);
        Assert.True(port.Calls.IndexOf("Scan") < port.Calls.IndexOf("Close"));
        var (m2, port2, _, _) = Build(P(Closer, ReconciliationPermissions.Close), OpenSession(Reviewer));
        port2.Scan = ConfigResult<int>.Fail(ConfigStatus.Conflict, "scan_down");
        Assert.Equal("scan_down", (await m2.CloseAsync(Sess, 3)).Code);
        Assert.DoesNotContain("Close", port2.Calls);
    }

    [Fact]
    public async Task C5_OpenReversalFlagBlocksTheClose()
    {
        var (m, port, _, _) = Build(P(Closer, ReconciliationPermissions.Close), OpenSession(Reviewer));
        port.OpenFlags = 1;
        var r = await m.CloseAsync(Sess, 3);
        Assert.Equal((ConfigStatus.Conflict, "reversal_flag_open"), Pair(r));
        Assert.DoesNotContain("Close", port.Calls);
    }

    [Fact]
    public async Task C5_ReviewReportsOpenFlagsAfterwards()
    {
        var (m, port, _, _) = Build(P(Reviewer, ReconciliationPermissions.Review));
        port.OpenFlags = 3;
        Assert.Equal(3, (await m.ReviewAsync(Sess, 3)).Value!.OpenFlags);
    }

    [Fact]
    public async Task C5_ScanFlagsAreOnlyReportedNeverVoided()
    {
        var (m, port, _, _) = Build(P(Reviewer, ReconciliationPermissions.Review));
        port.Scan = ConfigResult<int>.Ok(1);
        await m.ReviewAsync(Sess, 3);
        Assert.DoesNotContain("VoidMatch", port.Calls);
    }

    // ================= Manual match, suggestions, difference, read-only ledger access

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.00001")]
    [InlineData("10000000000000000")]
    public async Task ManualMatchRefusesInexactOrNonPositiveAmounts(string amount)
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.Match));
        Assert.Equal("match_invalid", (await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture))).Code);
        Assert.Empty(port.Calls);
    }

    [Fact]
    public async Task ManualMatchAndUnmatchWorkOnAnOpenSession()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.Match));
        Assert.True((await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 12.3456m)).IsOk);
        port.Match = new BankMatchView(Guid.NewGuid(), Sess, Guid.NewGuid(), Guid.NewGuid(), 1m, Opener, DateTimeOffset.UnixEpoch, null, null);
        Assert.True((await m.UnmatchAsync(port.Match.Id)).IsOk);
        Assert.Contains("VoidMatch", port.Calls);
    }

    [Fact]
    public async Task UnknownSessionOrMatchIsNotFound()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.Match));
        port.Session = null;
        Assert.Equal("session_not_found", (await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 1m)).Code);
        Assert.Equal("match_not_found", (await m.UnmatchAsync(Guid.NewGuid())).Code);
    }

    [Fact]
    public async Task SuggestionsUseTheMatcherOverPostedLedgerLines()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.View));
        var s1 = Guid.NewGuid(); var l1 = Guid.NewGuid();
        port.StatementLines = [new StatementLine(s1, new DateOnly(2026, 3, 1), 100m, "USD", "R1")];
        port.LedgerLines = [new LedgerCandidate(l1, new DateOnly(2026, 3, 2), 100m, "USD", "R1")];
        var r = await m.SuggestAsync(Account, new MatchParameters(3, 2, false));
        var sug = Assert.Single(r.Value!);
        Assert.Equal((s1, MatchKind.OneToOne, 0m), (sug.StatementLineId, sug.Kind, sug.Difference));
        Assert.Equal("match_parameters_invalid", (await m.SuggestAsync(Account, new MatchParameters(-1, 2, false))).Code);
    }

    [Fact]
    public void DifferenceIsExactPerCurrencyWithNoToleranceOrWriteOff()
    {
        var d = ReconciliationDifference.Compute(
            [new StatementLine(Guid.NewGuid(), new DateOnly(2026, 3, 1), 0.1m, "USD", null), new StatementLine(Guid.NewGuid(), new DateOnly(2026, 3, 1), 0.2m, "USD", null), new StatementLine(Guid.NewGuid(), new DateOnly(2026, 3, 1), -5m, "EUR", null)],
            [new LedgerCandidate(Guid.NewGuid(), new DateOnly(2026, 3, 1), 0.3m, "USD", null), new LedgerCandidate(Guid.NewGuid(), new DateOnly(2026, 3, 1), 7.0001m, "GBP", null)]);
        Assert.Equal(["EUR", "GBP", "USD"], d.Select(x => x.Currency).ToArray());
        var usd = d.Single(x => x.Currency == "USD");
        Assert.Equal(0m, usd.Difference);                       // 0.1 + 0.2 - 0.3 is exactly zero in decimal
        Assert.False(usd.IsFullyMatched);                       // zero net does NOT mean matched: lines are still unmatched
        Assert.Equal(-5m, d.Single(x => x.Currency == "EUR").Difference);
        Assert.Equal(-7.0001m, d.Single(x => x.Currency == "GBP").Difference);
        Assert.Empty(ReconciliationDifference.Compute([], []));
        Assert.True(new CurrencyDifference("USD", 0, 0, 0, 0).IsFullyMatched);
    }

    [Fact]
    public async Task DifferenceOperationReadsBothSidesAndTouchesNothingElse()
    {
        var (m, port, _, _) = Build(P(Opener, ReconciliationPermissions.View));
        port.StatementLines = [new StatementLine(Guid.NewGuid(), new DateOnly(2026, 3, 1), 10m, "USD", null)];
        var r = await m.DifferenceAsync(Account);
        Assert.Equal(10m, Assert.Single(r.Value!).Difference);
        Assert.Equal(["StmtLines", "LedgerLines"], port.Calls.ToArray());
    }

    [Fact]
    public void LedgerAccessIsReadOnly_PortHasNoPostingOrLedgerWriteOperation()
    {
        var names = typeof(IReconciliationPort).GetMethods().Select(m => m.Name).ToArray();
        Assert.DoesNotContain(names, n => n.Contains("Post", StringComparison.OrdinalIgnoreCase) || n.Contains("Journal", StringComparison.OrdinalIgnoreCase) || n.Contains("WriteOff", StringComparison.OrdinalIgnoreCase) || n.Contains("Adjust", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("UnmatchedLedgerLinesAsync", names);
    }

    [Fact]
    public async Task FullLifecycleOpenImportMatchReviewClose()
    {
        var pr = new Principals { Current = P(Opener, ReconciliationPermissions.Match, ReconciliationPermissions.Import) };
        var port = new Port { Session = OpenSession() }; var store = new Store();
        var m = new ReconciliationSessionManager(port, pr, store);
        Assert.True((await m.OpenSessionAsync(Account)).IsOk);
        Assert.True((await m.ImportStatementAsync(Account, Csv())).IsOk);
        Assert.True((await m.MatchAsync(Sess, Guid.NewGuid(), Guid.NewGuid(), 100.5m)).IsOk);
        pr.Current = P(Reviewer, ReconciliationPermissions.Review);
        var review = await m.ReviewAsync(Sess, 3);
        Assert.True(review.IsOk);
        port.Session = review.Value!.Session;                    // the store now reports the reviewed session
        pr.Current = P(Closer, ReconciliationPermissions.Close);
        var closed = await m.CloseAsync(Sess, review.Value.Session.Revision);
        Assert.True(closed.IsOk);
        Assert.False(closed.Value!.IsOpen);
    }
}
