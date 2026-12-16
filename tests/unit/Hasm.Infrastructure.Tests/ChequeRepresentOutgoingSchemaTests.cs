// CANDIDATE unit tests (no PostgreSQL) for company migration 0085, cheque re-presentation and outgoing Returned/Stopped. Destination once authorized:
// tests/unit/Hasm.Infrastructure.Tests/ChequeRepresentOutgoingSchemaTests.cs. They read the GENERATED migration text (Migrations/0085_company_cheque_represent_outgoing_states.sql) and the merged 0071 text, parse what the SQL says and compare it with the
// pure ChequeStateMachine (companion change, see ChequeStateMachine.companion.cs.candidate); the machine, not a copy of the SQL, is the oracle. Not compiled, not run: NOT VERIFIED. Expected count to register: 11 facts (no Skip).
//
// MUTATION LIST (each mutation of the SQL, or of the companion machine, must make at least one fact below fail):
//  M1  add or remove one edge of the rule function (for example outgoing 0 to 6 or incoming 4 to 5)               -> Rule_function_edges_equal_the_machine_over_every_direction_from_to_triple
//  M2  allow outgoing 4 to 0 in the function but not in the machine (or the reverse)                               -> Rule_function_edges_equal_the_machine_over_every_direction_from_to_triple
//  M3  replace a fourth function of 0071, or drop OR REPLACE for a new function                                  -> Exactly_the_three_approved_functions_are_replaced
//  M4  a constraint, index, column or trigger of 0071 is removed or altered (any ALTER TABLE, any removal verb)  -> The_migration_contains_no_removal_alteration_seed_dynamic_sql_or_security_definer
//  M5  the replaced row guard loses or changes a line of the 0071 immutability list                              -> The_replaced_row_guard_is_the_0071_body_except_the_transition_record_check
//  M6  the replaced row guard accepts a cycle row of ANOTHER transaction or another edge                          -> The_replaced_row_guard_is_the_0071_body_except_the_transition_record_check (ordered: also a deleted duplicate line or swapped checks)
//  M7  the consistency function drops the gap check, the revision sum or the Returned-first-cycle check          -> The_replaced_consistency_function_keeps_the_old_branch_and_checks_both_logs
//  M8  the cycle guard stops reading the NEWEST setting (ORDER BY ... DESC LIMIT 1), accepts no row or a disabled one -> The_cycle_guard_is_fail_closed_stamps_the_setting_and_serialises_on_the_cheque_row
//  M9  the cycle guard trusts the caller's setting version instead of stamping it                                  -> The_cycle_guard_is_fail_closed_stamps_the_setting_and_serialises_on_the_cheque_row
//  M10 an enabled setting without legal reference or with approver equal to recorder is allowed by the CHECK     -> The_setting_check_requires_legal_reference_and_a_different_approver_for_an_enabled_version
//  M11 a new table loses its append-only row trigger, its TRUNCATE trigger or its REVOKE, or a deferred trigger     -> Every_new_table_is_append_only_and_the_commit_time_triggers_are_deferred
//  M12 the old-log freeze trigger is removed, made AFTER, or stops requiring the outgoing reason                  -> The_old_log_freeze_trigger_is_additive_and_requires_the_outgoing_reason
//  M13 the 3-argument machine changes (outgoing Returned or re-presentation reachable through it), or the 4-argument one allows 4 to 0 without the flag -> The_three_argument_machine_is_unchanged_and_the_new_overload_adds_exactly_the_two_edges
//  M17 the licensing cycle row need not be the newest (drop the max(seq) conjunct)                                 -> The_replaced_row_guard_is_the_0071_body_except_the_transition_record_check (N-H1)
//  M18 the chain check or the first-row check dropped from the consistency function                               -> The_replaced_consistency_function_keeps_the_old_branch_and_checks_both_logs (N-H1)
//  M15 the cycle guard loses the cross-log idempotency check (M-1)                                              -> The_cycle_guard_is_fail_closed_stamps_the_setting_and_serialises_on_the_cheque_row
//  M16 an enabled version without a cap is allowed (the 101-cycle CHECK can strand a cheque)                      -> The_setting_check_requires_legal_reference_and_a_different_approver_for_an_enabled_version
//  M14 Endorsed (6) reachable from any state in function or machine                                               -> Rule_function_edges_equal_the_machine_over_every_direction_from_to_triple
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Cy = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeCycleTransition;
using Sm = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeStopMark;
using St = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeRepresentSetting;
using Ch = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque;
using Tr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeTransition;
using Rl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeRule;

