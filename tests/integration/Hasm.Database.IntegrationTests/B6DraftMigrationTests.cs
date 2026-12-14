using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.Recurring;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Je = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Jl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;
using Bi = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Bl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementLine;
using Bs = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;
using Bm = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch;
using Rv = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankLineReview;
using Fl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatchFlag;
using Pt = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplate;
using Pv = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateVersion;
using Ps = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared plumbing of the three B6 draft migrations (company 0073 recurring run ledger, 0074 bank reconciliation, 0075 print templates; NOT AUTHORIZED, branch only, provisional numbers). The services run through the test single-principal
/// resolver (owner): the runtime-role assertions open the REAL least-privilege role (PostgresRoleFact). Disposable cluster only.
/// </summary>
public abstract class B6TestBase : JournalTestBase
{
    protected CompanyAuditedTransactions Atx = null!;
    protected static readonly Guid Actor = Guid.NewGuid();

    protected async Task PrepareB6()
    {
        await PrepareJournal();
        Atx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
    }

    protected async Task<NpgsqlConnection> AsRuntime()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    protected static async Task<string?> TryRt(NpgsqlConnection conn, string sql)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try { await using var cmd = new NpgsqlCommand(sql, conn, tx); await cmd.ExecuteNonQueryAsync(); await tx.CommitAsync(); return null; }
        catch (PostgresException ex) { return ex.MessageText; }
    }

    protected Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");
    /// <summary>The MESSAGE of the PostgreSQL refusal of the statements run in one transaction at the given isolation level (null = committed).</summary>
    protected async Task<string?> FailMessage(System.Data.IsolationLevel level, params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(level);
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return null; }
        catch (PostgresException ex) { return ex.MessageText; }
    }
    protected static void Fails<T>(ConfigResult<T> r, ConfigStatus status, string code) => Assert.Equal((status, code), (r.Status, r.Code));
    protected static string D(DateOnly d) => d.ToString("yyyy-MM-dd");
}

public class RecurringRunLedgerTests : B6TestBase
{
    private static readonly RecurrenceRule Monthly = new(RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 31), null);
    private static readonly DateOnly Today = new(2026, 6, 30);
    private RecurringRunLedgerService Svc2 = null!;

    private async Task Prep() { await PrepareB6(); Svc2 = new RecurringRunLedgerService(Resolver, Atx, Clock); }

    [PostgresFact]
    public async Task A_cycle_is_claimed_once_and_a_second_claim_finds_the_existing_run_without_a_new_row_or_event()
    {
        await Prep();
        var t = Guid.NewGuid();
        var first = Ok(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, 2, Today));
        Assert.True(first.Created);
        Assert.Equal(new DateOnly(2026, 3, 31), first.Run.CycleDate);                                       // computed from the start: no month-end drift (31 Jan, 28 Feb, 31 Mar)
        var again = Ok(await Svc2.ClaimAsync(Guid.NewGuid(), Company.Id, t, Monthly, 2, Today));
        Assert.False(again.Created);
        Assert.Equal(first.Run.Id, again.Run.Id);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunClaimed));
        Assert.Equal(RecurrenceSchedule.IdempotencyKey(t, 2), $"{t:N}:2");
    }

    [PostgresFact]
    public async Task Sixteen_concurrent_schedulers_claim_the_same_cycle_exactly_once_and_distinct_cycles_all_succeed()
    {
        await Prep();
        var t = Guid.NewGuid();
        var same = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Svc2.ClaimAsync(Guid.NewGuid(), Company.Id, t, Monthly, 1, Today)));
        Assert.All(same, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal(1, same.Count(r => r.Value!.Created));
        Assert.Single(same.Select(r => r.Value!.Run.Id).Distinct());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t}'"));
        var distinct = await Task.WhenAll(Enumerable.Range(2, 4).Select(i => Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, i, Today)));
        Assert.All(distinct, r => Assert.True(r.IsOk && r.Value!.Created));
        Assert.Equal(5L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t}'"));
        Assert.Equal(5L, await Events(RecurringAuditEvents.RunClaimed));                                    // one event per created run, none for the 15 duplicate claims
    }

    [PostgresFact]
    public async Task A_cycle_that_is_not_due_out_of_range_or_with_an_invalid_rule_is_refused_and_writes_nothing()
    {
        await Prep();
        var t = Guid.NewGuid();
        Fails(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, 6, Today), ConfigStatus.PreconditionFailed, "recurring_cycle_not_due");      // 31 Jul > 30 Jun
        Fails(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly with { End = new DateOnly(2026, 2, 28) }, 2, Today), ConfigStatus.Invalid, "recurring_cycle_out_of_range");
        Fails(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly with { Every = 0 }, 0, Today), ConfigStatus.Invalid, "recurring_rule_invalid");
        Fails(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, -1, Today), ConfigStatus.Invalid, "recurring_rule_invalid");
        Fails(await Svc2.ClaimAsync(Guid.Empty, Company.Id, t, Monthly, 0, Today), ConfigStatus.Invalid, "recurring_run_invalid");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal(0L, await Events(RecurringAuditEvents.RunClaimed));
    }

    [PostgresFact]
    public async Task A_claimed_run_is_completed_once_with_its_document_and_the_document_can_belong_to_one_run_only()
    {
        await Prep();
        var t = Guid.NewGuid();
        var a = Ok(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, 0, Today)).Run;
        var b = Ok(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, 1, Today)).Run;
        var doc = Guid.NewGuid();
        Fails(await Svc2.CompleteAsync(Actor, Company.Id, a.Id, a.Revision + 5, "sales_invoice", doc), ConfigStatus.PreconditionFailed, "revision_mismatch");
        var done = Ok(await Svc2.CompleteAsync(Actor, Company.Id, a.Id, a.Revision, "sales_invoice", doc));
        Assert.Equal((RecurringRunStatus.Produced, doc, 2L), (done.Status, done.DocumentId, done.Revision));
        Fails(await Svc2.CompleteAsync(Actor, Company.Id, a.Id, done.Revision, "sales_invoice", Guid.NewGuid()), ConfigStatus.Conflict, "recurring_run_state_conflict");   // produced is final
        Fails(await Svc2.FailAsync(Actor, Company.Id, a.Id, done.Revision, "late"), ConfigStatus.Conflict, "recurring_run_state_conflict");
        Fails(await Svc2.CompleteAsync(Actor, Company.Id, b.Id, b.Revision, "sales_invoice", doc), ConfigStatus.Conflict, "recurring_document_already_produced");        // the same document for another cycle
        Assert.Equal(RecurringRunStatus.Claimed, (await Svc2.GetAsync(Company.Id, b.Id))!.Status);                                                                  // the refused completion rolled back
        Fails(await Svc2.CompleteAsync(Actor, Company.Id, Guid.NewGuid(), 1, "sales_invoice", Guid.NewGuid()), ConfigStatus.NotFound, "recurring_run_not_found");
        Fails(await Svc2.CompleteAsync(Actor, Company.Id, b.Id, b.Revision, " bad ", Guid.NewGuid()), ConfigStatus.Invalid, "recurring_document_invalid");
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunProduced));
    }

    [PostgresFact]
    public async Task A_failure_is_kept_with_its_reason_retried_with_a_counted_attempt_and_the_history_stays_in_the_audit_stream()
    {
        await Prep();
        var t = Guid.NewGuid();
        var run = Ok(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, 0, Today)).Run;
        Fails(await Svc2.FailAsync(Actor, Company.Id, run.Id, run.Revision, "   "), ConfigStatus.Invalid, "recurring_failure_reason_invalid");
        Fails(await Svc2.FailAsync(Actor, Company.Id, run.Id, run.Revision, new string('x', 201)), ConfigStatus.Invalid, "recurring_failure_reason_invalid");
        var failed = Ok(await Svc2.FailAsync(Actor, Company.Id, run.Id, run.Revision, "period_closed"));
        Assert.Equal((RecurringRunStatus.Failed, "period_closed", 1), (failed.Status, failed.FailureReason, failed.Attempt));
        Fails(await Svc2.RetryAsync(Actor, Company.Id, run.Id, 99, CancellationToken.None), ConfigStatus.PreconditionFailed, "revision_mismatch");
        var retried = Ok(await Svc2.RetryAsync(Actor, Company.Id, run.Id, failed.Revision));
        Assert.Equal((RecurringRunStatus.Claimed, null, 2), (retried.Status, retried.FailureReason, retried.Attempt));
        Fails(await Svc2.RetryAsync(Actor, Company.Id, run.Id, retried.Revision), ConfigStatus.Conflict, "recurring_run_state_conflict");                       // only a failed run is retried
        var ok = Ok(await Svc2.CompleteAsync(Actor, Company.Id, run.Id, retried.Revision, "journal_entry", Guid.NewGuid()));
        Assert.Equal(RecurringRunStatus.Produced, ok.Status);
        Assert.Equal((1L, 1L, 1L, 1L), (await Events(RecurringAuditEvents.RunClaimed), await Events(RecurringAuditEvents.RunFailed), await Events(RecurringAuditEvents.RunRetried), await Events(RecurringAuditEvents.RunProduced)));
        Assert.Single(await Svc2.ListAsync(Company.Id, t));
    }

    [PostgresFact]
    public async Task PostgreSQL_refuses_a_forged_row_an_identity_change_a_delete_and_a_truncate()
    {
        await Prep();
        var t = Guid.NewGuid();
        var run = Ok(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, 0, Today)).Run;
        var cols = $"({Rr.Id}, {Rr.TemplateId}, {Rr.CycleIndex}, {Rr.CycleDate}, {Rr.Status}, {Rr.Attempt}, {Rr.ClaimedBy}, {Rr.ClaimedAtUtc}, {Rr.Revision})";
        Assert.NotNull(await Fails($"INSERT INTO {Rr.Table} {cols} VALUES ('{Guid.NewGuid()}', '{t}', 0, DATE '2026-01-31', 1, 1, '{Actor}', now(), 1)"));                  // duplicate (template, cycle)
        Assert.NotNull(await Fails($"INSERT INTO {Rr.Table} {cols} VALUES ('{Guid.NewGuid()}', '{t}', 9, DATE '2026-01-31', 2, 1, '{Actor}', now(), 1)"));                  // born produced
        Assert.NotNull(await Fails($"INSERT INTO {Rr.Table} {cols} VALUES ('{Guid.NewGuid()}', '{t}', 9, DATE '2026-01-31', 1, 2, '{Actor}', now(), 1)"));                  // born with attempt 2
        Assert.Equal("P0001", await Fails($"UPDATE {Rr.Table} SET {Rr.CycleIndex} = 7, {Rr.Revision} = 2 WHERE {Rr.Id} = '{run.Id}'"));
        Assert.Equal("P0001", await Fails($"UPDATE {Rr.Table} SET {Rr.CycleDate} = DATE '2027-01-01', {Rr.Revision} = 2 WHERE {Rr.Id} = '{run.Id}'"));
        Assert.Equal("P0001", await Fails($"UPDATE {Rr.Table} SET {Rr.Attempt} = 5 WHERE {Rr.Id} = '{run.Id}'"));                                                            // revision must advance
        Assert.Equal("P0001", await Fails($"DELETE FROM {Rr.Table} WHERE {Rr.Id} = '{run.Id}'"));
        Assert.Equal("P0001", await Fails($"TRUNCATE {Rr.Table}"));
        var failed = Ok(await Svc2.FailAsync(Actor, Company.Id, run.Id, run.Revision, "x"));
        var retry = $"UPDATE {Rr.Table} SET {Rr.Status} = 1, {Rr.FailureReason} = NULL, {Rr.CompletedAtUtc} = NULL, {Rr.Attempt} = {{0}}, {Rr.Revision} = {failed.Revision + 1} WHERE {Rr.Id} = '{run.Id}'";
        Assert.Equal("P0001", await Fails(string.Format(retry, 1)));                                                                   // a retry that does not count the attempt
        Assert.Equal("P0001", await Fails(string.Format(retry, 3)));                                                                   // a retry that counts two
        Assert.Null(await Fails(string.Format(retry, 2)));                                                                              // exactly one more
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
    }

    [PostgresFact]
    public async Task A_second_company_has_its_own_ledger_the_same_template_and_cycle_do_not_collide()
    {
        await Prep();
        var b = await ReadyCompany();
        var adminB = await NewAdminOf(b);
        var resolverB = SinglePrincipalResolver(b);
        var svcB = new RecurringRunLedgerService(resolverB, new CompanyAuditedTransactions(resolverB, Audit, Clock), Clock);
        var t = Guid.NewGuid();
        Assert.True(Ok(await Svc2.ClaimAsync(Actor, Company.Id, t, Monthly, 0, Today)).Created);
        Assert.True(Ok(await svcB.ClaimAsync(adminB.Id, b.Id, t, Monthly, 0, Today)).Created);                         // the other company's database does not know the first claim
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}", b));
        Assert.Empty(await Svc2.ListAsync(Company.Id, Guid.NewGuid()));
    }

    [PostgresRoleFact]
    public async Task The_real_runtime_role_can_transition_a_run_but_not_delete_truncate_or_rewrite_its_identity()
    {
        await Prep();
        var run = Ok(await Svc2.ClaimAsync(Actor, Company.Id, Guid.NewGuid(), Monthly, 0, Today)).Run;
        await using var rt = await AsRuntime();
        Assert.Contains("permission denied", await TryRt(rt, $"DELETE FROM {Rr.Table}"));
        Assert.Contains("permission denied", await TryRt(rt, $"TRUNCATE {Rr.Table}"));
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Rr.Table} SET {Rr.TemplateId} = '{Guid.NewGuid()}', {Rr.Revision} = 2 WHERE {Rr.Id} = '{run.Id}'"));
        Assert.Null(await TryRt(rt, $"UPDATE {Rr.Table} SET {Rr.Status} = 3, {Rr.FailureReason} = 'x', {Rr.CompletedAtUtc} = now(), {Rr.Revision} = 2 WHERE {Rr.Id} = '{run.Id}'"));
    }
}

