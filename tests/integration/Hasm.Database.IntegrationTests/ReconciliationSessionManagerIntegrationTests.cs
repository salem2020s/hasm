using System.Text;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Bi = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Bl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementLine;
using Bs = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Je = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Jl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M3 phase 3.20: the NEW <see cref="ReconciliationSessionManager"/> and <see cref="BankReconciliationServicePort"/> over the real PostgreSQL service (company 0074). Written by Local; registered and run by Cloud/owner on the disposable cluster only.
/// Covers V-36 conditions 1 to 5 end to end through the real database. The existing service-level PostgreSQL coverage is <see cref="BankReconciliationTests"/>.
/// </summary>
public class ReconciliationSessionManagerIntegrationTests : B6TestBase
{
    private sealed class Principals : IReconciliationPrincipalSource { public ReconciliationPrincipal? Current { get; set; } }
    private sealed class MemoryStore : IStatementSourceStore
    {
        public List<(string Hash, byte[] Bytes)> Kept { get; } = [];
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) { lock (Kept) Kept.Add((sha256, source)); return Task.FromResult(sha256); }
    }

    private static readonly Guid Reviewer = Guid.NewGuid(), Acknowledger = Guid.NewGuid();
    private static readonly string[] AllPermissions = [ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.Close, ReconciliationPermissions.AcknowledgeFlag];

    private BankReconciliationService Bank = null!;
    private ReconciliationSessionManager Mgr = null!;
    private Principals Who = null!;
    private MemoryStore Evidence = null!;
    private Guid account;

    private async Task Prep()
    {
        await PrepareB6();
        Bank = new BankReconciliationService(Resolver, Atx, Clock);
        Who = new Principals(); Evidence = new MemoryStore();
        Mgr = new ReconciliationSessionManager(new BankReconciliationServicePort(Bank), Who, Evidence);
        account = Guid.NewGuid();
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{account}', 2, 'MGR1', 'Bank', (SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}), '{Cash.Id}', 'JOD', 'B', 'BB', '\\x00ff'::bytea, 'k1', '7519', true, 1, '{Guid.NewGuid()}', now(), now())");
    }

    private void As(Guid user, params string[] permissions) => Who.Current = new ReconciliationPrincipal(user, Company.Id, new HashSet<string>(permissions));
    private static byte[] Csv(string statementNo = "ST-9", decimal amount = 100m) => Encoding.UTF8.GetBytes($"date,amount,currency,reference,statement_no\n2026-03-10,{amount},JOD,R1,{statementNo}\n");

    private async Task<Guid> PostedBankLine(decimal amount)
    {
        var e = await Posted(Entry("2026-03-10", Dr(Cash.Id, amount), Cr(Sales.Id, amount)));
        return await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
    }

    [PostgresFact]
    public async Task Condition_2_and_3_the_import_stores_the_hash_of_the_original_bytes_the_source_statement_number_and_the_raw_record_and_retains_the_bytes()
    {
        await Prep();
        As(Actor, ReconciliationPermissions.Import);
        var bytes = Csv("ST-9");
        var r = Ok(await Mgr.ImportStatementAsync(account, bytes));
        Assert.Equal((1, 1), (r.Created, r.Accepted));
        var expected = BankReconciliationService.FileHash(bytes);
        Assert.Equal(expected, await Sql<string>($"SELECT {Bi.FileSha256} FROM {Bi.Table}"));
        Assert.Equal("ST-9", await Sql<string>($"SELECT {Bi.StatementNo} FROM {Bi.Table}"));
        Assert.Equal(CanonicalCsvParser.Version, await Sql<string>($"SELECT {Bi.ParserVersion} FROM {Bi.Table}"));
        Assert.Contains("ST-9", await Sql<string>($"SELECT {Bl.RawRecord} FROM {Bl.Table}"));
        var kept = Assert.Single(Evidence.Kept);
        Assert.Equal((expected, bytes), (kept.Hash, kept.Bytes));
        Fails(await Mgr.ImportStatementAsync(account, bytes), ConfigStatus.Conflict, "statement_file_already_imported");      // the same bytes are refused by the hash identity in PostgreSQL
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
        // a source without a statement number imports with NULL, never a default
        var plain = Encoding.UTF8.GetBytes("date,amount,currency\n2026-03-11,5,JOD\n");
        Ok(await Mgr.ImportStatementAsync(account, plain));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bi.Table} WHERE {Bi.StatementNo} IS NULL"));
    }

    [PostgresFact]
    public async Task Condition_1_without_a_principal_or_the_permission_nothing_reaches_the_database()
    {
        await Prep();
        Who.Current = null;
        Assert.Equal("principal_required", (await Mgr.ImportStatementAsync(account, Csv())).Code);
        Assert.Equal("principal_required", (await Mgr.OpenSessionAsync(account)).Code);
        As(Actor, ReconciliationPermissions.View);
        Assert.Equal("permission_denied", (await Mgr.OpenSessionAsync(account)).Code);
        Assert.Equal("permission_denied", (await Mgr.ImportStatementAsync(account, Csv())).Code);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bs.Table}"));
        Assert.Empty(Evidence.Kept);
    }

    [PostgresFact]
    public async Task Conditions_1_4_full_lifecycle_review_freezes_the_session_the_reviewer_cannot_close_and_a_close_without_review_is_refused()
    {
        await Prep();
        As(Actor, AllPermissions);
        var imp = Ok(await Mgr.ImportStatementAsync(account, Csv()));
        var ledger = await PostedBankLine(100m);
        var session = Ok(await Mgr.OpenSessionAsync(account));
        var sugg = Ok(await Mgr.SuggestAsync(account, new MatchParameters(5, 2, false))).Single();       // the pure matcher over REAL unmatched lines
        Assert.Equal((MatchKind.OneToOne, 0m), (sugg.Kind, sugg.Difference));
        var diff = Ok(await Mgr.DifferenceAsync(account)).Single();
        Assert.Equal(("JOD", 0m, false), (diff.Currency, diff.Difference, diff.IsFullyMatched));         // equal nets, still unmatched lines
        Ok(await Mgr.MatchAsync(session.Id, sugg.StatementLineId, sugg.LedgerLineIds.Single(), 100m));
        Assert.True(Ok(await Mgr.DifferenceAsync(account)).Count == 0);                                  // fully matched: nothing left

        Fails(await Mgr.CloseAsync(session.Id, session.Revision), ConfigStatus.Conflict, "session_not_reviewed");   // no forced closure
        As(Actor, ReconciliationPermissions.Review);
        Fails(await Mgr.ReviewAsync(session.Id, session.Revision), ConfigStatus.Conflict, "reviewer_not_independent");   // the opener cannot review
        As(Reviewer, ReconciliationPermissions.Review);
        var reviewed = Ok(await Mgr.ReviewAsync(session.Id, session.Revision));
        Assert.Equal(Reviewer, reviewed.Session.ReviewedBy);

        As(Reviewer, ReconciliationPermissions.Match, ReconciliationPermissions.Close);
        Fails(await Mgr.MatchAsync(session.Id, sugg.StatementLineId, ledger, 1m), ConfigStatus.Conflict, "session_reviewed");      // frozen
        Fails(await Mgr.CloseAsync(session.Id, reviewed.Session.Revision), ConfigStatus.Conflict, "closer_must_differ");
        As(Actor, ReconciliationPermissions.Close);
        var closed = Ok(await Mgr.CloseAsync(session.Id, reviewed.Session.Revision));
        Assert.False(closed.IsOpen);
        Assert.Equal(Actor, closed.ClosedBy);
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.SessionReviewed));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.SessionClosed));
        Assert.Equal(imp.ImportId, await Sql<Guid>($"SELECT {Bl.ImportId} FROM {Bl.Table}"));
    }

    [PostgresFact]
    public async Task Condition_5_a_reversal_after_the_review_is_flagged_by_the_scan_and_blocks_the_close_until_an_independent_acknowledgement()
    {
        await Prep();
        As(Actor, AllPermissions);
        Ok(await Mgr.ImportStatementAsync(account, Csv()));
        var e = await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        var ledger = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
        var session = Ok(await Mgr.OpenSessionAsync(account));
        var statementLine = await Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table}");
        Ok(await Mgr.MatchAsync(session.Id, statementLine, ledger, 100m));
        As(Reviewer, ReconciliationPermissions.Review);
        var reviewed = Ok(await Mgr.ReviewAsync(session.Id, session.Revision));
        Assert.Equal(0, reviewed.OpenFlags);

        // the ledger line is reversed after the review
        var rev = Ok(await Journal.ReverseAsync(Maker, Company.Id, e.Header.Id, e.Header.Revision, new ReversalInput(new DateOnly(2026, 3, 12), "reverse")));
        var sub = Ok(await Journal.SubmitAsync(Maker, Company.Id, rev.Header.Id, rev.Header.Revision));
        Ok(await Journal.PostAsync(Checker3, Company.Id, rev.Header.Id, sub.Header.Revision, false));
        Assert.Equal(5, await Sql<int>($"SELECT {Je.Status}::int FROM {Je.Table} WHERE {Je.Id} = '{e.Header.Id}'"));

        As(Actor, ReconciliationPermissions.Close);
        Fails(await Mgr.CloseAsync(session.Id, reviewed.Session.Revision), ConfigStatus.Conflict, "reversal_flag_open");          // the scan ran inside the close and flagged it
        Assert.Equal(1, (await Bank.ListFlagsAsync(Company.Id, account, onlyOpen: true)).Count);
        Assert.True((await Bank.GetSessionAsync(Company.Id, session.Id))!.IsOpen);                                                 // no forced closure, nothing voided
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch.Table} WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch.VoidedAtUtc} IS NULL"));

        var flag = (await Bank.ListFlagsAsync(Company.Id, account, onlyOpen: true)).Single();
        As(Acknowledger, ReconciliationPermissions.AcknowledgeFlag);
        Assert.False(Ok(await Mgr.AcknowledgeReversalAsync(flag.Id, "reviewed with the bank")).IsOpen);
        As(Actor, ReconciliationPermissions.Close);
        Assert.False(Ok(await Mgr.CloseAsync(session.Id, reviewed.Session.Revision)).IsOpen);
    }

    [PostgresFact]
    public async Task A_voided_match_through_the_manager_frees_the_amounts_and_an_unknown_session_is_not_found()
    {
        await Prep();
        As(Actor, AllPermissions);
        Ok(await Mgr.ImportStatementAsync(account, Csv()));
        var ledger = await PostedBankLine(100m);
        var session = Ok(await Mgr.OpenSessionAsync(account));
        var line = await Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table}");
        var m = Ok(await Mgr.MatchAsync(session.Id, line, ledger, 100m));
        Assert.Empty(Ok(await Mgr.DifferenceAsync(account)));
        Assert.NotNull(Ok(await Mgr.UnmatchAsync(m.Id)).VoidedAtUtc);
        Assert.Single(Ok(await Mgr.DifferenceAsync(account)));                                           // both sides unmatched again
        Fails(await Mgr.MatchAsync(Guid.NewGuid(), line, ledger, 1m), ConfigStatus.NotFound, "session_not_found");
        Fails(await Mgr.UnmatchAsync(Guid.NewGuid()), ConfigStatus.NotFound, "match_not_found");
    }
}
