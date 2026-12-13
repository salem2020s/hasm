using Hasm.Infrastructure.SystemDatabase;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Cur = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Currency;
using Guard = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReversalBeforeOriginalGuard;
using Je = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// PKG-FIN-01 rule R3 (owner decision OD-FIN-A option A, D-472, D-476; company migration 0058) against real PostgreSQL, disposable cluster only: a reversal is never dated before its original (same day and later are
/// allowed), refused with the stable code reversal_before_original by the service (before any write) and by a PostgreSQL trigger for every writer; closed periods stay governed by the existing posting gate.
/// </summary>
public class ReversalBeforeOriginalTests : YearEndHardeningBase
{
    private async Task<long> EntryCount() => await Sql<long>($"SELECT count(*) FROM {Je.Table}");

    /// <summary>Runs the statements in ONE transaction that is always rolled back and returns the database message of the first failure (null when all succeeded).</summary>
    private async Task<string?> Probe(params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } return null; }
        catch (PostgresException ex) { return ex.MessageText; }
        finally { await tx.RollbackAsync(); }
    }

    /// <summary>Submits a draft and, when the policy asks for approvals, approves it with an independent approver; returns the entry ready to post.</summary>
    private async Task<JournalEntryView> ReadyToPost(Guid id)
    {
        var d = await Reload(id);
        var s = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Header.Revision));
        return s.Header.Status == JournalStatus.PendingApproval ? Ok(await Approve(s, Checker1)) : s;
    }

    private static string InsertReversal(Guid original, string date) =>
        $"INSERT INTO {Je.Table} ({Je.Id}, {Je.Status}, {Je.Type}, {Je.Source}, {Je.Date}, {Je.Desc}, {Je.Branch}, {Je.BaseCur}, {Je.BaseTotal}, {Je.Rev}, {Je.CreatedBy}, {Je.CreatedAt}, {Je.UpdatedAt}, {Je.Reverses}) " +
        $"SELECT gen_random_uuid(), 1, 2, {Je.Source}, '{date}', {Je.Desc}, {Je.Branch}, {Je.BaseCur}, {Je.BaseTotal}, 1, {Je.CreatedBy}, {Je.CreatedAt}, {Je.UpdatedAt}, {Je.Id} FROM {Je.Table} WHERE {Je.Id} = '{original}'";

    [PostgresFact]
    public async Task R3_a_reversal_dated_before_its_original_is_refused_before_any_write_and_the_same_day_and_later_dates_are_allowed()
    {
        await PrepareClosing();
        var entry = await Posted(Entry("2026-06-15", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var before = await EntryCount();
        foreach (var bad in new[] { new DateOnly(2026, 6, 14), new DateOnly(2026, 1, 1), new DateOnly(2025, 12, 31) })
        {
            var r = await JMg.ReverseAsync(Admin.Id, Company.Id, entry.Header.Id, entry.Header.Revision, new ReversalInput(bad, null));
            Assert.False(r.IsOk, $"accepted {bad}");
            Assert.Equal((ConfigStatus.Conflict, "reversal_before_original"), (r.Status, r.Code));
        }
        Assert.Equal(before, await EntryCount());                                                                    // nothing was written
        Assert.Equal(JournalStatus.Posted, (await Reload(entry.Header.Id)).Header.Status);
        var same = await JMg.ReverseAsync(Admin.Id, Company.Id, entry.Header.Id, entry.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 15), null));
        Assert.True(same.IsOk, $"{same.Status} {same.Code}");                                                       // the same day is allowed
        var entry2 = await Posted(Entry("2026-06-16", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var later = await JMg.ReverseAsync(Admin.Id, Company.Id, entry2.Header.Id, entry2.Header.Revision, new ReversalInput(new DateOnly(2026, 7, 1), null));
        Assert.True(later.IsOk, $"{later.Status} {later.Code}");                                                    // a later day is allowed
    }

    [PostgresFact]
    public async Task R3_PostgreSQL_refuses_an_early_reversal_for_every_writer_insert_and_draft_date_edit_while_the_same_day_is_accepted()
    {
        await PrepareClosing();
        var entry = await Posted(Entry("2026-06-15", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var draft = Ok(await JMg.ReverseAsync(Admin.Id, Company.Id, entry.Header.Id, entry.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 20), null)));
        var spare = await Posted(Entry("2026-06-15", Dr(Cash.Id, 5m), Cr(Sales.Id, 5m)));                              // an original with no reversal yet (one active reversal per original)
        Assert.Contains("reversal_before_original", await Probe(InsertReversal(spare.Header.Id, "2026-06-14")) ?? "");
        Assert.Contains("reversal_before_original", await Probe($"UPDATE {Je.Table} SET {Je.Date} = '2026-06-14' WHERE {Je.Id} = '{draft.Header.Id}'") ?? "");
        Assert.Null(await Probe(InsertReversal(spare.Header.Id, "2026-06-15")));                                     // same day
        Assert.Null(await Probe($"UPDATE {Je.Table} SET {Je.Date} = '2026-06-15' WHERE {Je.Id} = '{draft.Header.Id}'"));
        Assert.Equal(new DateOnly(2026, 6, 20), (await Reload(draft.Header.Id)).Header.EntryDate);                    // every probe was rolled back
        // an ordinary (type 1) entry with a reverses value is not a reversal and is not judged by this guard (only type 2 is)
        Assert.DoesNotContain("reversal_before_original", await Probe($"UPDATE {Je.Table} SET {Je.Date} = '2026-06-01' WHERE {Je.Id} = '{entry.Header.Id}'") ?? "");
    }

    [PostgresFact]
    public async Task Mutation_proof_without_the_guard_trigger_the_early_reversal_is_accepted_and_with_only_it_off_no_other_trigger_gives_its_code()
    {
        await PrepareClosing();
        var entry = await Posted(Entry("2026-06-15", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var draft = Ok(await JMg.ReverseAsync(Admin.Id, Company.Id, entry.Header.Id, entry.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 20), null)));
        var spare = await Posted(Entry("2026-06-15", Dr(Cash.Id, 5m), Cr(Sales.Id, 5m)));
        var off = $"ALTER TABLE {Je.Table} DISABLE TRIGGER {Guard.TrGuard}";
        Assert.Null(await Probe(off, InsertReversal(spare.Header.Id, "2026-06-14")));                                // INSERT accepted without the guard
        Assert.Null(await Probe(off, $"UPDATE {Je.Table} SET {Je.Date} = '2026-06-14' WHERE {Je.Id} = '{draft.Header.Id}'"));   // draft date edit accepted without the guard
        Assert.Contains("reversal_before_original", await Probe(InsertReversal(spare.Header.Id, "2026-06-14")) ?? "");   // the switch was rolled back: in force again
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE tgname = '{Guard.TrGuard}' AND tgenabled = 'O'"));
    }

    /// <summary>L-2 of the PR 595 review: with the 0058 trigger DISABLED (committed, always re-enabled) only the service pre-check can refuse. Deleting the service check would let the early reversal draft persist, failing this test.</summary>
    [PostgresFact]
    public async Task R3_the_service_pre_check_alone_refuses_an_early_reversal_with_the_trigger_disabled_and_writes_nothing()
    {
        await PrepareClosing();
        var entry = await Posted(Entry("2026-06-15", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var before = await EntryCount();
        var linesBefore = await Sql<long>($"SELECT count(*) FROM {CompanySchema.JournalLine.Table}");
        async Task Exec(string sql)
        {
            await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync();
        }
        await Exec($"ALTER TABLE {Je.Table} DISABLE TRIGGER {Guard.TrGuard}");
        try
        {
            Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE tgname = '{Guard.TrGuard}' AND tgenabled = 'D'"));   // the trigger really is off
            var r = await JMg.ReverseAsync(Admin.Id, Company.Id, entry.Header.Id, entry.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 14), null));
            Assert.Equal((ConfigStatus.Conflict, "reversal_before_original"), (r.Status, r.Code));
            Assert.Equal(before, await EntryCount());                                                              // no reversal header
            Assert.Equal(linesBefore, await Sql<long>($"SELECT count(*) FROM {CompanySchema.JournalLine.Table}"));   // no reversal lines
            var reloaded = await Reload(entry.Header.Id);
            Assert.Equal(JournalStatus.Posted, reloaded.Header.Status);
            Assert.Equal(entry.Header.Revision, reloaded.Header.Revision);                                         // original untouched
        }
        finally { await Exec($"ALTER TABLE {Je.Table} ENABLE TRIGGER {Guard.TrGuard}"); }
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE tgname = '{Guard.TrGuard}' AND tgenabled = 'O'"));
    }

    [PostgresFact]
    public async Task R3_closed_periods_stay_respected_a_reversal_dated_in_a_soft_or_final_closed_period_cannot_be_posted()
    {
        await PrepareClosing();
        var entry = await Posted(Entry("2026-03-10", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var year = (await Cal.ListAsync(Company.Id)).Single(y => y.Id == Year.Id);
        var april = year.Periods.Single(x => x.StartDate <= new DateOnly(2026, 4, 20) && new DateOnly(2026, 4, 20) <= x.EndDate);
        var soft = Ok(await Cal.SoftCloseAsync(Admin.Id, Company.Id, april.Id, april.Revision));
        var draft = Ok(await JMg.ReverseAsync(Admin.Id, Company.Id, entry.Header.Id, entry.Header.Revision, new ReversalInput(new DateOnly(2026, 4, 20), null)));
        var sub = await ReadyToPost(draft.Header.Id);
        var refusedSoft = await Journal.PostAsync(Checker3, Company.Id, draft.Header.Id, sub.Header.Revision, false);
        Assert.Equal((ConfigStatus.Conflict, "fiscal_period_soft_closed"), (refusedSoft.Status, refusedSoft.Code));
        Ok(await Cal.FinalCloseAsync(Admin.Id, Company.Id, april.Id, soft.Revision));
        var refusedFinal = await Journal.PostAsync(Checker3, Company.Id, draft.Header.Id, sub.Header.Revision, false);
        Assert.Equal((ConfigStatus.Conflict, "fiscal_period_final_closed"), (refusedFinal.Status, refusedFinal.Code));
        Assert.Equal(sub.Header.Status, (await Reload(draft.Header.Id)).Header.Status);                          // nothing was posted
    }
}

/// <summary>The pre-merge DRILL for migration 0058: a POPULATED 0057 database with an early-dated reversal already POSTED and one still a DRAFT upgrades with every old row unchanged and nothing repaired; the posted history stays, the early draft can be cancelled but not submitted, a rerun is a no-op.</summary>
public class ReversalBeforeOriginalMigrationDrillTests : YearEndHardeningBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 57)];   // lazy (read during base construction); widened after the migration
    /// <summary>The runtime-access check of this build requires the table of migration 0059, which this drill (0057 to 0058) never applies: it exists as an EMPTY placeholder throughout.</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE TABLE {CompanySchema.ItemExpiryCorrection.Table} (placeholder integer)", conn);
        await create.ExecuteNonQueryAsync();
        await using var create2 = new NpgsqlCommand($"CREATE TABLE {CompanySchema.TrackingSettings.Table} (placeholder integer)", conn);
        await create2.ExecuteNonQueryAsync();
        foreach (var table in new[] { CompanySchema.TrackingReassignment.Table, CompanySchema.TrackingReassignmentLine.Table, CompanySchema.StocktakeTrackingCount.Table, CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // Phase 3.8C S4b (migration 0061): placeholders in this pre-0061 drill
        {
            await using var createReassign = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await createReassign.ExecuteNonQueryAsync();
        }
    }
    private static IReadOnlyList<MigrationScript> UpTo58 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 58)];
    private async Task<string?> Probe2(params string[] statements) => await MessageOf(statements);   // committed (the drill needs the legacy rows)
    private async Task<string> Digest() => string.Join("|", await Task.WhenAll(new[] { Je.Table, CompanySchema.JournalLine.Table }.Select(t => Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));

    [PostgresFact]
    public async Task A_populated_0057_database_upgrades_with_every_old_row_unchanged_and_nothing_repaired_the_early_draft_can_still_be_cancelled_and_the_rerun_is_a_noop()
    {
        await PrepareClosing();
        Assert.Equal(57L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var a = await Posted(Entry("2026-06-15", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        var b = await Posted(Entry("2026-06-16", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        // the 0057 database accepts an early date (the service of THIS build refuses it, so the drafts are moved with a plain statement, as an older build or a direct writer could have left them)
        var early1 = Ok(await JMg.ReverseAsync(Admin.Id, Company.Id, a.Header.Id, a.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 20), null)));
        var early2 = Ok(await JMg.ReverseAsync(Admin.Id, Company.Id, b.Header.Id, b.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 20), null)));
        Assert.Null(await Probe2($"UPDATE {Je.Table} SET {Je.Date} = '2026-06-01' WHERE {Je.Id} = '{early1.Header.Id}'", $"UPDATE {Je.Table} SET {Je.Date} = '2026-06-02' WHERE {Je.Id} = '{early2.Header.Id}'"));
        early2 = await Reload(early2.Header.Id);
        var ready = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, early1.Header.Id, (await Reload(early1.Header.Id)).Header.Revision));
        if (ready.Header.Status == JournalStatus.PendingApproval) ready = Ok(await Approve(ready, Checker1));
        var posted = Ok(await Journal.PostAsync(Checker3, Company.Id, early1.Header.Id, ready.Header.Revision, false));   // an early-dated reversal is POSTED history
        Assert.Equal(JournalStatus.Posted, posted.Header.Status);
        var before = await Digest();

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo58).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([58], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 58));                         // the SAME list the resolver holds
        Assert.Equal(before, await Digest());                                                                         // every old row identical, nothing repaired
        Assert.Equal(58L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(JournalStatus.Reversed, (await Reload(a.Header.Id)).Header.Status);                              // posted history stays as it was
        // the early draft is no longer submittable (judged), but it can be cancelled (status 6 is never judged)
        var submit = await Journal.SubmitAsync(Admin.Id, Company.Id, early2.Header.Id, early2.Header.Revision);
        Assert.False(submit.IsOk);
        Assert.Equal("reversal_before_original", submit.Code);
        var cancelled = Ok(await Journal.CancelAsync(Admin.Id, Company.Id, early2.Header.Id, early2.Header.Revision));
        Assert.Equal(JournalStatus.Cancelled, cancelled.Header.Status);
        // new early reversals are refused now, even for a different original
        var c = await Posted(Entry("2026-06-17", Dr(Cash.Id, 10m), Cr(Sales.Id, 10m)));
        Assert.Equal("reversal_before_original", (await JMg.ReverseAsync(Admin.Id, Company.Id, c.Header.Id, c.Header.Revision, new ReversalInput(new DateOnly(2026, 6, 1), null))).Code);
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo58).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
    }
}