public class BankReconciliationTests : B6TestBase
{
    private BankReconciliationService Bank = null!;
    private Guid account;
    private static readonly Guid Reviewer = Guid.NewGuid();   // never the importer or the closer (D-572)
    private static readonly DateOnly Mar10 = new(2026, 3, 10);

    private async Task Prep()
    {
        await PrepareB6();
        Bank = new BankReconciliationService(Resolver, Atx, Clock);
        account = await BankAccount("BK1", Cash.Id);
    }

    private async Task<Guid> BankAccount(string code, Guid gl, int kind = 2, string currency = "JOD")
    {
        var id = Guid.NewGuid();
        var bank = kind == 2 ? "'B', 'BB', '\\x00ff'::bytea, 'k1', '7519'" : "NULL, NULL, NULL, NULL, NULL";
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{id}', {kind}, '{code}', 'Bank', (SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}), '{gl}', '{currency}', {bank}, true, 1, '{Guid.NewGuid()}', now(), now())");
        return id;
    }

    private static StatementLineInput Line(decimal amount, string date = "2026-03-10", string? reference = null, string? ext = null, string cur = "JOD") => new(DateOnly.Parse(date), amount, cur, reference, ext, null, null, $"{date},{amount},{cur},{reference},{ext}");
    private static string Hash(string seed) => BankReconciliationService.FileHash(System.Text.Encoding.UTF8.GetBytes(seed));

