using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using Ac = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using SRC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxRateSource;
using KND = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxRateKind;
using RATE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxSourcedRate;
using CLS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxAccountClassification;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Company migration 0081 (FX rate sources, sourced rates, rate kinds, monetary classification; reviews M-1, M-3) as the OWNER: the kind table decides the kind-dependent rules (no permanent CHECK), the confirmation evidence is immutable after the decision,
/// independent confirmation, one confirmed rate per currency, kind and date, the supersede order at commit, and the insert-only tables. One mutant (a trigger removed) per key guard.
/// </summary>
public class Chain0081FxRateSourceTests : ChainPgTestBase
{
    private const string Ccy = "USD";
    private readonly Guid maker = Guid.NewGuid(), checker = Guid.NewGuid();

    private static string InsSource(Guid id, string code = "CBJ") =>
        $"INSERT INTO {SRC.Table} ({SRC.Id}, {SRC.Code}, {SRC.NameAr}, {SRC.NameEn}, {SRC.Description}, {SRC.IsActive}, {SRC.Revision}, {SRC.CreatedBy}, {SRC.CreatedAtUtc}, {SRC.UpdatedAtUtc}) " +
        $"VALUES ('{id}', '{code}', 'مصدر', 'Source', NULL, true, 1, '{Guid.NewGuid()}', now(), now())";

    /// <summary>A proposed rate; a null source or evidence or a given estimate note builds the invalid shapes the guard must refuse.</summary>
    private string InsRate(Guid id, int kind, Guid? source, string rate = "0.7100000000", string date = "2026-03-31", string? evidence = "'EV-1'", string? estimateNote = null, int status = 1, Guid? by = null) =>
        $"INSERT INTO {RATE.Table} ({RATE.Id}, {RATE.CurrencyCode}, {RATE.Kind}, {RATE.Rate}, {RATE.EffectiveDate}, {RATE.SourceId}, {RATE.SourceReference}, {RATE.EvidenceReference}, {RATE.EstimateNote}, {RATE.EnteredBy}, {RATE.EnteredAtUtc}, {RATE.Status}, {RATE.Revision}) " +
        $"VALUES ('{id}', '{Ccy}', {kind}, {rate}, '{date}', {(source is null ? "NULL" : $"'{source}'")}, NULL, {evidence ?? "NULL"}, {(estimateNote is null ? "NULL" : $"'{estimateNote}'")}, '{by ?? maker}', now(), {status}, 1)";

    private string Decide(Guid id, int status, Guid by, long revision = 2, string? link = null, string note = "NULL", string at = "now()", string? superseder = null) =>
        $"UPDATE {RATE.Table} SET {RATE.Status} = {status}, {RATE.DecidedBy} = '{by}', {RATE.DecidedAtUtc} = {at}, {RATE.DecisionNote} = {note}, {RATE.ExchangeRateId} = {link ?? "NULL"}, {RATE.SupersededBy} = {(superseder is null ? "NULL" : $"'{superseder}'")}, {RATE.Revision} = {revision} WHERE {RATE.Id} = '{id}'";

    private async Task<Guid> Source()
    {
        var id = Guid.NewGuid();
        await Committed(InsSource(id, "S" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()));
        return id;
    }

    private async Task<Guid> Proposed(int kind, string date = "2026-03-31", string rate = "0.7100000000")
    {
        var id = Guid.NewGuid();
        await Committed(InsRate(id, kind, kind == 3 ? null : await Source(), rate: rate, date: date, estimateNote: kind == 3 ? "method" : null));
        return id;
    }

    [PostgresFact]
    public async Task F82_01_a_rate_source_keeps_its_code_and_stamps_advances_by_one_revision_and_is_never_deleted()
    {
        await PrepareInventory();
        var id = Guid.NewGuid();
        await Committed(InsSource(id));
        await Refused(Check, null, InsSource(Guid.NewGuid(), "cbj"));   // the code pattern
        await Refused(Unique, null, InsSource(Guid.NewGuid()));
        await Refused(Guard, "code and creation", $"UPDATE {SRC.Table} SET {SRC.Code} = 'OTHER', {SRC.Revision} = 2 WHERE {SRC.Id} = '{id}'");
        await Refused(Guard, "advances by one", $"UPDATE {SRC.Table} SET {SRC.NameEn} = 'x', {SRC.Revision} = 3 WHERE {SRC.Id} = '{id}'");
        await Committed($"UPDATE {SRC.Table} SET {SRC.NameEn} = 'Central bank', {SRC.IsActive} = false, {SRC.Revision} = 2, {SRC.UpdatedAtUtc} = now() WHERE {SRC.Id} = '{id}'");
        await Refused(Guard, "never deleted", $"DELETE FROM {SRC.Table} WHERE {SRC.Id} = '{id}'");
        await Refused(Guard, "rate sources are never deleted", $"TRUNCATE {SRC.Table} CASCADE");
        await Off(SRC.Table, SRC.TrDelete);   // mutant
        await Committed($"DELETE FROM {SRC.Table} WHERE {SRC.Id} = '{id}'");
    }

