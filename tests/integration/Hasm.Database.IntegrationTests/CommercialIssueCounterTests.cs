using System.Data;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using Acc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using Grp = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingGroup;
using IG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemGroup;
using Kc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialIssueCounter;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of Phase 3.13 S4d3-5c (company migration 0050: the commercial issue counter account KC on the inventory accounting version and its DEFERRED K-class guard; plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, owner
/// decisions D-336 and D-354). Everything is DIRECT SQL as the database owner (nobody can bypass the guard) on a freshly provisioned company; nothing reads the column in the application yet. Disposable cluster only.
/// </summary>
public abstract class IssueCounterTestBase : CompanyRuntimeTestBase
{
    protected const string Guard = "P0001";
    protected CompanyRecord Co = null!;
    protected string Db => Co.PhysicalDatabaseName;
    protected Guid D, R, I, Adj, Obl, Var;   // the other accounts of a standard version row (all active postable base-currency asset accounts, all different)
    private int seq;

    protected async Task PrepareIc(IReadOnlyList<MigrationScript>? scripts = null)
    {
        await StartCompanies();
        Co = await ReadyCompany(scripts);
        await InCompany(Db, $"INSERT INTO {CC.Table} ({CC.Code}, {CC.IsBase}, {CC.Enabled}, {CC.Revision}, {CC.UpdatedAtUtc}) VALUES ('JOD', true, true, 1, now())");
        (D, R, I, Adj, Obl, Var) = (await Acct(), await Acct(), await Acct(), await Acct(), await Acct(), await Acct());
    }

    /// <summary>An account by direct insert: type 1 asset, 2 liability, 5 expense; policy 1 base, 2 any, 3 specific (with a currency).</summary>
    protected async Task<Guid> Acct(int type = 1, bool group = false, bool active = true, int policy = 1, string? currency = null)
    {
        var id = Guid.NewGuid();
        var n = Interlocked.Increment(ref seq);
        var nature = type is 1 or 5 ? 1 : 2;
        var statement = type <= 3 ? 1 : 2;
        await InCompany(Db, $"INSERT INTO {Acc.Table} ({Acc.Id}, {Acc.Code}, {Acc.NameEn}, {Acc.Type}, {Acc.Nature}, {Acc.Statement}, {Acc.IsGroup}, {Acc.IsActive}, {Acc.CurrencyPolicy}, {Acc.CurrencyCode}, {Acc.CreatedAtUtc}, {Acc.UpdatedAtUtc}) " +
                                  $"VALUES ('{id}', 'K{n:0000}', 'Account {n}', {type}, {nature}, {statement}, {group.ToString().ToLowerInvariant()}, {active.ToString().ToLowerInvariant()}, {policy}, {(currency is null ? "NULL" : $"'{currency}'")}, now(), now())");
        return id;
    }

    protected async Task<Guid> ItemGroup()
    {
        var id = Guid.NewGuid();
        var n = Interlocked.Increment(ref seq);
        await InCompany(Db, $"INSERT INTO {IG.Table} ({IG.Id}, {IG.Code}, {IG.NameEn}, {IG.CreatedAtUtc}, {IG.UpdatedAtUtc}) VALUES ('{id}', 'G{n:0000}', 'Group {n}', now(), now())");
        return id;
    }

    protected static string N(Guid? g) => g is { } v && v != Guid.Empty ? $"'{v}'" : "NULL";   // Guid.Empty = NULL

    /// <summary>The version row (written FIRST, its group rows after it). The other accounts default to the standard ones; null kc is a version without KC.</summary>
    protected string VerSql(Guid id, long no, Guid? kc, Guid? def = null, Guid? rec = null, Guid? iss = null, Guid? adj = null, Guid? obl = null, Guid? vari = null, bool legacy = false) =>
        $"INSERT INTO {Ver.Table} ({Ver.Id}, {Ver.VersionNo}, {Ver.CreatedAtUtc}, {Ver.CreatedBy}, {Ver.DefaultAccountId}, {Ver.ReceiptCounterAccountId}, {Ver.IssueCounterAccountId}, {Ver.GroupCount}, {Ver.ContentHash}, " +
        $"{Ver.AdjustmentCounterAccountId}, {Ver.ObligationAccountId}, {Ver.VarianceAccountId}{(legacy ? "" : ", " + Kc.AccountId)}) VALUES ('{id}', {no}, now(), '{Guid.NewGuid()}', {N(def ?? D)}, {N(rec ?? R)}, {N(iss ?? I)}, 0, '{new string('a', 64)}', {N(adj ?? Adj)}, {N(obl ?? Obl)}, {N(vari ?? Var)}{(legacy ? "" : ", " + N(kc))})";

    protected static string ChildSql(Guid ver, Guid group, Guid account) => $"INSERT INTO {Grp.Table} ({Grp.VersionId}, {Grp.GroupId}, {Grp.AccountId}) VALUES ('{ver}', '{group}', '{account}')";

    protected Task<long> NextNo() => InCompany<long>(Db, $"SELECT (COALESCE(max({Ver.VersionNo}), 0) + 1)::bigint FROM {Ver.Table}");

    protected async Task<(string? State, string Message)> Tx(params string[] sqls)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Db));
        await conn.OpenAsync();
        return await Commit(conn, sqls);
    }

    protected static async Task<(string? State, string Message)> Commit(NpgsqlConnection conn, params string[] sqls)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            foreach (var sql in sqls) { await using var cmd = new NpgsqlCommand(sql, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return (null, "");
        }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    /// <summary>A version with the given KC and child rows (accounts of fresh item groups), the children written AFTER the version row, in one transaction.</summary>
    protected async Task<(string? State, string Message)> Save(Guid? kc, Guid[]? children = null, Guid? def = null, Guid? rec = null, Guid? iss = null, Guid? adj = null, Guid? obl = null, Guid? vari = null)
    {
        var id = Guid.NewGuid();
        var sqls = new List<string> { VerSql(id, await NextNo(), kc, def, rec, iss, adj, obl, vari) };
        foreach (var a in children ?? []) sqls.Add(ChildSql(id, await ItemGroup(), a));
        return await Tx([.. sqls]);
    }
}