    private async Task<StatementImportResult> Import(string seed, params StatementLineInput[] lines) => Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash(seed), lines));
    private Task<Guid> StatementLine(int lineNo, Guid? import = null) => Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table} WHERE {Bl.LineNo} = {lineNo}" + (import is null ? "" : $" AND {Bl.ImportId} = '{import}'") + $" ORDER BY {Bl.Id} LIMIT 1");

    /// <summary>A posted entry Dr Cash (the bank account's bound ledger account) / Cr Sales and the id of the bank-side line.</summary>
    private async Task<Guid> PostedBankLine(decimal amount, string date = "2026-03-10", bool debit = true)
    {
        var e = await Posted(Entry(date, debit ? Dr(Cash.Id, amount) : Cr(Cash.Id, amount), debit ? Cr(Sales.Id, amount) : Dr(Sales.Id, amount)));
        return await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
    }

    /// <summary>The two recorded steps: the independent review by <see cref="Reviewer"/>, then the close by <see cref="Actor"/>.</summary>
    private async Task<ReconciliationSessionView> ReviewThenClose(Guid sessionId)
    {
        var cur = (await Bank.GetSessionAsync(Company.Id, sessionId))!;
        var reviewed = Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, sessionId, cur.Revision));
        return Ok(await Bank.CloseSessionAsync(Actor, Company.Id, sessionId, reviewed.Revision));
    }

    private async Task<ReconciliationSessionView> Open() => Ok(await Bank.OpenSessionAsync(Actor, Company.Id, account));

    [PostgresFact]
    public async Task An_import_stores_every_line_the_same_file_is_refused_and_an_overlap_without_evidence_is_held_for_review_never_discarded()
    {
        await Prep();
        var first = await Import("file-1", Line(100m, reference: "R1"), Line(-25.5m, reference: "FEE"), Line(40m, "2026-03-11"));
        Assert.Equal((3, 3, 3, 0, 0), (first.Supplied, first.Created, first.Accepted, first.Duplicates, first.InReview));
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("file-1"), [Line(1m)]), ConfigStatus.Conflict, "statement_file_already_imported");
        var overlap = await Import("file-2", Line(100m, reference: "R1"), Line(40m, "2026-03-11"), Line(7m, "2026-03-12"));
        Assert.Equal((3, 3, 1, 0, 2), (overlap.Supplied, overlap.Created, overlap.Accepted, overlap.Duplicates, overlap.InReview));      // nothing discarded; two lines wait for a human
        Assert.Equal(new short[] { 3, 3, 1 }, overlap.Outcomes.Select(o => o.Disposition).ToArray());
        Assert.All(overlap.Outcomes.Where(o => o.Disposition == 3), o => { Assert.Equal((short)8, o.Basis); Assert.NotNull(o.RelatedLineId); });
        Assert.Equal(6L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
        Assert.Equal(2L, await Events(BankReconciliationAuditEvents.StatementImported));                         // the refused re-import wrote no event and no import row
        Assert.Equal(2L, await Events(BankReconciliationAuditEvents.LineHeldForReview));                         // durable audit evidence for every held line
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
    }

    [PostgresFact]
    public async Task Identical_lines_inside_one_file_are_both_accepted_and_the_same_lines_in_a_later_file_are_held_not_discarded()
    {
        await Prep();
        var r = await Import("twin", Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"));
        Assert.Equal((3, 3, 0, 0), (r.Created, r.Accepted, r.Duplicates, r.InReview));
        var again = await Import("twin-2", Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"));
        Assert.Equal((2, 0, 0, 2), (again.Created, again.Accepted, again.Duplicates, again.InReview));
        Assert.Equal(5L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
        Assert.Equal(2, (await Bank.LinesInReviewAsync(Company.Id, account)).Count);
    }

    [PostgresFact]
    public async Task The_bank_transaction_identifier_decides_first_same_id_and_values_is_a_duplicate_same_id_other_values_is_reviewed_different_ids_are_distinct()
    {
        await Prep();
        await Import("i1", Line(50m, reference: "SAME", ext: "TX-1"), Line(50m, reference: "SAME", ext: "TX-2"));              // identical visible values, two different bank ids: two transactions
        var r = await Import("i2", Line(50m, reference: "SAME", ext: "TX-1"), Line(60m, reference: "SAME", ext: "TX-2"), Line(50m, reference: "SAME", ext: "TX-3"), Line(50m, reference: "SAME"));
        Assert.Equal((short)2, r.Outcomes[0].Disposition); Assert.Equal((short)4, r.Outcomes[0].Basis);                          // TX-1 again with the same values: recognised duplicate (kept)
        Assert.Equal((short)3, r.Outcomes[1].Disposition); Assert.Equal((short)7, r.Outcomes[1].Basis);                          // TX-2 reused with another amount: a human decides
        Assert.Equal((short)1, r.Outcomes[2].Disposition); Assert.Equal((short)2, r.Outcomes[2].Basis);                          // a new bank id: distinct even though the visible values match
        Assert.Equal((short)3, r.Outcomes[3].Disposition); Assert.Equal((short)8, r.Outcomes[3].Basis);                          // no id on this line: the visible values match earlier lines without evidence
        Assert.Equal(6L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.LineRecognisedDuplicate));
        Assert.Equal(2L, await Events(BankReconciliationAuditEvents.LineHeldForReview));
        // PostgreSQL derives the verdict: a forged "accepted" row with an existing bank id and values is overwritten, the backstop index never sees two accepted lines of one id
        var imp = r.ImportId;
        await Sql($"INSERT INTO {Bl.Table} ({Bl.Id}, {Bl.ImportId}, {Bl.BankAccountId}, {Bl.LineNo}, {Bl.ValueDate}, {Bl.Amount}, {Bl.Currency}, {Bl.Reference}, {Bl.ExternalId}, {Bl.RawRecord}, {Bl.Disposition}, {Bl.Basis}) VALUES ('{Guid.NewGuid()}', '{imp}', '{account}', 9, DATE '2026-03-10', 50, 'JOD', 'SAME', 'TX-3', 'raw', 1, 1)");
        Assert.Equal("2", await Sql<string>($"SELECT {Bl.Disposition}::text FROM {Bl.Table} WHERE {Bl.LineNo} = 9"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bl.Table} WHERE {Bl.ExternalId} = 'TX-3' AND {Bl.Disposition} = 1"));
    }

    [PostgresFact]
    public async Task Running_balance_is_decisive_only_with_a_comparable_position_equal_balance_is_a_duplicate_and_contradictions_or_missing_evidence_are_reviewed()
    {
        await Prep();
        Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("b1"), [Line(10m, reference: "COFFEE") with { Sequence = 1, RunningBalance = 100m }, Line(10m, reference: "COFFEE") with { Sequence = 2, RunningBalance = 110m }, Line(30m, "2026-03-12", "CON") with { Sequence = 4, RunningBalance = 140m }], "S1"));
        var r = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("b2"), [
            Line(10m, reference: "COFFEE") with { RunningBalance = 100m },                    // same balance after the line, no position to contradict it: the same transaction again
            Line(10m, reference: "COFFEE") with { Sequence = 5, RunningBalance = 130m },      // another balance AND another position: another transaction, accepted
            Line(30m, "2026-03-12", "CON") with { Sequence = 4, RunningBalance = 999m },      // same statement position, different balance: contradictory, a human decides
            Line(10m, reference: "COFFEE"),                                                   // no evidence at all
            Line(10m, reference: "COFFEE") with { RunningBalance = 130m }], "S1"));           // another balance but NO comparable position: not decisive (review), never "distinct"
        Assert.Equal(new short[] { 2, 1, 3, 3, 3 }, r.Outcomes.Select(o => o.Disposition).ToArray());
        Assert.Equal(new short[] { 6, 3, 9, 8, 8 }, r.Outcomes.Select(o => o.Basis).ToArray());
        Assert.Equal(8L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
    }

    [PostgresFact]
    public async Task An_equal_balance_at_another_position_of_the_same_statement_is_contradicting_evidence_and_goes_to_review_never_to_duplicate()
    {
        await Prep();
        Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("m1"), [Line(10m, reference: "COFFEE") with { Sequence = 3, RunningBalance = 100m }], "ST-1"));
        var r = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("m2"), [Line(10m, reference: "COFFEE") with { Sequence = 7, RunningBalance = 100m }], "ST-1"));
        Assert.Equal(((short)3, (short)9), (r.Outcomes[0].Disposition, r.Outcomes[0].Basis));
        var other = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("m3"), [Line(10m, reference: "COFFEE") with { Sequence = 7, RunningBalance = 100m }], "ST-2"));
        Assert.Equal(((short)2, (short)6), (other.Outcomes[0].Disposition, other.Outcomes[0].Basis));        // another statement number: an equal balance is a duplicate again (overlapping statements)
    }

    [PostgresFact]
    public async Task Descriptions_are_compared_trimmed_case_folded_and_whitespace_normalised()
    {
        await Prep();
        await Import("n1", Line(10m, reference: "Coffee  Shop"));
        var r = await Import("n2", Line(10m, reference: " COFFEE shop "), Line(10m, reference: "COFFEE SHOP 2"));
        Assert.Equal(new short[] { 3, 1 }, r.Outcomes.Select(o => o.Disposition).ToArray());
    }

    [PostgresFact]
    public async Task Classification_is_refused_from_a_stale_snapshot_under_repeatable_read_and_serializable()
    {
        await Prep();
        await Import("i0", Line(77m, reference: "SNAP"));
        var imp = Guid.NewGuid();
        var insImport = $"INSERT INTO {Bi.Table} ({Bi.Id}, {Bi.BankAccountId}, {Bi.FileSha256}, {Bi.SourceFormat}, {Bi.ParserVersion}, {Bi.LineCount}, {Bi.ImportedBy}, {Bi.ImportedAtUtc}) VALUES ('{imp}', '{account}', '{Hash("snap")}', 1, 'test-1', 1, '{Actor}', now())";
        var insLine = $"INSERT INTO {Bl.Table} ({Bl.Id}, {Bl.ImportId}, {Bl.BankAccountId}, {Bl.LineNo}, {Bl.ValueDate}, {Bl.Amount}, {Bl.Currency}, {Bl.Reference}, {Bl.RawRecord}, {Bl.Disposition}, {Bl.Basis}) VALUES ('{Guid.NewGuid()}', '{imp}', '{account}', 1, DATE '2026-03-10', 77, 'JOD', 'SNAP', 'raw', 1, 1)";
        foreach (var level in new[] { System.Data.IsolationLevel.RepeatableRead, System.Data.IsolationLevel.Serializable })
            Assert.Contains("READ COMMITTED", await FailMessage(level, insImport, insLine));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));                                   // nothing was written
        Assert.Null(await FailMessage(System.Data.IsolationLevel.ReadCommitted, insImport, insLine));
        Assert.Equal("3", await Sql<string>($"SELECT {Bl.Disposition}::text FROM {Bl.Table} WHERE {Bl.ImportId} = '{imp}'"));   // the control: held for review
    }

    [PostgresFact]
    public async Task Concurrent_imports_of_the_same_line_of_one_account_are_serialised_one_is_accepted_and_the_others_are_held()
    {
        await Prep();
        // six concurrent imports of the SAME line of one account (different files): the per-account lock serialises them, so exactly one is accepted and every other sees it and is held
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Bank.ImportAsync(Actor, Company.Id, account, Hash("race" + i), [Line(5m, "2026-03-15", "RACE")])));
        Assert.All(results, r => Assert.True(r.IsOk));
        Assert.Equal((1, 5), (results.Count(r => r.Value!.Outcomes[0].Disposition == 1), results.Count(r => r.Value!.Outcomes[0].Disposition == 3)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bl.Table} WHERE {Bl.Reference} = 'RACE' AND {Bl.Disposition} = 1"));
    }

    [PostgresFact]
    public async Task Position_evidence_needs_the_same_statement_number_and_sequence()
    {
        await Prep();
        Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("p1"), [Line(20m, "2026-03-11", "POS") with { Sequence = 3 }, Line(21m, "2026-03-11", "POS") with { Sequence = 4, RunningBalance = 50m }], "ST-7"));
        var same = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("p2"), [Line(20m, "2026-03-11", "POS") with { Sequence = 3 }, Line(21m, "2026-03-11", "POS") with { Sequence = 4, RunningBalance = 51m }], "ST-7"));
        Assert.Equal((short)2, same.Outcomes[0].Disposition); Assert.Equal((short)5, same.Outcomes[0].Basis);      // same statement number and sequence, no balance to contradict
        Assert.Equal((short)3, same.Outcomes[1].Disposition); Assert.Equal((short)9, same.Outcomes[1].Basis);      // same position but the balances differ: contradictory evidence goes to a human
        var other = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("p3"), [Line(20m, "2026-03-11", "POS") with { Sequence = 3 }], "ST-8"));
        Assert.Equal((short)3, other.Outcomes[0].Disposition); Assert.Equal((short)8, other.Outcomes[0].Basis);    // another statement number: the position proves nothing
        var balances = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("p4"), [Line(21m, "2026-03-11", "POS") with { Sequence = 9, RunningBalance = 77m }], "ST-9"));
        Assert.Equal(((short)1, (short)3), (balances.Outcomes[0].Disposition, balances.Outcomes[0].Basis));        // both earlier candidates (balances 50 and 51) differ from 77: decisive evidence of another transaction
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("p5"), [Line(1m) with { Sequence = 0 }]), ConfigStatus.Invalid, "statement_line_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("p6"), [Line(1m)], new string('x', 51)), ConfigStatus.Invalid, "statement_invalid");
    }

    [PostgresFact]
    public async Task Contradicting_evidence_from_one_earlier_line_is_never_overridden_by_a_duplicate_verdict_from_another()
    {
        await Prep();
        Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("a"), [Line(10m, reference: "COFFEE") with { Sequence = 3, RunningBalance = 50m }], "ST-1"));
        var c = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("c"), [Line(10m, reference: "COFFEE") with { Sequence = 1, RunningBalance = 100m }], "ST-2"));
        Assert.Equal(((short)1, (short)3), (c.Outcomes[0].Disposition, c.Outcomes[0].Basis));
        // same position as A with another balance (contradiction) AND the balance of C at another statement (duplicate evidence): a human decides
        var n = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("n"), [Line(10m, reference: "COFFEE") with { Sequence = 3, RunningBalance = 100m }], "ST-1"));
        Assert.Equal(((short)3, (short)9), (n.Outcomes[0].Disposition, n.Outcomes[0].Basis));
    }

    [PostgresFact]
    public async Task Recognised_duplicates_are_never_candidates_of_later_lines()
    {
        await Prep();
        Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("ca"), [Line(10m, reference: "COFFEE", ext: "TX-A")]));
        var b = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("cb"), [Line(10m, reference: "COFFEE", ext: "TX-A") with { Sequence = 9, RunningBalance = 999m }], "ST-5"));
        Assert.Equal(((short)2, (short)4), (b.Outcomes[0].Disposition, b.Outcomes[0].Basis));                       // a duplicate by bank id, kept
        // C matches the duplicate line B by position and balance, but B is not a candidate: against the accepted line A there is no decisive evidence
        var c = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("cc"), [Line(10m, reference: "COFFEE") with { Sequence = 9, RunningBalance = 999m }], "ST-5"));
        var a = await Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table} WHERE {Bl.Disposition} = 1 AND {Bl.ExternalId} = 'TX-A'");
        Assert.Equal(((short)3, (short)8, (Guid?)a), (c.Outcomes[0].Disposition, c.Outcomes[0].Basis, c.Outcomes[0].RelatedLineId));
    }

    [PostgresFact]
    public async Task The_related_line_of_a_reused_bank_id_is_the_accepted_line_even_when_a_held_line_has_the_same_import_time()
    {
        await Prep();
        var ids = Enumerable.Range(0, 8).Select(i => "X" + i).ToArray();
        await Import("o1", ids.Select(x => Line(50m, reference: "R" + x, ext: x)).ToArray());
        var held = await Import("o2", ids.Select(x => Line(60m, reference: "R" + x, ext: x)).ToArray());            // the same ids with another amount: held, related to the accepted line
        Assert.All(held.Outcomes, o => Assert.Equal(((short)3, (short)7), (o.Disposition, o.Basis)));
        var third = await Import("o3", ids.Select(x => Line(70m, reference: "R" + x, ext: x)).ToArray());           // a third amount: the related line must again be the ACCEPTED one (eight chances against a random tie-break)
        for (var i = 0; i < ids.Length; i++)
        {
            var accepted = await Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table} WHERE {Bl.ExternalId} = '{ids[i]}' AND {Bl.Disposition} = 1");
            Assert.Equal(accepted, third.Outcomes[i].RelatedLineId);
            Assert.Equal(accepted, held.Outcomes[i].RelatedLineId);
        }
    }

    [PostgresFact]
    public async Task The_original_record_text_is_mandatory_in_the_service_and_in_PostgreSQL()
    {
        await Prep();
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("noraw"), [Line(3m) with { RawRecord = null }]), ConfigStatus.Invalid, "statement_line_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("noraw2"), [Line(3m) with { RawRecord = "" }]), ConfigStatus.Invalid, "statement_line_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("noraw3"), [Line(3m) with { RawRecord = new string('x', 4001) }]), ConfigStatus.Invalid, "statement_line_invalid");
        var imp = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("rawok"), [Line(3m) with { RawRecord = new string('x', 4000) }])).ImportId;
        Assert.NotNull(await Fails($"INSERT INTO {Bl.Table} ({Bl.Id}, {Bl.ImportId}, {Bl.BankAccountId}, {Bl.LineNo}, {Bl.ValueDate}, {Bl.Amount}, {Bl.Currency}, {Bl.Disposition}, {Bl.Basis}) VALUES ('{Guid.NewGuid()}', '{imp}', '{account}', 9, DATE '2026-03-10', 4, 'JOD', 1, 1)"));   // NOT NULL
        Assert.NotNull(await Fails($"INSERT INTO {Bl.Table} ({Bl.Id}, {Bl.ImportId}, {Bl.BankAccountId}, {Bl.LineNo}, {Bl.ValueDate}, {Bl.Amount}, {Bl.Currency}, {Bl.RawRecord}, {Bl.Disposition}, {Bl.Basis}) VALUES ('{Guid.NewGuid()}', '{imp}', '{account}', 9, DATE '2026-03-10', 4, 'JOD', '', 1, 1)"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
    }

    [PostgresFact]
    public async Task A_held_line_cannot_be_matched_until_a_reviewer_accepts_it_a_rejected_or_duplicate_line_never_can_and_every_decision_is_final_and_audited()
    {
        await Prep();
        await Import("h1", Line(100m, reference: "X"), Line(70m, "2026-03-11", "Y", "TX-9"), Line(5m, "2026-03-12", "Z"));
        var r = await Import("h2", Line(100m, reference: "X"), Line(70m, "2026-03-11", "Y", "TX-9"), Line(5m, "2026-03-12", "Z"), Line(5m, "2026-03-12", "Z"));
        var held = r.Outcomes[0]; var dup = r.Outcomes[1];
        Assert.Equal(((short)3, (short)2), (held.Disposition, dup.Disposition));
        var session = await Open();
        var j = await PostedBankLine(100m); var j2 = await PostedBankLine(100m); var j70 = await PostedBankLine(70m, "2026-03-11");
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, held.LineId, j, 100m), ConfigStatus.Conflict, "statement_line_in_review");
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, dup.LineId, j70, 70m), ConfigStatus.Conflict, "statement_line_duplicate");
        Assert.DoesNotContain(await Bank.UnmatchedStatementLinesAsync(Company.Id, account), l => l.Id == held.LineId || l.Id == dup.LineId);
        Assert.Equal(3, (await Bank.LinesInReviewAsync(Company.Id, account)).Count);
        Fails(await Bank.DecideLineAsync(Reviewer, Company.Id, held.LineId, true, "  "), ConfigStatus.Invalid, "review_invalid");
        Fails(await Bank.DecideLineAsync(Actor, Company.Id, held.LineId, true, "my own import"), ConfigStatus.Conflict, "reviewer_must_differ");   // the importer cannot decide its own held line (D-572)
        Fails(await Bank.DecideLineAsync(Reviewer, Company.Id, Guid.NewGuid(), true, "n"), ConfigStatus.NotFound, "statement_line_not_found");
        Fails(await Bank.DecideLineAsync(Reviewer, Company.Id, dup.LineId, true, "n"), ConfigStatus.Conflict, "line_not_in_review");        // only a held line has a decision
        Ok(await Bank.DecideLineAsync(Reviewer, Company.Id, held.LineId, true, "second coffee, confirmed with the bank"));
        Fails(await Bank.DecideLineAsync(Reviewer, Company.Id, held.LineId, false, "changed my mind"), ConfigStatus.Conflict, "line_already_decided");   // final
        Assert.Contains(await Bank.UnmatchedStatementLinesAsync(Company.Id, account), l => l.Id == held.LineId);
        Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, held.LineId, j, 100m));
        var rejected = r.Outcomes[2];
        Ok(await Bank.DecideLineAsync(Reviewer, Company.Id, rejected.LineId, false, "a duplicate of the earlier line"));
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, rejected.LineId, j2, 5m), ConfigStatus.Conflict, "statement_line_in_review");
        Assert.DoesNotContain(await Bank.UnmatchedStatementLinesAsync(Company.Id, account), l => l.Id == rejected.LineId);
        Assert.Equal(1, (await Bank.LinesInReviewAsync(Company.Id, account)).Count);
        Assert.Equal(2L, await Events(BankReconciliationAuditEvents.LineReviewDecided));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Rv.Table}"));
        Assert.Equal("P0001", await Fails($"UPDATE {Rv.Table} SET {Rv.Decision} = 2"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Rv.Table}"));
        Assert.NotNull(await Fails($"TRUNCATE {Rv.Table}"));
    }

    [PostgresFact]
    public async Task Only_one_session_can_be_open_per_bank_account_even_concurrently_and_a_new_one_opens_after_the_close()
    {
        await Prep();
        var first = await Open();
        Fails(await Bank.OpenSessionAsync(Actor, Company.Id, account), ConfigStatus.Conflict, "session_already_open");
        var other = await BankAccount("BK2", AnyAcc.Id);
        Ok(await Bank.OpenSessionAsync(Actor, Company.Id, other));                                                                   // another bank account has its own open session
        await ReviewThenClose(first.Id);
        var second = await Open();
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bs.Table} WHERE {Bs.BankAccountId} = '{account}' AND {Bs.Status} = 1"));
        var third = await BankAccount("BK3", BaseOnly.Id);
        var race = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Bank.OpenSessionAsync(Actor, Company.Id, third)));
        Assert.Equal(1, race.Count(x => x.IsOk));
        Assert.All(race.Where(x => !x.IsOk), x => Assert.Equal("session_already_open", x.Code));
        Assert.NotNull(await Fails($"INSERT INTO {Bs.Table} ({Bs.Id}, {Bs.BankAccountId}, {Bs.Status}, {Bs.OpenedBy}, {Bs.OpenedAtUtc}, {Bs.Revision}) VALUES ('{Guid.NewGuid()}', '{account}', 1, '{Actor}', now(), 1)"));
    }

    private async Task<(Guid session, Guid match, Guid entry)> MatchedAndReverseLater(bool closeBeforeReversal)
    {
        await Import("rv" + closeBeforeReversal, Line(100m));
        var s = await StatementLine(1);
        var e = await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        var j = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
        var session = await Open();
        var m = Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, s, j, 100m));
        if (closeBeforeReversal) await ReviewThenClose(session.Id);
        var rev = Ok(await Journal.ReverseAsync(Maker, Company.Id, e.Header.Id, e.Header.Revision, new ReversalInput(new DateOnly(2026, 3, 12), "reverse")));
        var sub = Ok(await Journal.SubmitAsync(Maker, Company.Id, rev.Header.Id, rev.Header.Revision));
        Ok(await Journal.PostAsync(Checker3, Company.Id, rev.Header.Id, sub.Header.Revision, false));
        Assert.Equal(5, await Sql<int>($"SELECT {Je.Status}::int FROM {Je.Table} WHERE {Je.Id} = '{e.Header.Id}'"));
        return (session.Id, m.Id, e.Header.Id);
    }

    [PostgresFact]
    public async Task A_reversal_after_the_close_is_flagged_durably_and_the_closed_reconciliation_is_never_changed()
    {
        await Prep();
        var (session, match, _) = await MatchedAndReverseLater(closeBeforeReversal: true);
        var snapshot = await Sql<string>($"SELECT (SELECT string_agg(s::text, '|') FROM {Bs.Table} s) || '#' || (SELECT string_agg(m::text, '|') FROM {Bm.Table} m)");
        Assert.Empty(await Bank.ListFlagsAsync(Company.Id));
        Assert.Equal(1, Ok(await Bank.RecordReversalFlagsAsync(Actor, Company.Id)));
        Assert.Equal(0, Ok(await Bank.RecordReversalFlagsAsync(Actor, Company.Id)));                                           // idempotent
        Assert.Equal(snapshot, await Sql<string>($"SELECT (SELECT string_agg(s::text, '|') FROM {Bs.Table} s) || '#' || (SELECT string_agg(m::text, '|') FROM {Bm.Table} m)"));   // session and match byte-for-byte unchanged
        var flag = (await Bank.ListFlagsAsync(Company.Id, account, onlyOpen: true)).Single();
        Assert.Equal((match, session, true), (flag.MatchId, flag.SessionId, flag.IsOpen));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.ReversalFlagged));
        Fails(await Bank.VoidMatchAsync(Actor, Company.Id, match), ConfigStatus.Conflict, "session_closed");                  // never auto-voided, never silently edited
        Fails(await Bank.AcknowledgeReversalAsync(Actor, Company.Id, flag.Id, " "), ConfigStatus.Invalid, "flag_invalid");
        Fails(await Bank.AcknowledgeReversalAsync(Actor, Company.Id, flag.Id, "closer acknowledges"), ConfigStatus.Conflict, "acknowledger_must_differ");   // not the user who closed the session (D-572)
        var ack = Ok(await Bank.AcknowledgeReversalAsync(Reviewer, Company.Id, flag.Id, "customer payment returned; handled in the next session"));
        Assert.False(ack.IsOpen); Assert.Equal(Reviewer, ack.ReviewedBy);
        Fails(await Bank.AcknowledgeReversalAsync(Actor, Company.Id, flag.Id, "again"), ConfigStatus.PreconditionFailed, "flag_not_open");
        Assert.Equal(snapshot, await Sql<string>($"SELECT (SELECT string_agg(s::text, '|') FROM {Bs.Table} s) || '#' || (SELECT string_agg(m::text, '|') FROM {Bm.Table} m)"));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.ReversalAcknowledged));
        Assert.Equal("P0001", await Fails($"UPDATE {Fl.Table} SET {Fl.Status} = 1"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Fl.Table}"));
        Assert.NotNull(await Fails($"TRUNCATE {Fl.Table}"));
    }

    [PostgresFact]
    public async Task An_open_session_with_an_active_match_on_a_reversed_ledger_line_cannot_be_closed_until_the_match_is_voided_or_the_reversal_acknowledged()
    {
        await Prep();
        var (session, match, _) = await MatchedAndReverseLater(closeBeforeReversal: false);
        var open = (await Bank.GetSessionAsync(Company.Id, session))!;
        var closeSql = $"UPDATE {Bs.Table} SET {Bs.Status} = 2, {Bs.ClosedBy} = '{Actor}', {Bs.ClosedAtUtc} = now(), {Bs.Revision} = {open.Revision + 1} WHERE {Bs.Id} = '{session}'";
        var reviewSql = $"UPDATE {Bs.Table} SET {Bs.ReviewedBy} = '{Reviewer}', {Bs.ReviewedAtUtc} = now(), {Bs.Revision} = {open.Revision + 1} WHERE {Bs.Id} = '{session}'";
        Assert.Contains("no reversal flag yet", await FailMessage(System.Data.IsolationLevel.ReadCommitted, reviewSql));                              // a direct review of an UNFLAGGED reversed match is refused by PostgreSQL                              // a direct close of an UNFLAGGED reversed match is refused by PostgreSQL
        Fails(await Bank.ReviewSessionAsync(Reviewer, Company.Id, session, open.Revision), ConfigStatus.Conflict, "reversal_flag_open");                // the review runs the scan first: flagged (report only), then refused until acknowledged
        Assert.Equal(1, (await Bank.ListFlagsAsync(Company.Id, account, onlyOpen: true)).Count);
        Assert.Null((await Bank.GetMatchAsync(Company.Id, match))!.VoidedAtUtc);                                                                      // never auto-voided
        var flag = (await Bank.ListFlagsAsync(Company.Id)).Single();
        Ok(await Bank.AcknowledgeReversalAsync(Reviewer, Company.Id, flag.Id, "reviewed"));
        Assert.False((await ReviewThenClose(session)).IsOpen);
        // the alternative: voiding the match of a second open session frees it and needs no flag
        await Import("rv2", Line(5m, "2026-03-20"));
        var s2 = await Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table} WHERE {Bl.Amount} = 5");
        var e2 = await Posted(Entry("2026-03-20", Dr(Cash.Id, 5m), Cr(Sales.Id, 5m)));
        var j2 = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e2.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
        var ses2 = await Open();
        var m2 = Ok(await Bank.MatchAsync(Actor, Company.Id, ses2.Id, s2, j2, 5m));
        var rev = Ok(await Journal.ReverseAsync(Maker, Company.Id, e2.Header.Id, e2.Header.Revision, new ReversalInput(new DateOnly(2026, 3, 21), "r")));
        Ok(await Journal.PostAsync(Checker3, Company.Id, rev.Header.Id, Ok(await Journal.SubmitAsync(Maker, Company.Id, rev.Header.Id, rev.Header.Revision)).Header.Revision, false));
        Fails(await Bank.ReviewSessionAsync(Reviewer, Company.Id, ses2.Id, ses2.Revision), ConfigStatus.Conflict, "reversal_flag_open");
        Ok(await Bank.VoidMatchAsync(Actor, Company.Id, m2.Id));
        Assert.Equal(0, Ok(await Bank.RecordReversalFlagsAsync(Actor, Company.Id)));                                           // a voided match needs no flag
        Assert.False((await ReviewThenClose(ses2.Id)).IsOpen);
        // a flag for a match whose ledger line is NOT reversed is refused by PostgreSQL
        var ses3 = await Open(); await Import("rv3", Line(9m, "2026-03-22"));
        var s3 = await Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table} WHERE {Bl.Amount} = 9");
        var j3 = await PostedBankLine(9m, "2026-03-22");
        var m3 = Ok(await Bank.MatchAsync(Actor, Company.Id, ses3.Id, s3, j3, 9m));
        var flagIns = $"INSERT INTO {Fl.Table} ({Fl.Id}, {Fl.MatchId}, {Fl.BankAccountId}, {Fl.Status}, {Fl.RecordedBy}, {Fl.RecordedAtUtc}) VALUES ('{Guid.NewGuid()}', '{m3.Id}', '{account}', 1, '{Actor}', now())";
        Assert.Contains("reversal flag records", await FailMessage(System.Data.IsolationLevel.ReadCommitted, flagIns));
        _ = match;
    }

    [PostgresFact]
    public async Task An_unacknowledged_reversal_flag_does_not_block_opening_the_next_session_but_blocks_closing_it()
    {
        await Prep();
        var (_, match, _) = await MatchedAndReverseLater(closeBeforeReversal: true);
        Assert.Equal(1, Ok(await Bank.RecordReversalFlagsAsync(Actor, Company.Id)));
        var next = await Open();                                                                                                    // opening is never blocked
        Fails(await Bank.ReviewSessionAsync(Reviewer, Company.Id, next.Id, next.Revision), ConfigStatus.Conflict, "reversal_flag_open");  // finishing the next session is
        var flag = (await Bank.ListFlagsAsync(Company.Id)).Single();
        Ok(await Bank.AcknowledgeReversalAsync(Reviewer, Company.Id, flag.Id, "handled"));
        Assert.False((await ReviewThenClose(next.Id)).IsOpen);
        Assert.NotNull(match);
    }

    [PostgresFact]
    public async Task A_reversal_flag_is_refused_from_a_stale_snapshot()
    {
        await Prep();
        var (_, match, _) = await MatchedAndReverseLater(closeBeforeReversal: false);
        var ins = $"INSERT INTO {Fl.Table} ({Fl.Id}, {Fl.MatchId}, {Fl.BankAccountId}, {Fl.Status}, {Fl.RecordedBy}, {Fl.RecordedAtUtc}) VALUES ('{Guid.NewGuid()}', '{match}', '{account}', 1, '{Actor}', now())";
        foreach (var level in new[] { System.Data.IsolationLevel.RepeatableRead, System.Data.IsolationLevel.Serializable })
            Assert.Contains("READ COMMITTED", await FailMessage(level, ins));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Fl.Table}"));
        Assert.Null(await FailMessage(System.Data.IsolationLevel.ReadCommitted, ins));
    }

    private async Task<(ReconciliationSessionView session, Guid match)> SessionWithOneMatch(string seed)
    {
        await Import(seed, Line(40m));
        var s = await Open();
        var line = await StatementLine(1); var j = await PostedBankLine(40m);
        var m = Ok(await Bank.MatchAsync(Actor, Company.Id, s.Id, line, j, 40m));
        return (s, m.Id);
    }

    [PostgresFact]
    public async Task The_reviewer_of_a_session_is_recorded_once_in_their_own_step_and_is_not_the_opener_or_a_matcher()
    {
        await Prep();
        var (s, _) = await SessionWithOneMatch("rv1");
        Fails(await Bank.ReviewSessionAsync(Actor, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "reviewer_not_independent");                // the opener and matcher cannot review
        var reviewed = Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, s.Id, s.Revision));
        Assert.Equal((Reviewer, true), (reviewed.ReviewedBy, reviewed.IsOpen));
        Fails(await Bank.ReviewSessionAsync(Guid.NewGuid(), Company.Id, s.Id, reviewed.Revision), ConfigStatus.Conflict, "session_already_reviewed");   // once
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.SessionReviewed));
    }

    [PostgresFact]
    public async Task A_session_cannot_be_closed_without_an_existing_review_and_a_reviewer_named_in_the_close_itself_is_refused()
    {
        await Prep();
        var (s, _) = await SessionWithOneMatch("rv2");
        Fails(await Bank.CloseSessionAsync(Actor, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "session_not_reviewed");
        var raw = $"UPDATE {Bs.Table} SET {Bs.Status} = 2, {Bs.ClosedBy} = '{Actor}', {Bs.ClosedAtUtc} = now(), {Bs.Revision} = 2 WHERE {Bs.Id} = '{s.Id}'";
        Assert.Contains("only after its independent review", await FailMessage(System.Data.IsolationLevel.ReadCommitted, raw));                        // PostgreSQL, not only the service
        var ghostClose = $"UPDATE {Bs.Table} SET {Bs.Status} = 2, {Bs.ClosedBy} = '{Actor}', {Bs.ClosedAtUtc} = now(), {Bs.ReviewedBy} = '{Guid.NewGuid()}', {Bs.ReviewedAtUtc} = now(), {Bs.Revision} = 2 WHERE {Bs.Id} = '{s.Id}'";
        Assert.Contains("only after its independent review", await FailMessage(System.Data.IsolationLevel.ReadCommitted, ghostClose));              // a reviewer id named by the closer in the close itself never acted (probe P3)
        Assert.True((await Bank.GetSessionAsync(Company.Id, s.Id))!.IsOpen);
    }

    [PostgresFact]
    public async Task A_user_who_matched_in_the_session_without_opening_it_cannot_review_it()
    {
        await Prep();
        await Import("rv6", Line(40m));
        var s = await Open();                                                                      // opened by Actor
        var line = await StatementLine(1); var j = await PostedBankLine(40m);
        var matcher = Guid.NewGuid();
        Ok(await Bank.MatchAsync(matcher, Company.Id, s.Id, line, j, 40m));                        // matched by ANOTHER user (so the opener check alone cannot catch the reviewer)
        Fails(await Bank.ReviewSessionAsync(matcher, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "reviewer_not_independent");
        Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, s.Id, s.Revision));
    }

    [PostgresFact]
    public async Task A_user_who_voided_a_match_in_the_session_cannot_review_it()
    {
        await Prep();
        await Import("rv7", Line(40m));
        var s = await Open();
        var line = await StatementLine(1); var j = await PostedBankLine(40m);
        var m = Ok(await Bank.MatchAsync(Actor, Company.Id, s.Id, line, j, 40m));
        Ok(await Bank.VoidMatchAsync(Reviewer, Company.Id, m.Id));                                 // voided by the would-be reviewer
        Fails(await Bank.ReviewSessionAsync(Reviewer, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "reviewer_not_independent");
        Ok(await Bank.ReviewSessionAsync(Guid.NewGuid(), Company.Id, s.Id, s.Revision));
    }

    [PostgresFact]
    public async Task A_close_cannot_replace_or_alter_the_recorded_reviewer_or_the_review_time()
    {
        await Prep();
        var (s, _) = await SessionWithOneMatch("rv8");
        var reviewed = Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, s.Id, s.Revision));
        var other = Guid.NewGuid();
        var replace = $"UPDATE {Bs.Table} SET {Bs.Status} = 2, {Bs.ClosedBy} = '{Actor}', {Bs.ClosedAtUtc} = now(), {Bs.ReviewedBy} = '{other}', {Bs.Revision} = {reviewed.Revision + 1} WHERE {Bs.Id} = '{s.Id}'";
        Assert.Contains("review of a session never changes", await FailMessage(System.Data.IsolationLevel.ReadCommitted, replace));            // another reviewer id named in the close (probe Q4)
        var retime = $"UPDATE {Bs.Table} SET {Bs.Status} = 2, {Bs.ClosedBy} = '{Actor}', {Bs.ClosedAtUtc} = now(), {Bs.ReviewedAtUtc} = now() + interval '1 day', {Bs.Revision} = {reviewed.Revision + 1} WHERE {Bs.Id} = '{s.Id}'";
        Assert.Contains("review of a session never changes", await FailMessage(System.Data.IsolationLevel.ReadCommitted, retime));
        Assert.True((await Bank.GetSessionAsync(Company.Id, s.Id))!.IsOpen);
        Assert.Equal(Reviewer, (await Bank.GetSessionAsync(Company.Id, s.Id))!.ReviewedBy);
    }

    [PostgresFact]
    public async Task A_reviewed_session_accepts_no_further_match()
    {
        await Prep();
        var (s, _) = await SessionWithOneMatch("rv3");
        Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, s.Id, s.Revision));
        var j2 = await PostedBankLine(10m); var line2 = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("rv3b"), [Line(10m, "2026-03-12")])).Outcomes[0].LineId;
        Fails(await Bank.MatchAsync(Actor, Company.Id, s.Id, line2, j2, 10m), ConfigStatus.Conflict, "session_reviewed");
    }

    [PostgresFact]
    public async Task A_reviewed_session_accepts_no_void_of_its_matches()
    {
        await Prep();
        var (s, m) = await SessionWithOneMatch("rv4");
        Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, s.Id, s.Revision));
        Fails(await Bank.VoidMatchAsync(Actor, Company.Id, m), ConfigStatus.Conflict, "session_reviewed");
    }

    [PostgresFact]
    public async Task The_reviewer_cannot_close_the_session_another_user_can_and_a_closed_reconciliation_is_immutable()
    {
        await Prep();
        var (s, _) = await SessionWithOneMatch("rv5");
        var reviewed = Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, s.Id, s.Revision));
        Fails(await Bank.CloseSessionAsync(Reviewer, Company.Id, s.Id, reviewed.Revision), ConfigStatus.Conflict, "closer_must_differ");
        var closed = Ok(await Bank.CloseSessionAsync(Actor, Company.Id, s.Id, reviewed.Revision));
        Assert.Equal((Actor, Reviewer), (closed.ClosedBy, closed.ReviewedBy));
        Assert.Equal("P0001", await Fails($"UPDATE {Bs.Table} SET {Bs.ReviewedBy} = '{Actor}' WHERE {Bs.Id} = '{s.Id}'"));                           // immutable afterwards
    }

    [PostgresFact]
    public async Task The_acknowledger_of_a_flag_of_an_open_session_cannot_become_its_closer()
    {
        await Prep();
        var (session, _, _) = await MatchedAndReverseLater(closeBeforeReversal: false);
        Assert.Equal(1, Ok(await Bank.RecordReversalFlagsAsync(Actor, Company.Id)));
        var flag = (await Bank.ListFlagsAsync(Company.Id)).Single();
        Ok(await Bank.AcknowledgeReversalAsync(Actor, Company.Id, flag.Id, "ack by the later closer"));                                              // an open session has no closer yet, the acknowledgement is accepted
        var cur = (await Bank.GetSessionAsync(Company.Id, session))!;
        var reviewed = Ok(await Bank.ReviewSessionAsync(Reviewer, Company.Id, session, cur.Revision));
        Fails(await Bank.CloseSessionAsync(Actor, Company.Id, session, reviewed.Revision), ConfigStatus.Conflict, "closer_acknowledged_flag");       // D-572 (2): the closer cannot be the acknowledger
        Assert.False(Ok(await Bank.CloseSessionAsync(Guid.NewGuid(), Company.Id, session, reviewed.Revision)).IsOpen);
    }

    [PostgresFact]
    public async Task The_source_format_parser_version_and_original_record_of_an_import_are_kept_as_evidence_and_unsupported_sources_are_refused()
    {
        await Prep();
        var parsed = CanonicalCsvParser.Parse("date,amount,currency,reference,bank_txn_id\n2026-03-10,100.50,JOD,\"INV, 1\",TX-77\n");
        Assert.True(parsed.IsOk);
        var r = Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash("csv"), parsed.Lines, null, SourceFormats.Csv, CanonicalCsvParser.Version));
        Assert.Equal("1|canonical-csv-1|2026-03-10,100.50,JOD,\"INV, 1\",TX-77", await Sql<string>($"SELECT i.{Bi.SourceFormat}::text || '|' || i.{Bi.ParserVersion} || '|' || l.{Bl.RawRecord} FROM {Bi.Table} i JOIN {Bl.Table} l ON l.{Bl.ImportId} = i.{Bi.Id} WHERE i.{Bi.Id} = '{r.ImportId}'"));
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("fmt"), [Line(1m)], null, 9), ConfigStatus.Invalid, "statement_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("fmt2"), [Line(1m)], null, SourceFormats.Csv, " "), ConfigStatus.Invalid, "statement_invalid");
        Assert.NotNull(await Fails($"UPDATE {Bi.Table} SET {Bi.ParserVersion} = 'x'"));
    }

    [PostgresFact]
    public async Task Invalid_statements_foreign_currency_cash_boxes_and_direct_writes_are_refused()
    {
        await Prep();
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, "nothex", [Line(1m)]), ConfigStatus.Invalid, "statement_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), []), ConfigStatus.Invalid, "statement_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), [Line(0m)]), ConfigStatus.Invalid, "statement_line_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), [Line(1.00001m)]), ConfigStatus.Invalid, "statement_line_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), [Line(5m, cur: "USD")]), ConfigStatus.Conflict, "statement_currency_mismatch");                     // not the currency of the account
        var cashbox = await BankAccount("CB1", BaseOnly.Id, kind: 1);
        Fails(await Bank.ImportAsync(Actor, Company.Id, cashbox, Hash("y"), [Line(5m)]), ConfigStatus.Conflict, "not_a_bank_account");
        await Import("ok", Line(5m));
        Assert.Equal("P0001", await Fails($"UPDATE {Bl.Table} SET {Bl.Amount} = 6"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Bi.Table}"));
        Assert.NotNull(await Fails($"TRUNCATE {Bl.Table}"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
    }

    [PostgresFact]
    public async Task A_full_match_uses_both_lines_up_a_second_match_is_refused_and_a_void_frees_the_amounts()
    {
        await Prep();
        await Import("a", Line(100m));
        var s = await StatementLine(1); var j = await PostedBankLine(100m);
        var session = await Open();
        var m = Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, s, j, 100m));
        Assert.Equal(100m, m.MatchedAmount);
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, s, j, 0.0001m), ConfigStatus.Conflict, "statement_line_over_matched");
        var j2 = await PostedBankLine(100m);
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, s, j2, 1m), ConfigStatus.Conflict, "statement_line_over_matched");        // the statement line is used up
        Assert.Empty(await Bank.UnmatchedStatementLinesAsync(Company.Id, account));
        var voided = Ok(await Bank.VoidMatchAsync(Actor, Company.Id, m.Id));
        Assert.NotNull(voided.VoidedAtUtc);
        Fails(await Bank.VoidMatchAsync(Actor, Company.Id, m.Id), ConfigStatus.Conflict, "match_already_voided");
        Assert.Single(await Bank.UnmatchedStatementLinesAsync(Company.Id, account));
        Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, s, j2, 100m));                                                              // the freed statement amount matches another ledger line
        Assert.Equal((2L, 1L, 1L, 1L), (await Events(BankReconciliationAuditEvents.MatchCreated), await Events(BankReconciliationAuditEvents.MatchVoided), await Events(BankReconciliationAuditEvents.SessionOpened), await Events(BankReconciliationAuditEvents.StatementImported)));
    }

    [PostgresFact]
    public async Task Partial_and_one_to_many_matches_are_exact_each_line_is_used_only_up_to_its_remaining_amount()
    {
        await Prep();
        await Import("p", Line(100m, reference: "BIG"), Line(60m, "2026-03-11"));
        var big = await StatementLine(1); var sixty = await StatementLine(2);
        var j60 = await PostedBankLine(60m); var j40 = await PostedBankLine(40m); var j200 = await PostedBankLine(200m);
        var session = await Open();
        Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, big, j60, 60m));                                                           // one-to-many: 60 + 40 = 100
        Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, big, j40, 40m));
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, sixty, j60, 1m), ConfigStatus.Conflict, "ledger_line_over_matched");    // j60 is used up
        Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, sixty, j200, 25m));                                                        // partial: the ledger line keeps 175, the statement line 35
        Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, sixty, j200, 35m));
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, sixty, j200, 1m), ConfigStatus.Conflict, "statement_line_over_matched");
        var ledgerLeft = await Bank.UnmatchedLedgerLinesAsync(Company.Id, account);
        Assert.Equal([140m], ledgerLeft.Select(l => l.RemainingAmount).ToArray());                                                         // 200 - 25 - 35, visible, never written off
    }

    [PostgresFact]
    public async Task A_match_must_be_a_posted_line_of_the_bound_account_in_the_same_currency_and_direction_and_in_an_open_session_of_the_account()
    {
        await Prep();
        await Import("v", Line(100m), Line(-50m, "2026-03-11"));
        var inflow = await StatementLine(1); var outflow = await StatementLine(2);
        var session = await Open();
        var debitLine = await PostedBankLine(100m);
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, outflow, debitLine, 50m), ConfigStatus.Conflict, "direction_mismatch");   // money out against a debit line
        var draft = await Draft(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        var draftLine = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{draft.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, inflow, draftLine, 100m), ConfigStatus.Conflict, "ledger_line_not_posted");
        var salesLine = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} j JOIN {Je.Table} e ON e.{Je.Id} = j.{Jl.Entry} WHERE j.{Jl.Account} = '{Sales.Id}' AND e.{Je.Status} = 4 LIMIT 1");
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, inflow, salesLine, 100m), ConfigStatus.Conflict, "ledger_line_not_on_bank_account");
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, inflow, Guid.NewGuid(), 1m), ConfigStatus.Conflict, "ledger_line_not_found");   // unknown line: fail closed
        var other = await BankAccount("BK2", AnyAcc.Id);
        var otherSession = Ok(await Bank.OpenSessionAsync(Actor, Company.Id, other));
        Fails(await Bank.MatchAsync(Actor, Company.Id, otherSession.Id, inflow, debitLine, 100m), ConfigStatus.Conflict, "statement_line_not_of_account");   // a line of another bank account
        Fails(await Bank.MatchAsync(Actor, Company.Id, Guid.NewGuid(), inflow, debitLine, 100m), ConfigStatus.NotFound, "session_not_found");
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, inflow, debitLine, -1m), ConfigStatus.Invalid, "match_invalid");
        var m = Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, inflow, debitLine, 100m));
        var closed = await ReviewThenClose(session.Id);
        Assert.False(closed.IsOpen);
        Fails(await Bank.CloseSessionAsync(Actor, Company.Id, session.Id, closed.Revision), ConfigStatus.PreconditionFailed, "session_not_open_or_revision_mismatch");
        var j2 = await PostedBankLine(10m);
        Fails(await Bank.MatchAsync(Actor, Company.Id, session.Id, inflow, j2, 1m), ConfigStatus.Conflict, "session_not_open");
        Fails(await Bank.VoidMatchAsync(Actor, Company.Id, m.Id), ConfigStatus.Conflict, "session_closed");                                  // a closed session is frozen
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bm.Table}"));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.MatchCreated));                                                          // every refusal wrote nothing
    }

    [PostgresFact]
    public async Task Eight_concurrent_matches_never_exceed_the_ledger_line_or_the_statement_line()
    {
        await Prep();
        await Import("c", Line(100m), Line(100m, "2026-03-11"), Line(100m, "2026-03-12"));
        var lines = new[] { await StatementLine(1), await StatementLine(2), await StatementLine(3) };
        var j = await PostedBankLine(100m);                                                                                                  // ONE ledger line of 100 matched by 8 x 20 against three statement lines
        var session = await Open();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Bank.MatchAsync(Actor, Company.Id, session.Id, lines[i % 3], j, 20m)));
        Assert.Equal(5, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal("ledger_line_over_matched", r.Code));
        Assert.Equal(100m, await Sql<decimal>($"SELECT coalesce(sum({Bm.MatchedAmount}), 0) FROM {Bm.Table} WHERE {Bm.JournalLineId} = '{j}' AND {Bm.VoidedAtUtc} IS NULL"));
        var j2 = await PostedBankLine(100m);
        var over = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Bank.MatchAsync(Actor, Company.Id, session.Id, lines[0], j2, 40m)));
        Assert.True(await Sql<decimal>($"SELECT coalesce(sum({Bm.MatchedAmount}), 0) FROM {Bm.Table} WHERE {Bm.StatementLineId} = '{lines[0]}' AND {Bm.VoidedAtUtc} IS NULL") <= 100m);
        _ = over;
    }

    [PostgresFact]
    public async Task The_pure_matcher_feeds_the_service_and_the_matches_it_suggests_are_accepted_by_PostgreSQL()
    {
        await Prep();
        await Import("m", Line(100m, reference: "INV-1"), Line(30m, "2026-03-11"));
        await PostedBankLine(100m); await PostedBankLine(30m, "2026-03-11");
        var statement = await Bank.UnmatchedStatementLinesAsync(Company.Id, account);
        var ledger = await Bank.UnmatchedLedgerLinesAsync(Company.Id, account);
        var suggestions = StatementMatcher.Suggest(statement, ledger, new MatchParameters(3, 3, false));
        Assert.Equal(2, suggestions.Count);
        var session = await Open();
        foreach (var s in suggestions) foreach (var l in s.LedgerLineIds) Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, s.StatementLineId, l, ledger.Single(x => x.Id == l).RemainingAmount));
        Assert.Empty(await Bank.UnmatchedStatementLinesAsync(Company.Id, account));
        Assert.Empty(await Bank.UnmatchedLedgerLinesAsync(Company.Id, account));
    }

    [PostgresFact]
    public async Task PostgreSQL_refuses_direct_writes_that_bypass_the_service_serializable_matches_amount_edits_deletes_and_second_voids()
    {
        await Prep();
        await Import("d", Line(100m));
        var s = await StatementLine(1); var j = await PostedBankLine(100m);
        var session = await Open();
        var ins = $"INSERT INTO {Bm.Table} ({Bm.Id}, {Bm.SessionId}, {Bm.BankAccountId}, {Bm.StatementLineId}, {Bm.JournalLineId}, {Bm.MatchedAmount}, {Bm.MatchedBy}, {Bm.MatchedAtUtc}) VALUES ('{Guid.NewGuid()}', '{session.Id}', '{account}', '{s}', '{j}', 10, '{Actor}', now())";
        Assert.Contains("READ COMMITTED", await FailMessage(System.Data.IsolationLevel.Serializable, ins));
        Assert.Null(await Fails(ins));
        Assert.Equal("P0001", await Fails($"UPDATE {Bm.Table} SET {Bm.MatchedAmount} = 99"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Bm.Table}"));
        Assert.NotNull(await Fails($"TRUNCATE {Bm.Table}"));
        Assert.Equal("P0001", await Fails($"UPDATE {Bs.Table} SET {Bs.Status} = 1, {Bs.Revision} = 2 WHERE {Bs.Id} = '{session.Id}'"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Bs.Table}"));
    }

    [PostgresRoleFact]
    public async Task The_real_runtime_role_can_import_open_match_and_void_but_not_delete_truncate_or_edit_an_amount()
    {
        await Prep();
        await Import("r", Line(100m));
        var s = await StatementLine(1); var j = await PostedBankLine(100m);
        var session = await Open();
        var m = Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, s, j, 10m));
        await using var rt = await AsRuntime();
        foreach (var t in new[] { Bi.Table, Bl.Table, Rv.Table, Bs.Table, Bm.Table, Fl.Table })
        { Assert.Contains("permission denied", await TryRt(rt, $"DELETE FROM {t}")); Assert.Contains("permission denied", await TryRt(rt, $"TRUNCATE {t}")); }
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Bm.Table} SET {Bm.MatchedAmount} = 99 WHERE {Bm.Id} = '{m.Id}'"));
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Bl.Table} SET {Bl.Amount} = 5"));
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Bl.Table} SET {Bl.Disposition} = 1"));
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Rv.Table} SET {Rv.Decision} = 1"));
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Fl.Table} SET {Fl.RecordedBy} = '{Actor}'"));
        Assert.Null(await TryRt(rt, $"UPDATE {Bm.Table} SET {Bm.VoidedBy} = '{Actor}', {Bm.VoidedAtUtc} = now() WHERE {Bm.Id} = '{m.Id}'"));
    }

    [PostgresFact]
    public async Task A_second_company_does_not_see_the_statement_lines_of_the_first()
    {
        await Prep();
        await Import("iso", Line(100m));
        var b = await ReadyCompany();
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}", b));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
        Assert.Empty(await Bank.UnmatchedStatementLinesAsync(Company.Id, Guid.NewGuid()));
    }

    [PostgresFact]
    public async Task Lines_whose_fields_would_collide_under_a_plain_separator_are_all_stored_and_the_extreme_amounts_are_valid()
    {
        await Prep();
        var r = await Import("collide", Line(10m, reference: "a|", ext: "b"), Line(10m, reference: "a", ext: "|b"));
        Assert.Equal((2, 2, 2), (r.Created, r.Accepted, r.Outcomes.Count));
        var big = await Import("big", Line(9999999999999999.9999m, "2026-03-12"), Line(-9999999999999999.9999m, "2026-03-13"));   // the largest numeric(20,4) amounts are valid
        Assert.Equal(2, big.Created);
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("huge"), [Line(10000000000000000m)]), ConfigStatus.Invalid, "statement_line_invalid");
    }

    [PostgresFact]
    public async Task A_match_cannot_be_voided_or_a_session_closed_from_a_stale_snapshot_under_repeatable_read_or_serializable()
    {
        await Prep();
        await Import("rr", Line(100m));
        var s = await StatementLine(1); var j = await PostedBankLine(100m);
        var session = await Open();
        var m = Ok(await Bank.MatchAsync(Actor, Company.Id, session.Id, s, j, 10m));
        var voidSql = $"UPDATE {Bm.Table} SET {Bm.VoidedBy} = '{Actor}', {Bm.VoidedAtUtc} = now() WHERE {Bm.Id} = '{m.Id}'";
        var closeSql = $"UPDATE {Bs.Table} SET {Bs.Status} = 2, {Bs.ClosedBy} = '{Actor}', {Bs.ClosedAtUtc} = now(), {Bs.ReviewedBy} = '{Reviewer}', {Bs.ReviewedAtUtc} = now(), {Bs.Revision} = 2 WHERE {Bs.Id} = '{session.Id}'";
        foreach (var level in new[] { System.Data.IsolationLevel.RepeatableRead, System.Data.IsolationLevel.Serializable })
        {
            Assert.Contains("READ COMMITTED", await FailMessage(level, voidSql));
            Assert.Contains("READ COMMITTED", await FailMessage(level, closeSql));
        }
        Assert.Null((await Bank.GetMatchAsync(Company.Id, m.Id))!.VoidedAtUtc);
        Assert.True((await Bank.GetSessionAsync(Company.Id, session.Id))!.IsOpen);
    }
}

