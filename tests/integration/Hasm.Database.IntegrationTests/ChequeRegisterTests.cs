using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using Ac = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using C = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque;
using T = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeTransition;
using P = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequePolicyVersion;
using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeRule;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.19 slices b and c: the cheque register, its transitions, audit, idempotency and the inert per-company policy (company migration of tools/schema/company-0071-cheque-register.cjs; owner-authorized 2026-12-11: the run
/// applies the body-identical copy generated as 0067). NOTHING POSTS: the tests prove which tables a cheque operation writes. The state machine is proven in the service AND directly in PostgreSQL (raw SQL that bypasses the service).
/// Disposable cluster only.
/// </summary>
public class ChequeRegisterTests : CommercialTestBase
{
    private const string Guard = "P0001", Check = "23514", Unique = "23505";
    private ChequeRegisterService Svc = null!;
    private ChequePolicyService Pol = null!;
    private Guid branch, party;
    private int seq;

    private async Task PrepareCheques()
    {
        await Prepare();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Svc = new ChequeRegisterService(Resolver, tx, Clock);
        Pol = new ChequePolicyService(Resolver, tx, Clock);
        branch = await NewBranchId("CQ1"); party = await NewCustomerId("CQC1");
    }

    private ChequeInput Input(ChequeDirection dir = ChequeDirection.Incoming, string? number = null, string? key = null, decimal amount = 150.5m) =>
        new(dir, branch, "National Bank", number ?? $"CHQ-{++seq:0000}", party, "JOD", amount, new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1), key ?? $"reg-key-{seq:0000}x");

    private async Task<ChequeView> New(ChequeDirection dir = ChequeDirection.Incoming) => Ok(await Svc.RegisterAsync(Admin.Id, Company.Id, Input(dir)));
    private int keyN;
    private ChequeTransitionInput To(ChequeState s, string? key = null, string? note = null) => new(s, note, key ?? $"trn-key-{++keyN:0000}x");
    private async Task<ChequeView> Move(ChequeView c, ChequeState s) => Ok(await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(s))).Cheque;
    private Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");
    private Task<long> Rows(string table) => Sql<long>($"SELECT count(*) FROM {table}");

    private async Task<Dictionary<string, long>> Footprint()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT c.relname, (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %I', c.relname), false, true, '')))[1]::text::bigint " +
            "FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE s.nspname = 'public' AND c.relkind = 'r' ORDER BY 1", conn);
        var map = new Dictionary<string, long>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) map[r.GetString(0)] = r.GetInt64(1);
        return map;
    }

    private async Task<Guid> Gl(string code, bool group = false, bool active = true)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {Ac.Table} ({Ac.Id}, {Ac.Code}, {Ac.NameEn}, {Ac.Type}, {Ac.Nature}, {Ac.Statement}, {Ac.IsGroup}, {Ac.IsActive}, {Ac.CurrencyPolicy}, {Ac.CurrencyCode}, {Ac.Revision}, {Ac.CreatedAtUtc}, {Ac.UpdatedAtUtc}) " +
            $"VALUES ('{id}', '{code}', 'gl {code}', 1, 1, 1, {(group ? "true" : "false")}, {(active ? "true" : "false")}, 1, NULL, 1, now(), now())");
        return id;
    }

    [PostgresFact]
    public async Task A_cheque_is_registered_in_the_portfolio_with_one_audit_event_and_nothing_but_the_register_and_the_audit_trail_is_written()
    {
        await PrepareCheques();
        var before = await Footprint();
        var c = await New();
        var after = await Footprint();
        Assert.Equal(ChequeState.Portfolio, c.State); Assert.Equal(1, c.Revision); Assert.Equal(ChequeDirection.Incoming, c.Direction); Assert.Equal(150.5m, c.Amount); Assert.Equal("JOD", c.CurrencyCode);
        Assert.Equal(1, await Events(ChequeAuditEvents.Registered));
        var registerWrites = Changed(before, after);
        // the reference: what ANY audited mutation writes besides its own table (the audit trail and its bookkeeping), measured with an unrelated policy write
        var b2 = await Footprint();
        Ok(await Pol.PutAsync(Admin.Id, Company.Id, new ChequePolicyInput(false, null, null, null, null, "probe", "probe-key-0001")));
        var policyWrites = Changed(b2, await Footprint());
        Assert.Contains(C.Table, registerWrites); Assert.Contains(P.Table, policyWrites);
        Assert.Equal(policyWrites.Where(n => n != P.Table).Order(), registerWrites.Where(n => n != C.Table).Order());   // the register, the audit trail and its bookkeeping only: no journal, stock, party or bank table moved
        Assert.Equal(0, await Rows(T.Table));
    }

    private static List<string> Changed(Dictionary<string, long> before, Dictionary<string, long> after) =>
        after.Where(kv => !before.TryGetValue(kv.Key, out var b) || b != kv.Value).Select(kv => kv.Key).ToList();

    [PostgresFact]
    public async Task Registration_is_idempotent_validated_and_refuses_a_duplicate_identity()
    {
        await PrepareCheques();
        var input = Input(number: "DUP-1", key: "idem-key-0001");
        var a = Ok(await Svc.RegisterAsync(Admin.Id, Company.Id, input));
        var again = Ok(await Svc.RegisterAsync(Admin.Id, Company.Id, input));
        Assert.True(again.Replayed); Assert.Equal(a.Id, again.Id); Assert.Equal(1, await Rows(C.Table)); Assert.Equal(1, await Events(ChequeAuditEvents.Registered));
        Assert.Equal("idempotency_key_reused", (await Svc.RegisterAsync(Admin.Id, Company.Id, input with { Amount = 151m })).Code);
        Assert.Equal("duplicate_cheque", (await Svc.RegisterAsync(Admin.Id, Company.Id, input with { IdempotencyKey = "idem-key-0002" })).Code);
        // the same number at another bank or the other direction is another cheque
        Ok(await Svc.RegisterAsync(Admin.Id, Company.Id, input with { BankName = "Other Bank", IdempotencyKey = "idem-key-0003" }));
        Ok(await Svc.RegisterAsync(Admin.Id, Company.Id, input with { Direction = ChequeDirection.Outgoing, IdempotencyKey = "idem-key-0004" }));
        Assert.Equal(3, await Rows(C.Table));
        var badInputs = new[] { input with { Amount = 0 }, input with { Amount = -1 }, input with { Amount = 1.1234567m }, input with { DueDate = new DateOnly(2026, 2, 1) }, input with { BankName = " " }, input with { ChequeNumber = null },
                     input with { CurrencyCode = "JO" }, input with { IdempotencyKey = "short" }, input with { Direction = null }, input with { BranchId = null }, input with { Direction = (ChequeDirection)9 }};
        for (var i = 0; i < badInputs.Length; i++)
        {
            var bad = await Svc.RegisterAsync(Admin.Id, Company.Id, badInputs[i].IdempotencyKey == "short" ? badInputs[i] : badInputs[i] with { IdempotencyKey = $"bad-key-{++seq:0000}x" });
            Assert.True(bad.Status == ConfigStatus.Invalid, $"case {i}: {bad.Status} {bad.Code}");
        }
        Assert.Equal("branch_not_found", (await Svc.RegisterAsync(Admin.Id, Company.Id, Input() with { BranchId = Guid.NewGuid() })).Code);
        Assert.Equal("party_not_found", (await Svc.RegisterAsync(Admin.Id, Company.Id, Input() with { PartyId = Guid.NewGuid() })).Code);
        Assert.Equal("currency_not_enabled", (await Svc.RegisterAsync(Admin.Id, Company.Id, Input() with { CurrencyCode = "EUR" })).Code);
        Assert.Equal(3, await Rows(C.Table));
    }

    [PostgresFact]
    public async Task An_incoming_cheque_follows_the_proposed_table_and_every_terminal_state_refuses_every_move_with_audit_and_log()
    {
        await PrepareCheques();
        var c = await New();
        c = await Move(c, ChequeState.Deposited); c = await Move(c, ChequeState.UnderCollection); c = await Move(c, ChequeState.Collected);
        Assert.Equal(4, c.Revision); Assert.Equal(ChequeState.Collected, c.State);
        var log = await Svc.TransitionsAsync(Company.Id, c.Id);
        Assert.Equal([(ChequeState.Portfolio, ChequeState.Deposited), (ChequeState.Deposited, ChequeState.UnderCollection), (ChequeState.UnderCollection, ChequeState.Collected)], log.Select(t => (t.FromState, t.ToState)));
        Assert.Equal(3, await Events(ChequeAuditEvents.Transitioned));
        foreach (var s in Enum.GetValues<ChequeState>())
            Assert.Equal(s == ChequeState.Endorsed ? "endorsement_not_supported" : "illegal_transition", (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(s))).Code);
        // the other terminal states
        var returned = await Move(await Move(await New(), ChequeState.Deposited), ChequeState.Returned);
        var cancelled = await Move(await New(), ChequeState.Cancelled);
        foreach (var t in new[] { returned, cancelled })
            foreach (var s in Enum.GetValues<ChequeState>()) Assert.False((await Svc.TransitionAsync(Admin.Id, Company.Id, t.Id, t.Revision, To(s))).IsOk);
        // a deposit may be collected or returned directly, a portfolio cheque cannot be collected
        Assert.True((await Svc.TransitionAsync(Admin.Id, Company.Id, (await New()).Id, 1, To(ChequeState.Collected))).Code == "illegal_transition");
        Assert.Equal(ChequeState.Collected, (await Move(await Move(await New(), ChequeState.Deposited), ChequeState.Collected)).State);
        Assert.Equal(3 + 2 + 1 + 2, await Events(ChequeAuditEvents.Transitioned));
    }

    [PostgresFact]
    public async Task An_outgoing_cheque_is_cleared_or_cancelled_only_and_cannot_be_deposited()
    {
        await PrepareCheques();
        var o = await New(ChequeDirection.Outgoing);
        foreach (var s in new[] { ChequeState.Deposited, ChequeState.UnderCollection, ChequeState.Returned, ChequeState.Endorsed })
            Assert.False((await Svc.TransitionAsync(Admin.Id, Company.Id, o.Id, o.Revision, To(s))).IsOk);
        Assert.Equal(ChequeState.Collected, (await Move(o, ChequeState.Collected)).State);
        Assert.Equal(ChequeState.Cancelled, (await Move(await New(ChequeDirection.Outgoing), ChequeState.Cancelled)).State);
    }

    [PostgresFact]
    public async Task Endorsement_is_refused_from_every_state_by_the_service_and_cannot_exist_in_PostgreSQL()
    {
        await PrepareCheques();
        foreach (var dir in new[] { ChequeDirection.Incoming, ChequeDirection.Outgoing })
        {
            var c = await New(dir);
            Assert.Equal("endorsement_not_supported", (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(ChequeState.Endorsed))).Code);
            var steps = dir == ChequeDirection.Incoming ? new[] { ChequeState.Deposited, ChequeState.UnderCollection } : [];
            foreach (var s in steps) { c = await Move(c, s); Assert.Equal("endorsement_not_supported", (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(ChequeState.Endorsed))).Code); }
        }
        var raw = await New();
        Assert.Contains(await Fails($"UPDATE {C.Table} SET {C.State} = 6, {C.Revision} = {C.Revision} + 1 WHERE {C.Id} = '{raw.Id}'"), new[] { Guard, Check });   // the rule function (guard) and the state CHECK both refuse it
        Assert.Contains(await Fails($"INSERT INTO {T.Table} ({T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.IdempotencyKey}, {T.PayloadHash}, {T.ActorId}, {T.OccurredAtUtc}, {T.TxId}) VALUES ('{Guid.NewGuid()}', '{raw.Id}', 0, 6, 'raw-key-0001', '{new string('a', 64)}', '{Admin.Id}', now(), 0)"), new[] { Guard, Check });
        Assert.False(await Sql<bool>($"SELECT {R.FnCanTransition}(1::smallint, 0::smallint, 6::smallint) OR {R.FnCanTransition}(2::smallint, 0::smallint, 6::smallint) OR {R.FnCanTransition}(1::smallint, 1::smallint, 6::smallint) OR {R.FnCanTransition}(1::smallint, 2::smallint, 6::smallint)"));
    }

    [PostgresFact]
    public async Task The_SQL_rule_function_equals_the_C_sharp_state_machine_for_every_direction_and_state_pair()
    {
        await PrepareCheques();
        foreach (var dir in Enum.GetValues<ChequeDirection>())
            foreach (var from in Enum.GetValues<ChequeState>())
                foreach (var to in Enum.GetValues<ChequeState>())
                    Assert.Equal(ChequeStateMachine.CanTransition(dir, from, to, true), await Sql<bool>($"SELECT {R.FnCanTransition}({(int)dir + 1}::smallint, {(int)from}::smallint, {(int)to}::smallint)"));
        Assert.False(await Sql<bool>($"SELECT {R.FnCanTransition}(3::smallint, 0::smallint, 1::smallint)"));
    }

    [PostgresFact]
    public async Task PostgreSQL_refuses_every_illegal_change_that_bypasses_the_service()
    {
        await PrepareCheques();
        var c = await New();
        var raw = (string key, int from, int to) => $"INSERT INTO {T.Table} ({T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.IdempotencyKey}, {T.PayloadHash}, {T.ActorId}, {T.OccurredAtUtc}, {T.TxId}) VALUES ('{Guid.NewGuid()}', '{c.Id}', {from}, {to}, '{key}', '{new string('a', 64)}', '{Admin.Id}', now(), 0)";
        Assert.Equal(Guard, await Fails($"UPDATE {C.Table} SET {C.State} = 1, {C.Revision} = {C.Revision} + 1 WHERE {C.Id} = '{c.Id}'"));          // a state change with no transition record
        Assert.Equal(Guard, await Fails(raw("raw-key-0001", 0, 3)));                                                                                  // incoming portfolio -> collected is not in the table
        Assert.Equal(Guard, await Fails(raw("raw-key-0002", 1, 2)));                                                                                  // does not leave the current state
        Assert.Equal(Guard, await Fails(raw("raw-key-0003", 0, 1) + $"; UPDATE {C.Table} SET {C.State} = 1, {C.Revision} = {C.Revision} + 5 WHERE {C.Id} = '{c.Id}'"));   // the revision advances by exactly one
        Assert.Equal(Guard, await Fails(raw("raw-key-0004", 0, 1) + $"; UPDATE {C.Table} SET {C.State} = 5, {C.Revision} = {C.Revision} + 1 WHERE {C.Id} = '{c.Id}'"));   // the cheque moves to another state than the record names
        Assert.Equal(Guard, await Fails($"UPDATE {C.Table} SET {C.Amount} = 1, {C.Revision} = {C.Revision} + 1 WHERE {C.Id} = '{c.Id}'"));          // nothing but the state changes
        Assert.Equal(Guard, await Fails($"UPDATE {C.Table} SET {C.ChequeNumber} = 'X-1' WHERE {C.Id} = '{c.Id}'"));
        Assert.Equal(Guard, await Fails($"DELETE FROM {C.Table} WHERE {C.Id} = '{c.Id}'"));
        Assert.Equal(Guard, await Fails($"TRUNCATE {C.Table} CASCADE"));
        Assert.Equal(Guard, await Fails($"INSERT INTO {C.Table} ({C.Id}, {C.Direction}, {C.State}, {C.BranchId}, {C.BankName}, {C.ChequeNumber}, {C.CurrencyCode}, {C.Amount}, {C.IssueDate}, {C.DueDate}, {C.Revision}, {C.IdempotencyKey}, {C.PayloadHash}, {C.CreatedBy}, {C.CreatedAtUtc}, {C.UpdatedAtUtc}) " +
            $"VALUES ('{Guid.NewGuid()}', 1, 3, '{branch}', 'B', 'N-1', 'JOD', 1, '2026-03-01', '2026-03-02', 1, 'rawinsert-1', '{new string('a', 64)}', '{Admin.Id}', now(), now())"));   // a cheque is born in the portfolio
        // the legal pair in one transaction goes through, and then the record is append-only and a state is left once
        Assert.Null(await Fails(raw("raw-key-0005", 0, 1) + $"; UPDATE {C.Table} SET {C.State} = 1, {C.Revision} = {C.Revision} + 1 WHERE {C.Id} = '{c.Id}'"));
        Assert.Equal(Guard, await Fails(raw("raw-key-0006", 0, 5)));
        var tid = await Sql<Guid>($"SELECT {T.Id} FROM {T.Table} WHERE {T.ChequeId} = '{c.Id}'");
        Assert.Equal(Guard, await Fails($"UPDATE {T.Table} SET {T.Note} = 'x' WHERE {T.Id} = '{tid}'"));
        Assert.Equal(Guard, await Fails($"DELETE FROM {T.Table} WHERE {T.Id} = '{tid}'"));
        Assert.Equal(Guard, await Fails($"TRUNCATE {T.Table}"));
        Assert.Equal(Unique, await Fails(raw("raw-key-0005", 1, 2)));   // the (cheque, key) pair is unique even for a legal move
    }

    [PostgresFact]
    public async Task A_transition_is_idempotent_fenced_by_the_revision_and_never_repeats_a_deposit_or_a_collection()
    {
        await PrepareCheques();
        var c = await New();
        Assert.Equal(ConfigStatus.PreconditionRequired, (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, null, To(ChequeState.Deposited))).Status);
        Assert.Equal(ConfigStatus.PreconditionFailed, (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 7, To(ChequeState.Deposited))).Status);
        Assert.Equal(ConfigStatus.NotFound, (await Svc.TransitionAsync(Admin.Id, Company.Id, Guid.NewGuid(), 1, To(ChequeState.Deposited))).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 1, new ChequeTransitionInput(ChequeState.Deposited, null, "x"))).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 1, new ChequeTransitionInput((ChequeState)42, null, "idem-key-9999"))).Status);
        var first = Ok(await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(ChequeState.Deposited, "dep-key-0001", "bank slip 17")));
        Assert.False(first.Replayed); Assert.Equal(2, first.Cheque.Revision);
        var replay = Ok(await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(ChequeState.Deposited, "dep-key-0001", "bank slip 17")));   // a retry with the OLD revision still returns the original
        Assert.True(replay.Replayed); Assert.Equal(first.Transition.Id, replay.Transition.Id); Assert.Equal(1, await Rows(T.Table)); Assert.Equal(1, await Events(ChequeAuditEvents.Transitioned));
        Assert.Equal("idempotency_key_reused", (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 2, To(ChequeState.Collected, "dep-key-0001"))).Code);
        Assert.Equal("illegal_transition", (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 2, To(ChequeState.Deposited, "dep-key-0002"))).Code);   // no double deposit
        var col = Ok(await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 2, To(ChequeState.Collected, "col-key-0001")));
        Assert.Equal("illegal_transition", (await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 3, To(ChequeState.Collected, "col-key-0002"))).Code);        // no double collection
        Assert.True(Ok(await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, 3, To(ChequeState.Collected, "col-key-0001"))).Replayed);
        Assert.Equal("bank slip 17", (await Svc.TransitionsAsync(Company.Id, c.Id))[0].Note);
        Assert.Equal(2, await Rows(T.Table)); Assert.Equal(3, col.Cheque.Revision);
    }

    [PostgresFact]
    public async Task Concurrent_transitions_of_one_cheque_commit_exactly_one_and_concurrent_identical_requests_are_one_operation()
    {
        await PrepareCheques();
        var c = await New();
        var rivals = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(i % 2 == 0 ? ChequeState.Deposited : ChequeState.Cancelled, $"race-key-{i:0000}x"))));
        Assert.Equal(1, rivals.Count(r => r.IsOk));
        Assert.All(rivals.Where(r => !r.IsOk), r => Assert.True(r.Code is "revision_conflict" or "illegal_transition" or "concurrent_change" or "invariant_violation", r.Code));
        Assert.Equal(1, await Rows(T.Table)); Assert.Equal(1, await Events(ChequeAuditEvents.Transitioned));
        Assert.Equal(2, (await Svc.GetAsync(Company.Id, c.Id))!.Revision);
        var d = await New();
        var same = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Svc.TransitionAsync(Admin.Id, Company.Id, d.Id, d.Revision, To(ChequeState.Deposited, "same-key-0001"))));
        Assert.All(same, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal(1, same.Count(r => !r.Value!.Replayed)); Assert.Equal(2, await Rows(T.Table));
        var regs = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Svc.RegisterAsync(Admin.Id, Company.Id, Input(number: "RACE-1", key: "reg-race-0001"))));
        Assert.All(regs, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal(1, regs.Select(r => r.Value!.Id).Distinct().Count()); Assert.Equal(1, await Sql<long>($"SELECT count(*) FROM {C.Table} WHERE {C.ChequeNumber} = 'RACE-1'"));
    }

    [PostgresFact]
    public async Task Another_company_sees_no_cheque_and_cannot_move_one()
    {
        await PrepareCheques();
        var c = await New();
        var other = await ReadyCompany();
        var rB = SinglePrincipalResolver(other);
        var svcB = new ChequeRegisterService(rB, new CompanyAuditedTransactions(rB, Audit, Clock), Clock);
        var polB = new ChequePolicyService(rB, new CompanyAuditedTransactions(rB, Audit, Clock), Clock);
        Assert.Null(await svcB.GetAsync(other.Id, c.Id));
        Assert.Empty(await svcB.TransitionsAsync(other.Id, c.Id));
        Assert.Equal(ConfigStatus.NotFound, (await svcB.TransitionAsync(Admin.Id, other.Id, c.Id, 1, To(ChequeState.Deposited))).Status);
        Assert.Equal("branch_not_found", (await svcB.RegisterAsync(Admin.Id, other.Id, Input())).Code);   // the branch of company A does not exist in company B
        Assert.Equal(ChequeState.Portfolio, (await Svc.GetAsync(Company.Id, c.Id))!.State);
        Assert.Equal(0, await Sql<long>($"SELECT count(*) FROM {C.Table}", other));
        Assert.Equal(PolicyDisabled, (await polB.GetEffectiveAsync(other.Id)).Version);
    }

    private const long PolicyDisabled = 0;

    [PostgresFact]
    public async Task The_cheque_policy_is_disabled_by_default_validated_against_the_chart_append_only_and_cannot_be_enabled_yet()
    {
        await PrepareCheques();
        var none = await Pol.GetEffectiveAsync(Company.Id);
        Assert.False(none.Enabled); Assert.Equal(0, none.Version);
        var a = await Gl("9101"); var b = await Gl("9102"); var g = await Gl("9103", group: true); var off = await Gl("9104", active: false);
        ChequePolicyInput Put(Guid? r = null, Guid? u = null, Guid? ret = null, bool enabled = false, string? evidence = null, string? key = null) => new(enabled, evidence, r, u, ret, null, key ?? $"pol-key-{++seq:0000}x");
        Assert.Equal("policy_activation_not_authorized", (await Pol.PutAsync(Admin.Id, Company.Id, Put(enabled: true, evidence: "legal opinion 2026-12"))).Code);
        Assert.Equal("policy_activation_not_authorized", (await Pol.PutAsync(Admin.Id, Company.Id, Put(enabled: true))).Code);
        Assert.Equal("account_not_found", (await Pol.PutAsync(Admin.Id, Company.Id, Put(r: Guid.NewGuid()))).Code);
        Assert.Equal("account_not_postable", (await Pol.PutAsync(Admin.Id, Company.Id, Put(r: g))).Code);
        Assert.Equal("account_inactive", (await Pol.PutAsync(Admin.Id, Company.Id, Put(u: off))).Code);
        Assert.Equal("accounts_not_distinct", (await Pol.PutAsync(Admin.Id, Company.Id, Put(r: a, u: a))).Code);
        Assert.Equal(0, await Rows(P.Table));
        var v1 = Ok(await Pol.PutAsync(Admin.Id, Company.Id, Put(r: a, u: b, key: "pol-key-v1-001")));
        Assert.Equal(1, v1.Version); Assert.False(v1.Enabled);
        Assert.True(Ok(await Pol.PutAsync(Admin.Id, Company.Id, Put(r: a, u: b, key: "pol-key-v1-001"))).Replayed);
        Assert.Equal("idempotency_key_reused", (await Pol.PutAsync(Admin.Id, Company.Id, Put(r: b, u: a, key: "pol-key-v1-001"))).Code);
        var v2 = Ok(await Pol.PutAsync(Admin.Id, Company.Id, Put(ret: b)));
        Assert.Equal(2, v2.Version); Assert.Equal(2, (await Pol.GetEffectiveAsync(Company.Id)).Version); Assert.Null((await Pol.GetEffectiveAsync(Company.Id)).ReceivableAccountId);
        Assert.Equal(2, await Events(ChequeAuditEvents.PolicyVersionWritten));
        var raw = (long v, string cols, string vals) => $"INSERT INTO {P.Table} ({P.Version}, {P.Enabled}, {P.IdempotencyKey}, {P.PayloadHash}, {P.CreatedBy}, {P.CreatedAtUtc}{cols}) VALUES ({v}, {{0}}, 'rawpol-{v}-{cols.Length}', '{new string('a', 64)}', '{Admin.Id}', now(){vals})";
        Assert.Equal(Check, await Fails(string.Format(raw(3, "", ""), "true")));                                  // enabled needs an evidence reference (the database, beside the service)
        Assert.Equal(Guard, await Fails(string.Format(raw(5, "", ""), "false")));                                 // versions are contiguous
        Assert.Equal(Guard, await Fails(string.Format(raw(3, $", {P.ReceivableAccountId}", $", '{g}'"), "false")));   // a group account, below the service
        Assert.Equal(Guard, await Fails(string.Format(raw(3, $", {P.ReceivableAccountId}", $", '{off}'"), "false")));
        Assert.Equal(Guard, await Fails(string.Format(raw(3, $", {P.ReceivableAccountId}", $", '{Guid.NewGuid()}'"), "false")));   // a missing account (the guard fires before the foreign key)
        Assert.Equal(Check, await Fails(string.Format(raw(3, $", {P.ReceivableAccountId}, {P.ReturnedAccountId}", $", '{a}', '{a}'"), "false")));
        Assert.Null(await Fails(string.Format(raw(3, "", ""), "false")));                                         // a plain next version is fine
        Assert.Equal(Guard, await Fails($"UPDATE {P.Table} SET {P.Note} = 'x' WHERE {P.Version} = 1"));
        Assert.Equal(Guard, await Fails($"DELETE FROM {P.Table}"));
        Assert.Equal(Guard, await Fails($"TRUNCATE {P.Table}"));
        // no posting and no preset: the policy and the register hold no journal reference and no seeded row
        Assert.Equal(0, await Rows(C.Table));
    }
    [PostgresFact]
    public async Task The_log_and_the_register_must_agree_at_commit_an_orphan_log_row_or_a_savepoint_rollback_is_refused_and_never_wedges_the_cheque()
    {
        await PrepareCheques();
        var c = await New();
        string Row(string key, int from, int to) => $"INSERT INTO {T.Table} ({T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.IdempotencyKey}, {T.PayloadHash}, {T.ActorId}, {T.OccurredAtUtc}, {T.TxId}) VALUES ('{Guid.NewGuid()}', '{c.Id}', {from}, {to}, '{key}', '{new string('a', 64)}', '{Admin.Id}', now(), 0)";
        string Move1() => $"UPDATE {C.Table} SET {C.State} = 1, {C.Revision} = {C.Revision} + 1 WHERE {C.Id} = '{c.Id}'";
        // attack 1: a log row on its own (the runtime role holds INSERT on the log)
        Assert.Equal(Guard, await Fails(Row("orphan-key-001", 0, 1)));
        // attack 2: the legal pair, then the cheque update is rolled back to a savepoint while the log row is kept
        Assert.Equal(Guard, await InTx("SAVEPOINT s0", Row("orphan-key-002", 0, 1), Move1() + " /*x*/", "ROLLBACK TO SAVEPOINT s0", Row("orphan-key-003", 0, 1)));
        var kept = await InTx(Row("orphan-key-004", 0, 1), "SAVEPOINT s1", Move1(), "ROLLBACK TO SAVEPOINT s1");
        Assert.Equal(Guard, kept);
        Assert.Equal(0, await Rows(T.Table));
        Assert.Equal(ChequeState.Portfolio, (await Svc.GetAsync(Company.Id, c.Id))!.State);
        // the cheque is not wedged: a real transition still works, and the consistent pair in one transaction is accepted
        Assert.Equal(ChequeState.Deposited, (await Move(c, ChequeState.Deposited)).State);
        // a revision that does not match the log is refused at commit too (the revision is advanced twice by a legal-looking pair)
        var d = await New();
        Assert.Equal(Guard, await InTx($"INSERT INTO {T.Table} ({T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.IdempotencyKey}, {T.PayloadHash}, {T.ActorId}, {T.OccurredAtUtc}, {T.TxId}) VALUES ('{Guid.NewGuid()}', '{d.Id}', 0, 1, 'orphan-key-005', '{new string('a', 64)}', '{Admin.Id}', now(), 0)"));
        Assert.Equal(1, await Sql<long>($"SELECT {C.Revision} FROM {C.Table} WHERE {C.Id} = '{d.Id}'"));
    }

    [PostgresFact]
    public async Task Payload_hashes_are_unambiguous_and_name_the_actor()
    {
        await PrepareCheques();
        var a = Input(number: "C", key: "amb-key-0001") with { BankName = "A|B" };
        Ok(await Svc.RegisterAsync(Admin.Id, Company.Id, a));
        Assert.Equal("idempotency_key_reused", (await Svc.RegisterAsync(Admin.Id, Company.Id, a with { BankName = "A", ChequeNumber = "B|C" })).Code);   // not a "replay" of another cheque
        var c = await New();
        var first = Ok(await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(ChequeState.Deposited, "act-key-0001")));
        var other = Guid.NewGuid();
        Assert.Equal("idempotency_key_reused", (await Svc.TransitionAsync(other, Company.Id, c.Id, c.Revision, To(ChequeState.Deposited, "act-key-0001"))).Code);   // another actor is no replay
        Assert.True(Ok(await Svc.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, To(ChequeState.Deposited, "act-key-0001"))).Replayed);
        Assert.Equal(first.Transition.Id, (await Svc.TransitionsAsync(Company.Id, c.Id)).Single().Id);
    }

    [PostgresFact]
    public async Task Identical_concurrent_policy_requests_are_one_version_and_replays()
    {
        await PrepareCheques();
        var input = new ChequePolicyInput(false, null, null, null, null, "same", "pol-race-0001");
        var rs = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Pol.PutAsync(Admin.Id, Company.Id, input)));
        Assert.All(rs, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal(1, await Rows(P.Table)); Assert.Equal(1, rs.Count(r => !r.Value!.Replayed));
    }
}
