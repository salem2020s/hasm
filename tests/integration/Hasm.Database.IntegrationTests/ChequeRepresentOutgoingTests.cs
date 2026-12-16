// CANDIDATE PostgreSQL facts for company migration 0085 (cheque re-presentation, outgoing Returned, Stopped). Destination once authorized:
// tests/integration/Hasm.Database.IntegrationTests/ChequeRepresentOutgoingTests.cs, on B6TestBase (B6DraftMigrationTests.cs; JournalTestBase): PrepareB6, Sql, Sql<T>, Options, Company, FailMessage(IsolationLevel, params string[]) (statements of ONE transaction at the given isolation level; returns the refusal MESSAGE, null = committed),
// AsRuntime() (returns an open connection of the REAL runtime role) and TryRt(conn, sql) (refusal message, null = succeeded), all verified by reading B6DraftMigrationTests.cs. The branch is created by raw SQL (the NewBranchId statement of CommercialTestBase). NO Skip. NOT compiled, NOT run (no PostgreSQL was used): NOT VERIFIED.
// Run only through scripts/test-pg/cloud-validate.sh (Cloud VM) or scripts/test-pg/local-pg-test.sh. Expected counts to register (DP-02, from source discovery): 23 [PostgresFact] + 1 [PostgresRoleFact] = 24.
// Conventions: raw SQL only (the guards are the unit under test, no service is involved); a transition is ONE transaction: the log row FIRST, then the cheque UPDATE (revision + 1); the cheque row guard compares the transaction id the log guard stamps.
//
// MUTATION LIST (each must fail at least the named fact; the unit draft ChequeRepresentOutgoingSchemaTests covers the text-level mutations):
//  P1  cycle guard ignores the setting or treats "no row" as enabled                      -> Representation_is_refused_without_setting_and_with_a_disabled_newest_version
//  P2  cycle guard reads the OLDEST setting version instead of the newest                 -> A_later_disabling_version_closes_representation_again
//  P3  the setting CHECK lets an enabled version without legal reference or same approver -> The_setting_table_is_versioned_append_only_and_an_enabled_version_needs_reference_and_a_second_person
//  P4  cycle number or sequence number not enforced                                       -> Cycle_and_sequence_numbers_are_enforced_and_an_idempotency_key_cannot_repeat
//  P5  the old log keeps accepting rows after a re-presentation                           -> After_a_representation_the_original_log_is_frozen_for_that_cheque_and_a_deposit_cannot_repeat_within_a_cycle
//  P6  register guard accepts a state change with no record, or a record of another transaction -> A_cheque_state_change_needs_its_record_of_the_same_transaction_in_either_log
//  P7  consistency function misses a log row kept after a rollback to a savepoint         -> A_cycle_row_kept_after_a_savepoint_rollback_fails_at_commit
//  P8  max count not enforced                                                              -> The_maximum_number_of_representations_is_enforced
//  P9  outgoing 4 to 0 or incoming 0 to 4 becomes legal                                    -> Outgoing_returned_needs_a_reason_and_no_other_new_edge_exists
//  P10 stop mark allowed for an incoming cheque, outside the cancelling transaction, twice, or with a blank reason -> The_stop_mark_* (two facts)
//  P11 the replaced row guard stops freezing a column (for example a later cheque identity column reverted by this replacement) -> The_replaced_row_guard_still_freezes_every_column_except_state_revision_and_update_time
//  P12 legacy edge broken by the replacement (0071 consistency branch)                    -> Legacy_first_cycle_transitions_behave_exactly_as_before
//  P13 runtime role may UPDATE, DELETE or TRUNCATE a new table, or INSERT the setting                -> The_runtime_role_can_only_select_the_setting_and_select_and_insert_the_other_new_tables_and_the_guard_still_freezes_the_register
//  P15 the cycle guard accepts a key already used in the 0071 log                         -> A_key_already_used_in_the_original_log_cannot_be_replayed_as_a_new_cycle_transition
//  P16 the cycle guard stops refusing RR/SERIALIZABLE, or the consistency check is lost when forced early -> A_cycle_row_is_refused_at_repeatable_read_and_serializable_and_a_constraint_check_forced_early_fails_closed
//  P17 cap not required or the 101 bound reachable without the cap                         -> The_cap_bounds_the_cycles_so_the_cycle_check_never_strands_a_cheque and the setting fact (cap defects)
//  P18 the licensing cycle row need not be the newest (N-H1)                               -> A_register_change_without_its_own_row_cannot_ride_on_an_earlier_cycle_row_of_the_same_transaction (reviewer sequence s1..s7)
//  P19 the commit-time chain check or first-row check is lost (register guard disabled by the owner role in a rolled-back transaction) -> The_commit_time_chain_check_refuses_a_broken_cycle_chain_even_when_the_row_guard_is_out_of_play
//  P20 SQL rule function and the 4-argument machine differ on any (direction, from, to) triple  -> The_SQL_rule_function_equals_the_four_argument_machine_for_every_triple
//  P14 a writer other than the cheque + cycle log + setting tables is touched by a re-presentation (any ledger or stock table) -> A_representation_writes_only_the_register_and_the_cycle_log
using System.Data;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeRule;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Ch = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque;
using Tr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeTransition;
using Cy = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeCycleTransition;
using Sm = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeStopMark;
using St = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeRepresentSetting;