namespace Hasm.Infrastructure.Tests;

public sealed class ChequeRepresentOutgoingSchemaTests
{
    private static string Dir => Path.Combine(FindRoot(), "src", "backend", "Hasm.Infrastructure", "CompanyDatabase", "Migrations");
    private static string Raw => File.ReadAllText(Path.Combine(Dir, "0085_company_cheque_represent_outgoing_states.sql"));
    private static string Old => File.ReadAllText(Path.Combine(Dir, "0071_company_cheque_register.sql"));
    private static string Strip(string s) => string.Join('\n', s.Split('\n').Where(l => !l.TrimStart().StartsWith("--")));
    private static string Code => Strip(Raw);
    private static string FindRoot() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent; return d!.FullName; }

    /// <summary>One whole function (CREATE [OR REPLACE] FUNCTION name(...) ... closing $$;) of the given script.</summary>
    private static string Function(string script, string name) { var m = Regex.Match(script, $@"CREATE (?:OR REPLACE )?FUNCTION {name}\(.*?\n\$\$;", RegexOptions.Singleline); Assert.True(m.Success, name); return m.Value; }
    private static string Normal(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    private static HashSet<(int Dir, int From, int To)> SqlEdges()
    {
        var f = Function(Code, Rl.FnCanTransition); var edges = new HashSet<(int, int, int)>();
        var parts = Regex.Match(f, @"WHEN 1 THEN(.*?)WHEN 2 THEN(.*?)ELSE false END", RegexOptions.Singleline); Assert.True(parts.Success);
        for (var d = 1; d <= 2; d++)
        {
            var text = parts.Groups[d].Value;
            foreach (Match c in Regex.Matches(text, @"from_state = (\d) AND to_state (?:IN \(([\d, ]+)\)|= (\d))"))
                foreach (var to in c.Groups[2].Success ? c.Groups[2].Value.Split(',').Select(x => int.Parse(x.Trim())) : [int.Parse(c.Groups[3].Value)]) edges.Add((d, int.Parse(c.Groups[1].Value), to));
            // every OR-part must be exactly one parsed shape (an extra part such as "OR true" must not pass unseen)
            var shapes = Regex.Replace(text, @"\(?from_state = \d AND to_state (?:IN \([\d, ]+\)|= \d)\)?", "").Replace("OR", "").Trim().TrimEnd(';').Trim();
            Assert.Equal("", Regex.Replace(shapes, @"[()\s]", ""));
        }
        return edges;
    }

    [Fact]
    public void Rule_function_edges_equal_the_machine_over_every_direction_from_to_triple()
    {
        var sql = SqlEdges(); var machine = new HashSet<(int, int, int)>();
        foreach (var d in Enum.GetValues<ChequeDirection>()) foreach (var f in Enum.GetValues<ChequeState>()) foreach (var t in Enum.GetValues<ChequeState>())
            if (ChequeStateMachine.CanTransition(d, f, t, representationEnabled: true)) machine.Add(((int)d + 1, (int)f, (int)t));
        Assert.Equal(machine.OrderBy(x => x).ToList(), sql.OrderBy(x => x).ToList());
        Assert.DoesNotContain(sql, e => e.To == 6 || e.From == 6);   // Endorsed stays refused (R-01)
        Assert.Contains((1, 4, 0), sql); Assert.Contains((2, 0, 4), sql); Assert.DoesNotContain((2, 4, 0), sql); Assert.DoesNotContain((1, 5, 0), sql);
    }

    [Fact]
    public void Exactly_the_three_approved_functions_are_replaced()
    {
        var replaced = Regex.Matches(Code, @"CREATE OR REPLACE FUNCTION (f_[0-9a-f]{8})\(").Select(m => m.Groups[1].Value).OrderBy(x => x).ToList();
        Assert.Equal(new[] { Rl.FnCanTransition, Ch.FnGuard, Rl.FnCheckConsistent }.OrderBy(x => x).ToList(), replaced);
        // every function created by 0071 that is not on the list is untouched: no other 0071 function name is created or replaced here
        foreach (var n in Regex.Matches(Old, @"CREATE FUNCTION (f_[0-9a-f]{8})\(").Select(m => m.Groups[1].Value).Where(n => !replaced.Contains(n)))
            Assert.DoesNotContain($"FUNCTION {n}(", Code);
        // the replaced row guard is attached by 0071 and stays attached: this migration creates no second trigger on the register
        Assert.DoesNotContain($"ON {Ch.Table} ", Code);
    }

    [Fact]
    public void The_migration_contains_no_removal_alteration_seed_dynamic_sql_or_security_definer()
    {
        Assert.DoesNotMatch(@"(?im)\bDROP\b|\bALTER\b|\bDELETE\s+FROM\b|\bINSERT\s+INTO\b|^\s*UPDATE\b|SECURITY\s+DEFINER|\bEXECUTE\s+'|\bEXECUTE\s+format|search_path|\bGRANT\b|CREATE\s+(?:UNIQUE\s+)?INDEX\s+\w+\s+ON\s+" + Ch.Table, Code);
        Assert.Empty(Regex.Matches(Code, @"(?<!BEFORE )\bTRUNCATE\b"));
        Assert.Equal(3, Regex.Matches(Code, @"(?m)^CREATE TABLE ").Count);   // exactly the three new tables
    }

    [Fact]
    public void The_replaced_row_guard_is_the_0071_body_except_the_transition_record_check()
    {
        // ORDER- and DUPLICATE-sensitive (review L-4): the replaced body equals the 0071 body line for line, except the header (OR REPLACE) and the single EXISTS line, which becomes the two-part check
        var o = Function(Old, Ch.FnGuard).Split('\n').Select(l => l.Trim()).ToList(); var n = Function(Code, Ch.FnGuard).Split('\n').Select(l => l.Trim()).ToList();
        var at = o.FindIndex(l => l.StartsWith("IF NOT EXISTS (SELECT 1 FROM " + Tr.Table)); Assert.True(at > 0);
        Assert.Equal(o.Count + 2, n.Count);   // one old line became three (two alternatives, the second with its newest-row conjunct on its own line)
        Assert.Equal("CREATE OR REPLACE " + o[0]["CREATE ".Length..], n[0]);
        Assert.Equal(o.Skip(1).Take(at - 1).ToList(), n.Skip(1).Take(at - 1).ToList());   // everything before the check, in order (INSERT branch, immutable list, revision and rule checks)
        Assert.Equal(o.Skip(at + 1).ToList(), n.Skip(at + 3).ToList());   // everything after it, in order (the refusal text, RETURN NEW, END, closing)
        var check = Normal(n[at] + " " + n[at + 1] + " " + n[at + 2]);
        // both alternatives bind the SAME cheque, the leaving state, the target state and the CURRENT transaction
        foreach (var (table, c, f, t2, x) in new[] { (Tr.Table, Tr.ChequeId, Tr.FromState, Tr.ToState, Tr.TxId), (Cy.Table, Cy.ChequeId, Cy.FromState, Cy.ToState, Cy.TxId) })
            Assert.Contains($"FROM {table} t WHERE t.{c} = OLD.{Ch.Id} AND t.{f} = OLD.{Ch.State} AND t.{t2} = NEW.{Ch.State} AND t.{x} = txid_current()", check);
        // review N-H1: the licensing cycle row must be the NEWEST row of the cheque, so an earlier row of the same transaction with the same edge cannot license a second register change
        Assert.Contains($"AND t.{Cy.SeqNo} = (SELECT max(u.{Cy.SeqNo}) FROM {Cy.Table} u WHERE u.{Cy.ChequeId} = OLD.{Ch.Id})))", check);
        Assert.DoesNotContain("max(u.", check[..check.IndexOf(") OR EXISTS", StringComparison.Ordinal)]);   // the 0071-log alternative stays exactly as in 0071
        Assert.StartsWith("IF NOT (EXISTS", check); Assert.EndsWith("THEN", check); Assert.Equal(1, Regex.Matches(check, @"\) OR EXISTS").Count);
    }

    [Fact]
    public void The_replaced_consistency_function_keeps_the_old_branch_and_checks_both_logs()
    {
        var f = Normal(Function(Code, Rl.FnCheckConsistent)); var o = Function(Old, Rl.FnCheckConsistent);
        foreach (Match m in Regex.Matches(o, @"RAISE EXCEPTION '([^']+)'")) Assert.Contains(m.Groups[1].Value, f);   // every old refusal text is kept
        Assert.Contains("IF rev <> n + k + 1 THEN", f);
        Assert.Contains("IF lastold IS DISTINCT FROM 4 THEN", f);
        Assert.Contains("IF maxseq <> k THEN", f);
        // review N-H1: continuity, checked at commit independently of the row guards
        Assert.Contains($"t.{Cy.SeqNo} = 1 AND t.{Cy.FromState} = 4", f);
        Assert.Contains($"JOIN {Cy.Table} p ON p.{Cy.ChequeId} = t.{Cy.ChequeId} AND p.{Cy.SeqNo} = t.{Cy.SeqNo} - 1 WHERE t.{Cy.ChequeId} = cid AND t.{Cy.FromState} <> p.{Cy.ToState}", f);
        Assert.Contains("is not a continuous chain", f);
        Assert.Contains($"ORDER BY t.{Tr.FromState} DESC LIMIT 1", f);   // the first-cycle rule is unchanged
        Assert.Contains($"ORDER BY t.{Cy.SeqNo} DESC LIMIT 1", f);
        Assert.Equal(Cy.Table, Regex.Match(Code, $@"CREATE CONSTRAINT TRIGGER {Cy.TrCommit} AFTER INSERT ON (t_[0-9a-f]{{8}}) DEFERRABLE INITIALLY DEFERRED").Groups[1].Value);
    }

    [Fact]
    public void The_cycle_guard_is_fail_closed_stamps_the_setting_and_serialises_on_the_cheque_row()
    {
        var g = Normal(Function(Code, Cy.FnGuard));
        Assert.Contains("current_setting('transaction_isolation') <> 'read committed'", g);
        Assert.Contains($"FROM {Ch.Table} c WHERE c.{Ch.Id} = NEW.{Cy.ChequeId} FOR UPDATE", g);
        Assert.Contains($"FROM {St.Table} v ORDER BY v.{St.Version} DESC LIMIT 1", g);
        Assert.Contains("IF NOT FOUND OR NOT en THEN RAISE EXCEPTION 're-presentation of returned cheques is not enabled for this company'", g);   // empty or disabled: refused
        Assert.Contains($"NEW.{Cy.SettingVersion} := ver", g);   // the version is stamped by the database, never trusted
        Assert.Contains("IF maxrep IS NULL OR reps + 1 > maxrep THEN", g);   // an enabled version always carries the cap (CHECK); NULL is refused here too
        Assert.Contains($"NEW.{Cy.SeqNo} <> cnt + 1", g); Assert.Contains($"NEW.{Cy.CycleNo} <> reps + 1", g);
        Assert.Contains($"NEW.{Cy.TxId} := txid_current()", g);
        // review M-1: a key already used by this cheque in the ORIGINAL log is refused before anything else is written
        Assert.Contains($"IF EXISTS (SELECT 1 FROM {Tr.Table} o WHERE o.{Tr.ChequeId} = NEW.{Cy.ChequeId} AND o.{Tr.IdempotencyKey} = NEW.{Cy.IdempotencyKey}) THEN RAISE EXCEPTION 'the idempotency key was already used", g);
        Assert.Contains("IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque cycle transition records are append-only'", g);
        Assert.True(g.IndexOf("FOR UPDATE") < g.IndexOf($"FROM {St.Table}"), "the cheque row is locked before the setting is read");
    }

    [Fact]
    public void The_setting_check_requires_legal_reference_and_a_different_approver_for_an_enabled_version()
    {
        var table = Regex.Match(Code, $@"CREATE TABLE {St.Table} \(.*?\n\);", RegexOptions.Singleline).Value; Assert.NotEmpty(table); var t = Normal(table);
        Assert.Contains($"AND (NOT {St.Enabled} OR ({St.LegalValidationReference} IS NOT NULL AND {St.ApprovedBy} IS NOT NULL AND {St.ApprovedBy} <> {St.RecordedBy} AND {St.MaxRepresentCount} IS NOT NULL))", t);   // review L-1: an enabled version always carries a cap, so the 101-cycle CHECK can never strand a cheque
        Assert.Contains($"{St.MaxRepresentCount} BETWEEN 1 AND 100", t);
        Assert.DoesNotContain("DEFAULT", t);   // no default can enable anything; nothing is seeded
    }

    [Fact]
    public void Every_new_table_is_append_only_and_the_commit_time_triggers_are_deferred()
    {
        foreach (var (table, row, trunc, fn) in new[] { (St.Table, St.TrRow, St.TrTruncate, St.FnGuard), (Cy.Table, Cy.TrRow, Cy.TrTruncate, Cy.FnGuard), (Sm.Table, Sm.TrRow, Sm.TrTruncate, Sm.FnGuard) })
        {
            Assert.Contains($"CREATE TRIGGER {row} BEFORE INSERT OR UPDATE OR DELETE ON {table} FOR EACH ROW EXECUTE FUNCTION {fn}()", Code);
            Assert.Contains($"CREATE TRIGGER {trunc} BEFORE TRUNCATE ON {table} FOR EACH STATEMENT EXECUTE FUNCTION {fn}()", Code);
            Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC;", Code);
            Assert.Contains("IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION", Function(Code, fn));
        }
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {Cy.TrCommit} AFTER INSERT ON {Cy.Table} DEFERRABLE INITIALLY DEFERRED", Code);
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {Sm.TrCommit} AFTER INSERT ON {Sm.Table} DEFERRABLE INITIALLY DEFERRED", Code);
        var mark = Normal(Function(Code, Sm.FnGuard));
        Assert.Contains("IF dir <> 2 OR cur <> 5 THEN", mark);   // only a cancelled OUTGOING cheque
        Assert.Contains($"t.{Tr.FromState} = 0 AND t.{Tr.ToState} = 5 AND t.{Tr.TxId} = txid_current()", mark);   // in the transaction of the cancellation
    }

    [Fact]
    public void The_old_log_freeze_trigger_is_additive_and_requires_the_outgoing_reason()
    {
        Assert.Contains($"CREATE TRIGGER {Cy.TrOldLogFreeze} BEFORE INSERT ON {Tr.Table} FOR EACH ROW EXECUTE FUNCTION {Cy.FnOldLogFreeze}()", Code);
        var f = Normal(Function(Code, Cy.FnOldLogFreeze));
        Assert.Contains($"FOR UPDATE", f);
        Assert.Contains($"IF EXISTS (SELECT 1 FROM {Cy.Table} t WHERE t.{Cy.ChequeId} = NEW.{Tr.ChequeId}) THEN RAISE EXCEPTION", f);
        Assert.Contains($"IF dir = 2 AND NEW.{Tr.ToState} = 4 AND NEW.{Tr.Note} IS NULL THEN RAISE EXCEPTION 'an outgoing returned transition needs a reason'", f);
    }

    [Fact]
    public void The_three_argument_machine_is_unchanged_and_the_new_overload_adds_exactly_the_two_edges()
    {
        // review M-2 decision: the 3-argument overload keeps today's meaning (the service and its tests are unaffected)
        Assert.False(ChequeStateMachine.CanTransition(ChequeDirection.Outgoing, ChequeState.Portfolio, ChequeState.Returned));
        foreach (var d in Enum.GetValues<ChequeDirection>()) foreach (var f in Enum.GetValues<ChequeState>()) Assert.False(ChequeStateMachine.CanTransition(d, f, ChequeState.Portfolio));
        // the 4-argument overload: outgoing 0 to 4 always, incoming 4 to 0 only with the setting on, nothing else differs from the 3-argument one
        foreach (var d in Enum.GetValues<ChequeDirection>()) foreach (var f in Enum.GetValues<ChequeState>()) foreach (var to in Enum.GetValues<ChequeState>())
        {
            var extra = (d == ChequeDirection.Outgoing && f == ChequeState.Portfolio && to == ChequeState.Returned) ? 1 : 0;
            Assert.Equal(ChequeStateMachine.CanTransition(d, f, to) || extra == 1, ChequeStateMachine.CanTransition(d, f, to, false));
            var rep = d == ChequeDirection.Incoming && f == ChequeState.Returned && to == ChequeState.Portfolio;
            Assert.Equal(ChequeStateMachine.CanTransition(d, f, to, false) || rep, ChequeStateMachine.CanTransition(d, f, to, true));
        }
        Assert.False(ChequeStateMachine.CanTransition(ChequeDirection.Outgoing, ChequeState.Returned, ChequeState.Portfolio, true));   // outgoing Returned is terminal
        Assert.False(ChequeStateMachine.CanTransition(ChequeDirection.Incoming, ChequeState.Portfolio, ChequeState.Returned, true));
    }

    [Fact]
    public void Stopped_is_not_a_state_and_endorsement_stays_refused()
    {
        Assert.Equal(7, Enum.GetValues<ChequeState>().Length);   // Portfolio .. Cancelled, Endorsed: no Stopped member (owner question U1)
        foreach (var d in Enum.GetValues<ChequeDirection>()) foreach (var f in Enum.GetValues<ChequeState>())
            foreach (var flag in new[] { false, true }) Assert.False(ChequeStateMachine.CanTransition(d, f, ChequeState.Endorsed, flag));
        foreach (var d in Enum.GetValues<ChequeDirection>()) foreach (var f in Enum.GetValues<ChequeState>()) Assert.False(ChequeStateMachine.CanTransition(d, f, ChequeState.Endorsed));
        Assert.True(ChequeStateMachine.CanTransition(ChequeDirection.Outgoing, ChequeState.Portfolio, ChequeState.Cancelled));
    }
}