/// <summary>The K-class guard of migration 0050 and its catalog: every refusal, every "differs from" case, children written after the version row, NULL KC unchanged, deferred timing, the lock, concurrency and the append-only guard of 0015.</summary>
public class IssueCounterGuardTests : IssueCounterTestBase
{
    [PostgresFact]
    public async Task The_migration_adds_only_the_nullable_column_its_foreign_key_and_one_deferred_constraint_trigger()
    {
        await PrepareIc();
        Assert.Equal(("uuid", "YES"), (await InCompany<string>(Db, $"SELECT data_type FROM information_schema.columns WHERE table_name = '{Ver.Table}' AND column_name = '{Kc.AccountId}'"),
            await InCompany<string>(Db, $"SELECT is_nullable FROM information_schema.columns WHERE table_name = '{Ver.Table}' AND column_name = '{Kc.AccountId}'")));
        Assert.Equal(1L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_constraint WHERE conname = '{Kc.FkAccount}' AND contype = 'f' AND conrelid = '{Ver.Table}'::regclass AND confrelid = '{Acc.Table}'::regclass"));
        // the trigger set of the version table: the two append-only guards of 0015 plus exactly one new constraint trigger, DEFERRABLE INITIALLY DEFERRED, AFTER INSERT ROW, calling the new function
        Assert.Equal(3L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgrelid = '{Ver.Table}'::regclass AND NOT tgisinternal"));
        Assert.Equal(1L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgrelid = '{Ver.Table}'::regclass AND tgname = '{Kc.TrCommit}' AND tgconstraint <> 0 AND tgdeferrable AND tginitdeferred AND tgfoid = '{Kc.FnCommit}'::regproc AND (tgtype & 1) = 1 AND (tgtype & 4) = 4 AND (tgtype & 2) = 0"));
        Assert.Equal(1L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgrelid = '{Grp.Table}'::regclass AND tgname = '{Kc.TrChildCommit}' AND tgconstraint <> 0 AND tgdeferrable AND tginitdeferred AND tgfoid = '{Kc.FnChildCommit}'::regproc AND (tgtype & 1) = 1 AND (tgtype & 4) = 4 AND (tgtype & 2) = 0"));
        Assert.Equal(1L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_proc WHERE proname = '{Kc.FnCommit}' AND NOT prosecdef AND prolang = (SELECT oid FROM pg_language WHERE lanname = 'plpgsql') AND proconfig IS NULL"));
        Assert.Equal(2L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgrelid = '{Ver.Table}'::regclass AND tgname IN ('{Ver.GuardRow}', '{Ver.GuardTruncate}')"));   // the 0015 guards are intact...
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgrelid = '{Ver.Table}'::regclass AND tgenabled <> 'O'"));                                       // ...and enabled
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{Ver.Table}'::regclass)) WHERE grantee = 0"));          // nothing for PUBLIC
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table}"));                                                                                              // nothing seeded
    }

    [PostgresFact]
    public async Task A_version_without_KC_is_not_judged_by_anything_new_even_with_accounts_the_guard_would_refuse()
    {
        await PrepareIc();
        // every other column equal (receipt = issue = default) and a null KC: exactly the behaviour before the migration
        Assert.Equal((null, ""), await Save(null, def: I, rec: I, iss: I, adj: I, obl: I, vari: I));
        Assert.Equal((null, ""), await Save(null));
        Assert.Equal(2L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table} WHERE {Kc.AccountId} IS NULL"));
    }

    [PostgresFact]
    public async Task A_valid_KC_commits_for_every_accepted_currency_policy_with_and_without_group_rows()
    {
        await PrepareIc();
        var kcBase = await Acct(); var kcAny = await Acct(policy: 2); var kcSpecificBase = await Acct(policy: 3, currency: "JOD");
        var g1 = await Acct(); var g2 = await Acct();
        Assert.Equal((null, ""), await Save(kcBase));
        Assert.Equal((null, ""), await Save(kcAny, [g1, g2]));
        Assert.Equal((null, ""), await Save(kcSpecificBase, [g1]));
        Assert.Equal((null, ""), await Save(await Acct(), [g1, g2, D, R]));   // group rows may reuse the other configured accounts: the guard compares KC only
        Assert.Equal(4L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table} WHERE {Kc.AccountId} IS NOT NULL"));
    }

    [PostgresFact]
    public async Task Every_account_class_state_and_currency_refusal_of_KC_has_its_stable_code_and_nothing_is_written()
    {
        await PrepareIc();
        (string Case, Guid Kc, string Code)[] table =
        [
            ("group account", await Acct(group: true), "kc_account_not_postable"),
            ("inactive account", await Acct(active: false), "kc_account_not_postable"),
            ("liability account", await Acct(type: 2), "kc_account_not_asset"),
            ("expense account", await Acct(type: 5), "kc_account_not_asset"),
            ("foreign-currency-only account", await Acct(policy: 3, currency: "USD"), "kc_account_currency_not_base"),
        ];
        foreach (var (name, kc, code) in table)
        {
            var r = await Save(kc);
            Assert.True((Guard, code) == (r.State, r.Message), $"{name}: {r.State} {r.Message}");
        }
        // an unknown account is the foreign key (immediate, not deferred)
        Assert.Equal("23503", (await Save(Guid.NewGuid())).State);
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table}"));
    }

    [PostgresFact]
    public async Task KC_must_differ_from_the_receipt_counter_the_issue_counter_and_every_other_account_of_the_version_row()
    {
        await PrepareIc();
        (string Case, Guid Kc, string Code)[] table =
        [
            ("issue counter K", I, "kc_equals_issue_counter"), ("receipt counter", R, "kc_equals_receipt_counter"),
            ("default inventory account", D, "kc_equals_configured_account"), ("adjustment counter", Adj, "kc_equals_configured_account"),
            ("obligation account O", Obl, "kc_equals_configured_account"), ("variance account V", Var, "kc_equals_configured_account"),
        ];
        foreach (var (name, kc, code) in table)
        {
            var r = await Save(kc);
            Assert.True((Guard, code) == (r.State, r.Message), $"{name}: {r.State} {r.Message}");
        }
        // an unconfigured optional column (null) never matches
        Assert.Equal((null, ""), await Save(await Acct(), adj: Guid.Empty, obl: Guid.Empty, vari: Guid.Empty));
        Assert.Equal(1L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table}"));
    }

    [PostgresFact]
    public async Task KC_must_differ_from_every_group_inventory_account_of_the_version_child_rows_written_after_the_version_row()
    {
        await PrepareIc();
        var kc = await Acct(); var other1 = await Acct(); var other2 = await Acct();
        // the child with KC is the first, a middle and the last of several; the version row is written first in every case
        foreach (var children in new[] { new[] { kc, other1, other2 }, new[] { other1, kc, other2 }, new[] { other1, other2, kc }, new[] { kc } })
        {
            var r = await Save(kc, children);
            Assert.True((Guard, "kc_equals_inventory_account") == (r.State, r.Message), $"{r.State} {r.Message}");
        }
        Assert.Equal((null, ""), await Save(kc, [other1, other2]));
        // the SAME account used by another version's child row is no conflict: only the children of THIS version are compared
        Assert.Equal((null, ""), await Save(await Acct(), [kc]));
        Assert.Equal(2L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table}"));
        Assert.Equal(3L, await InCompany<long>(Db, $"SELECT count(*) FROM {Grp.Table}"));
    }

    [PostgresFact]
    public async Task The_guard_is_deferred_it_runs_at_commit_and_judges_the_state_at_commit_not_at_insert()
    {
        await PrepareIc();
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Db));
        await conn.OpenAsync();
        // (1) the violating row is accepted by its statement; the refusal arrives only when the constraint is checked
        await using (var tx = await conn.BeginTransactionAsync())
        {
            await using (var ins = new NpgsqlCommand(VerSql(Guid.NewGuid(), 1, I), conn, tx)) await ins.ExecuteNonQueryAsync();   // KC = K: no error yet
            await using var now = new NpgsqlCommand("SET CONSTRAINTS ALL IMMEDIATE", conn, tx);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => now.ExecuteNonQueryAsync());
            Assert.Equal((Guard, "kc_equals_issue_counter"), (ex.SqlState, ex.MessageText));
            await tx.RollbackAsync();
        }
        // (2) valid at insert, invalid at commit: the account is deactivated later in the same transaction
        var kc = await Acct();
        var r = await Tx(VerSql(Guid.NewGuid(), 1, kc), $"UPDATE {Acc.Table} SET {Acc.IsActive} = false, {Acc.Revision} = {Acc.Revision} + 1, {Acc.UpdatedAtUtc} = now() WHERE {Acc.Id} = '{kc}'");
        Assert.Equal((Guard, "kc_account_not_postable"), (r.State, r.Message));
        // (3) the children are written after the version row and are seen at commit
        var v = Guid.NewGuid();
        var kc2 = await Acct();
        Assert.Equal(Guard, (await Tx(VerSql(v, 1, kc2), ChildSql(v, await ItemGroup(), kc2))).State);
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table}"));
    }