    [PostgresFact]
    public async Task F82_02_the_three_rate_kinds_are_seeded_insert_only_and_referenced_by_a_foreign_key_so_a_new_kind_is_a_new_row()
    {
        await PrepareInventory();
        Assert.Equal("1:spot:true:false|2:closing:false:false|3:estimated:false:true",
            string.Join("|", await Rows($"SELECT {KND.Code}::text || ':' || {KND.NameEn} || ':' || {KND.FeedsPostingRate}::text || ':' || {KND.IsEstimate}::text FROM {KND.Table} ORDER BY {KND.Code}")));
        await Refused(Guard, "never changed", $"UPDATE {KND.Table} SET {KND.NameEn} = 'x' WHERE {KND.Code} = 1");
        await Refused(Guard, "never changed", $"DELETE FROM {KND.Table} WHERE {KND.Code} = 3");
        await Refused(Guard, "rate kinds are never changed", $"TRUNCATE {KND.Table} CASCADE");
        await Refused(ForeignKey, null, InsRate(Guid.NewGuid(), 9, await Source()));   // an unknown kind
        await Committed($"INSERT INTO {KND.Table} ({KND.Code}, {KND.NameEn}, {KND.FeedsPostingRate}, {KND.IsEstimate}) VALUES (4, 'average', false, false)");   // widening needs no DROP
        await Committed(InsRate(Guid.NewGuid(), 4, await Source()));
        await Off(KND.Table, KND.TrUpdate);   // mutant
        await Committed($"UPDATE {KND.Table} SET {KND.NameEn} = 'x' WHERE {KND.Code} = 1");
    }

    [PostgresFact]
    public async Task F82_03_a_rate_is_proposed_first_and_the_kind_table_decides_source_evidence_and_estimate_note()
    {
        await PrepareInventory();
        var src = await Source();
        await Committed(InsRate(Guid.NewGuid(), 1, src), InsRate(Guid.NewGuid(), 2, src, date: "2026-03-30"), InsRate(Guid.NewGuid(), 3, null, date: "2026-03-29", estimateNote: "method"));
        await Refused(Guard, "proposed first", InsRate(Guid.NewGuid(), 1, src, status: 2));
        await Refused(Guard, "observed rate needs", InsRate(Guid.NewGuid(), 2, null));   // no source
        await Refused(Guard, "observed rate needs", InsRate(Guid.NewGuid(), 2, src, evidence: null));
        await Refused(Guard, "observed rate needs", InsRate(Guid.NewGuid(), 1, src, estimateNote: "an estimate"));
        await Refused(Guard, "estimated rate needs", InsRate(Guid.NewGuid(), 3, null));   // no note
        await Refused(Guard, "estimated rate needs", InsRate(Guid.NewGuid(), 3, null, evidence: null, estimateNote: "m"));
        await Refused(Check, null, InsRate(Guid.NewGuid(), 1, src, rate: "0", date: "2026-02-01"));
        // mutant: the row trigger removed accepts the observed rate without a source
        await Off(RATE.Table, RATE.TrRow);
        await Committed(InsRate(Guid.NewGuid(), 2, null, date: "2026-01-01"));
    }

