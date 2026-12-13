using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// CT9 of Phase 3.8C slice S2a (design 11: raw SQL as the RUNTIME role cannot update or delete tracking entries, cannot make a balance negative, cannot place a serial in two warehouses) and the gate safety test of the plan ("the S2a PR
/// carries a CT9-style test that the runtime role cannot change the gate"), as the REAL per-company runtime role (role-capable disposable cluster only): table and column privileges are exactly the catalog's, the gate is read-only and its
/// writer function cannot be executed, and the guards answer the role's own statements.
/// </summary>
public class TrackingLedgerRuntimeRoleTests : TrackingLedgerTestBase
{
    protected override bool RolesRequired => true;

    private async Task<(string? State, string? Message)> Rt(NpgsqlConnectionStringBuilder cs, params string[] statements)
    {
        await using var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return (null, null);
        }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_gate_cannot_be_changed_entries_cannot_be_updated_or_deleted_a_balance_cannot_go_negative_and_a_serial_cannot_be_in_two_warehouses()
    {
        await PrepareAdjustments();
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);   // S2b (0057): this S2a test writes ledger rows with no cost position; the S2b role test pins the reconciliation as the role
        var t = await Tracked(lot: true);
        var u = await Tracked(serial: true);
        var lot = Guid.NewGuid(); var s1 = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot, t.Item.Id, "RL1", t.ReceiptDoc), SerialRow(s1, u.Item.Id, "RS1", u.ReceiptDoc, W1.Id), Entry(u.Receipt, u.Item.Id, W1.Id, null, s1, 1, 1m))).State);   // the receipt of the serial: row and IN entry
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var db = Company.PhysicalDatabaseName;
        var role = CompanyRuntimeRole.NameFor(db);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(db, credential.Username, credential.Password)) { Pooling = false };
        await using (var rt = new NpgsqlConnection(cs.ConnectionString))
        {
            await rt.OpenAsync();
            Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
            Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        }

        // exact table privileges, and exact UPDATE columns
        string Privileges(string table) => $"SELECT COALESCE(string_agg(privilege_type, ',' ORDER BY privilege_type), '') FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}')";
        Assert.Equal("SELECT", await Sql<string>(Privileges(TG.Table)));
        foreach (var table in new[] { TL.Table, TE.Table, TB.Table, ISR.Table }) Assert.Equal("INSERT,SELECT", await Sql<string>(Privileges(table)));
        string Columns(string table) => $"SELECT COALESCE(string_agg(attname, ',' ORDER BY attname), '') FROM pg_attribute WHERE attrelid = '{table}'::regclass AND attnum > 0 AND NOT attisdropped AND has_column_privilege('{role}', attrelid, attnum, 'UPDATE')";
        Assert.Equal(string.Join(",", new[] { ISR.State, ISR.WarehouseId }.Order(StringComparer.Ordinal)), await Sql<string>(Columns(ISR.Table)));
        Assert.Equal(string.Join(",", new[] { TB.Quantity, TB.UpdatedAtUtc }.Order(StringComparer.Ordinal)), await Sql<string>(Columns(TB.Table)));
        Assert.Equal("", await Sql<string>(Columns(TE.Table)));
        Assert.Equal("", await Sql<string>(Columns(TG.Table)));
        Assert.Equal("", await Sql<string>(Columns(TL.Table)));

        // the gate: readable, never changeable, its writer called by the role fails on the table (no UPDATE, INSERT, DELETE, TRUNCATE)
        Assert.Null((await Rt(cs, $"SELECT {TG.Active} FROM {TG.Table}")).State);
        Assert.Equal("42501", (await Rt(cs, $"UPDATE {TG.Table} SET {TG.Active} = true, {TG.Revision} = {TG.Revision} + 1, {TG.ChangedAtUtc} = now()")).State);
        Assert.Equal("42501", (await Rt(cs, $"INSERT INTO {TG.Table} ({TG.Id}, {TG.Active}) VALUES (2, true)")).State);
        Assert.Equal("42501", (await Rt(cs, $"DELETE FROM {TG.Table}")).State);
        Assert.Equal("42501", (await Rt(cs, $"TRUNCATE {TG.Table}")).State);
        Assert.Equal("42501", (await Rt(cs, $"SELECT {TG.FnSet}(true)")).State);   // callable by PUBLIC as every function is, but it runs with the caller's privileges: the UPDATE of the gate table is refused
        Assert.Equal("42501", (await Rt(cs, $"SELECT {TG.FnSet}(false)")).State);
        Assert.False(await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT {TG.Revision} FROM {TG.Table}"));

        // entries: written by INSERT with their balance, never updated, deleted or truncated (privilege, and the guards behind it)
        Assert.Null((await Rt(cs, BalanceRow(t.Item.Id, W1.Id, lot, 5m), Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 1, 5m))).State);
        Assert.Equal("42501", (await Rt(cs, $"UPDATE {TE.Table} SET {TE.BaseQuantity} = 1")).State);
        Assert.Equal("42501", (await Rt(cs, $"DELETE FROM {TE.Table}")).State);
        Assert.Equal("42501", (await Rt(cs, $"TRUNCATE {TE.Table}")).State);
        Assert.Equal("42501", (await Rt(cs, $"DELETE FROM {TB.Table}")).State);
        Assert.Equal("42501", (await Rt(cs, $"UPDATE {TB.Table} SET {TB.WarehouseId} = '{W2.Id}'")).State);                                   // only the quantity columns
        Assert.Equal("42501", (await Rt(cs, $"UPDATE {ISR.Table} SET {ISR.SerialNo} = 'X' WHERE {ISR.Id} = '{s1}'")).State);                   // only state and warehouse
        // a balance cannot go negative, and cannot change without an entry
        Assert.Equal("23514", (await Rt(cs, BalanceSet(t.Item.Id, W1.Id, lot, -1m), Entry(t.Issue, t.Item.Id, W1.Id, lot, null, 2, 6m))).State);
        Assert.Equal(Guard, (await Rt(cs, BalanceSet(t.Item.Id, W1.Id, lot, 9m))).State);
        Assert.Equal(Guard, (await Rt(cs, BalanceSet(t.Item.Id, W1.Id, lot, 0m))).State);                                                      // lowering it without an issue entry
        Assert.Null((await Rt(cs, BalanceSet(t.Item.Id, W1.Id, lot, 1m), Entry(t.Issue, t.Item.Id, W1.Id, lot, null, 2, 4m))).State);          // the real issue: the entry and the balance together
        Assert.Equal(1m, await Sql<decimal>($"SELECT {TB.Quantity} FROM {TB.Table}"));
        // a serial: into stock once, out again together with its state; never in two warehouses; the column-limited UPDATE and the entry guard's row lock work for the role
        Assert.Equal(Guard, (await Rt(cs, Entry(u.Receipt, u.Item.Id, W2.Id, null, s1, 1, 1m), SerialState(s1, 1, W2.Id))).State);             // in two warehouses
        Assert.Equal(Guard, (await Rt(cs, SerialState(s1, 1, W2.Id))).State);                                                                  // moved with no entry
        Assert.Equal(Guard, (await Rt(cs, SerialState(s1, 2, null))).State);                                                                   // left with no entry
        Assert.Null((await Rt(cs, Entry(u.Issue, u.Item.Id, W1.Id, null, s1, 2, 1m), SerialState(s1, 2, null))).State);
        Assert.Equal((short)2, await Sql<short>($"SELECT {ISR.State} FROM {ISR.Table} WHERE {ISR.Id} = '{s1}'"));
        Assert.Equal(4L, await Count(TE.Table));
        // M1 of the review: the role holds INSERT on the serial register, but a serial registered in stock with no entry is refused at commit
        Assert.Contains("only together with a tracking entry", (await Rt(cs, SerialRow(Guid.NewGuid(), u.Item.Id, "RS2", u.ReceiptDoc, W1.Id))).Message);
        // N1 of the delta review of PR 583: the role can choose the identity id of its entries (OVERRIDING SYSTEM VALUE), so the serial rules must not order by it: an IN entry with a huge id, then OUT entries
        var s3 = Guid.NewGuid();
        string Ov(Guid posting, int direction, long id) =>
            $"INSERT INTO {TE.Table} ({TE.Id}, {TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) OVERRIDING SYSTEM VALUE " +
            $"VALUES ({id}, '{posting}', 1, '{u.Item.Id}', '{W1.Id}', '{s3}', {direction}, 1, DATE '2026-03-10', now())";
        Assert.Null((await Rt(cs, SerialRow(s3, u.Item.Id, "RS3", u.ReceiptDoc, W1.Id), Ov(u.Receipt, 1, 9000000000000000000L))).State);                  // registered with an IN entry whose id is 9e18
        Assert.Equal(1, await Sql<int>($"SELECT {TE.SerialSeq} FROM {TE.Table} WHERE {TE.SerialId} = '{s3}'"));                                          // its position is the guard's count, not the id
        Assert.Equal(Guard, (await Rt(cs, Ov(u.Issue, 2, 5000000000000000000L + 1))).State);                                                                                   // an OUT entry with no state change: refused at commit
        Assert.Equal(Guard, (await Rt(cs, Ov(u.Issue, 2, 5000000000000000000L + 2), Ov(u.Issue, 2, 5000000000000000000L + 3))).State);                                                              // two OUT entries (ids 2 and 3 are LOWER than the IN id): the second leaves a serial that is not in
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.SerialId} = '{s3}'"));
        Assert.Null((await Rt(cs, Ov(u.Issue, 2, 5000000000000000000L + 4), SerialState(s3, 2, null))).State);                                                                 // the proper exit still works
        Assert.Equal("1,2", await Sql<string>($"SELECT string_agg({TE.SerialSeq}::text, ',' ORDER BY {TE.SerialSeq}) FROM {TE.Table} WHERE {TE.SerialId} = '{s3}'"));
        // L10 of the third review: a caller-supplied SerialSeq (7, then 3) is ignored; the stored positions are the guard's count (1, then 2)
        var s4 = Guid.NewGuid();
        string Seq(Guid posting, int direction, int seq, long id) =>
            $"INSERT INTO {TE.Table} ({TE.Id}, {TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.SerialId}, {TE.SerialSeq}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) OVERRIDING SYSTEM VALUE " +
            $"VALUES ({id}, '{posting}', 1, '{u.Item.Id}', '{W1.Id}', '{s4}', {seq}, {direction}, 1, DATE '2026-03-10', now())";
        Assert.Null((await Rt(cs, SerialRow(s4, u.Item.Id, "RS4", u.ReceiptDoc, W1.Id), Seq(u.Receipt, 1, 7, 6000000000000000001L))).State);
        Assert.Null((await Rt(cs, Seq(u.Issue, 2, 3, 6000000000000000002L), SerialState(s4, 2, null))).State);
        Assert.Equal("1,2", await Sql<string>($"SELECT string_agg({TE.SerialSeq}::text, ',' ORDER BY {TE.Id}) FROM {TE.Table} WHERE {TE.SerialId} = '{s4}'"));
        // L3 of the review: a drifted COLUMN-level UPDATE grant (invisible to has_table_privilege) is reported
        Assert.Null((await Err($"GRANT UPDATE ({TG.Active}) ON TABLE {TG.Table} TO \"{role}\"")).State);
        await using (var rt = new NpgsqlConnection(cs.ConnectionString))
        {
            await rt.OpenAsync();
            Assert.Contains("update_not_in_catalog", await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        }
        Assert.Null((await Err($"REVOKE UPDATE ({TG.Active}) ON TABLE {TG.Table} FROM \"{role}\"")).State);
        await using (var rt = new NpgsqlConnection(cs.ConnectionString))
        {
            await rt.OpenAsync();
            Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        }
    }
}