    [PostgresFact]
    public async Task The_referenced_KC_account_is_locked_FOR_SHARE_so_it_cannot_be_deactivated_between_the_check_and_the_commit()
    {
        await PrepareIc();
        var kc = await Acct();
        await using var a = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Db));
        await using var b = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Db));
        await a.OpenAsync(); await b.OpenAsync();
        await using var txA = await a.BeginTransactionAsync();
        await using (var ins = new NpgsqlCommand(VerSql(Guid.NewGuid(), 1, kc), a, txA)) await ins.ExecuteNonQueryAsync();
        await using (var chk = new NpgsqlCommand("SET CONSTRAINTS ALL IMMEDIATE", a, txA)) await chk.ExecuteNonQueryAsync();   // the guard ran: the account row is share-locked by A
        await using (var timeout = new NpgsqlCommand("SET lock_timeout = '500ms'", b)) await timeout.ExecuteNonQueryAsync();
        await using var upd = new NpgsqlCommand($"UPDATE {Acc.Table} SET {Acc.IsActive} = false, {Acc.Revision} = {Acc.Revision} + 1, {Acc.UpdatedAtUtc} = now() WHERE {Acc.Id} = '{kc}'", b);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => upd.ExecuteNonQueryAsync());
        Assert.Equal("55P03", ex.SqlState);   // lock_not_available: the writer waits for the version transaction
        await txA.CommitAsync();
        Assert.Equal(1L, await InCompany<long>(Db, $"SELECT count(*) FROM {Acc.Table} WHERE {Acc.Id} = '{kc}' AND {Acc.IsActive}"));
    }

    [PostgresFact]
    public async Task A_group_row_equal_to_KC_added_to_a_committed_version_in_a_later_transaction_is_refused_at_commit()
    {
        await PrepareIc();
        var kc = await Acct(); var other = await Acct();
        var v = Guid.NewGuid();
        Assert.Equal((null, ""), await Tx(VerSql(v, 1, kc), ChildSql(v, await ItemGroup(), other)));
        var r = await Tx(ChildSql(v, await ItemGroup(), kc));
        Assert.Equal((Guard, "kc_equals_inventory_account"), (r.State, r.Message));
        Assert.Equal((null, ""), await Tx(ChildSql(v, await ItemGroup(), await Acct())));   // a legitimate later child still works
        Assert.Equal(2L, await InCompany<long>(Db, $"SELECT count(*) FROM {Grp.Table}"));
    }

    [PostgresFact]
    public async Task A_group_row_equal_to_KC_inserted_after_an_early_SET_CONSTRAINTS_IMMEDIATE_in_the_same_transaction_is_refused_at_commit()
    {
        await PrepareIc();
        var kc = await Acct();
        var v = Guid.NewGuid();
        var g = await ItemGroup();
        var r = await Tx(VerSql(v, 1, kc), "SET CONSTRAINTS ALL IMMEDIATE", ChildSql(v, g, kc));
        Assert.Equal((Guard, "kc_equals_inventory_account"), (r.State, r.Message));
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table}"));
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {Grp.Table}"));
    }

    [PostgresFact]
    public async Task Child_rows_of_a_version_without_KC_and_child_rows_with_other_accounts_are_unaffected_by_the_child_guard()
    {
        await PrepareIc();
        var v1 = Guid.NewGuid(); var v2 = Guid.NewGuid(); var shared = await Acct();
        Assert.Equal((null, ""), await Tx(VerSql(v1, 1, null), ChildSql(v1, await ItemGroup(), shared)));
        Assert.Equal((null, ""), await Tx(ChildSql(v1, await ItemGroup(), await Acct())));          // later child of a KC-less committed version
        Assert.Equal((null, ""), await Tx(VerSql(v2, 2, await Acct()), ChildSql(v2, await ItemGroup(), shared)));
        Assert.Equal(3L, await InCompany<long>(Db, $"SELECT count(*) FROM {Grp.Table}"));
    }

    [PostgresFact]
    public async Task The_guard_is_per_company_a_KC_of_one_company_never_judges_or_blocks_another()
    {
        await PrepareIc();
        var coA = Co;
        var kcA = await Acct();
        Assert.Equal((null, ""), await Save(kcA));
        // a second company: its own database, its own accounts; a version there with KC = that company's issue counter is refused there, and A's rows are untouched
        await PrepareIc();
        var coB = Co;
        Assert.NotEqual(coA.PhysicalDatabaseName, coB.PhysicalDatabaseName);
        Assert.Equal(Guard, (await Save(I)).State);
        Assert.Equal((null, ""), await Save(await Acct()));
        Assert.Equal(1L, await InCompany<long>(coA.PhysicalDatabaseName, $"SELECT count(*) FROM {Ver.Table} WHERE {Kc.AccountId} = '{kcA}'"));
        Assert.Equal(0L, await InCompany<long>(coB.PhysicalDatabaseName, $"SELECT count(*) FROM {Ver.Table} WHERE {Kc.AccountId} = '{kcA}'"));
    }

    [PostgresFact]
    public async Task Versions_stay_append_only_KC_is_never_updated_or_deleted_and_the_table_is_never_truncated()
    {
        await PrepareIc();
        var kc = await Acct();
        Assert.Equal((null, ""), await Save(kc));
        var other = await Acct();
        Assert.Equal(Guard, (await Tx($"UPDATE {Ver.Table} SET {Kc.AccountId} = '{other}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {Ver.Table} SET {Kc.AccountId} = NULL")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {Ver.Table}")).State);
        Assert.Contains((await Tx($"TRUNCATE {Ver.Table}")).State, new[] { Guard, "0A000" });
        Assert.Equal(kc, await InCompany<Guid>(Db, $"SELECT {Kc.AccountId} FROM {Ver.Table}"));
    }

    [PostgresFact]
    public async Task Two_versions_inserted_concurrently_keep_the_numbering_contiguous_and_unique_with_KC_set()
    {
        await PrepareIc();
        Assert.Equal((null, ""), await Save(await Acct()));   // version 1
        Guid kcA = await Acct(), kcB = await Acct();
        await using var a = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Db));
        await using var b = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Db));
        await a.OpenAsync(); await b.OpenAsync();
        await using var txA = await a.BeginTransactionAsync();
        await using (var ins = new NpgsqlCommand(VerSql(Guid.NewGuid(), 2, kcA), a, txA)) await ins.ExecuteNonQueryAsync();
        // B wants the same number: it waits on the unique index of A's uncommitted row
        var other = Task.Run(async () =>
        {
            await using var txB = await b.BeginTransactionAsync();
            try
            {
                await using var ins = new NpgsqlCommand(VerSql(Guid.NewGuid(), 2, kcB), b, txB);
                await ins.ExecuteNonQueryAsync();
                await txB.CommitAsync();
                return (string?)null;
            }
            catch (PostgresException ex) { return ex.SqlState; }
        });
        await Task.Delay(300);
        Assert.False(other.IsCompleted);
        await txA.CommitAsync();
        Assert.Equal("23505", await other);   // unique_violation: exactly one version 2
        Assert.Equal((null, ""), await Save(kcB));   // the loser retries with the next number (3)
        Assert.Equal("1,2,3", await InCompany<string>(Db, $"SELECT string_agg({Ver.VersionNo}::text, ',' ORDER BY {Ver.VersionNo}) FROM {Ver.Table}"));
    }
}