    [PostgresFact]
    public async Task F82_04_a_decision_needs_an_independent_decider_database_time_and_the_confirmation_evidence_never_changes_afterwards()
    {
        await PrepareInventory();
        var closing = await Proposed(2);
        await Refused(Check, null, Decide(closing, 2, maker));   // the enterer cannot confirm (maker-checker)
        await Refused(Guard, "decision time", Decide(closing, 2, checker, at: "now() + interval '1 hour'"));
        await Refused(Guard, "decision time", Decide(closing, 2, checker, at: "now() - interval '1 day'"));   // before the entry
        await Refused(Guard, "exactly when", Decide(closing, 2, checker, link: "12345"));   // a closing rate links no posting rate
        await Refused(Check, null, Decide(closing, 4, checker, note: "NULL"));   // a rejection needs a note
        await Committed(Decide(closing, 2, checker, note: "'verified'"));
        // M-3: who, when and the note of a decided rate never change; a decision is not repeated
        await Refused(Guard, "never changes", $"UPDATE {RATE.Table} SET {RATE.DecisionNote} = 'edited', {RATE.Revision} = 3 WHERE {RATE.Id} = '{closing}'");
        await Refused(Guard, "never changes", $"UPDATE {RATE.Table} SET {RATE.DecidedBy} = '{Guid.NewGuid()}', {RATE.Revision} = 3 WHERE {RATE.Id} = '{closing}'");
        await Refused(Guard, "never changes", $"UPDATE {RATE.Table} SET {RATE.DecidedAtUtc} = now(), {RATE.Revision} = 3 WHERE {RATE.Id} = '{closing}'");
        await Refused(Guard, "not allowed", $"UPDATE {RATE.Table} SET {RATE.Status} = 2, {RATE.Revision} = 3 WHERE {RATE.Id} = '{closing}'");   // re-decide
        await Refused(Guard, "not allowed", $"UPDATE {RATE.Table} SET {RATE.Status} = 4, {RATE.Revision} = 3 WHERE {RATE.Id} = '{closing}'");
        await Refused(Guard, "never changes", $"UPDATE {RATE.Table} SET {RATE.Rate} = 9, {RATE.Revision} = 3 WHERE {RATE.Id} = '{closing}'");   // the content
        await Refused(Guard, "never deleted", $"DELETE FROM {RATE.Table} WHERE {RATE.Id} = '{closing}'");
        await Refused(Guard, "sourced rates are never deleted", $"TRUNCATE {RATE.Table} CASCADE");
        // a rejected rate stays rejected
        var other = await Proposed(2, date: "2026-04-30");
        await Committed(Decide(other, 4, checker, note: "'no evidence'"));
        await Refused(Guard, "not allowed", $"UPDATE {RATE.Table} SET {RATE.Status} = 2, {RATE.Revision} = 3 WHERE {RATE.Id} = '{other}'");
        // one confirmed rate per currency, kind and date
        var duplicate = await Proposed(2);
        await Refused(Unique, null, Decide(duplicate, 2, checker));
        // mutant: the row trigger removed lets the evidence be rewritten
        await Off(RATE.Table, RATE.TrRow);
        await Committed($"UPDATE {RATE.Table} SET {RATE.DecisionNote} = 'edited', {RATE.Revision} = 3 WHERE {RATE.Id} = '{closing}'");
    }

    [PostgresFact]
    public async Task F82_05_a_superseded_rate_needs_a_confirmed_superseder_of_the_same_currency_kind_and_date_at_commit_in_the_documented_order()
    {
        await PrepareInventory();
        var old = await Proposed(2);
        await Committed(Decide(old, 2, checker));
        var next = await Proposed(2, rate: "0.7200000000");
        var weak = await Proposed(2, rate: "0.7300000000");
        var otherDate = await Proposed(2, date: "2026-04-30");
        await Refused(Guard, "supersede itself", $"UPDATE {RATE.Table} SET {RATE.Status} = 3, {RATE.SupersededBy} = '{old}', {RATE.Revision} = 3 WHERE {RATE.Id} = '{old}'");
        // a proposed (not confirmed) superseder fails at COMMIT
        await Refused(Guard, "confirmed superseding", $"UPDATE {RATE.Table} SET {RATE.Status} = 3, {RATE.SupersededBy} = '{weak}', {RATE.Revision} = 3 WHERE {RATE.Id} = '{old}'");
        // a confirmed superseder of another date fails at COMMIT
        await Committed(Decide(otherDate, 2, checker));
        await Refused(Guard, "confirmed superseding", $"UPDATE {RATE.Table} SET {RATE.Status} = 3, {RATE.SupersededBy} = '{otherDate}', {RATE.Revision} = 3 WHERE {RATE.Id} = '{old}'");
        // the documented order in one transaction: the old rate 2 to 3 first, then the new rate 1 to 2
        await Committed($"UPDATE {RATE.Table} SET {RATE.Status} = 3, {RATE.SupersededBy} = '{next}', {RATE.Revision} = 3 WHERE {RATE.Id} = '{old}'", Decide(next, 2, checker));
        Assert.Equal(3, await Sql<int>($"SELECT {RATE.Status}::int FROM {RATE.Table} WHERE {RATE.Id} = '{old}'"));
        Assert.Equal(2, await Sql<int>($"SELECT {RATE.Status}::int FROM {RATE.Table} WHERE {RATE.Id} = '{next}'"));
        // mutant: the deferred trigger removed accepts the unconfirmed superseder
        var fresh = await Proposed(2, date: "2026-05-31");
        await Committed(Decide(fresh, 2, checker));
        await Sql($"DROP TRIGGER {RATE.TrSupersede} ON {RATE.Table}");
        await Committed($"UPDATE {RATE.Table} SET {RATE.Status} = 3, {RATE.SupersededBy} = '{weak}', {RATE.Revision} = 3 WHERE {RATE.Id} = '{fresh}'");
    }