public class CanonicalCsvParserTests
{
    [Fact]
    public void A_valid_file_is_parsed_with_optional_fields_kept_only_when_given_and_never_invented()
    {
        var r = CanonicalCsvParser.Parse("\uFEFFDate,Amount,Currency,Reference,Sequence,Running_Balance\r\n2026-03-10,-25.5,JOD,Fee,3,\r\n2026-03-11,100,JOD,,,1200.0000\r\n\r\n");
        Assert.True(r.IsOk);
        Assert.Equal(2, r.Lines.Count);
        Assert.Equal((new DateOnly(2026, 3, 10), -25.5m, "Fee", 3, (decimal?)null), (r.Lines[0].ValueDate, r.Lines[0].Amount, r.Lines[0].Reference, r.Lines[0].Sequence, r.Lines[0].RunningBalance));
        Assert.Equal((null, null, 1200m), (r.Lines[1].ExternalId, r.Lines[1].Sequence, r.Lines[1].RunningBalance));    // no id and no sequence are made up
        Assert.Equal("2026-03-11,100,JOD,,,1200.0000", r.Lines[1].RawRecord);
    }

    [Theory]
    [InlineData("", "empty_file")]
    [InlineData("date,amount,currency\n", "empty_file")]
    [InlineData("date,amount\n2026-03-10,5\n", "missing_column_currency")]
    [InlineData("date,amount,currency,foo\n2026-03-10,5,JOD,x\n", "unknown_column")]
    [InlineData("date,amount,amount,currency\n2026-03-10,5,5,JOD\n", "duplicate_column")]
    [InlineData("date,amount,currency\n10/03/2026,5,JOD\n", "date_invalid")]
    [InlineData("date,amount,currency\n2026-03-10,\"1,000.50\",JOD\n", "amount_invalid")]
    [InlineData("date,amount,currency\n2026-03-10,5,50,JOD\n", "field_count")]
    [InlineData("date,amount,currency\n2026-03-10,1.5e2,JOD\n", "amount_invalid")]
    [InlineData("date,amount,currency\n2026-03-10,0,JOD\n", "amount_invalid")]
    [InlineData("date,amount,currency\n2026-03-10,5.00001,JOD\n", "amount_invalid")]
    [InlineData("date,amount,currency\n2026-03-10,5,jod\n", "currency_invalid")]
    [InlineData("date,amount,currency,sequence\n2026-03-10,5,JOD,0\n", "sequence_invalid")]
    [InlineData("date,amount,currency,reference\n2026-03-10,5,JOD,\"open\n", "unterminated_quote")]
    [InlineData("date,amount,currency,reference\n2026-03-10,5,JOD,\"ab\"cd\n", "malformed_quote")]
    [InlineData("date,amount,currency,reference\n2026-03-10,5,JOD,ab\"cd\n", "malformed_quote")]
    [InlineData("date,amount,currency,reference\n2026-03-10,5,JOD, \"ab\"\n", "malformed_quote")]
    [InlineData("date,amount,currency,statement_no\n2026-03-10,5,JOD,S1\n2026-03-11,6,JOD,S2\n", "statement_no_inconsistent")]
    [InlineData("date,amount,currency,statement_no\n2026-03-10,5,JOD,S1\n2026-03-11,6,JOD,\n", "statement_no_inconsistent")]
    [InlineData("date,amount,currency,statement_no\n2026-03-10,5,JOD,\n2026-03-11,6,JOD,S1\n", "statement_no_inconsistent")]
    public void Unsupported_or_ambiguous_input_is_refused_as_a_whole(string text, string code)
    {
        var r = CanonicalCsvParser.Parse(text);
        Assert.False(r.IsOk);
        Assert.Empty(r.Lines);
        Assert.Contains(r.Errors, e => e.Code == code);
    }

