using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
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

    private static StatementLineInput Line(decimal amount, string date = "2026-03-10", string? reference = null, string? ext = null, string cur = "JOD") => new(DateOnly.Parse(date), amount, cur, reference, ext);
    private static string Hash(string seed) => BankReconciliationService.FileHash(System.Text.Encoding.UTF8.GetBytes(seed));

    private async Task<StatementImportResult> Import(string seed, params StatementLineInput[] lines) => Ok(await Bank.ImportAsync(Actor, Company.Id, account, Hash(seed), lines));
    private Task<Guid> StatementLine(int lineNo, Guid? import = null) => Sql<Guid>($"SELECT {Bl.Id} FROM {Bl.Table} WHERE {Bl.LineNo} = {lineNo}" + (import is null ? "" : $" AND {Bl.ImportId} = '{import}'") + $" ORDER BY {Bl.Id} LIMIT 1");

    /// <summary>A posted entry Dr Cash (the bank account's bound ledger account) / Cr Sales and the id of the bank-side line.</summary>
    private async Task<Guid> PostedBankLine(decimal amount, string date = "2026-03-10", bool debit = true)
    {
        var e = await Posted(Entry(date, debit ? Dr(Cash.Id, amount) : Cr(Cash.Id, amount), debit ? Cr(Sales.Id, amount) : Dr(Sales.Id, amount)));
        return await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
    }

    private async Task<ReconciliationSessionView> Open() => Ok(await Bank.OpenSessionAsync(Actor, Company.Id, account));

    [PostgresFact]
    public async Task An_import_creates_its_lines_the_same_file_is_refused_and_an_overlapping_statement_creates_no_duplicate()
    {
        await Prep();
        var first = await Import("file-1", Line(100m, reference: "R1"), Line(-25.5m, reference: "FEE"), Line(40m, "2026-03-11"));
        Assert.Equal((3, 3, 0), (first.Supplied, first.Created, first.DuplicatesSkipped));
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("file-1"), [Line(1m)]), ConfigStatus.Conflict, "statement_file_already_imported");
        var overlap = await Import("file-2", Line(100m, reference: "R1"), Line(40m, "2026-03-11"), Line(7m, "2026-03-12"));
        Assert.Equal((3, 1, 2), (overlap.Supplied, overlap.Created, overlap.DuplicatesSkipped));
        Assert.Equal(4L, await Sql<long>($"SELECT count(*) FROM {Bl.Table}"));
        Assert.Equal(2L, await Events(BankReconciliationAuditEvents.StatementImported));                         // the refused re-import wrote no event and no import row
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
    }

    [PostgresFact]
    public async Task Identical_lines_inside_one_file_are_legitimate_and_get_ascending_occurrences_but_a_reimport_adds_none()
    {
        await Prep();
        var r = await Import("twin", Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"));
        Assert.Equal(3, r.Created);
        Assert.Equal("1,2,3", await Sql<string>($"SELECT string_agg({Bl.Occurrence}::text, ',' ORDER BY {Bl.Occurrence}) FROM {Bl.Table}"));
        var again = await Import("twin-2", Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"));
        Assert.Equal((0, 2), (again.Created, again.DuplicatesSkipped));
        var more = await Import("twin-3", Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"), Line(10m, reference: "COFFEE"));
        Assert.Equal((1, 3), (more.Created, more.DuplicatesSkipped));
    }

    [PostgresFact]
    public async Task Invalid_statements_foreign_currency_cash_boxes_and_forged_duplicate_keys_are_refused()
    {
        await Prep();
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, "nothex", [Line(1m)]), ConfigStatus.Invalid, "statement_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), []), ConfigStatus.Invalid, "statement_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), [Line(0m)]), ConfigStatus.Invalid, "statement_line_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), [Line(1.00001m)]), ConfigStatus.Invalid, "statement_line_invalid");
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("x"), [Line(5m, cur: "USD")]), ConfigStatus.Conflict, "statement_currency_mismatch");                     // not the currency of the account
        var cashbox = await BankAccount("CB1", BaseOnly.Id, kind: 1);
        Fails(await Bank.ImportAsync(Actor, Company.Id, cashbox, Hash("y"), [Line(5m)]), ConfigStatus.Conflict, "not_a_bank_account");
        var imp = (await Import("ok", Line(5m))).ImportId;
        Assert.NotNull(await Fails($"INSERT INTO {Bl.Table} ({Bl.Id}, {Bl.ImportId}, {Bl.BankAccountId}, {Bl.LineNo}, {Bl.ValueDate}, {Bl.Amount}, {Bl.Currency}, {Bl.Occurrence}, {Bl.DedupKey}) VALUES ('{Guid.NewGuid()}', '{imp}', '{account}', 9, DATE '2026-03-10', 6, 'JOD', 1, '{new string('a', 64)}')"));   // forged key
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
        var closed = Ok(await Bank.CloseSessionAsync(Actor, Company.Id, session.Id, session.Revision));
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
        foreach (var t in new[] { Bi.Table, Bl.Table, Bs.Table, Bm.Table })
        { Assert.Contains("permission denied", await TryRt(rt, $"DELETE FROM {t}")); Assert.Contains("permission denied", await TryRt(rt, $"TRUNCATE {t}")); }
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Bm.Table} SET {Bm.MatchedAmount} = 99 WHERE {Bm.Id} = '{m.Id}'"));
        Assert.Contains("permission denied", await TryRt(rt, $"UPDATE {Bl.Table} SET {Bl.Amount} = 5"));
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
    public async Task Fields_that_would_collide_under_a_plain_separator_get_different_keys_and_both_lines_are_created()
    {
        await Prep();
        var r = await Import("collide", Line(10m, reference: "a|", ext: "b"), Line(10m, reference: "a", ext: "|b"));
        Assert.Equal((2, 0), (r.Created, r.DuplicatesSkipped));
        Assert.Equal(2L, await Sql<long>($"SELECT count(DISTINCT {Bl.DedupKey}) FROM {Bl.Table}"));
        Assert.NotEqual(BankReconciliationService.DedupKey(Mar10, 10m, "JOD", "a|", "b", 1), BankReconciliationService.DedupKey(Mar10, 10m, "JOD", "a", "|b", 1));
        var big = await Import("big", Line(9999999999999999.9999m, "2026-03-12"), Line(-9999999999999999.9999m, "2026-03-13"));   // the largest numeric(20,4) amounts are valid
        Assert.Equal(2, big.Created);
        Fails(await Bank.ImportAsync(Actor, Company.Id, account, Hash("huge"), [Line(10000000000000000m)]), ConfigStatus.Invalid, "statement_line_invalid");
    }

    [PostgresFact]
    public async Task An_identical_line_in_a_different_file_is_never_dropped_silently_it_is_reported_by_position_for_review()
    {
        await Prep();
        await Import("f1", Line(50m, reference: "ATM"));
        var second = await Import("f2", Line(50m, reference: "ATM"), Line(5m));                                                          // a genuinely second transaction OR an overlap: only a human can tell (owner question B-Q1)
        Assert.Equal((1, 1), (second.Created, second.DuplicatesSkipped));
        Assert.Equal([1], second.SkippedLineNos);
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
        var closeSql = $"UPDATE {Bs.Table} SET {Bs.Status} = 2, {Bs.ClosedBy} = '{Actor}', {Bs.ClosedAtUtc} = now(), {Bs.Revision} = 2 WHERE {Bs.Id} = '{session.Id}'";
        foreach (var level in new[] { System.Data.IsolationLevel.RepeatableRead, System.Data.IsolationLevel.Serializable })
        {
            Assert.Contains("READ COMMITTED", await FailMessage(level, voidSql));
            Assert.Contains("READ COMMITTED", await FailMessage(level, closeSql));
        }
        Assert.Null((await Bank.GetMatchAsync(Company.Id, m.Id))!.VoidedAtUtc);
        Assert.True((await Bank.GetSessionAsync(Company.Id, session.Id))!.IsOpen);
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