    [PostgresFact]
    public async Task F82_06_a_spot_rate_links_exactly_the_posting_rate_of_its_currency_rate_and_date_once_at_confirmation()
    {
        await PrepareInventory();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Ok(await Svc.PutSettingsAsync(Admin.Id, Company.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC")));
        foreach (var (code, isBase) in new[] { ("JOD", true), ("USD", false) })
            await Sql($"INSERT INTO {Cc.Table} ({Cc.Code}, {Cc.IsBase}, {Cc.Enabled}, {Cc.Revision}, {Cc.UpdatedAtUtc}) VALUES ('{code}', {(isBase ? "true" : "false")}, true, 1, now())");
        var posting = Ok(await new ExchangeRateService(Resolver, tx, Clock).EnterAsync(Admin.Id, Company.Id, 0, new ExchangeRateInput(Ccy, 0.71m, new DateOnly(2026, 1, 1), null)));
        var spot = await Proposed(1, date: "2026-01-01");
        await Refused(Guard, "exactly when", Decide(spot, 2, checker));   // a spot rate must link its posting rate
        await Refused(Guard, "linked posting rate", Decide(spot, 2, checker, link: (posting.Id + 1000).ToString()));
        var wrong = await Proposed(1, date: "2026-01-02", rate: "0.7100000000");   // another date
        await Refused(Guard, "linked posting rate", Decide(wrong, 2, checker, link: posting.Id.ToString()));
        await Committed(Decide(spot, 2, checker, link: posting.Id.ToString()));
        var twin = await Proposed(1, date: "2026-01-01", rate: "0.7100000000");
        await Refused(Unique, null, Decide(twin, 2, checker, link: posting.Id.ToString()));   // the link is unique (and one confirmed spot per day)
        await Refused(Guard, "not allowed", $"UPDATE {RATE.Table} SET {RATE.ExchangeRateId} = NULL, {RATE.Revision} = 3 WHERE {RATE.Id} = '{spot}'");
    }

    [PostgresFact]
    public async Task F82_07_an_account_classification_is_an_independent_approval_written_once()
    {
        await PrepareInventory();
        await Sql($"INSERT INTO {Ac.Table} ({Ac.Code}, {Ac.NameEn}, {Ac.ParentId}, {Ac.Type}, {Ac.Nature}, {Ac.Statement}, {Ac.IsGroup}, {Ac.IsActive}, {Ac.Revision}, {Ac.CreatedAtUtc}, {Ac.UpdatedAtUtc}) VALUES ('CLS1', 'x', NULL, 1, 1, 1, false, true, 1, now(), now())");
        var account = await Sql<Guid>($"SELECT {Ac.Id} FROM {Ac.Table} WHERE {Ac.Code} = 'CLS1'");
        string Ins(Guid acct, Guid proposer, Guid approver, string from = "2026-01-01", int cls = 1) =>
            $"INSERT INTO {CLS.Table} ({CLS.AccountId}, {CLS.EffectiveFrom}, {CLS.Classification}, {CLS.Basis}, {CLS.ProposedBy}, {CLS.ApprovedBy}, {CLS.ApprovedAtUtc}) VALUES ('{acct}', '{from}', {cls}, 'policy', '{proposer}', '{approver}', now())";
        await Refused(Check, null, Ins(account, maker, maker));   // approver equals proposer
        await Refused(Check, null, Ins(account, maker, checker, cls: 3));
        await Refused(ForeignKey, null, Ins(Guid.NewGuid(), maker, checker));
        await Committed(Ins(account, maker, checker));
        await Committed(Ins(account, maker, checker, from: "2026-07-01", cls: 2));   // a change is a new row with a later date
        await Refused(Unique, null, Ins(account, maker, checker));
        await Refused(Guard, "written once", $"UPDATE {CLS.Table} SET {CLS.Basis} = 'x' WHERE {CLS.AccountId} = '{account}'");
        await Refused(Guard, "written once", $"DELETE FROM {CLS.Table} WHERE {CLS.AccountId} = '{account}'");
        await Refused(Guard, "account classification", $"TRUNCATE {CLS.Table} CASCADE");
        await Off(CLS.Table, CLS.TrUpdate);   // mutant
        await Committed($"UPDATE {CLS.Table} SET {CLS.Basis} = 'x' WHERE {CLS.AccountId} = '{account}'");
    }

    private async Task<List<string>> Rows(string sql)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<string>();
        while (await r.ReadAsync()) list.Add(r.GetString(0));
        return list;
    }
}

/// <summary>Company migration 0081 as the REAL runtime role (role-capable cluster only): the column UPDATE lists pinned by the patch.</summary>
public class Chain0081FxRateSourceRuntimeRoleTests : ChainPgTestBase
{
    protected override bool RolesRequired => true;

