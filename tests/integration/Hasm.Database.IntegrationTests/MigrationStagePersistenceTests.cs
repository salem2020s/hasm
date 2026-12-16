// CANDIDATE PostgreSQL facts for company migration 0083 (migration stage persistence). Destination once authorized:
// tests/integration/Hasm.Database.IntegrationTests/MigrationStagePersistenceTests.cs (extends B6TestBase of B6DraftMigrationTests.cs: PrepareB6, Sql<T>, FailMessage, AsRuntime). NO Skip.
// NOT compiled, NOT run (no PostgreSQL was used): NOT VERIFIED. Run only through scripts/test-pg/cloud-validate.sh (Cloud VM) or scripts/test-pg/local-pg-test.sh.
// Expected counts to register (DP-02): 17 [PostgresFact] + 1 [PostgresRoleFact] = 18, counts from source discovery.
// Conventions: every transition is ONE transaction: the logged event FIRST, then the stage UPDATE (FailMessage runs its statements in one transaction and returns the refusal text, null = committed).
// Scope of the state x action x profile x actor matrix of DESIGN 5.2 (honest reduction): states Draft, Prepared, Approved (Applied and Accepted are unreachable by design, the apply gate is tested separately), the six reachable actions
// (Prepare, Approve, Reject, Cancel, Edit, Withdraw), BOTH profiles (one fact each, the profile in force is set through the approved-request path) and three actors (preparer, designated approver, a third user); the policy of the
// machine is the default (ApplyAuthorized = false) with every application flag true and every permission granted, so only the twinned rules decide. Not covered by the matrix: the actor-coincidence of the later duties (applier, accepter),
// which are unreachable here and covered by the CkDuties facts (hostile rows with the guard triggers disabled by the owner role inside a rolled-back transaction).
using System.Data;
using Hasm.Infrastructure.DataMigration;
using Npgsql;
using St = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStage;
using Ev = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStageEvent;
using Rq = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationDutyProfileRequest;
using Vr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationDutyProfileVersion;

namespace Hasm.Database.IntegrationTests;

public class MigrationStagePersistenceTests : B6TestBase
{
    private static readonly Guid P = Guid.NewGuid(), A = Guid.NewGuid(), X = Guid.NewGuid(), C = Guid.NewGuid();
    private const string Plan = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Digest = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", Other = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
    private const IsolationLevel RC = IsolationLevel.ReadCommitted;
    private static string M(string? message) => message ?? "(committed)";

    private static string NewStage(Guid id, int profile = 1) => $"INSERT INTO {St.Table} ({St.Id},{St.Kind},{St.State},{St.Revision},{St.Profile},{St.CutoverDate},{St.TimezoneId},{St.PreparedBy},{St.CreatedAtUtc},{St.UpdatedAtUtc}) VALUES ('{id}',1,1,1,{profile},DATE '2026-01-01','Asia/Riyadh','{P}',now(),now())";
    private static string Event(Guid stage, long rev, int action, int from, int to, Guid actor, string? plan = null, string? digest = null) =>
        $"INSERT INTO {Ev.Table} ({Ev.Id},{Ev.StageId},{Ev.Revision},{Ev.Action},{Ev.FromState},{Ev.ToState},{Ev.Actor},{Ev.AtUtc},{Ev.PlanHash},{Ev.EvidenceDigest},{Ev.TxId}) VALUES ('{Guid.NewGuid()}','{stage}',{rev},{action},{from},{to},'{actor}',now()," +
        $"{(plan is null ? "NULL" : $"'{plan}'")},{(digest is null ? "NULL" : $"'{digest}'")},0)";
    private static string Upd(Guid id, long rev, string set) => $"UPDATE {St.Table} SET {St.Revision}={rev},{set} WHERE {St.Id}='{id}'";
    private static string DoPrepare(Guid id) => Upd(id, 2, $"{St.State}=2,{St.PlanHash}='{Plan}',{St.EvidenceDigest}='{Digest}'");
    private static string DoApprove(Guid id, Guid by) => Upd(id, 3, $"{St.State}=3,{St.ApprovedBy}='{by}'");