    [Fact]
    public void One_bad_record_refuses_the_whole_file_no_partial_import()
    {
        var r = CanonicalCsvParser.Parse("date,amount,currency\n2026-03-10,5,JOD\n2026-03-11,x,JOD\n");
        Assert.False(r.IsOk);
        Assert.Equal([new CsvParseError(3, "amount_invalid")], r.Errors);
    }

    [Fact]
    public void An_over_long_original_record_refuses_the_file_instead_of_dropping_the_evidence()
    {
        var r = CanonicalCsvParser.Parse("date,amount,currency,reference\n2026-03-10,5,JOD,\"" + new string(' ', 4100) + "x\"\n");
        Assert.False(r.IsOk);
        Assert.Contains(r.Errors, e => e.Code == "record_too_long");
        var ok = CanonicalCsvParser.Parse("date,amount,currency,reference\n2026-03-10,5,JOD,\"a\"\"b\"\n");                  // a correctly escaped quote is fine
        Assert.True(ok.IsOk); Assert.Equal("a\"b", ok.Lines[0].Reference);
    }

    [Fact]
    public void The_statement_number_comes_only_from_the_source_file_and_stays_null_otherwise()
    {
        Assert.Null(CanonicalCsvParser.Parse("date,amount,currency\n2026-03-10,5,JOD\n").StatementNo);
        Assert.Equal("ST-9", CanonicalCsvParser.Parse("date,amount,currency,statement_no\n2026-03-10,5,JOD,ST-9\n2026-03-11,6,JOD,ST-9\n").StatementNo);
    }