    [PostgresRoleFact]
    public async Task F82_R1_the_runtime_role_updates_only_the_decision_columns_of_a_sourced_rate_and_never_deletes_or_touches_the_kind_and_classification_tables()
    {
        await PrepareInventory();
        await using var rt = await AsRuntime();
        await AssertGrants(rt);
        var src = Guid.NewGuid();
        var rate = Guid.NewGuid();
        var maker = Guid.NewGuid();
        var checker = Guid.NewGuid();
        Assert.Equal((null, null), await RunOn(rt,
            $"INSERT INTO {SRC.Table} ({SRC.Id}, {SRC.Code}, {SRC.NameAr}, {SRC.NameEn}, {SRC.Description}, {SRC.IsActive}, {SRC.Revision}, {SRC.CreatedBy}, {SRC.CreatedAtUtc}, {SRC.UpdatedAtUtc}) VALUES ('{src}', 'RT1', 'م', 'S', NULL, true, 1, '{maker}', now(), now())",
            $"INSERT INTO {RATE.Table} ({RATE.Id}, {RATE.CurrencyCode}, {RATE.Kind}, {RATE.Rate}, {RATE.EffectiveDate}, {RATE.SourceId}, {RATE.EvidenceReference}, {RATE.EnteredBy}, {RATE.EnteredAtUtc}, {RATE.Status}, {RATE.Revision}) VALUES ('{rate}', '{"USD"}', 2, 0.7, '2026-03-31', '{src}', 'EV', '{maker}', now(), 1, 1)"));
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {RATE.Table} SET {RATE.Rate} = 0.8 WHERE {RATE.Id} = '{rate}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {RATE.Table} SET {RATE.EnteredBy} = '{checker}' WHERE {RATE.Id} = '{rate}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {SRC.Table} SET {SRC.Code} = 'X' WHERE {SRC.Id} = '{src}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {RATE.Table} WHERE {RATE.Id} = '{rate}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {KND.Table} SET {KND.NameEn} = 'x' WHERE {KND.Code} = 1")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"INSERT INTO {KND.Table} ({KND.Code}, {KND.NameEn}, {KND.FeedsPostingRate}, {KND.IsEstimate}) VALUES (7, 'x', false, false)")).State);   // the kind table is read-only for the runtime role
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {CLS.Table} SET {CLS.Basis} = 'x'")).State);
        Assert.Equal((null, null), await RunOn(rt, $"UPDATE {RATE.Table} SET {RATE.Status} = 2, {RATE.DecidedBy} = '{checker}', {RATE.DecidedAtUtc} = now(), {RATE.Revision} = 2 WHERE {RATE.Id} = '{rate}'"));
        Assert.Equal((null, null), await RunOn(rt, $"UPDATE {SRC.Table} SET {SRC.NameEn} = 'N', {SRC.Revision} = 2, {SRC.UpdatedAtUtc} = now() WHERE {SRC.Id} = '{src}'"));
    }
}