namespace Hasm.Database.IntegrationTests;

public class ChequeRepresentOutgoingTests : B6TestBase
{
    private const IsolationLevel RC = IsolationLevel.ReadCommitted;
    private static readonly Guid U1 = Guid.NewGuid(), U2 = Guid.NewGuid();
    private Guid branch; private int n;
    private static string M(string? m) => m ?? "(committed)";
    // AsRuntime(statement) is the B6TestBase helper that runs a statement as the runtime role and returns the refusal text (null = succeeded); signature to be confirmed when wiring.
    private async Task<Dictionary<string, long>> Footprint()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)); await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT c.relname, (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %I', c.relname), false, true, '')))[1]::text::bigint FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE s.nspname = 'public' AND c.relkind = 'r' ORDER BY 1", conn);
        var map = new Dictionary<string, long>(); await using var r = await cmd.ExecuteReaderAsync(); while (await r.ReadAsync()) map[r.GetString(0)] = r.GetInt64(1); return map;
    }
    private async Task<List<string>> Rows(string query)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)); await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(query, conn); var list = new List<string>(); await using var r = await cmd.ExecuteReaderAsync(); while (await r.ReadAsync()) list.Add(r.GetString(0)); return list;
    }
    private string Key() => $"key-{++n:000000}xx";
    private static readonly string Hash = new('a', 64);

    private async Task Setup()
    {
        await PrepareB6(); branch = Guid.NewGuid();
        await Sql($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{branch}', 'CQ84', 'CQ84', true, false, 1, 1, now(), now())");
    }

    /// <summary>A registered cheque (direction 1 incoming, 2 outgoing) in Portfolio at revision 1; returns its id.</summary>
    private async Task<Guid> NewCheque(int dir = 1)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {Ch.Table} ({Ch.Id},{Ch.Direction},{Ch.State},{Ch.BranchId},{Ch.BankName},{Ch.ChequeNumber},{Ch.PartyId},{Ch.CurrencyCode},{Ch.Amount},{Ch.IssueDate},{Ch.DueDate},{Ch.Revision},{Ch.IdempotencyKey},{Ch.PayloadHash},{Ch.CreatedBy},{Ch.CreatedAtUtc},{Ch.UpdatedAtUtc}) " +
            $"VALUES ('{id}',{dir},0,'{branch}','Bank 84','N-{++n:000000}',NULL,'JOD',100,'2026-03-01','2026-04-01',1,'{Key()}','{Hash}','{U1}',now(),now())");
        return id;
    }
    /// <summary>Statements of one transition recorded in the ORIGINAL log: the log row, then the register change.</summary>
    private string[] Old(Guid id, long rev, int from, int to, string? note = null, string? key = null) =>
        [$"INSERT INTO {Tr.Table} ({Tr.Id},{Tr.ChequeId},{Tr.FromState},{Tr.ToState},{Tr.IdempotencyKey},{Tr.PayloadHash},{Tr.ActorId},{Tr.OccurredAtUtc},{Tr.Note},{Tr.TxId}) VALUES ('{Guid.NewGuid()}','{id}',{from},{to},'{key ?? Key()}','{Hash}','{U1}',now(),{(note is null ? "NULL" : $"'{note}'")},0)",
         $"UPDATE {Ch.Table} SET {Ch.State}={to},{Ch.Revision}={rev},{Ch.UpdatedAtUtc}=now() WHERE {Ch.Id}='{id}'"];
    private string CycRow(Guid id, long seq, int cycle, int from, int to, string? reason = null, string? key = null, string setting = "NULL") =>
        $"INSERT INTO {Cy.Table} ({Cy.Id},{Cy.ChequeId},{Cy.SeqNo},{Cy.CycleNo},{Cy.FromState},{Cy.ToState},{Cy.IdempotencyKey},{Cy.PayloadHash},{Cy.ActorId},{Cy.OccurredAtUtc},{Cy.Reason},{Cy.SettingVersion},{Cy.TxId}) VALUES ('{Guid.NewGuid()}','{id}',{seq},{cycle},{from},{to},'{key ?? Key()}','{Hash}','{U1}',now(),{(reason is null ? "NULL" : $"'{reason}'")},{setting},0)";
    private static string Reg(Guid id, long rev, int to) => $"UPDATE {Ch.Table} SET {Ch.State}={to},{Ch.Revision}={rev},{Ch.UpdatedAtUtc}=now() WHERE {Ch.Id}='{id}'";
    /// <summary>A transition recorded in the CYCLE log (log row first, then the register change); setting version is stamped by the database for a re-presentation.</summary>
    private string[] Cyc(Guid id, long rev, long seq, int cycle, int from, int to, string? reason = null) => [CycRow(id, seq, cycle, from, to, reason), Reg(id, rev, to)];
    private async Task Run(params string[][] transitions) { foreach (var t in transitions) Assert.Null(await FailMessage(RC, t)); }
    private Task AddSetting(long version, bool enabled, short? max = null) => Sql($"INSERT INTO {St.Table} ({St.Version},{St.Enabled},{St.LegalValidationReference},{St.MaxRepresentCount},{St.RecordedBy},{St.ApprovedBy},{St.IdempotencyKey},{St.PayloadHash},{St.CreatedAtUtc}) " +
        $"VALUES ({version},{(enabled ? "true" : "false")},{(enabled ? "'legal review LV-1'" : "NULL")},{(enabled ? (max ?? 3).ToString() : "NULL")},'{U1}',{(enabled ? $"'{U2}'" : "NULL")},'{Key()}','{Hash}',now())");
    /// <summary>An incoming cheque returned in its first cycle (0 to 1 to 4), revision 3, state 4.</summary>
    private async Task<Guid> Returned()
    {
        var id = await NewCheque(); await Run(Old(id, 2, 0, 1), Old(id, 3, 1, 4)); return id;
    }

    [PostgresFact] public async Task Representation_is_refused_without_setting_and_with_a_disabled_newest_version()
    {
        await Setup(); var id = await Returned();
        Assert.Contains("not enabled", M(await FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, "customer re-presents"))));
        await AddSetting(1, false);
        Assert.Contains("not enabled", M(await FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, "customer re-presents"))));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Cy.Table}")); Assert.Equal((short)4, await Sql<short>($"SELECT {Ch.State} FROM {Ch.Table} WHERE {Ch.Id}='{id}'"));
    }

    [PostgresFact] public async Task The_setting_table_is_versioned_append_only_and_an_enabled_version_needs_reference_and_a_second_person()
    {
        await Setup();
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {St.Table}"));   // nothing seeded: empty means disabled
        Assert.Contains("contiguous", M(await FailMessage(RC, $"INSERT INTO {St.Table} ({St.Version},{St.Enabled},{St.RecordedBy},{St.IdempotencyKey},{St.PayloadHash},{St.CreatedAtUtc}) VALUES (2,false,'{U1}','{Key()}','{Hash}',now())")));
        // an enabled version with exactly ONE defect each: no legal reference, no approver, approver = recorder, no cap, cap 0, cap 101 (L-1: every enabled version carries a cap of 1 to 100)
        foreach (var (legal, approver, cap) in new[] { ("NULL", $"'{U2}'", "3"), ("'LV'", "NULL", "3"), ("'LV'", $"'{U1}'", "3"), ("'LV'", $"'{U2}'", "NULL"), ("'LV'", $"'{U2}'", "0"), ("'LV'", $"'{U2}'", "101") })
            Assert.Contains(St.CkValues, M(await FailMessage(RC, $"INSERT INTO {St.Table} ({St.Version},{St.Enabled},{St.LegalValidationReference},{St.MaxRepresentCount},{St.RecordedBy},{St.ApprovedBy},{St.IdempotencyKey},{St.PayloadHash},{St.CreatedAtUtc}) VALUES (1,true,{legal},{cap},'{U1}',{approver},'{Key()}','{Hash}',now())")));
        await AddSetting(1, true, 3);
        foreach (var stmt in new[] { $"UPDATE {St.Table} SET {St.Enabled}=false", $"DELETE FROM {St.Table}", $"TRUNCATE {St.Table} CASCADE" }) Assert.Contains("append-only", M(await FailMessage(RC, stmt)));
    }

    [PostgresFact] public async Task A_later_disabling_version_closes_representation_again()
    {
        await Setup(); var id = await Returned(); await AddSetting(1, true); await AddSetting(2, false);
        Assert.Contains("not enabled", M(await FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, "r"))));
        await AddSetting(3, true);
        Assert.Null(await FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, "r")));
        Assert.Equal(3L, await Sql<long>($"SELECT {Cy.SettingVersion} FROM {Cy.Table} WHERE {Cy.ChequeId}='{id}'"));   // the database stamped the version it relied on
    }

    [PostgresFact] public async Task A_representation_moves_a_returned_incoming_cheque_to_portfolio_and_a_second_cycle_completes_with_a_gapless_log()
    {
        await Setup(); var id = await Returned(); await AddSetting(1, true);
        await Run(Cyc(id, 4, 1, 1, 4, 0, "customer paid the fee"), Cyc(id, 5, 2, 2, 0, 1), Cyc(id, 6, 3, 2, 1, 3));
        Assert.Equal((short)3, await Sql<short>($"SELECT {Ch.State} FROM {Ch.Table} WHERE {Ch.Id}='{id}'")); Assert.Equal(6L, await Sql<long>($"SELECT {Ch.Revision} FROM {Ch.Table} WHERE {Ch.Id}='{id}'"));
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {Cy.Table} WHERE {Cy.ChequeId}='{id}'"));
        // Collected is terminal in the second cycle as in the first
        Assert.Contains("illegal", M(await FailMessage(RC, Cyc(id, 7, 4, 2, 3, 1))));
    }

    [PostgresFact] public async Task Representation_needs_a_reason_the_returned_state_and_an_incoming_cheque()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        Assert.Contains(Cy.CkValues, M(await FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, null))));   // no reason
        var deposited = await NewCheque(); await Run(Old(deposited, 2, 0, 1));
        Assert.Contains("illegal", M(await FailMessage(RC, Cyc(deposited, 3, 1, 1, 1, 0, "r"))));   // not Returned
        var outgoing = await NewCheque(2); await Run(Old(outgoing, 2, 0, 4, "bank refused"));
        Assert.Contains("illegal", M(await FailMessage(RC, Cyc(outgoing, 3, 1, 1, 4, 0, "r"))));   // outgoing Returned is terminal
        Assert.Contains("illegal", M(await FailMessage(RC, Cyc(await Returned(), 4, 1, 1, 4, 5, "r"))));
    }

    [PostgresFact] public async Task Cycle_and_sequence_numbers_are_enforced_and_an_idempotency_key_cannot_repeat()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        Assert.Contains("gapless", M(await FailMessage(RC, Cyc(id, 4, 2, 1, 4, 0, "r"))));
        Assert.Contains("cycle number", M(await FailMessage(RC, Cyc(id, 4, 1, 2, 4, 0, "r"))));
        Assert.Null(await FailMessage(RC, CycRow(id, 1, 1, 4, 0, "r", key: "fixed-key-0001"), Reg(id, 4, 0)));
        Assert.Contains("cycle number", M(await FailMessage(RC, Cyc(id, 5, 2, 1, 0, 1))));   // after one representation the next row is cycle 2
        Assert.Contains(Cy.UqIdempotency, M(await FailMessage(RC, CycRow(id, 2, 2, 0, 1, key: "fixed-key-0001"), Reg(id, 5, 1))));   // a repeated bank notification or retried request writes no second row
    }

    [PostgresFact] public async Task After_a_representation_the_original_log_is_frozen_for_that_cheque_and_a_deposit_cannot_repeat_within_a_cycle()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        await Run(Cyc(id, 4, 1, 1, 4, 0, "r"), Cyc(id, 5, 2, 2, 0, 1));
        Assert.Contains("cycle transition log", M(await FailMessage(RC, Old(id, 6, 1, 2))));   // the 0071 log takes no more rows (its unused from state 2 would otherwise slip through)
        Assert.Contains("does not leave the current state", M(await FailMessage(RC, Cyc(id, 6, 3, 2, 0, 1))));   // a second deposit in the cycle: the cheque is no longer in Portfolio
        Assert.Contains("gapless", M(await FailMessage(RC, Cyc(id, 6, 5, 2, 1, 2))));
    }

    [PostgresFact] public async Task The_maximum_number_of_representations_is_enforced()
    {
        await Setup(); await AddSetting(1, true, 1); var id = await Returned();
        await Run(Cyc(id, 4, 1, 1, 4, 0, "r"), Cyc(id, 5, 2, 2, 0, 1), Cyc(id, 6, 3, 2, 1, 4));
        Assert.Contains("maximum", M(await FailMessage(RC, Cyc(id, 7, 4, 2, 4, 0, "r2"))));
        await AddSetting(2, true, 2);   // a later version raises the limit
        Assert.Null(await FailMessage(RC, Cyc(id, 7, 4, 2, 4, 0, "r2")));
    }

    [PostgresFact] public async Task A_cheque_state_change_needs_its_record_of_the_same_transaction_in_either_log()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        Assert.Contains("only together with its transition record", M(await FailMessage(RC, Reg(id, 4, 0))));   // no record at all
        await Run(Cyc(id, 4, 1, 1, 4, 0, "r"));
        // a record committed in an EARLIER transaction does not license a later register change (Portfolio to Deposited has no record of THIS transaction), and the revision must advance by one
        Assert.Contains("only together with its transition record", M(await FailMessage(RC, Reg(id, 5, 1))));
        Assert.Contains("revision by exactly one", M(await FailMessage(RC, Reg(id, 7, 1))));
        // original log cannot carry a transition into Portfolio (its CHECK), so the register change has no admissible record there
        Assert.Contains(Tr.CkValues, M(await FailMessage(RC, Old(await Returned(), 4, 4, 0))));
    }

    [PostgresFact] public async Task A_cycle_row_kept_after_a_savepoint_rollback_fails_at_commit()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        var message = await FailMessage(RC, CycRow(id, 1, 1, 4, 0, "r"), "SAVEPOINT s1", Reg(id, 4, 0), "ROLLBACK TO SAVEPOINT s1");
        Assert.Contains("revision does not match", M(message));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Cy.Table}"));
    }

    [PostgresFact] public async Task Outgoing_returned_needs_a_reason_and_no_other_new_edge_exists()
    {
        await Setup(); var a = await NewCheque(2);
        Assert.Contains("needs a reason", M(await FailMessage(RC, Old(a, 2, 0, 4))));
        Assert.Null(await FailMessage(RC, Old(a, 2, 0, 4, "bank refused the cheque")));
        foreach (var to in new[] { 1, 2, 3, 5 }) Assert.Contains("illegal", M(await FailMessage(RC, Old(a, 3, 4, to))));
        var i = await NewCheque(1);
        Assert.Contains("illegal", M(await FailMessage(RC, Old(i, 2, 0, 4, "x"))));   // incoming 0 to 4 stays illegal
        foreach (var to in new[] { 3 }) Assert.Null(await FailMessage(RC, Old(await NewCheque(2), 2, 0, to)));   // legacy outgoing 0 to 3
    }

    [PostgresFact] public async Task The_stop_mark_turns_an_outgoing_cancellation_into_a_stop_in_the_same_transaction_only()
    {
        await Setup(); var a = await NewCheque(2);
        var mark = $"INSERT INTO {Sm.Table} ({Sm.ChequeId},{Sm.Reason},{Sm.ActorId},{Sm.OccurredAtUtc}) VALUES ('{a}','payment stopped before presentation','{U1}',now())";
        Assert.Contains("belongs to a cancelled outgoing cheque", M(await FailMessage(RC, mark)));   // still in Portfolio
        Assert.Null(await FailMessage(RC, [.. Old(a, 2, 0, 5), mark]));
        Assert.Contains("transaction of the cancellation", M(await FailMessage(RC, mark)));   // a second mark in a LATER transaction is refused by the guard
        // once per cheque really reaches the primary key: two marks inside the cancelling transaction (M-3a)
        var twice = await NewCheque(2);
        var mark2 = mark.Replace(a.ToString(), twice.ToString());
        Assert.Contains(Sm.Pk, M(await FailMessage(RC, [.. Old(twice, 2, 0, 5), mark2, mark2])));
        foreach (var stmt in new[] { $"UPDATE {Sm.Table} SET {Sm.Reason}='x'", $"DELETE FROM {Sm.Table}", $"TRUNCATE {Sm.Table} CASCADE" }) Assert.Contains("append-only", M(await FailMessage(RC, stmt)));
        // a cancellation committed earlier cannot be marked later (the mark belongs to the transaction of the cancellation)
        var b = await NewCheque(2); await Run(Old(b, 2, 0, 5));
        Assert.Contains("transaction of the cancellation", M(await FailMessage(RC, mark.Replace(a.ToString(), b.ToString()))));
    }

    [PostgresFact] public async Task The_stop_mark_is_refused_for_incoming_cheques_and_blank_reasons_and_a_rolled_back_cancellation_never_commits()
    {
        await Setup(); var inc = await NewCheque(1); await Run(Old(inc, 2, 0, 5));
        Assert.Contains("belongs to a cancelled outgoing cheque", M(await FailMessage(RC, $"INSERT INTO {Sm.Table} ({Sm.ChequeId},{Sm.Reason},{Sm.ActorId},{Sm.OccurredAtUtc}) VALUES ('{inc}','r','{U1}',now())")));
        var a = await NewCheque(2);
        Assert.Contains(Sm.CkValues, M(await FailMessage(RC, [.. Old(a, 2, 0, 5), $"INSERT INTO {Sm.Table} ({Sm.ChequeId},{Sm.Reason},{Sm.ActorId},{Sm.OccurredAtUtc}) VALUES ('{a}','  ','{U1}',now())"])));
        var b = await NewCheque(2); var o = Old(b, 2, 0, 5);
        var msg = await FailMessage(RC, o[0], "SAVEPOINT s1", o[1], $"INSERT INTO {Sm.Table} ({Sm.ChequeId},{Sm.Reason},{Sm.ActorId},{Sm.OccurredAtUtc}) VALUES ('{b}','r','{U1}',now())", "ROLLBACK TO SAVEPOINT s1");
        Assert.Contains("revision does not match", M(msg));   // the log row kept after the register change was rolled back never commits (the mark, written after the cancellation, is rolled back with it; its own deferred check is defence in depth)
    }

    [PostgresFact] public async Task Legacy_first_cycle_transitions_behave_exactly_as_before()
    {
        await Setup(); var a = await NewCheque(); await Run(Old(a, 2, 0, 1), Old(a, 3, 1, 2), Old(a, 4, 2, 3));
        Assert.Contains("illegal", M(await FailMessage(RC, Old(a, 5, 3, 4))));
        var b = await NewCheque(); Assert.Null(await FailMessage(RC, Old(b, 2, 0, 5)));
        var c = await NewCheque(2); Assert.Null(await FailMessage(RC, Old(c, 2, 0, 3)));
        var d = await NewCheque(2); Assert.Contains("illegal", M(await FailMessage(RC, Old(d, 2, 0, 1))));
        var e = await NewCheque(); Assert.Contains("illegal", M(await FailMessage(RC, Old(e, 2, 0, 0))));   // no transition into Portfolio from Portfolio
        var f = await Returned(); Assert.Contains("not enabled", M(await FailMessage(RC, Cyc(f, 4, 1, 1, 4, 0, "r"))));
        Assert.Contains("only together", M(await FailMessage(RC, Reg(f, 4, 0))));   // default OFF: no way around it by writing the register alone
    }

    [PostgresFact] public async Task The_replaced_row_guard_still_freezes_every_column_except_state_revision_and_update_time()
    {
        await Setup(); var id = await NewCheque();
        var cols = await Rows($"SELECT column_name || '|' || data_type || '|' || COALESCE(character_maximum_length::text, '0') FROM information_schema.columns WHERE table_name = '{Ch.Table}' ORDER BY ordinal_position");
        Assert.NotEmpty(cols);
        foreach (var col in cols.Select(c => c.Split('|')).Where(c => c[0] != Ch.State && c[0] != Ch.Revision && c[0] != Ch.UpdatedAtUtc))
        {
            var changed = col[1] switch
            {
                "uuid" => "gen_random_uuid()", "date" => $"{col[0]} + 1", "numeric" => $"{col[0]} + 1", "smallint" => $"{col[0]} + 1", "bigint" => $"{col[0]} + 1",
                "timestamp with time zone" => $"{col[0]} + interval '1 second'", "character" => $"repeat('b', {col[2]})", _ => $"{col[0]} || 'x'"   // a value of the column's own length, so the statement reaches the guard (char(3) currency, char(64) hash)
            };
            Assert.Contains("only the state of a registered cheque changes", M(await FailMessage(RC, $"UPDATE {Ch.Table} SET {col[0]} = {changed} WHERE {Ch.Id}='{id}'")));   // an UPDATE of a column that has no changed value of its own type would fail here, not pass silently   // a column added by a LATER migration (cheque identity 0083) must appear here too
        }
    }

    [PostgresFact] public async Task A_representation_writes_only_the_register_and_the_cycle_log()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        var before = await Footprint(); await Run(Cyc(id, 4, 1, 1, 4, 0, "r")); var after = await Footprint();
        // the footprint is a ROW COUNT per table: the register row is UPDATED (state and revision; the row count does not move) and exactly the cycle log gains a row; no other table changes (no journal, stock, receivable, bank or 0071 transition log row)
        Assert.Equal(new[] { Cy.Table }, after.Where(kv => !before.TryGetValue(kv.Key, out var b) || b != kv.Value).Select(kv => kv.Key).OrderBy(x => x));
        Assert.Equal(before[Cy.Table] + 1, after[Cy.Table]);
        Assert.Equal((short)0, await Sql<short>($"SELECT {Ch.State} FROM {Ch.Table} WHERE {Ch.Id}='{id}'"));   // Portfolio again
    }

    [PostgresFact] public async Task Two_concurrent_representations_of_one_cheque_serialise_and_exactly_one_commits()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        var results = await Task.WhenAll(FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, "r")), FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, "r")));
        Assert.Equal(1, results.Count(r => r is null)); Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Cy.Table}"));
    }

    /// <summary>The reviewer's counterexample (N-H1), exactly s1..s7 in ONE transaction on a Returned incoming cheque (rev 3, two 0071 rows).</summary>
    private string[] ReviewerSequence(Guid id) =>
    [
        CycRow(id, 1, 1, 4, 0, "r"), Reg(id, 4, 0),   // s1 4 to 0
        CycRow(id, 2, 2, 0, 1), Reg(id, 5, 1),        // s2 0 to 1
        CycRow(id, 3, 2, 1, 4), Reg(id, 6, 4),        // s3 1 to 4
        CycRow(id, 4, 2, 4, 0, "r"), Reg(id, 7, 0),   // s4 4 to 0 (rev 7)
        Reg(id, 8, 1),                                // register UPDATE 0 to 1 with NO row of its own, once licensed by the old row s2
        CycRow(id, 5, 3, 1, 4), Reg(id, 9, 4),        // s5 1 to 4
        CycRow(id, 6, 3, 4, 0, "r"),                  // s6 4 to 0 with NO register update (the cheque stays in 4)
        CycRow(id, 7, 4, 4, 0, "r"), Reg(id, 10, 0),  // s7 4 to 0 (cycle 4)
    ];

    [PostgresFact] public async Task A_register_change_without_its_own_row_cannot_ride_on_an_earlier_cycle_row_of_the_same_transaction()
    {
        await Setup(); await AddSetting(1, true, 10); var id = await Returned();
        // review N-H1: before the fix this whole transaction COMMITTED (revision 10 = 2 + 7 + 1, newest target 0 = state); now the unlicensed register change is refused by the row guard
        Assert.Contains("only together with its transition record", M(await FailMessage(RC, ReviewerSequence(id))));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Cy.Table}")); Assert.Equal((short)4, await Sql<short>($"SELECT {Ch.State} FROM {Ch.Table} WHERE {Ch.Id}='{id}'"));
        // the honest sequence (row, then its own register change, for every step) still commits
        Assert.Null(await FailMessage(RC, Cyc(id, 4, 1, 1, 4, 0, "r").Concat(Cyc(id, 5, 2, 2, 0, 1)).Concat(Cyc(id, 6, 3, 2, 1, 4)).Concat(Cyc(id, 7, 4, 2, 4, 0, "r")).ToArray()));
    }

    [PostgresFact] public async Task The_commit_time_chain_check_refuses_a_broken_cycle_chain_even_when_the_row_guard_is_out_of_play()
    {
        await Setup(); await AddSetting(1, true, 10); var id = await Returned();
        // the owner role switches the register row guard off INSIDE the transaction (rolled back by the refusal): only the commit-time function can still see the chain 4-0, 0-1, 1-4, 4-0, 4-0 (rows s6 and s7 both leave 4)
        var message = await FailMessage(RC, [$"ALTER TABLE {Ch.Table} DISABLE TRIGGER {Ch.TrRow}", .. ReviewerSequence(id)]);
        Assert.Contains("not a continuous chain", M(message));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Cy.Table}")); Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE tgname = '{Ch.TrRow}' AND tgenabled = 'O'"));   // the guard is enabled again after the rolled-back transaction
    }

    [PostgresFact] public async Task The_SQL_rule_function_equals_the_four_argument_machine_for_every_triple()
    {
        await Setup();
        foreach (var dir in Enum.GetValues<ChequeDirection>()) foreach (var from in Enum.GetValues<ChequeState>()) foreach (var to in Enum.GetValues<ChequeState>())
            Assert.Equal(ChequeStateMachine.CanTransition(dir, from, to, true), await Sql<bool>($"SELECT {R.FnCanTransition}({(int)dir + 1}::smallint, {(int)from}::smallint, {(int)to}::smallint)"));
        Assert.False(await Sql<bool>($"SELECT {R.FnCanTransition}(3::smallint, 0::smallint, 1::smallint)"));
    }

    [PostgresRoleFact] public async Task The_runtime_role_can_only_select_the_setting_and_select_and_insert_the_other_new_tables_and_the_guard_still_freezes_the_register()
    {
        await Setup(); var id = await NewCheque(); await using var rt = await AsRuntime();
        foreach (var table in new[] { St.Table, Cy.Table, Sm.Table })
        {
            foreach (var stmt in new[] { $"UPDATE {table} SET {(table == St.Table ? St.Enabled : table == Cy.Table ? Cy.Reason : Sm.Reason)} = {(table == St.Table ? "true" : "'x'")}", $"DELETE FROM {table}", $"TRUNCATE {table}" })
                Assert.Contains("permission denied", M(await TryRt(rt, stmt)));
            Assert.Null(await TryRt(rt, $"SELECT count(*) FROM {table}"));
        }
        // review L-3: nothing may write a setting through the runtime role until the service slice grants it (the table is created empty and stays disabled)
        Assert.Contains("permission denied", M(await TryRt(rt, $"INSERT INTO {St.Table} ({St.Version},{St.Enabled},{St.RecordedBy},{St.IdempotencyKey},{St.PayloadHash},{St.CreatedAtUtc}) VALUES (1,false,'{U1}','{Key()}','{Hash}',now())")));
        // 0071 grants UPDATE on the register table (not column-level): what holds for the amount is the GUARD, not a permission
        Assert.Contains("only the state of a registered cheque changes", M(await TryRt(rt, $"UPDATE {Ch.Table} SET {Ch.Amount} = 1 WHERE {Ch.Id} = '{id}'")));
    }

    [PostgresFact] public async Task A_key_already_used_in_the_original_log_cannot_be_replayed_as_a_new_cycle_transition()
    {
        await Setup(); await AddSetting(1, true); var id = await NewCheque();
        await Run(Old(id, 2, 0, 1, key: "first-cycle-key-1"), Old(id, 3, 1, 4), Cyc(id, 4, 1, 1, 4, 0, "r"));
        // the retried deposit request of the FIRST cycle (same cheque, same key) must not write a second deposit in the second cycle (review M-1)
        Assert.Contains("idempotency key was already used", M(await FailMessage(RC, [CycRow(id, 2, 2, 0, 1, key: "first-cycle-key-1"), Reg(id, 5, 1)])));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Cy.Table} WHERE {Cy.ChequeId}='{id}'"));
    }

    [PostgresFact] public async Task A_cycle_row_is_refused_at_repeatable_read_and_serializable_and_a_constraint_check_forced_early_fails_closed()
    {
        await Setup(); await AddSetting(1, true); var id = await Returned();
        foreach (var level in new[] { IsolationLevel.RepeatableRead, IsolationLevel.Serializable }) Assert.Contains("READ COMMITTED", M(await FailMessage(level, Cyc(id, 4, 1, 1, 4, 0, "r"))));
        // SET CONSTRAINTS ALL IMMEDIATE between the log row and the register change fires the consistency check while the log is ahead: refused (fail closed)
        Assert.Contains("revision does not match", M(await FailMessage(RC, CycRow(id, 1, 1, 4, 0, "r"), "SET CONSTRAINTS ALL IMMEDIATE", Reg(id, 4, 0))));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Cy.Table}"));
    }

    [PostgresFact] public async Task The_cap_bounds_the_cycles_so_the_cycle_check_never_strands_a_cheque()
    {
        await Setup(); await AddSetting(1, true, 100); var id = await Returned();
        // 100 re-presentations (each: 4 to 0, 0 to 1, 1 to 4) in ONE transaction: cycle numbers reach 101, the CHECK bound; the 101st re-presentation is refused by the cap, not by the CHECK
        var stmts = new List<string>(); long rev = 3, seq = 0; var cycle = 1;
        for (var k = 1; k <= 100; k++)
        {
            foreach (var (from, to) in new[] { (4, 0), (0, 1), (1, 4) })
            { rev++; seq++; stmts.Add(CycRow(id, seq, cycle, from, to, to == 0 ? "r" : null)); stmts.Add(Reg(id, rev, to)); if (to == 0) cycle++; }
        }
        Assert.Null(await FailMessage(RC, [.. stmts]));
        Assert.Equal((short)101, await Sql<short>($"SELECT max({Cy.CycleNo}) FROM {Cy.Table} WHERE {Cy.ChequeId}='{id}'"));
        Assert.Contains("maximum number of re-presentations", M(await FailMessage(RC, CycRow(id, 301, 101, 4, 0, "r"), Reg(id, 304, 0))));
    }
}
