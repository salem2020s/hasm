using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using XC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemExpiryCorrection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The pre-merge DRILL for migration 0059 and the before/after CATALOG COMPARISON (CT15): a POPULATED 0058 database (a tracked lot with an expiry date, received and part-issued) upgrades with every old row unchanged, every existing function,
/// trigger, constraint, index, column and privilege byte-identical (the only additions are one table, one function and two triggers), nothing written, the rerun a no-op and the previous build refused; then a correction works on the old data.
/// </summary>
public class ExpiryCorrectionMigrationDrillTests : StockPostingTestBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 58)];
    private static IReadOnlyList<MigrationScript> UpTo(int v) => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= v)];

    /// <summary>The runtime-access check of this build requires the table of the migration under test, so it exists as an EMPTY placeholder while the old data is written and is dropped again just before the migration (nothing writes to it).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE TABLE {XC.Table} (placeholder integer, {XC.Seq} bigint, {XC.NewExpiresOn} date, {XC.LotId} uuid, {XC.SerialId} uuid)", conn);
        await create.ExecuteNonQueryAsync();
        await using var settings = new NpgsqlCommand($"CREATE TABLE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingSettings.Table} (placeholder integer)", conn);   // the table of 0060 stays a placeholder throughout: this drill migrates to 0059 only
        await settings.ExecuteNonQueryAsync();
        foreach (var table in new[] { CompanySchema.TrackingReassignment.Table, CompanySchema.TrackingReassignmentLine.Table, CompanySchema.StocktakeTrackingCount.Table, CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // Phase 3.8C S4b (migration 0061): placeholders in this pre-0061 drill
        {
            await using var createReassign = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await createReassign.ExecuteNonQueryAsync();
        }
    }

    private async Task<HashSet<string>> Lines(string sql) => [.. (await Sql<string?>(sql) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    private async Task<Dictionary<string, HashSet<string>>> Catalog() => new()
    {
        ["functions"] = await Lines("SELECT string_agg(p.proname || ':' || md5(p.prosrc) || ':' || p.prosecdef::text || ':' || p.provolatile::text || ':' || COALESCE(p.proacl::text, ''), E'\\n') FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace"),
        ["triggers"] = await Lines("SELECT string_agg(c.relname || ':' || t.tgname || ':' || t.tgenabled::text || ':' || pg_get_triggerdef(t.oid), E'\\n') FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid WHERE NOT t.tgisinternal AND c.relnamespace = 'public'::regnamespace"),
        ["constraints"] = await Lines("SELECT string_agg(c.relname || ':' || k.conname || ':' || pg_get_constraintdef(k.oid), E'\\n') FROM pg_constraint k JOIN pg_class c ON c.oid = k.conrelid WHERE c.relnamespace = 'public'::regnamespace"),
        ["indexes"] = await Lines("SELECT string_agg(tablename || ':' || indexname || ':' || indexdef, E'\\n') FROM pg_indexes WHERE schemaname = 'public'"),
        ["columns"] = await Lines("SELECT string_agg(table_name || ':' || column_name || ':' || ordinal_position || ':' || data_type || ':' || is_nullable || ':' || COALESCE(column_default, ''), E'\\n') FROM information_schema.columns WHERE table_schema = 'public'"),
        ["tables"] = await Lines("SELECT string_agg(table_name, E'\\n') FROM information_schema.tables WHERE table_schema = 'public'"),
        ["privileges"] = await Lines("SELECT string_agg(c.relname || ':' || COALESCE(c.relacl::text, ''), E'\\n') FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r'"),
    };

    private async Task<string[]> BaseTables() => (await Sql<string>($"SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '{SystemSchema.MigrationJournalTable}'")).Split(',');

    private async Task<string> Digest(string[] tables)
    {
        var parts = new List<string>();
        foreach (var t in tables) parts.Add(t + "=" + await Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"));
        return string.Join("|", parts);
    }

    [PostgresFact]
    public async Task CT15_a_populated_0058_database_upgrades_with_every_existing_object_and_row_unchanged_only_one_table_one_function_and_two_triggers_added_the_rerun_a_noop_and_the_previous_build_refused()
    {
        await PreparePosting();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        var item = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("XLOT", null, "XLOT", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, true, null, [])));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", new StockLineInput(item.Id, Pcs.Id, 6, null, [new StockTrackingInput("OLD", 6, "2026-11-12", null, null)]))), Amounts(60m)));
        Ok(await Post(await Approved(Issue(W1, "2026-11-10", new StockLineInput(item.Id, Pcs.Id, 1, null, [new StockTrackingInput("OLD", 1, null, null, null)])))));
        Assert.Equal(58L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_proc WHERE proname = '{XC.FnGuard}'"));
        await Sql($"DROP TABLE {XC.Table}");
        var before = await Catalog();
        var oldTables = await BaseTables();
        var digest = await Digest(oldTables);

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(59)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([59], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 59));         // the SAME list the resolver holds

        // CT15: nothing that existed is gone or different; the additions are exactly the new table (with its columns, constraints, indexes), one function and two triggers
        var after = await Catalog();
        foreach (var kind in before.Keys) Assert.Empty(before[kind].Except(after[kind]));
        Assert.Equal([XC.Table], after["tables"].Except(before["tables"]));
        Assert.All(after["columns"].Except(before["columns"]), c => Assert.StartsWith(XC.Table + ":", c));
        Assert.All(after["indexes"].Except(before["indexes"]), c => Assert.StartsWith(XC.Table + ":", c));
        Assert.All(after["constraints"].Except(before["constraints"]), c => Assert.StartsWith(XC.Table + ":", c));
        Assert.All(after["privileges"].Except(before["privileges"]), c => Assert.StartsWith(XC.Table + ":", c));
        Assert.Equal([XC.FnGuard], after["functions"].Except(before["functions"]).Select(f => f.Split(':')[0]).ToList());
        Assert.Equal(new[] { $"{XC.Table}|{XC.TrRow}", $"{XC.Table}|{XC.TrTruncate}" }.Order(), after["triggers"].Except(before["triggers"]).Select(a => a.Split(':')[0] + "|" + a.Split(':')[1]).Order());
        Assert.Equal(digest, await Digest(oldTables));                                                  // every old row is identical
        Assert.Equal(59L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(0L, await Rows(XC.Table));
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");

        // the old data keeps working: the expired-by-date lot is refused, a correction (the new table) makes it valid and dispatch passes
        Fails(await Post(await Approved(Issue(W1, "2026-11-12", new StockLineInput(item.Id, Pcs.Id, 1, null, [new StockTrackingInput("OLD", 1, null, null, null)])))), ConfigStatus.Conflict, "lot_expired");
        var corr = new ExpiryCorrectionService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        Ok(await corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(item.Id, "OLD", null, new DateOnly(2027, 1, 1), "drill", null)));
        Ok(await Post(await Approved(Issue(W1, "2026-11-12", new StockLineInput(item.Id, Pcs.Id, 1, null, [new StockTrackingInput("OLD", 1, null, null, null)])))));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(59)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0059) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(58)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(59L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo(58)).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}

/// <summary>The correction register as the REAL per-company runtime role (role-capable disposable cluster only): the role holds SELECT and INSERT only, so it can neither update, delete nor truncate, cannot switch the guard off or drop it, and its INSERT still meets the guard.</summary>
public class ExpiryCorrectionRuntimeRoleTests : CompanyRuntimeTestBase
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

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_correction_register_is_insert_only_the_guard_judges_the_insert_and_it_cannot_be_disabled_dropped_updated_or_truncated()
    {
        await StartCompanies();
        var c = await ReadyCompany();
        await Provisioner().GrantAsync(c.Id);
        await using var rt = await AsRuntime(c);
        var role = CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        var insert = $"INSERT INTO {XC.Table} ({XC.Id}, {XC.ItemId}, {XC.LotId}, {XC.SerialId}, {XC.OldExpiresOn}, {XC.NewExpiresOn}, {XC.Reason}, {XC.CorrectedBy}, {XC.CreatedAtUtc}) VALUES ('{Guid.NewGuid()}', '{Guid.NewGuid()}', '{Guid.NewGuid()}', NULL, '2026-12-01', '2027-01-01', 'raw', '{Guid.NewGuid()}', now())";
        var refused = await Commit(rt, insert);                                   // INSERT is allowed by the grant; the guard refuses the unknown item
        Assert.Equal("P0001", refused.State);
        Assert.Contains("expiry_correction_item_not_expiry", refused.Message);
        // the writer cannot choose the order either: a supplied sequence number (with OVERRIDING SYSTEM VALUE too) reaches the same guard, which assigns the number itself (the assignment is proven with data in ExpiryCorrectionTests)
        var forged = await Commit(rt, $"INSERT INTO {XC.Table} ({XC.Id}, {XC.Seq}, {XC.ItemId}, {XC.LotId}, {XC.OldExpiresOn}, {XC.NewExpiresOn}, {XC.Reason}, {XC.CorrectedBy}, {XC.CreatedAtUtc}) OVERRIDING SYSTEM VALUE VALUES ('{Guid.NewGuid()}', 999999, '{Guid.NewGuid()}', '{Guid.NewGuid()}', '2026-12-01', '2027-01-01', 'raw', '{Guid.NewGuid()}', now())");
        Assert.NotEqual((null, null), forged);
        Assert.Equal("42501", (await Commit(rt, $"UPDATE {XC.Table} SET {XC.Reason} = 'x'")).State);
        Assert.Equal("42501", (await Commit(rt, $"DELETE FROM {XC.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"TRUNCATE {XC.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"UPDATE {LOT.Table} SET {LOT.ExpiresOn} = '2030-01-01'")).State);   // the lot register stays closed to the role
        Assert.Equal("42501", (await Commit(rt, $"ALTER TABLE {XC.Table} DISABLE TRIGGER {XC.TrRow}")).State);
        Assert.Equal("42501", (await Commit(rt, $"DROP TRIGGER {XC.TrRow} ON {XC.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"ALTER TABLE {XC.Table} DISABLE TRIGGER USER")).State);
    }
}