    [Fact]
    public void The_strict_byte_entry_point_refuses_invalid_utf8_and_hashes_exactly_the_parsed_bytes()
    {
        var good = System.Text.Encoding.UTF8.GetBytes("date,amount,currency,reference\n2026-03-10,5,JOD,\u0627\u0644\n");
        var r = CanonicalCsvParser.ParseBytes(good);
        Assert.True(r.IsOk);
        Assert.Equal(BankReconciliationService.FileHash(good), r.FileSha256);
        var bad = good.Concat(new byte[] { 0xC3, 0x28 }).ToArray();
        var refused = CanonicalCsvParser.ParseBytes(bad);
        Assert.False(refused.IsOk); Assert.Contains(refused.Errors, e => e.Code == "encoding_invalid"); Assert.Null(refused.FileSha256);
    }
}

public class PrintTemplateTests : B6TestBase
{
    private PrintTemplateService Svc2 = null!;
    private const string Body = """{"page":{"size":"A4"},"blocks":[{"type":"text","value":"INV"}]}""";

    private async Task Prep() { await PrepareB6(); Svc2 = new PrintTemplateService(Resolver, Atx, Clock); }
    private static PrintTemplateInput In(string code = "INV-A4", string type = "sales_invoice", PaperSize p = PaperSize.A4) => new(code, type, p, "فاتورة", "Invoice");

