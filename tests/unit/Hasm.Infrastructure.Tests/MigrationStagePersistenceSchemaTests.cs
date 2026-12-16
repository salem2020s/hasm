// CANDIDATE unit tests (no PostgreSQL) for company migration 0083, migration stage persistence. Destination once authorized:
// tests/unit/Hasm.Infrastructure.Tests/MigrationStagePersistenceSchemaTests.cs. They read the GENERATED migration text (Migrations/0083_company_migration_stage.sql) and parse what the SQL says, then compare it with what
// the pure MigrationStageMachine and MigrationDutyProfileRules decide; no C# copy of the SQL rules is used as the oracle. Not compiled, not run: NOT VERIFIED. Expected count to register: 8 facts.
//
// MUTATION LIST (each mutation of the SQL must make at least one fact below fail; killed by the reviewer's exact re-implementation of the assertions on the previous revision where noted):
//  M1 drop the preparer-accepter pair (P-C) from CkDuties                        -> Duty_pairs_parsed_from_CkDuties_equal_the_pairs_derived_from_the_machine
//  M2 add an extra edge (for example Approve 3 -> 3)                              -> The_edge_set_of_the_event_guard_equals_the_machine_edge_set_exactly
//  M3 Withdraw no longer preparer-only (drop 8 from IN (1, 7, 8))                 -> The_actor_rules_of_the_event_guard_match_the_machine
//  M4 apply gate only on Accept                                                    -> The_apply_gate_refuses_apply_and_accept
//  M8 the isolation refusal removed from either guard, or weakened back to REPEATABLE READ only (<> 'read committed' required)                    -> The_version_guard_refuses_origin_two_and_the_check_ties_origin_to_the_request_link (both guards scanned) and the PG fact A_repeatable_read_transaction_cannot_create...
//  M9 an extra OR-part in the edge list, such as (NEW.action = 2 AND true)        -> The_edge_set_of_the_event_guard_equals_the_machine_edge_set_exactly (every part must match the shape in full)
//  M10 the stage-side advisory lock moved after the profile read                   -> PostgreSQL fact ..._serialised_by_the_advisory_lock_in_both_orders (order 2); the unit fact pins the lock first
//  M5 origin 2 allowed beyond the first version / origin 2 not refused             -> The_version_guard_refuses_origin_two_and_the_check_ties_origin_to_the_request_link
//  M6 self-approval check removed                                                  -> The_actor_rules_of_the_event_guard_match_the_machine
//  M7 stage guard stops refusing a plan-hash change on Reject/Cancel               -> PostgreSQL fact Plan_hash_digest_approver_cutover_timezone_identity_and_apply_columns_cannot_change... (a unit scan cannot see it)
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DataMigration;
using Ev = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStageEvent;
using St = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStage;
using Vr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationDutyProfileVersion;
using Rq = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationDutyProfileRequest;

namespace Hasm.Infrastructure.Tests;