/// <summary>R3 as the REAL per-company runtime role (role-capable disposable cluster only): a direct INSERT and a COPY of an early reversal are refused, the same day is accepted, and the role can neither disable nor drop the trigger.</summary>
public class ReversalBeforeOriginalRuntimeRoleTests : CompanyRuntimeTestBase
{
    protected override bool RolesRequired => true;
    private CompanyRuntimeProvisioner Provisioner() => new(Configured(useRoleAdmin: true), Registry);

    private async Task<NpgsqlConnection> AsRuntime(CompanyRecord c)
    {
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(c.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(c.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<(string? State, string? Message)> Commit(NpgsqlConnection conn, params string[] statements)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    private static string Insert(Guid id, short type, string date, Guid? reverses, string branch, string cur) =>
        $"INSERT INTO {Je.Table} ({Je.Id}, {Je.Status}, {Je.Type}, {Je.Source}, {Je.Date}, {Je.Desc}, {Je.Branch}, {Je.BaseCur}, {Je.BaseTotal}, {Je.Rev}, {Je.CreatedBy}, {Je.CreatedAt}, {Je.UpdatedAt}, {Je.Reverses}) " +
        $"VALUES ('{id}', 1, {type}, 1, '{date}', 'raw', {branch}, {cur}, 0, 1, '{Guid.NewGuid()}', now(), now(), {(reverses is null ? "NULL" : $"'{reverses}'")})";

    [PostgresRoleFact]
    public async Task As_the_runtime_role_an_early_reversal_by_direct_insert_or_COPY_is_refused_the_same_day_is_accepted_and_the_trigger_cannot_be_disabled_or_dropped()
    {
        await StartCompanies();
        var c = await ReadyCompany();
        await Provisioner().GrantAsync(c.Id);
        await using var rt = await AsRuntime(c);
        var role = CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        var branch = await InCompany<Guid>(c.PhysicalDatabaseName, $"SELECT {Br.Id} FROM {Br.Table} LIMIT 1");
        var cur = await InCompany<string>(c.PhysicalDatabaseName, $"SELECT {Cur.Code} FROM {Cur.Table} LIMIT 1");
        var b = $"'{branch}'"; var k = $"'{cur}'";
        var original = Guid.NewGuid();
        Assert.Equal((null, null), await Commit(rt, Insert(original, 1, "2026-06-15", null, b, k)));                 // the original (a draft is enough for the guard)

        var early = await Commit(rt, Insert(Guid.NewGuid(), 2, "2026-06-14", original, b, k));
        Assert.Equal("P0001", early.State);
        Assert.Contains("reversal_before_original", early.Message);
        string? copyError = null;
        try
        {
            await using var importer = await rt.BeginBinaryImportAsync($"COPY {Je.Table} ({Je.Id}, {Je.Status}, {Je.Type}, {Je.Source}, {Je.Date}, {Je.Desc}, {Je.Branch}, {Je.BaseCur}, {Je.BaseTotal}, {Je.Rev}, {Je.CreatedBy}, {Je.CreatedAt}, {Je.UpdatedAt}, {Je.Reverses}) FROM STDIN (FORMAT BINARY)");
            await importer.StartRowAsync();
            await importer.WriteAsync(Guid.NewGuid(), NpgsqlTypes.NpgsqlDbType.Uuid); await importer.WriteAsync((short)1, NpgsqlTypes.NpgsqlDbType.Smallint); await importer.WriteAsync((short)2, NpgsqlTypes.NpgsqlDbType.Smallint);
            await importer.WriteAsync((short)1, NpgsqlTypes.NpgsqlDbType.Smallint); await importer.WriteAsync(new DateOnly(2026, 6, 14), NpgsqlTypes.NpgsqlDbType.Date); await importer.WriteAsync("raw", NpgsqlTypes.NpgsqlDbType.Varchar);
            await importer.WriteAsync(branch, NpgsqlTypes.NpgsqlDbType.Uuid); await importer.WriteAsync(cur, NpgsqlTypes.NpgsqlDbType.Varchar); await importer.WriteAsync(0m, NpgsqlTypes.NpgsqlDbType.Numeric);
            await importer.WriteAsync(1L, NpgsqlTypes.NpgsqlDbType.Bigint); await importer.WriteAsync(Guid.NewGuid(), NpgsqlTypes.NpgsqlDbType.Uuid);
            await importer.WriteAsync(DateTime.UtcNow, NpgsqlTypes.NpgsqlDbType.TimestampTz); await importer.WriteAsync(DateTime.UtcNow, NpgsqlTypes.NpgsqlDbType.TimestampTz);
            await importer.WriteAsync(original, NpgsqlTypes.NpgsqlDbType.Uuid);
            await importer.CompleteAsync();
        }
        catch (PostgresException ex) { copyError = ex.MessageText; }
        Assert.Contains("reversal_before_original", copyError ?? "");
        Assert.Equal((null, null), await Commit(rt, Insert(Guid.NewGuid(), 2, "2026-06-15", original, b, k)));         // the same day is accepted
        Assert.Equal(2L, await InCompany<long>(c.PhysicalDatabaseName, $"SELECT count(*) FROM {Je.Table}"));
        Assert.Equal("42501", (await Commit(rt, $"ALTER TABLE {Je.Table} DISABLE TRIGGER {Guard.TrGuard}")).State);
        Assert.Equal("42501", (await Commit(rt, $"DROP TRIGGER {Guard.TrGuard} ON {Je.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"ALTER TABLE {Je.Table} DISABLE TRIGGER USER")).State);
    }
}