    [PostgresFact]
    public async Task Nothing_is_seeded_a_template_is_created_inactive_ones_cannot_be_versioned_and_codes_are_unique()
    {
        await Prep();
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Pt.Table}"));                                                       // no preset template, no preset code
        var t = Ok(await Svc2.CreateAsync(Actor, Company.Id, In()));
        Assert.Equal((true, 1L, 0), (t.IsActive, t.Revision, t.LatestVersion));
        Fails(await Svc2.CreateAsync(Actor, Company.Id, In()), ConfigStatus.Conflict, "print_template_code_in_use");
        Fails(await Svc2.CreateAsync(Actor, Company.Id, In("lower")), ConfigStatus.Invalid, "print_template_invalid");
        Fails(await Svc2.CreateAsync(Actor, Company.Id, In(type: "Bad Type")), ConfigStatus.Invalid, "print_template_invalid");
        Fails(await Svc2.CreateAsync(Actor, Company.Id, new PrintTemplateInput("X1", "sales_invoice", (PaperSize)9, null, "n")), ConfigStatus.Invalid, "print_template_invalid");
        var off = Ok(await Svc2.DeactivateAsync(Actor, Company.Id, t.Id, t.Revision));
        Assert.False(off.IsActive);
        Fails(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, Body), ConfigStatus.Conflict, "print_template_inactive");
        Fails(await Svc2.DeactivateAsync(Actor, Company.Id, t.Id, off.Revision), ConfigStatus.PreconditionFailed, "revision_mismatch_or_unchanged");
        Ok(await Svc2.ReactivateAsync(Actor, Company.Id, t.Id, off.Revision));
        Assert.Equal(1L, await Events(PrintTemplateAuditEvents.TemplateCreated));
    }

    [PostgresFact]
    public async Task Versions_are_immutable_contiguous_and_hashed_by_the_database_and_invalid_bodies_are_refused()
    {
        await Prep();
        var t = Ok(await Svc2.CreateAsync(Actor, Company.Id, In()));
        var v1 = Ok(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, Body));
        var v2 = Ok(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, """{"page":{"size":"A4"},"blocks":[]}"""));
        Assert.Equal((1, 2), (v1.Version, v2.Version));
        Assert.Equal(PrintTemplateService.BodyHash(Body), v1.BodySha256);
        Fails(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, "[1,2]"), ConfigStatus.Invalid, "print_template_body_invalid");
        Fails(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, "not json"), ConfigStatus.Invalid, "print_template_body_invalid");
        Fails(await Svc2.AddVersionAsync(Actor, Company.Id, Guid.NewGuid(), Body), ConfigStatus.NotFound, "print_template_not_found");
        string Ins(int v, string hash) => $"INSERT INTO {Pv.Table} ({Pv.TemplateId}, {Pv.Version}, {Pv.Body}, {Pv.BodySha256}, {Pv.CreatedBy}, {Pv.CreatedAtUtc}) VALUES ('{t.Id}', {v}, '{{}}', '{hash}', '{Actor}', now())";
        Assert.Equal("P0001", await Fails(Ins(5, PrintTemplateService.BodyHash("{}"))));                                               // a gap with a CORRECT hash: only the numbering check can refuse it
        Assert.Equal("P0001", await Fails(Ins(2, PrintTemplateService.BodyHash("{}"))));                                               // a duplicate number with a correct hash
        Assert.Equal("P0001", await Fails(Ins(3, new string('a', 64))));                                                               // a forged hash
        Assert.Equal("P0001", await Fails($"UPDATE {Pv.Table} SET {Pv.Body} = '{{}}'"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Pv.Table}"));
        Assert.NotNull(await Fails($"TRUNCATE {Pv.Table}"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Pt.Table}"));
        Assert.Equal("P0001", await Fails($"UPDATE {Pt.Table} SET {Pt.Code} = 'OTHER', {Pt.Revision} = 9 WHERE {Pt.Id} = '{t.Id}'"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));
    }

    [PostgresFact]
    public async Task Eight_concurrent_new_versions_are_numbered_contiguously_without_a_gap_or_duplicate()
    {
        await Prep();
        var t = Ok(await Svc2.CreateAsync(Actor, Company.Id, In()));
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Svc2.AddVersionAsync(Actor, Company.Id, t.Id, $$"""{"n":{{i}}}""")));
        Assert.All(results, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal("1,2,3,4,5,6,7,8", await Sql<string>($"SELECT string_agg({Pv.Version}::text, ',' ORDER BY {Pv.Version}) FROM {Pv.Table}"));
        Assert.Equal(8L, await Events(PrintTemplateAuditEvents.VersionAdded));
    }

    [PostgresFact]
    public async Task A_document_is_sealed_once_and_a_reprint_reproduces_the_original_version_even_after_newer_versions()
    {
        await Prep();
        var t = Ok(await Svc2.CreateAsync(Actor, Company.Id, In()));
        Ok(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, Body));
        var doc = Guid.NewGuid();
        var seal = Ok(await Svc2.SealDocumentAsync(Actor, Company.Id, "sales_invoice", doc, t.Id, null));                         // the latest version at the time
        Assert.Equal((1, PrintTemplateService.BodyHash(Body)), (seal.Version, seal.BodySha256));
        Ok(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, """{"page":{"size":"A4"},"changed":true}"""));
        Fails(await Svc2.SealDocumentAsync(Actor, Company.Id, "sales_invoice", doc, t.Id, 2), ConfigStatus.Conflict, "document_already_sealed");
        var reprint = (await Svc2.SealedVersionAsync(Company.Id, "sales_invoice", doc))!;
        Assert.Equal((1, Body), (reprint.Version, reprint.Body));                                                                     // the original template, not the latest
        Fails(await Svc2.SealDocumentAsync(Actor, Company.Id, "purchase_order", Guid.NewGuid(), t.Id, null), ConfigStatus.Conflict, "print_template_document_type_mismatch");
        Fails(await Svc2.SealDocumentAsync(Actor, Company.Id, "sales_invoice", Guid.NewGuid(), t.Id, 9), ConfigStatus.NotFound, "print_template_version_not_found");
        var forged = $"INSERT INTO {Ps.Table} ({Ps.DocumentType}, {Ps.DocumentId}, {Ps.TemplateId}, {Ps.Version}, {Ps.BodySha256}, {Ps.SealedBy}, {Ps.SealedAtUtc}) VALUES ('sales_invoice', '{Guid.NewGuid()}', '{t.Id}', 1, '{{0}}', '{Actor}', now())";
        Assert.Equal("P0001", await Fails(string.Format(forged, new string('b', 64))));                                              // a seal whose hash differs from the version
        Assert.Null(await Fails(string.Format(forged, PrintTemplateService.BodyHash(Body))));                                        // the right hash is accepted (the check is the only difference)
        var off = Ok(await Svc2.DeactivateAsync(Actor, Company.Id, t.Id, t.Revision));
        Fails(await Svc2.SealDocumentAsync(Actor, Company.Id, "sales_invoice", Guid.NewGuid(), t.Id, null), ConfigStatus.Conflict, "print_template_inactive");
        Assert.Equal("P0001", await Fails($"UPDATE {Ps.Table} SET {Ps.Version} = 2"));
        Assert.Equal("P0001", await Fails($"DELETE FROM {Ps.Table}"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        Assert.Equal(1L, await Events(PrintTemplateAuditEvents.DocumentSealed));
        _ = off;
    }

    [PostgresRoleFact]
    public async Task The_real_runtime_role_can_create_version_and_seal_but_not_delete_truncate_or_edit_a_version_or_a_template_code()
    {
        await Prep();
        var t = Ok(await Svc2.CreateAsync(Actor, Company.Id, In()));
        Ok(await Svc2.AddVersionAsync(Actor, Company.Id, t.Id, Body));
        await using var rt = await AsRuntime();
        foreach (var table in new[] { Pt.Table, Pv.Table, Ps.Table })
        { Assert.Contains("permission denied", await TryRt(rt, $"DELETE FROM {table}")); Assert.Contains("permission denied", await TryRt(rt, $"TRUNCATE {table}")); }
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Pv.Table} SET {Pv.Body} = '{{}}'"));
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Pt.Table} SET {Pt.Code} = 'X9' WHERE {Pt.Id} = '{t.Id}'"));
        Assert.Null(await TryRt(rt, $"UPDATE {Pt.Table} SET {Pt.NameEn} = 'Renamed', {Pt.Revision} = 2, {Pt.UpdatedAtUtc} = now() WHERE {Pt.Id} = '{t.Id}'"));
    }
}