public sealed class MigrationStagePersistenceSchemaTests
{
    private static string Raw => File.ReadAllText(Path.Combine(FindRoot(), "src", "backend", "Hasm.Infrastructure", "CompanyDatabase", "Migrations", "0083_company_migration_stage.sql"));
    private static string Code => string.Join('\n', Raw.Split('\n').Where(l => !l.TrimStart().StartsWith("--")));
    private static string FindRoot() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent; return d!.FullName; }
    private static readonly Guid[] Users = Enumerable.Range(1, 4).Select(i => new Guid(i, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0])).ToArray();
    private static readonly IReadOnlySet<string> All = new HashSet<string> { MigrationPermissions.Prepare, MigrationPermissions.Approve, MigrationPermissions.Apply, MigrationPermissions.Accept };
    private static readonly MigrationPolicy Authorized = new(ApplyAuthorized: true);

    /// <summary>The text of one named function of the migration, from CREATE FUNCTION to its closing $$;.</summary>
    private static string Function(string name) { var m = Regex.Match(Code, $@"CREATE FUNCTION {name}\(\).*?\n\$\$;", RegexOptions.Singleline); Assert.True(m.Success, name); return m.Value; }
    /// <summary>Which function a trigger of the table calls (by trigger name token), so the tests find the guard without hard-coding the opaque names.</summary>
    private static string FunctionOfTrigger(string trigger) { var m = Regex.Match(Code, $@"CREATE (?:CONSTRAINT )?TRIGGER {trigger} .*? EXECUTE FUNCTION (f_[0-9a-f]{{8}})\(\)"); Assert.True(m.Success, trigger); return m.Groups[1].Value; }
    private static string EventGuard => Function(FunctionOfTrigger(Ev.TrRow));
    private static string StageGuard => Function(FunctionOfTrigger(St.TrRow));
    private static string VersionGuard => Function(FunctionOfTrigger(Vr.TrRow));

    private static HashSet<(int Action, int From, int To)> MachineEdges()
    {
        var edges = new HashSet<(int, int, int)>();
        foreach (var state in new[] { MigrationStageState.Draft, MigrationStageState.Prepared, MigrationStageState.Approved, MigrationStageState.Applied, MigrationStageState.Accepted, MigrationStageState.Rejected, MigrationStageState.Cancelled })
        foreach (var profile in Enum.GetValues<MigrationDutyProfile>())
        foreach (var action in Enum.GetValues<MigrationAction>())
        foreach (var actor in new[] { Users[0], Users[1], Users[2], Users[3] })
        {
            var stage = new MigrationStageSnapshot(state, 5, "plan", Users[0], state >= MigrationStageState.Approved && state != MigrationStageState.Rejected ? Users[1] : null,
                state is MigrationStageState.Applied or MigrationStageState.Accepted ? Users[2] : null, state == MigrationStageState.Accepted ? Users[3] : null, "ev", profile);
            // DEFAULT policy: apply is not authorized, so Apply never appears; Accept needs Applied and is judged with the same default
            var r = MigrationStageMachine.Evaluate(stage, new MigrationTransitionRequest(action, actor, 5, "plan", true, true, true, true, true, EvidenceDigest: "ev", CompanyProfile: profile, Permissions: All));
            if (r.Allowed && state is not (MigrationStageState.Applied or MigrationStageState.Accepted)) edges.Add(((int)action, (int)state, (int)r.NextState));
        }
        return edges;
    }

    private static HashSet<(int, int, int)> SqlEdges()
    {
        var guard = EventGuard; var m = Regex.Match(guard, @"IF NOT \(\((.*?)\)\) THEN\s+RAISE EXCEPTION 'invalid_transition'", RegexOptions.Singleline); Assert.True(m.Success);
        var edges = new HashSet<(int, int, int)>();
        foreach (Match c in Regex.Matches(m.Groups[1].Value, $@"NEW\.{Ev.Action} = (\d) AND NEW\.{Ev.FromState} (?:= (\d)|IN \(([\d, ]+)\)) AND NEW\.{Ev.ToState} = (\d)"))
        {
            var froms = c.Groups[2].Success ? [int.Parse(c.Groups[2].Value)] : c.Groups[3].Value.Split(',').Select(s => int.Parse(s.Trim())).ToArray();
            foreach (var f in froms) edges.Add((int.Parse(c.Groups[1].Value), f, int.Parse(c.Groups[4].Value)));
        }
        // EVERY OR-part must be one of the two parsed shapes in FULL (an extra part such as "(NEW.a = 2 AND true)" or an IN (...) of another shape fails here, not silently)
        var parts = Regex.Split(m.Groups[1].Value, @"\)\s+OR\s+\(");
        var shape = new Regex($@"^NEW\.{Ev.Action} = \d AND NEW\.{Ev.FromState} (?:= \d|IN \([\d, ]+\)) AND NEW\.{Ev.ToState} = \d$");
        Assert.All(parts, part => Assert.Matches(shape, part.Trim()));
        Assert.Equal(parts.Length, Regex.Matches(m.Groups[1].Value, $@"NEW\.{Ev.Action} = \d AND NEW\.{Ev.FromState}").Count);
        return edges;
    }

    [Fact]
    public void The_enum_catalogues_equal_the_closed_lists_of_the_schema()
    {
        Assert.Equal(Enumerable.Range(1, 7).Select(i => (short)i), Enum.GetValues<MigrationStageState>().Select(s => (short)s).Order());
        Assert.Equal(Enumerable.Range(1, 8).Select(i => (short)i), Enum.GetValues<MigrationAction>().Select(a => (short)a).Order());
        Assert.Equal(new short[] { 1, 2 }, Enum.GetValues<MigrationDutyProfile>().Select(p => (short)p).Order());
        Assert.Contains($"{St.State} BETWEEN 1 AND 7", Code); Assert.Contains($"{Ev.Action} BETWEEN 1 AND 8", Code); Assert.Contains($"{St.Profile} IN (1, 2)", Code);
    }

    [Fact]
    public void The_edge_set_of_the_event_guard_equals_the_machine_edge_set_exactly()
    {
        var machine = MachineEdges();
        Assert.Equal(new[] { (1, 1, 2), (2, 2, 3), (3, 2, 6), (6, 1, 7), (6, 2, 7), (6, 3, 7), (7, 1, 1), (8, 2, 1), (8, 3, 1) }.OrderBy(x => x), machine.OrderBy(x => x));      // the machine itself (Apply/Accept excluded: not authorized)
        Assert.Equal(machine.OrderBy(x => x), SqlEdges().OrderBy(x => x));                                                                                                      // EXACT: no missing and no extra edge in the SQL
    }

    [Fact]
    public void The_apply_gate_refuses_apply_and_accept()
    {
        var g = EventGuard;
        Assert.Matches(new Regex($@"IF NEW\.{Ev.Action} IN \(4, 5\) OR NEW\.{Ev.ToState} IN \(4, 5\) THEN RAISE EXCEPTION 'apply_not_authorized"), g);
        Assert.True(g.IndexOf("apply_not_authorized", StringComparison.Ordinal) < g.IndexOf("SELECT * INTO st", StringComparison.Ordinal));                                   // refused before any stage lookup
        Assert.Matches(new Regex($@"IF OLD\.{St.State} >= 4 THEN RAISE EXCEPTION 'opening_data_immutable"), StageGuard);
        Assert.Matches(new Regex($@"NEW\.{St.AppliedBy} IS DISTINCT FROM OLD\.{St.AppliedBy} OR NEW\.{St.AcceptedBy} IS DISTINCT FROM OLD\.{St.AcceptedBy} OR NEW\.{St.ApplyEvidenceDigest} IS DISTINCT FROM OLD\.{St.ApplyEvidenceDigest}"), StageGuard);
        Assert.False(MigrationPolicy.Current.ApplyAuthorized);
        var r = MigrationStageMachine.Evaluate(new MigrationStageSnapshot(MigrationStageState.Approved, 5, "p", Users[0], Users[1], null, null, "e", MigrationDutyProfile.TwoPerson),
            new MigrationTransitionRequest(MigrationAction.Apply, Users[0], 5, "p", true, true, true, true, EvidenceDigest: "e", CompanyProfile: MigrationDutyProfile.TwoPerson, Permissions: All));
        Assert.Contains("apply_not_authorized", r.Refusals);
    }

    private static (HashSet<(char, char)> Both, HashSet<(char, char)> FourOnly) ParseDuties()
    {
        var m = Regex.Match(Code, $@"CONSTRAINT {St.CkDuties} CHECK \((.*?)\)\n\);", RegexOptions.Singleline); Assert.True(m.Success);
        var letter = new Dictionary<string, char> { [St.PreparedBy] = 'P', [St.ApprovedBy] = 'A', [St.AppliedBy] = 'X', [St.AcceptedBy] = 'C' };
        var text = m.Groups[1].Value; var split = Regex.Match(text, $@"AND \({St.Profile} <> 1 OR \((.*)\)\)$", RegexOptions.Singleline); Assert.True(split.Success);
        HashSet<(char, char)> Pairs(string s) => Regex.Matches(s, @"\((c_[0-9a-f]{8}) IS NULL OR (c_[0-9a-f]{8}) IS NULL OR \1 <> \2\)").Select(x => Norm(letter[x.Groups[1].Value], letter[x.Groups[2].Value])).ToHashSet();
        return (Pairs(text[..split.Index]), Pairs(split.Groups[1].Value));
    }
    private static (char, char) Norm(char a, char b) => a < b ? (a, b) : (b, a);

    private static bool ChainAllowed(MigrationDutyProfile profile, Guid p, Guid a, Guid x, Guid c)
    {
        var approve = MigrationStageMachine.Evaluate(new MigrationStageSnapshot(MigrationStageState.Prepared, 1, "p", p, null, null, null, "e", profile), new(MigrationAction.Approve, a, 1, "p", EvidenceDigest: "e", CompanyProfile: profile, Permissions: All), Authorized);
        var apply = MigrationStageMachine.Evaluate(new MigrationStageSnapshot(MigrationStageState.Approved, 2, "p", p, a, null, null, "e", profile), new(MigrationAction.Apply, x, 2, "p", true, true, true, true, EvidenceDigest: "e", CompanyProfile: profile, Permissions: All), Authorized);
        var accept = MigrationStageMachine.Evaluate(new MigrationStageSnapshot(MigrationStageState.Applied, 3, "p", p, a, x, null, "e", profile), new(MigrationAction.Accept, c, 3, CompanyProfile: profile, PostApplyReconciliationPassed: true, Permissions: All), Authorized);
        return approve.Allowed && apply.Allowed && accept.Allowed;
    }

    [Fact]
    public void Duty_pairs_parsed_from_CkDuties_equal_the_pairs_derived_from_the_machine()
    {
        var (both, fourOnly) = ParseDuties();
        // derive from the machine: a pair is forbidden in a profile when making exactly that pair coincide (the other two duties distinct users) makes the chain refuse
        var duties = "PAXC"; var forbidden = new Dictionary<MigrationDutyProfile, HashSet<(char, char)>>();
        foreach (var profile in Enum.GetValues<MigrationDutyProfile>())
        {
            var set = new HashSet<(char, char)>();
            for (var i = 0; i < 4; i++) for (var j = i + 1; j < 4; j++)
            {
                var who = new Dictionary<char, Guid> { ['P'] = Users[0], ['A'] = Users[1], ['X'] = Users[2], ['C'] = Users[3] };
                who[duties[j]] = who[duties[i]];
                if (!ChainAllowed(profile, who['P'], who['A'], who['X'], who['C'])) set.Add(Norm(duties[i], duties[j]));
            }
            forbidden[profile] = set;
        }
        Assert.Equal(forbidden[MigrationDutyProfile.TwoPerson].OrderBy(x => x), both.OrderBy(x => x));                                                                                     // both profiles
        Assert.Equal(forbidden[MigrationDutyProfile.FourPerson].OrderBy(x => x), both.Union(fourOnly).OrderBy(x => x));                                                                    // FourPerson = both + P-X + A-C
        Assert.Equal(new[] { ('A', 'C'), ('P', 'X') }.OrderBy(x => x), fourOnly.OrderBy(x => x));
        // and the whole assignment space, decided by the PARSED pairs, equals the machine
        foreach (var profile in Enum.GetValues<MigrationDutyProfile>())
        foreach (var p in Users) foreach (var a in Users) foreach (var x in Users) foreach (var c in Users)
        {
            var who = new Dictionary<char, Guid> { ['P'] = p, ['A'] = a, ['X'] = x, ['C'] = c };
            var pairsOk = !both.Concat(profile == MigrationDutyProfile.FourPerson ? fourOnly : []).Any(q => who[q.Item1] == who[q.Item2]);
            Assert.Equal(ChainAllowed(profile, p, a, x, c), pairsOk);
        }
    }

    [Fact]
    public void The_minimum_distinct_users_of_each_profile_is_the_smallest_assignment_the_parsed_check_accepts()
    {
        var (both, fourOnly) = ParseDuties();
        foreach (var profile in Enum.GetValues<MigrationDutyProfile>())
        {
            var best = int.MaxValue;
            foreach (var p in Users) foreach (var a in Users) foreach (var x in Users) foreach (var c in Users)
            {
                var who = new Dictionary<char, Guid> { ['P'] = p, ['A'] = a, ['X'] = x, ['C'] = c };
                if (!both.Concat(profile == MigrationDutyProfile.FourPerson ? fourOnly : []).Any(q => who[q.Item1] == who[q.Item2])) best = Math.Min(best, new[] { p, a, x, c }.Distinct().Count());
            }
            Assert.Equal(MigrationDutyProfileRules.MinimumUsers(profile), best);
        }
    }

    [Fact]
    public void The_actor_rules_of_the_event_guard_match_the_machine()
    {
        var g = EventGuard; var act = Ev.Actor;
        // preparer-only actions: Prepare, Edit, Withdraw (not_stage_preparer); approve and reject never by the preparer; cancel of a draft by the preparer; cancel of a prepared or approved stage by the preparer or the approver
        Assert.Contains($"IF NEW.{Ev.Action} IN (1, 7, 8) AND NEW.{act} <> st.{St.PreparedBy} THEN RAISE EXCEPTION 'not_stage_preparer'", g);
        Assert.Contains($"IF NEW.{Ev.Action} IN (2, 3) AND NEW.{act} = st.{St.PreparedBy} THEN RAISE EXCEPTION 'self_approval_forbidden'", g);
        Assert.Contains($"NEW.{Ev.Action} = 6 AND st.{St.State} = 1 AND NEW.{act} <> st.{St.PreparedBy} THEN RAISE EXCEPTION 'not_stage_preparer'", g);
        Assert.Contains($"NEW.{Ev.Action} = 6 AND st.{St.State} <> 1 AND NEW.{act} <> st.{St.PreparedBy} AND NEW.{act} IS DISTINCT FROM st.{St.ApprovedBy} THEN RAISE EXCEPTION 'duty_separation_violation'", g);
        // the machine says the same (codes included)
        string Code1(MigrationStageState s, MigrationAction a, Guid actor, Guid? approver) => MigrationStageMachine.Evaluate(new MigrationStageSnapshot(s, 5, s >= MigrationStageState.Prepared ? "p" : null, Users[0], approver, null, null, s >= MigrationStageState.Prepared ? "e" : null, MigrationDutyProfile.FourPerson),
            new(a, actor, 5, "p", true, true, true, true, true, EvidenceDigest: "e", CompanyProfile: MigrationDutyProfile.FourPerson, Permissions: All)).Refusals.FirstOrDefault() ?? "allowed";
        Assert.Equal("not_stage_preparer", Code1(MigrationStageState.Prepared, MigrationAction.Withdraw, Users[1], null));
        Assert.Equal("not_stage_preparer", Code1(MigrationStageState.Draft, MigrationAction.Edit, Users[1], null));
        Assert.Equal("not_stage_preparer", Code1(MigrationStageState.Draft, MigrationAction.Cancel, Users[1], null));
        Assert.Equal("self_approval_forbidden", Code1(MigrationStageState.Prepared, MigrationAction.Approve, Users[0], null));
        Assert.Equal("self_approval_forbidden", Code1(MigrationStageState.Prepared, MigrationAction.Reject, Users[0], null));
        Assert.Equal("duty_separation_violation", Code1(MigrationStageState.Prepared, MigrationAction.Cancel, Users[2], null));
        Assert.Equal("allowed", Code1(MigrationStageState.Approved, MigrationAction.Cancel, Users[1], Users[1]));
    }

    [Fact]
    public void The_version_guard_refuses_origin_two_and_the_check_ties_origin_to_the_request_link()
    {
        var g = VersionGuard; var o = Vr.Origin;
        Assert.Matches(new Regex($@"BEGIN\s+IF NEW\.{o} = 2 THEN RAISE EXCEPTION 'profile_bootstrap_not_enabled"), g);                                                             // FIRST statement of the guard
        Assert.Contains("pg_advisory_xact_lock(-9005555585014814909)", g);
        Assert.Contains("pg_advisory_xact_lock(-9005555585014814909)", StageGuard);
        // the lock is followed (before any read of the profile or the open stages) by the refusal of every isolation level but READ COMMITTED, in BOTH guards; the stage guard takes it before reading the profile in force again
        foreach (var guard in new[] { g, StageGuard })
        {
            Assert.Matches(new Regex(@"pg_advisory_xact_lock\(-9005555585014814909\);\s+IF current_setting\('transaction_isolation'\) <> 'read committed' THEN RAISE EXCEPTION 'profile_lock_needs_read_committed"), guard);
        }
        var insertBranch = StageGuard[StageGuard.IndexOf("IF TG_OP = 'INSERT' THEN", StringComparison.Ordinal)..];
        Assert.True(insertBranch.IndexOf("pg_advisory_xact_lock", StringComparison.Ordinal) < insertBranch.IndexOf($"SELECT x.{Vr.Profile} INTO inforce", StringComparison.Ordinal));
        Assert.Contains($"{o} IN (1, 2)", Code);
        Assert.Matches(new Regex($@"\({o} = 1 AND {Vr.RequestId} IS NOT NULL AND {Vr.RequestedBy} IS NOT NULL AND {Vr.DecidedBy} IS NOT NULL"), Code);
        Assert.Matches(new Regex($@"\({o} = 2 AND {Vr.RequestId} IS NULL AND {Vr.RequestedBy} IS NULL AND {Vr.DecidedBy} IS NULL AND {Vr.SeqNo} = 1\)"), Code);
        // the open states of D-578 equal the states that block a profile change in the pure rule
        var blocking = Enum.GetValues<MigrationStageState>().Where(s => MigrationDutyProfileRules.EvaluateChange(new(MigrationDutyProfile.FourPerson, MigrationDutyProfile.TwoPerson, Users[0], Users[1],
            new HashSet<string> { MigrationPermissions.ProfileRequest }, new HashSet<string> { MigrationPermissions.ProfileApprove }, [s], 4)).Contains("profile_change_during_migration")).Select(s => (int)s).Order().ToArray();
        Assert.Equal(new[] { 1, 2, 3, 4 }, blocking);
        Assert.Contains($"{St.State} IN (1, 2, 3, 4)", g);
    }

    [Fact]
    public void The_migration_only_creates_nothing_is_seeded_dropped_granted_or_deleted()
    {
        Assert.DoesNotMatch(new Regex(@"\b(INSERT\s+INTO|DROP|ALTER\s+TABLE|GRANT|REVOKE|DELETE\s+FROM|TRUNCATE\s+TABLE|SECURITY\s+DEFINER)\b", RegexOptions.IgnoreCase), Code);
        Assert.Equal(4, Regex.Matches(Code, "CREATE TABLE").Count);
    }

    /// <summary>Review L1: every one of the four tables has its OWN BEFORE TRUNCATE statement trigger calling a refusal function with the table-specific message (the PostgreSQL facts assert the same messages; a plain TRUNCATE of a referenced table is refused by the foreign-key check first, so a removed trigger must not go unnoticed).</summary>
    [Fact]
    public void Each_of_the_four_tables_has_its_own_truncate_trigger_with_the_table_specific_refusal()
    {
        (string Table, string Trigger, string Message)[] expected =
        [
            (St.Table, St.TrTruncate, "migration stages are never deleted"),
            (Ev.Table, Ev.TrTruncate, "migration stage events are append-only"),
            (Rq.Table, Rq.TrTruncate, "duty profile requests are never deleted"),
            (Vr.Table, Vr.TrTruncate, "duty profile versions are append-only"),
        ];
        foreach (var (table, trigger, message) in expected)
        {
            Assert.Matches($@"CREATE TRIGGER {trigger} BEFORE TRUNCATE ON {table} FOR EACH STATEMENT EXECUTE FUNCTION f_[0-9a-f]{{8}}\(\);", Code);
            Assert.Contains($"RAISE EXCEPTION '{message}", Function(FunctionOfTrigger(trigger)));
        }
        Assert.Equal(4, Regex.Matches(Code, @"BEFORE TRUNCATE ON").Count);
    }
}