/// <summary>The pre-merge drill of fact 8 (plan S4d3-5): apply 0050 to a POPULATED database created at 0049, upgrade, rerun, and the previous build refuses a database that holds 0050.</summary>
public class IssueCounterMigrationDrillTests : IssueCounterTestBase
{
    /// <summary>Provisioning, migration or runtime-isolation suite: keeps the full product path (no template clone); see docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md section 8.</summary>
    protected override bool UseTemplateDatabases => false;
    private static IReadOnlyList<MigrationScript> UpTo49 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 49)];
    private static IReadOnlyList<MigrationScript> UpTo50 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 50)];   // the build of THIS slice: later migrations (0051) are applied by their own drill

    private string OldColumns => string.Join(", ", new[] { Ver.Id, Ver.VersionNo, Ver.CreatedBy, Ver.DefaultAccountId, Ver.ReceiptCounterAccountId, Ver.IssueCounterAccountId, Ver.GroupCount, Ver.ContentHash, Ver.AdjustmentCounterAccountId, Ver.ObligationAccountId, Ver.VarianceAccountId }
        .Select(c => $"COALESCE(v.{c}::text, '-')"));

    private Task<string> Digest() => InCompany<string>(Db, $"SELECT md5(string_agg(concat_ws('|', {OldColumns}), ',' ORDER BY v.{Ver.VersionNo})) FROM {Ver.Table} v");

    [PostgresFact]
    public async Task A_populated_0049_database_upgrades_to_0050_with_every_version_row_identical_the_rerun_is_a_noop_and_the_previous_build_is_refused()
    {
        await PrepareIc(UpTo49);
        Assert.Equal(49L, await InCompany<long>(Db, $"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM information_schema.columns WHERE table_name = '{Ver.Table}' AND column_name = '{Kc.AccountId}'"));   // the pre-0050 schema
        // populated: three versions saved by the previous build (the unreferenced columns of the old shape only); the first version references accounts, the others partly null
        foreach (var no in new long[] { 1, 2, 3 })
            Assert.Equal((null, ""), await Tx(no == 1 ? VerSql(Guid.NewGuid(), no, null, legacy: true) : VerSql(Guid.NewGuid(), no, null, adj: Guid.Empty, obl: Guid.Empty, vari: Guid.Empty, legacy: true)));
        var before = await Digest();
        var accountsBefore = await InCompany<long>(Db, $"SELECT count(*) FROM {Acc.Table}");

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo50).MigrateAsync(), o => o.CompanyId == Co.Id);

        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([50], outcome.Applied);
        Assert.Equal(before, await Digest());                                                                                                  // every pre-existing version row is identical
        Assert.Equal(3L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table}"));
        Assert.Equal(3L, await InCompany<long>(Db, $"SELECT count(*) FROM {Ver.Table} WHERE {Kc.AccountId} IS NULL"));                          // no backfill
        Assert.Equal(accountsBefore, await InCompany<long>(Db, $"SELECT count(*) FROM {Acc.Table}"));
        Assert.Equal(50L, await InCompany<long>(Db, $"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var checksums = await InCompany<string>(Db, $"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");
        // after the upgrade the guard works on the old data: a new version with a valid KC commits, one with KC = K is refused
        Assert.Equal((null, ""), await Save(await Acct()));
        Assert.Equal(Guard, (await Save(I)).State);

        // rerun is a no-op
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo50).MigrateAsync(), o => o.CompanyId == Co.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await InCompany<string>(Db, $"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0050) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo49).MigrateAsync(), o => o.CompanyId == Co.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(50L, await InCompany<long>(Db, $"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Co.Id))!.State);                                                      // never marked Failed or dropped
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Co, scripts: UpTo49).OpenAsync(Co.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}