/// <summary>
/// The pre-merge DRILL for migration 0056 and the before/after CATALOG COMPARISON (CT15, T9): a POPULATED 0055 database (items, two postings of a receipt and an issue, a serial and lot register row) upgrades with every old row unchanged,
/// every existing function, trigger, constraint, index and column byte-identical (the only additions are the new objects and the two new triggers/function on the serial register), only the OFF state of the gate written, the rerun a no-op,
/// the PREVIOUS build refused.
/// </summary>
public class TrackingLedgerMigrationDrillTests : TrackingLedgerTestBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 55)];
    private static IReadOnlyList<MigrationScript> UpTo(int v) => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= v)];
    private static readonly string[] NewTables = [TG.Table, TL.Table, TE.Table, TB.Table];

    /// <summary>The runtime-access check of this build requires the tables of the migration under test, so they exist as EMPTY placeholders while the old data is written and are dropped again just before the migration (nothing writes to them).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in NewTables.Append(CompanySchema.ItemExpiryCorrection.Table).Append(CompanySchema.TrackingSettings.Table).Append(CompanySchema.TrackingReassignment.Table).Append(CompanySchema.TrackingReassignmentLine.Table).Append(CompanySchema.StocktakeTrackingCount.Table).Append(CompanySchema.CashPostingReview.Table).Append(CompanySchema.CashVoucherApproval.Table).Append(CompanySchema.CashVoucherVoid.Table).Append(CompanySchema.CashTransferApproval.Table).Append(CompanySchema.CashTransferVoid.Table).Append(CompanySchema.PurchaseAccountingDraft.Table).Append(CompanySchema.PurchaseAccountingDraftTax.Table).Append(CompanySchema.PurchaseAccountingVersion.Table).Append(CompanySchema.PurchaseAccountingVersionTax.Table).Append(CompanySchema.ReceiptValuation.Table).Append(CompanySchema.SalesDocumentHeader.Table).Append(CompanySchema.AllocationRecord.Table).Append(CompanySchema.Cheque.Table).Append(CompanySchema.ChequeTransition.Table).Append(CompanySchema.ChequePolicyVersion.Table).Concat(CommercialAccountingTestTables.Since0072))   // the table of 0059 stays a placeholder: this drill migrates to 0056 only
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await create.ExecuteNonQueryAsync();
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
    };

    private async Task<string[]> BaseTables() => (await Sql<string>($"SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '{SystemSchema.MigrationJournalTable}'")).Split(',');

    private async Task<string> Digest(string[] tables)
    {
        var parts = new List<string>();
        foreach (var t in tables) parts.Add(t + "=" + await Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"));
        return string.Join("|", parts);
    }

    [PostgresFact]
    public async Task A_populated_0055_database_upgrades_with_every_existing_object_and_row_unchanged_only_new_objects_added_the_gate_off_the_rerun_a_noop_and_the_previous_build_refused()
    {
        await PrepareAdjustments();
        var t = await Tracked(lot: true, serial: true);
        var lot = Guid.NewGuid(); var serial = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot, t.Item.Id, "DL1", t.ReceiptDoc), SerialRow(serial, t.Item.Id, "DS1", t.ReceiptDoc, W1.Id))).State);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{TG.Table}' AND column_name = 'placeholder'"));   // really the pre-0056 schema
        Assert.Equal(55L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        foreach (var table in NewTables) Assert.Null((await Err($"DROP TABLE {table}")).State);
        var before = await Catalog();
        var oldTables = await BaseTables();
        var digest = await Digest(oldTables);
        var nonJournal = await Sql<long>($"SELECT count(*) FROM {ISR.Table}");

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(56)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([56], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 56));                                          // the SAME list the resolver holds

        // CT15 / T9: nothing that existed is gone or different; the additions are exactly the new objects
        var after = await Catalog();
        foreach (var kind in before.Keys) Assert.Empty(before[kind].Except(after[kind]));                                                  // every existing function, trigger, constraint, index, column and table is identical
        var addedTables = after["tables"].Except(before["tables"]).ToHashSet();
        Assert.Equal(NewTables.ToHashSet(), addedTables);
        Assert.Equal(8, after["functions"].Except(before["functions"]).Count());
        var addedTriggers = after["triggers"].Except(before["triggers"]).ToList();
        Assert.Equal(12, addedTriggers.Count);
        Assert.All(addedTriggers, a => Assert.Contains(a.Split(':')[0], NewTables.Append(ISR.Table)));                                     // on a new table, or the serial register of 0054
        Assert.Equal(2, addedTriggers.Count(a => a.StartsWith(ISR.Table + ":")));
        Assert.All(after["constraints"].Except(before["constraints"]), a => Assert.True(NewTables.Contains(a.Split(':')[0]) || a.StartsWith($"{ISR.Table}:{CompanySchema.ItemSerialTrace.TrCheck}:", StringComparison.Ordinal) || a.StartsWith($"{ISR.Table}:{CompanySchema.ItemSerialTrace.TrInsertCheck}:", StringComparison.Ordinal)));   // no constraint on an existing table (a constraint TRIGGER is listed as one: the two deferred serial checks are the only such)
        Assert.All(after["indexes"].Except(before["indexes"]), a => Assert.Contains(a.Split(':')[0], NewTables));
        Assert.All(after["columns"].Except(before["columns"]), a => Assert.Contains(a.Split(':')[0], NewTables));                          // no existing table altered
        Assert.Equal(digest, await Digest(oldTables));                                                                                              // every old row is identical (the new tables are not in the old digest)
        Assert.Equal(nonJournal, await Sql<long>($"SELECT count(*) FROM {ISR.Table}"));
        // inert: nothing written but the OFF state of the gate
        Assert.Equal((0L, 0L, 0L, 1L), (await Count(TL.Table), await Count(TE.Table), await Count(TB.Table), await Count(TG.Table)));
        Assert.False(await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"));
        Assert.Equal(56L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");

        // the new build on the old data: a tracked item is still refused, ordinary posting works
        Assert.NotEqual(Infrastructure.CompanyConfiguration.ConfigStatus.Ok, (await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", L(t.Item, Pcs, 1)))).Status);
        Ok(await Post(await Approved(Receipt(W1, "2026-03-12", L(Fifo, Pcs, 2))), Amounts(20m)));

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(56)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0056) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(55)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(56L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo(55)).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}