    /// <summary>A stage in the given state (1 Draft, 2 Prepared, 3 Approved by A) under the profile in force.</summary>
    private async Task<(Guid Id, long Rev)> StageIn(int state, int profile = 1)
    {
        var id = Guid.NewGuid();
        Assert.Null(await FailMessage(RC, NewStage(id, profile)));
        if (state >= 2) Assert.Null(await FailMessage(RC, Event(id, 2, 1, 1, 2, P, Plan, Digest), DoPrepare(id)));
        if (state >= 3) Assert.Null(await FailMessage(RC, Event(id, 3, 2, 2, 3, A, Plan, Digest), DoApprove(id, A)));
        return (id, state);
    }
    private static string Req(Guid id, int requested = 2, int current = 1) => $"INSERT INTO {Rq.Table} ({Rq.Id},{Rq.RequestedProfile},{Rq.CurrentProfileAtRequest},{Rq.RequestedBy},{Rq.RequestedAtUtc},{Rq.Reason},{Rq.Status}) VALUES ('{id}',{requested},{current},'{P}',now(),'small company',1)";
    private static string Decide(Guid id, int status = 2, Guid? by = null) => $"UPDATE {Rq.Table} SET {Rq.Status}={status},{Rq.DecidedBy}='{by ?? A}',{Rq.DecidedAtUtc}=now(),{Rq.EligibleUsersAtDecision}=2 WHERE {Rq.Id}='{id}'";
    private static string Ver(long seq, int profile, int origin, Guid? request) => $"INSERT INTO {Vr.Table} ({Vr.SeqNo},{Vr.Profile},{Vr.Origin},{Vr.RequestId},{Vr.RecordedBy},{Vr.EffectiveAtUtc}) VALUES ({seq},{profile},{origin},{(request is null ? "NULL" : $"'{request}'")},'{A}',now())";
    /// <summary>Puts TwoPerson in force through the approved-request path (origin 1); the company must have no stage yet.</summary>
    private async Task EnableTwoPerson() { var r = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Req(r))); Assert.Null(await FailMessage(RC, Decide(r), Ver(1, 2, 1, r))); }

    [PostgresFact] public async Task A_stage_walks_draft_prepared_approved_with_one_logged_event_per_change_and_the_log_is_append_only()
    {
        await PrepareB6(); var (id, _) = await StageIn(3);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.StageId}='{id}'"));
        foreach (var stmt in new[] { $"UPDATE {Ev.Table} SET {Ev.Note}='x'", $"DELETE FROM {Ev.Table}", $"TRUNCATE {Ev.Table} CASCADE" }) Assert.Contains("append-only", M(await FailMessage(RC, stmt)));
    }

    [PostgresFact] public async Task A_stage_change_needs_its_event_an_event_needs_its_stage_change_and_several_transitions_of_one_stage_may_share_a_transaction()
    {
        await PrepareB6(); var (id, _) = await StageIn(2);
        Assert.Contains("logged event", M(await FailMessage(RC, DoApprove(id, A))));
        Assert.Contains("same transaction", M(await FailMessage(RC, Event(id, 3, 2, 2, 3, A, Plan, Digest))));
        // Withdraw then Edit then Prepare of the same stage in ONE transaction (revisions 3, 4, 5): every event finds its stage change (L-1: the commit check is "stage revision >= event revision")
        Assert.Null(await FailMessage(RC, Event(id, 3, 8, 2, 1, P), Upd(id, 3, $"{St.State}=1,{St.PlanHash}=NULL,{St.EvidenceDigest}=NULL"),
            Event(id, 4, 7, 1, 1, P), Upd(id, 4, $"{St.CutoverDate}=DATE '2026-02-01'"),
            Event(id, 5, 1, 1, 2, P, Plan, Digest), Upd(id, 5, $"{St.State}=2,{St.PlanHash}='{Plan}',{St.EvidenceDigest}='{Digest}'")));
        Assert.Equal(5L, await Sql<long>($"SELECT {St.Revision} FROM {St.Table} WHERE {St.Id}='{id}'"));
    }

    [PostgresFact] public async Task The_revision_fence_and_the_logged_state_must_match_the_stage()
    {
        await PrepareB6(); var (id, _) = await StageIn(2);
        Assert.Contains("stale_revision", M(await FailMessage(RC, Event(id, 5, 2, 2, 3, A, Plan, Digest))));
        Assert.Contains("stale_revision", M(await FailMessage(RC, Event(id, 2, 2, 2, 3, A, Plan, Digest))));
        Assert.Contains("invalid_transition", M(await FailMessage(RC, Event(id, 3, 2, 1, 3, A, Plan, Digest))));      // logged from-state is not the state of the stage
    }

    [PostgresFact] public Task The_database_decides_every_reachable_transition_like_the_machine_under_FourPerson() => Matrix(1);
    [PostgresFact] public Task The_database_decides_every_reachable_transition_like_the_machine_under_TwoPerson() => Matrix(2);

    private async Task Matrix(int profileValue)
    {
        await PrepareB6(); if (profileValue == 2) await EnableTwoPerson();
        var profile = (MigrationDutyProfile)profileValue;
        var all = new HashSet<string> { MigrationPermissions.Prepare, MigrationPermissions.Approve, MigrationPermissions.Apply, MigrationPermissions.Accept };
        var twinned = new HashSet<string> { "not_stage_preparer", "self_approval_forbidden", "duty_separation_violation", "invalid_transition" };
        var cases = 0;
        foreach (var state in new[] { 1, 2, 3 })
        foreach (var action in new[] { MigrationAction.Prepare, MigrationAction.Approve, MigrationAction.Reject, MigrationAction.Cancel, MigrationAction.Edit, MigrationAction.Withdraw })
        foreach (var actor in new[] { P, A, X })
        {
            var (id, rev) = await StageIn(state, profileValue);
            var snapshot = new MigrationStageSnapshot((MigrationStageState)state, rev, state >= 2 ? Plan : null, P, state == 3 ? A : null, null, null, state >= 2 ? Digest : null, profile);
            var machine = MigrationStageMachine.Evaluate(snapshot, new MigrationTransitionRequest(action, actor, rev, Plan, true, true, true, true, true, EvidenceDigest: Digest, CompanyProfile: profile, Permissions: all));
            var to = machine.Allowed ? (int)machine.NextState : action switch { MigrationAction.Prepare => 2, MigrationAction.Approve => 3, MigrationAction.Reject => 6, MigrationAction.Cancel => 7, MigrationAction.Edit => state, _ => 1 };
            long n = rev + 1;
            string[] stmts = action switch
            {
                MigrationAction.Prepare => [Event(id, n, 1, state, to, actor, Plan, Digest), Upd(id, n, $"{St.State}=2,{St.PlanHash}='{Plan}',{St.EvidenceDigest}='{Digest}'")],
                MigrationAction.Approve => [Event(id, n, 2, state, to, actor, Plan, Digest), Upd(id, n, $"{St.State}=3,{St.ApprovedBy}='{actor}'")],
                MigrationAction.Reject => [Event(id, n, 3, state, to, actor), Upd(id, n, $"{St.State}=6")],
                MigrationAction.Cancel => [Event(id, n, 6, state, to, actor), Upd(id, n, $"{St.State}=7")],
                MigrationAction.Edit => [Event(id, n, 7, state, to, actor), Upd(id, n, $"{St.CutoverDate}=DATE '2026-03-01'")],
                _ => [Event(id, n, 8, state, to, actor), Upd(id, n, $"{St.State}=1,{St.PlanHash}=NULL,{St.EvidenceDigest}=NULL,{St.ApprovedBy}=NULL")],
            };
            var db = await FailMessage(RC, stmts);
            Assert.True(machine.Allowed == (db is null), $"profile {profileValue} state {state} action {action} actor {(actor == P ? "P" : actor == A ? "A" : "X")}: machine {string.Join(",", machine.Refusals)} versus database {M(db)}");
            if (!machine.Allowed && twinned.Contains(machine.Refusals[0]))
                Assert.Contains(machine.Refusals[0], M(db));
            cases++;
        }
        Assert.Equal(54, cases);
    }

    [PostgresFact] public async Task Plan_hash_digest_approver_cutover_timezone_identity_and_apply_columns_cannot_change_outside_their_action_even_with_a_valid_event()
    {
        await PrepareB6(); var (p, _) = await StageIn(2); var (a, _) = await StageIn(3); var (d, _) = await StageIn(1);
        // Approve with a valid event but the UPDATE also rewrites the plan hash, the digest, the cutover date or the timezone
        var (p1, _) = await StageIn(2);
        Assert.Contains("approve records the approver", M(await FailMessage(RC, Event(p, 3, 2, 2, 3, A, Plan, Digest), Upd(p, 3, $"{St.State}=3,{St.ApprovedBy}='{A}',{St.PlanHash}='{Other}'"))));
        Assert.Contains("approve records the approver", M(await FailMessage(RC, Event(p, 3, 2, 2, 3, A, Plan, Digest), Upd(p, 3, $"{St.State}=3,{St.ApprovedBy}='{A}',{St.EvidenceDigest}='{Other}'"))));
        Assert.Contains("only while editing", M(await FailMessage(RC, Event(p, 3, 2, 2, 3, A, Plan, Digest), Upd(p, 3, $"{St.State}=3,{St.ApprovedBy}='{A}',{St.CutoverDate}=DATE '2027-01-01'"))));
        Assert.Contains("only while editing", M(await FailMessage(RC, Event(p, 3, 2, 2, 3, A, Plan, Digest), Upd(p, 3, $"{St.State}=3,{St.ApprovedBy}='{A}',{St.TimezoneId}='UTC'"))));
        Assert.Contains("approve records the approver", M(await FailMessage(RC, Event(p, 3, 2, 2, 3, A, Plan, Digest), Upd(p, 3, $"{St.State}=3,{St.ApprovedBy}='{X}'"))));   // the approver is the actor of the event
        // identity columns never change (id, profile, preparer) with an otherwise valid Approve
        foreach (var set in new[] { $"{St.Profile}=2", $"{St.PreparedBy}='{A}'", $"{St.Id}='{Guid.NewGuid()}'" })
            Assert.Contains("never change", M(await FailMessage(RC, Event(p1, 3, 2, 2, 3, A, Plan, Digest), Upd(p1, 3, $"{St.State}=3,{St.ApprovedBy}='{A}',{set}"))));
        // Cancel, Reject and Edit do not touch the plan hash, the digest or the approver
        Assert.Contains("does not touch", M(await FailMessage(RC, Event(p1, 3, 6, 2, 7, P), Upd(p1, 3, $"{St.State}=7,{St.PlanHash}='{Other}'"))));
        Assert.Contains("does not touch", M(await FailMessage(RC, Event(p1, 3, 3, 2, 6, A), Upd(p1, 3, $"{St.State}=6,{St.ApprovedBy}='{A}'"))));
        Assert.Contains("does not touch", M(await FailMessage(RC, Event(d, 2, 7, 1, 1, P), Upd(d, 2, $"{St.PlanHash}='{Plan}'"))));
        // Prepare freezes exactly what the event presented; Withdraw must clear everything
        var (d2, _) = await StageIn(1);
        Assert.Contains("freezes the presented", M(await FailMessage(RC, Event(d2, 2, 1, 1, 2, P, Plan, Digest), Upd(d2, 2, $"{St.State}=2,{St.PlanHash}='{Other}',{St.EvidenceDigest}='{Digest}'"))));
        Assert.Contains("withdraw clears", M(await FailMessage(RC, Event(a, 4, 8, 3, 1, P), Upd(a, 4, $"{St.State}=1,{St.PlanHash}=NULL,{St.EvidenceDigest}=NULL"))));      // the approver is kept
        // the apply and accept columns are not changeable (any action), and a final stage never changes again
        Assert.Contains("not enabled", M(await FailMessage(RC, Event(a, 4, 6, 3, 7, P), Upd(a, 4, $"{St.State}=7,{St.AppliedBy}='{X}'"))));
        Assert.Contains("not enabled", M(await FailMessage(RC, Event(a, 4, 6, 3, 7, P), Upd(a, 4, $"{St.State}=7,{St.ApplyEvidenceDigest}='{Digest}'"))));
        Assert.Null(await FailMessage(RC, Event(a, 4, 6, 3, 7, P), Upd(a, 4, $"{St.State}=7")));
        Assert.Contains("opening_data_immutable", M(await FailMessage(RC, Upd(a, 5, $"{St.CutoverDate}=DATE '2027-01-01'"))));
        Assert.Contains("never deleted", M(await FailMessage(RC, $"DELETE FROM {St.Table}")));
        await AssertTruncateRefused(St.Table, "migration stages are never deleted");                                       // CASCADE reaches the guards past the foreign keys; the stage table is first in the list, so ITS trigger (not the event table's) must answer
        await AssertTruncateRefused(Ev.Table, "migration stage events are append-only");
    }

    [PostgresFact] public async Task Withdraw_clears_the_approval_keeps_the_withdrawn_hash_in_the_log_and_cancel_is_limited_to_the_preparer_and_the_approver()
    {
        await PrepareB6(); var (id, _) = await StageIn(3);
        Assert.Null(await FailMessage(RC, Event(id, 4, 8, 3, 1, P), Upd(id, 4, $"{St.State}=1,{St.PlanHash}=NULL,{St.EvidenceDigest}=NULL,{St.ApprovedBy}=NULL")));
        Assert.Equal(Plan, await Sql<string>($"SELECT {Ev.PlanHash} FROM {Ev.Table} WHERE {Ev.StageId}='{id}' AND {Ev.Action}=8"));       // the guard copies the withdrawn hash into the log
        var (c, _) = await StageIn(1);
        Assert.Contains("not_stage_preparer", M(await FailMessage(RC, Event(c, 2, 6, 1, 7, X))));                                              // L-2: same code as the machine
        var (c2, _) = await StageIn(2);
        Assert.Contains("duty_separation_violation", M(await FailMessage(RC, Event(c2, 3, 6, 2, 7, X))));
    }

    [PostgresFact] public async Task Apply_and_accept_are_refused_by_the_database_even_with_an_approved_stage_and_complete_evidence()
    {
        await PrepareB6(); var (id, _) = await StageIn(3);
        Assert.Contains("apply_not_authorized", M(await FailMessage(RC, Event(id, 4, 4, 3, 4, X, Plan, Digest))));
        Assert.Contains("apply_not_authorized", M(await FailMessage(RC, Event(id, 4, 4, 3, 4, X, Plan, Digest), Upd(id, 4, $"{St.State}=4,{St.AppliedBy}='{X}',{St.ApplyEvidenceDigest}='{Digest}',{St.BackupVerified}=true,{St.RecoveryRehearsed}=true,{St.CutoverPeriodOpenAtApply}=true"))));
        Assert.Contains("logged event", M(await FailMessage(RC, Upd(id, 4, $"{St.State}=4,{St.AppliedBy}='{X}',{St.ApplyEvidenceDigest}='{Digest}',{St.BackupVerified}=true,{St.RecoveryRehearsed}=true,{St.CutoverPeriodOpenAtApply}=true"))));
        Assert.Contains("apply_not_authorized", M(await FailMessage(RC, Event(id, 4, 5, 4, 5, C))));
        Assert.Equal((short)3, await Sql<short>($"SELECT {St.State} FROM {St.Table} WHERE {St.Id}='{id}'"));
    }

    [PostgresFact] public async Task The_duty_check_refuses_every_forbidden_pair_of_each_profile_even_when_the_guard_triggers_are_disabled_by_the_owner_role()
    {
        await PrepareB6();
        // Hostile rows are inserted as the table owner with the user triggers disabled INSIDE a transaction that is rolled back by the refusal (a committed row would be a failure of this fact).
        string Hostile(int profile, int state, Guid? approved, Guid? applied, Guid? accepted) =>
            $"INSERT INTO {St.Table} ({St.Id},{St.Kind},{St.State},{St.Revision},{St.Profile},{St.CutoverDate},{St.TimezoneId},{St.PlanHash},{St.EvidenceDigest},{St.PreparedBy},{St.ApprovedBy},{St.AppliedBy},{St.AcceptedBy},{St.ApplyEvidenceDigest},{St.BackupVerified},{St.RecoveryRehearsed},{St.CutoverPeriodOpenAtApply},{St.PostApplyReconciliationPassed},{St.CreatedAtUtc},{St.UpdatedAtUtc}) " +
            $"VALUES ('{Guid.NewGuid()}',1,{state},1,{profile},DATE '2026-01-01','UTC','{Plan}','{Digest}','{P}',{Q(approved)},{Q(applied)},{Q(accepted)},{(state >= 4 ? $"'{Digest}'" : "NULL")},{(state >= 4 ? "true" : "NULL")},{(state >= 4 ? "true" : "NULL")},{(state >= 4 ? "true" : "NULL")},{(state == 5 ? "true" : "NULL")},now(),now())";
        static string Q(Guid? g) => g is null ? "NULL" : $"'{g}'";
        var off = $"ALTER TABLE {St.Table} DISABLE TRIGGER USER";
        // refused in BOTH profiles: P-A, A-X, X-C, P-C
        foreach (var profile in new[] { 1, 2 })
        {
            Assert.Contains(St.CkDuties, M(await FailMessage(RC, off, Hostile(profile, 3, P, null, null))));                       // P = A
            Assert.Contains(St.CkDuties, M(await FailMessage(RC, off, Hostile(profile, 4, A, A, null))));                          // A = X
            Assert.Contains(St.CkDuties, M(await FailMessage(RC, off, Hostile(profile, 5, A, X, X))));                             // X = C
            Assert.Contains(St.CkDuties, M(await FailMessage(RC, off, Hostile(profile, 5, A, X, P))));                             // P = C
        }
        // refused only under FourPerson: P-X and A-C; allowed (committed row refused only by nothing) under TwoPerson is proven by the absence of a CkDuties message
        Assert.Contains(St.CkDuties, M(await FailMessage(RC, off, Hostile(1, 4, A, P, null))));                                     // P = X
        Assert.Contains(St.CkDuties, M(await FailMessage(RC, off, Hostile(1, 5, A, X, A))));                                         // A = C
        { var m = M(await FailMessage(RC, off, Hostile(2, 4, A, P, null), "SELECT 1/0")); Assert.DoesNotContain(St.CkDuties, m); Assert.Contains("division by zero", m); }
        { var m = M(await FailMessage(RC, off, Hostile(2, 5, A, X, A), "SELECT 1/0")); Assert.DoesNotContain(St.CkDuties, m); Assert.Contains("division by zero", m); }
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {St.Table}"));
    }

    [PostgresFact] public async Task A_duty_profile_request_is_decided_once_by_another_user_and_only_one_request_is_pending()
    {
        await PrepareB6(); var r1 = Guid.NewGuid();
        Assert.Null(await FailMessage(RC, Req(r1)));
        Assert.NotNull(await FailMessage(RC, Req(Guid.NewGuid())));                                                                              // second pending refused
        Assert.NotNull(await FailMessage(RC, Decide(r1, 2, P)));                                                                                 // self approval
        Assert.NotNull(await FailMessage(RC, Req(Guid.NewGuid(), 1, 1)));                                                                        // profile_unchanged
        Assert.Null(await FailMessage(RC, Decide(r1)));
        Assert.Contains("never changes", M(await FailMessage(RC, $"UPDATE {Rq.Table} SET {Rq.DecisionNote}='x' WHERE {Rq.Id}='{r1}'")));
        Assert.Contains("never deleted", M(await FailMessage(RC, $"DELETE FROM {Rq.Table}")));
        await AssertTruncateRefused(Rq.Table, "duty profile requests are never deleted");
        await AssertTruncateRefused(Vr.Table, "duty profile versions are append-only");
    }

    [PostgresFact] public async Task An_origin_one_version_needs_its_approved_request_copies_both_actors_from_it_and_is_append_only()
    {
        await PrepareB6(); var r = Guid.NewGuid();
        Assert.Null(await FailMessage(RC, Req(r)));
        Assert.Contains("approved request", M(await FailMessage(RC, Ver(1, 2, 1, r))));                                                        // still pending
        Assert.Null(await FailMessage(RC, Decide(r), Ver(1, 2, 1, r)));
        Assert.Equal(P, await Sql<Guid>($"SELECT {Vr.RequestedBy} FROM {Vr.Table} WHERE {Vr.SeqNo}=1"));
        Assert.Equal(A, await Sql<Guid>($"SELECT {Vr.DecidedBy} FROM {Vr.Table} WHERE {Vr.SeqNo}=1"));
        Assert.NotNull(await FailMessage(RC, Ver(2, 2, 1, r)));                                                                                 // one version per request
        foreach (var stmt in new[] { $"UPDATE {Vr.Table} SET {Vr.Profile}=1", $"DELETE FROM {Vr.Table}", $"TRUNCATE {Vr.Table} CASCADE" }) Assert.Contains("append-only", M(await FailMessage(RC, stmt)));
    }

    [PostgresFact] public async Task Origin_two_is_refused_for_every_profile_and_with_or_without_a_request_and_origin_one_without_a_request_is_refused()
    {
        await PrepareB6(); var r = Guid.NewGuid();
        Assert.Contains("profile_bootstrap_not_enabled", M(await FailMessage(RC, Ver(1, 2, 2, null))));                                          // a TwoPerson system default
        Assert.Contains("profile_bootstrap_not_enabled", M(await FailMessage(RC, Ver(1, 1, 2, null))));                                          // even the FourPerson system default
        Assert.NotNull(await FailMessage(RC, Ver(1, 2, 2, r)));                                                                                   // origin 2 with a link is refused by the CHECK or the guard
        Assert.NotNull(await FailMessage(RC, Ver(1, 2, 1, null)));                                                                                // origin 1 without a request
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Vr.Table}"));
    }

    [PostgresFact] public async Task A_profile_version_is_refused_while_a_stage_is_draft_prepared_or_approved_and_allowed_when_only_final_stages_exist()
    {
        await PrepareB6(); var r = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Req(r))); Assert.Null(await FailMessage(RC, Decide(r)));
        var (id, _) = await StageIn(1);
        Assert.Contains("profile_change_during_migration", M(await FailMessage(RC, Ver(1, 2, 1, r))));                                          // Draft
        Assert.Null(await FailMessage(RC, Event(id, 2, 1, 1, 2, P, Plan, Digest), DoPrepare(id)));
        Assert.Contains("profile_change_during_migration", M(await FailMessage(RC, Ver(1, 2, 1, r))));                                          // Prepared
        Assert.Null(await FailMessage(RC, Event(id, 3, 2, 2, 3, A, Plan, Digest), DoApprove(id, A)));
        Assert.Contains("profile_change_during_migration", M(await FailMessage(RC, Ver(1, 2, 1, r))));                                          // Approved
        Assert.Null(await FailMessage(RC, Event(id, 4, 6, 3, 7, P), Upd(id, 4, $"{St.State}=7")));                                              // Cancelled (final)
        Assert.Null(await FailMessage(RC, Ver(1, 2, 1, r)));
    }

    [PostgresFact] public async Task A_stage_freezes_the_profile_in_force_and_a_stage_of_another_profile_is_refused()
    {
        await PrepareB6();
        Assert.NotNull(await FailMessage(RC, NewStage(Guid.NewGuid(), 2)));                                                                       // no version: FourPerson is in force
        await EnableTwoPerson();
        Assert.Null(await FailMessage(RC, NewStage(Guid.NewGuid(), 2)));
        Assert.NotNull(await FailMessage(RC, NewStage(Guid.NewGuid(), 1)));
    }

    [PostgresFact] public async Task A_stage_created_concurrently_with_a_profile_version_is_serialised_by_the_advisory_lock_in_both_orders()
    {
        await PrepareB6(); var r = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Req(r))); Assert.Null(await FailMessage(RC, Decide(r)));
        // order 1: the stage insert holds the lock, the version insert waits and then SEES the open stage
        await using (var c1 = Admin()) await using (var c2 = Admin())
        {
            await c1.OpenAsync(); await c2.OpenAsync();
            await using var t1 = await c1.BeginTransactionAsync(RC);
            await using (var cmd = new NpgsqlCommand(NewStage(Guid.NewGuid(), 1), c1, t1)) await cmd.ExecuteNonQueryAsync();
            var second = Task.Run(() => Run(c2, Ver(1, 2, 1, r)));
            await WaitForAdvisoryWait(); Assert.False(second.IsCompleted);
            await t1.CommitAsync();
            Assert.Contains("profile_change_during_migration", M(await second));
            Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Vr.Table}"));
        }
        // order 2 (a mutation that moves the stage-side lock after the profile read is caught here): the version insert holds the lock (the first stage is cancelled so none is open),
        // the stage insert for the OLD profile waits and then must be refused
        foreach (var id in await Ids($"SELECT {St.Id} FROM {St.Table}")) Assert.Null(await FailMessage(RC, Event(id, 2, 6, 1, 7, P), Upd(id, 2, $"{St.State}=7")));
        await using (var c3 = Admin()) await using (var c4 = Admin())
        {
            await c3.OpenAsync(); await c4.OpenAsync();
            await using var t3 = await c3.BeginTransactionAsync(RC);
            await using (var cmd = new NpgsqlCommand(Ver(1, 2, 1, r), c3, t3)) await cmd.ExecuteNonQueryAsync();
            var stage = Task.Run(() => Run(c4, NewStage(Guid.NewGuid(), 1)));
            await WaitForAdvisoryWait(); Assert.False(stage.IsCompleted);
            await t3.CommitAsync();
            var refusal = await stage;
            Assert.NotNull(refusal);                                                                                                           // the stage of profile 1 is refused: profile 2 is now in force
            Assert.Contains("duty profile in force", refusal!);
        }
    }

    [PostgresFact] public async Task Only_a_read_committed_transaction_can_create_a_stage_or_a_profile_version()
    {
        await PrepareB6(); var r = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Req(r))); Assert.Null(await FailMessage(RC, Decide(r)));
        foreach (var level in new[] { IsolationLevel.RepeatableRead, IsolationLevel.Serializable })
        {
            Assert.Contains("profile_lock_needs_read_committed", M(await FailMessage(level, NewStage(Guid.NewGuid(), 1))));
            Assert.Contains("profile_lock_needs_read_committed", M(await FailMessage(level, Ver(1, 2, 1, r))));
        }
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {St.Table}")); Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Vr.Table}"));
        Assert.Null(await FailMessage(RC, NewStage(Guid.NewGuid(), 1)));                                                                       // READ COMMITTED is the only supported level
    }

    private NpgsqlConnection Admin() => new(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
    private static async Task<string?> Run(NpgsqlConnection c, string sql)
    {
        await using var t = await c.BeginTransactionAsync(RC);
        try { await using var cmd = new NpgsqlCommand(sql, c, t); await cmd.ExecuteNonQueryAsync(); await t.CommitAsync(); return null; }
        catch (PostgresException ex) { return ex.MessageText; }
    }
    private async Task<List<Guid>> Ids(string sql)
    {
        await using var c = Admin(); await c.OpenAsync(); await using var cmd = new NpgsqlCommand(sql, c); await using var rd = await cmd.ExecuteReaderAsync();
        var l = new List<Guid>(); while (await rd.ReadAsync()) l.Add(rd.GetGuid(0)); return l;
    }

    [PostgresFact] public async Task The_migration_creates_four_empty_tables_and_the_applied_stage_index_has_the_designed_shape()
    {
        await PrepareB6();
        foreach (var t in new[] { St.Table, Ev.Table, Rq.Table, Vr.Table }) Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {t}"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid WHERE c.relname = '{St.UqApplied}' AND i.indisunique AND pg_get_expr(i.indpred, i.indrelid) ~ 'ANY|IN'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid WHERE c.relname = '{Rq.UqPending}' AND i.indisunique AND i.indpred IS NOT NULL"));
    }

    [PostgresRoleFact] public async Task The_runtime_role_holds_exactly_the_candidate_grants()
    {
        await PrepareB6();
        await using var rt = await AsRuntime();
        async Task<bool> T(string table, string priv) => await Scalar(rt, $"SELECT has_table_privilege(current_user, '{table}', '{priv}')");
        async Task<bool> Col(string table, string column, string priv) => await Scalar(rt, $"SELECT has_column_privilege(current_user, '{table}', '{column}', '{priv}')");
        foreach (var t in new[] { St.Table, Ev.Table, Rq.Table, Vr.Table })
        {
            Assert.True(await T(t, "SELECT")); Assert.True(await T(t, "INSERT"));
            foreach (var denied in new[] { "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER" }) Assert.False(await T(t, denied), $"{t} {denied}");
        }
        Assert.False(await T(Ev.Table, "UPDATE")); Assert.False(await T(Vr.Table, "UPDATE"));
        Assert.False(await T(St.Table, "UPDATE")); Assert.False(await T(Rq.Table, "UPDATE"));                                                   // table-level UPDATE is not held; only the columns below
        foreach (var c in new[] { St.State, St.Revision, St.CutoverDate, St.TimezoneId, St.PlanHash, St.EvidenceDigest, St.ApprovedBy, St.UpdatedAtUtc }) Assert.True(await Col(St.Table, c, "UPDATE"), c);
        foreach (var c in new[] { St.Id, St.Kind, St.Profile, St.PreparedBy, St.CreatedAtUtc, St.AppliedBy, St.AcceptedBy, St.ApplyEvidenceDigest, St.BackupVerified, St.RecoveryRehearsed, St.CutoverPeriodOpenAtApply, St.PostApplyReconciliationPassed }) Assert.False(await Col(St.Table, c, "UPDATE"), c);
        foreach (var c in new[] { Rq.Status, Rq.DecidedBy, Rq.DecidedAtUtc, Rq.DecisionNote, Rq.EligibleUsersAtDecision }) Assert.True(await Col(Rq.Table, c, "UPDATE"), c);
        foreach (var c in new[] { Rq.Id, Rq.RequestedProfile, Rq.CurrentProfileAtRequest, Rq.RequestedBy, Rq.RequestedAtUtc, Rq.Reason }) Assert.False(await Col(Rq.Table, c, "UPDATE"), c);
        foreach (var t in new[] { St.Table, Ev.Table, Rq.Table, Vr.Table }) { Assert.NotNull(await TryRt(rt, $"DELETE FROM {t}")); Assert.NotNull(await TryRt(rt, $"TRUNCATE {t}")); }
    }

    /// <summary>TRUNCATE ... CASCADE of ONE table: PostgreSQL's foreign-key check is passed and the BEFORE TRUNCATE triggers fire in list order (the named table first, then the cascaded ones), so the table-specific message proves that table's own trigger exists.</summary>
    private async Task AssertTruncateRefused(string table, string tableSpecificMessage)
    {
        var m = M(await FailMessage(RC, $"TRUNCATE {table} CASCADE"));
        Assert.DoesNotContain("foreign key", m);
        Assert.Contains(tableSpecificMessage, m);
    }
    /// <summary>Waits until some session waits for an advisory lock (no fixed delay).</summary>
    private async Task WaitForAdvisoryWait()
    {
        for (var i = 0; i < 100; i++) { if (await Sql<long>("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted") > 0) return; await Task.Delay(100); }
        Assert.Fail("no session is waiting for the advisory lock");
    }

    private static async Task<bool> Scalar(NpgsqlConnection conn, string sql) { await using var cmd = new NpgsqlCommand(sql, conn); return (bool)(await cmd.ExecuteScalarAsync())!; }
}