/// <summary>The guard and the column as the REAL per-company runtime role (role-capable disposable cluster only): the role holds what the deferred guard needs (SELECT and the share lock on accounts) and nothing more.</summary>
public class IssueCounterRuntimeRoleTests : IssueCounterTestBase
{
    protected override bool RolesRequired => true;

    private CompanyRuntimeProvisioner Provisioner() => new(Configured(useRoleAdmin: true), Registry);

    [PostgresRoleFact]
    public async Task As_the_runtime_role_a_version_with_a_valid_KC_commits_a_violating_one_is_refused_at_commit_and_no_privilege_is_missing_or_added()
    {
        await PrepareIc();
        await Provisioner().GrantAsync(Co.Id);
        var role = CompanyRuntimeRole.NameFor(Db);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Co.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Db, credential.Username, credential.Password)) { Pooling = false };
        await using var rt = new NpgsqlConnection(cs.ConnectionString);
        await rt.OpenAsync();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal(1L, await InCompany<long>(Db, $"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{Ver.Table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}') AND privilege_type = 'INSERT'"));
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{Ver.Table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}') AND privilege_type NOT IN ('SELECT', 'INSERT')"));

        var kc = await Acct(); var group = await ItemGroup();
        var v1 = Guid.NewGuid();
        Assert.Equal((null, ""), await Commit(rt, VerSql(v1, 1, kc), ChildSql(v1, group, await Acct())));            // valid KC, children after the version row
        var v2 = Guid.NewGuid();
        Assert.Equal((Guard, "kc_equals_inventory_account"), await Commit(rt, VerSql(v2, 2, kc), ChildSql(v2, group, kc)));   // refused at commit, as the role
        Assert.Equal((Guard, "kc_equals_issue_counter"), await Commit(rt, VerSql(Guid.NewGuid(), 2, I)));
        Assert.Equal((null, ""), await Commit(rt, VerSql(Guid.NewGuid(), 2, null)));                                    // NULL KC unchanged
        Assert.Equal("42501", (await Commit(rt, $"UPDATE {Ver.Table} SET {Kc.AccountId} = NULL")).State);               // the role cannot update, delete or truncate the versions
        Assert.Equal("42501", (await Commit(rt, $"DELETE FROM {Ver.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"TRUNCATE {Ver.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"ALTER TABLE {Ver.Table} DISABLE TRIGGER {Kc.TrCommit}")).State);       // nor switch the guard off
    }
}
