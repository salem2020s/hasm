// CANDIDATE PostgreSQL facts for company migration 0084 (migration evidence retention). Destination once authorized:
// tests/integration/Hasm.Database.IntegrationTests/MigrationEvidenceTests.cs (extends B6TestBase of B6DraftMigrationTests.cs: PrepareB6, Sql<T>, Scalar, FailMessage, AsRuntime). NO Skip.
// NOT compiled, NOT run (no PostgreSQL was used): NOT VERIFIED. Run only through scripts/test-pg/cloud-validate.sh (Cloud VM) or scripts/test-pg/local-pg-test.sh.
// Expected counts to register (DP-02): 12 [PostgresFact] + 2 [PostgresRoleFact] = 14, counts from source discovery (the race fact opens runtime-role connections, so it is a [PostgresRoleFact]).
// Prerequisite: migration 0083 (stage tables) is part of the same database; a stage reaches Prepared through the 0083 conventions (event FIRST, then the stage UPDATE, in one transaction; helpers repeated below).
// The first PostgreSQL run must check every refusal TEXT asserted here against the real message (the texts are the ones of the candidate SQL).
using System.Data;
using Npgsql;
using At = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using St = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStage;
using Ev = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStageEvent;
using Ei = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationEvidenceItem;
using Eh = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationEvidenceHold;

namespace Hasm.Database.IntegrationTests;

public class MigrationEvidenceTests : B6TestBase
{
    private static readonly Guid P = Guid.NewGuid(), A = Guid.NewGuid(), U1 = Guid.NewGuid(), U2 = Guid.NewGuid();
    private const string Plan = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Digest = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", Plan2 = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd", Digest2 = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
    private const string Hash = "1111111111111111111111111111111111111111111111111111111111111111", WrongHash = "9999999999999999999999999999999999999999999999999999999999999999";
    private const IsolationLevel RC = IsolationLevel.ReadCommitted;
    private static string M(string? message) => message ?? "(committed)";
    private async Task<bool> Scalar(string sql) => await Sql<bool>(sql);
    private static async Task<bool> Scalar(NpgsqlConnection conn, string sql) { await using var cmd = new NpgsqlCommand(sql, conn); return (bool)(await cmd.ExecuteScalarAsync())!; }

    private static string NewStage(Guid id) => $"INSERT INTO {St.Table} ({St.Id},{St.Kind},{St.State},{St.Revision},{St.Profile},{St.CutoverDate},{St.TimezoneId},{St.PreparedBy},{St.CreatedAtUtc},{St.UpdatedAtUtc}) VALUES ('{id}',1,1,1,1,DATE '2026-01-01','Asia/Riyadh','{P}',now(),now())";
    private static string Event(Guid stage, long rev, int action, int from, int to, Guid actor, string? plan = null, string? digest = null) =>
        $"INSERT INTO {Ev.Table} ({Ev.Id},{Ev.StageId},{Ev.Revision},{Ev.Action},{Ev.FromState},{Ev.ToState},{Ev.Actor},{Ev.AtUtc},{Ev.PlanHash},{Ev.EvidenceDigest},{Ev.TxId}) VALUES ('{Guid.NewGuid()}','{stage}',{rev},{action},{from},{to},'{actor}',now()," +
        $"{(plan is null ? "NULL" : $"'{plan}'")},{(digest is null ? "NULL" : $"'{digest}'")},0)";
    private static string Upd(Guid id, long rev, string set) => $"UPDATE {St.Table} SET {St.Revision}={rev},{set} WHERE {St.Id}='{id}'";
    private async Task<Guid> PreparedStage(string plan = Plan, string digest = Digest) { var id = Guid.NewGuid(); Assert.Null(await FailMessage(RC, NewStage(id))); Assert.Null(await FailMessage(RC, Event(id, 2, 1, 1, 2, P, plan, digest), Upd(id, 2, $"{St.State}=2,{St.PlanHash}='{plan}',{St.EvidenceDigest}='{digest}'"))); return id; }
    private async Task<Guid> ApprovedStage() { var id = await PreparedStage(); Assert.Null(await FailMessage(RC, Event(id, 3, 2, 2, 3, A, Plan, Digest), Upd(id, 3, $"{St.State}=3,{St.ApprovedBy}='{A}'"))); return id; }

    private static string Att(Guid id, Guid subject, string kind = "migration_evidence", int sensitivity = 2, string? sha = null, long size = 10) =>
        $"INSERT INTO {At.Table} ({At.Id},{At.SubjectKind},{At.SubjectId},{At.FileName},{At.ContentType},{At.SizeBytes},{At.Sha256},{At.Sensitivity},{At.StorageName},{At.KeyId},{At.CreatedBy},{At.CreatedAtUtc},{At.UpdatedAtUtc}) " +
        $"VALUES ('{id}','{kind}','{subject}','f.csv','text/csv',{size},'{sha ?? Hash}',{sensitivity},'{id:N}.att',{(sensitivity == 2 ? "'k1'" : "NULL")},'{P}',now(),now())";
    /// <summary>The evidence item insert: the caller supplies ONLY identity, role, template and attachment; hash, size, plan and digest are copied by the guard.</summary>
    private static string Item(Guid id, Guid stage, Guid attachment, int role = 1, string? template = "opening_trial_balance") =>
        $"INSERT INTO {Ei.Table} ({Ei.Id},{Ei.StageId},{Ei.Role},{Ei.TemplateCode},{Ei.AttachmentId},{Ei.RecordedBy}) VALUES ('{id}','{stage}',{role},{(template is null ? "NULL" : $"'{template}'")},'{attachment}','{U1}')";
    private static string Hold(Guid stage, int action, Guid actor, string reason = "court order") => $"INSERT INTO {Eh.Table} ({Eh.Id},{Eh.StageId},{Eh.Action},{Eh.Actor},{Eh.Reason}) VALUES ('{Guid.NewGuid()}','{stage}',{action},'{actor}','{reason}')";
    private async Task<(Guid Item, Guid Att)> Evidence(Guid stage, int role = 1, string? template = "opening_trial_balance") { var a = Guid.NewGuid(); var i = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Att(a, stage), Item(i, stage, a, role, role == 1 ? template : null))); return (i, a); }

    private async Task<string?> HoldCode(int level = 84)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        return await Hasm.Infrastructure.Backup.RetentionService.ReadEvidenceHoldCodeAsync(conn, level, null, CancellationToken.None);
    }

    [PostgresFact] public async Task The_retention_reader_keeps_every_run_only_while_the_newest_event_of_some_stage_is_a_place()
    {
        await PrepareB6();
        Assert.Null(await HoldCode());                                                                                  // no event at all: no hold
        var s1 = await PreparedStage(); var s2 = await PreparedStage();
        Assert.Null(await FailMessage(RC, Hold(s1, 1, U1)));
        Assert.Equal("attachment_hold", await HoldCode());                                                              // newest event of s1 is a place
        Assert.Null(await FailMessage(RC, Hold(s2, 1, U1)));
        Assert.Null(await FailMessage(RC, Hold(s1, 2, U2)));
        Assert.Equal("attachment_hold", await HoldCode());                                                              // s1 released but s2 still placed: still held
        Assert.Null(await FailMessage(RC, Hold(s2, 2, U2)));
        Assert.Null(await HoldCode());                                                                                  // every stage released: no hold
        Assert.Null(await FailMessage(RC, Hold(s1, 1, U1)));
        Assert.Equal("attachment_hold", await HoldCode());                                                              // place again after a release
    }

    [PostgresFact] public async Task The_retention_reader_fails_closed_for_an_unreadable_or_missing_hold_table_and_ignores_a_company_below_the_migration_level()
    {
        await PrepareB6();
        Assert.Null(await HoldCode());
        await using var admin = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await admin.OpenAsync();
        async Task Exec(string sql) { await using var cmd = new NpgsqlCommand(sql, admin); await cmd.ExecuteNonQueryAsync(); }
        // missing table at migration level 84 or later: hold_check_failed; below the level (a level above every journal row): no hold
        await Exec($"ALTER TABLE {Eh.Table} RENAME TO t_renamed_for_fact");
        try
        {
            Assert.Equal("hold_check_failed", await Hasm.Infrastructure.Backup.RetentionService.ReadEvidenceHoldCodeAsync(admin, 84, null, CancellationToken.None));
            Assert.Null(await Hasm.Infrastructure.Backup.RetentionService.ReadEvidenceHoldCodeAsync(admin, 100000, null, CancellationToken.None));
        }
        finally { await Exec($"ALTER TABLE t_renamed_for_fact RENAME TO {Eh.Table}"); }
        // unreadable table (the reader's own query fails): hold_check_failed
        await Exec($"ALTER TABLE {Eh.Table} RENAME COLUMN {Eh.Action} TO c_renamed_for_fact");
        try { Assert.Equal("hold_check_failed", await Hasm.Infrastructure.Backup.RetentionService.ReadEvidenceHoldCodeAsync(admin, 84, null, CancellationToken.None)); }
        finally { await Exec($"ALTER TABLE {Eh.Table} RENAME COLUMN c_renamed_for_fact TO {Eh.Action}"); }
        Assert.Null(await HoldCode());
    }

    [PostgresFact] public async Task An_evidence_item_copies_hash_size_plan_and_digest_from_the_attachment_and_the_stage_and_never_trusts_the_caller()
    {
        await PrepareB6(); var s = await PreparedStage(); var (i, a) = await Evidence(s);
        Assert.Equal(Hash, (await Sql<string>($"SELECT trim({Ei.ContentSha256}) FROM {Ei.Table} WHERE {Ei.Id}='{i}'")));
        Assert.Equal(10L, await Sql<long>($"SELECT {Ei.SizeBytes} FROM {Ei.Table} WHERE {Ei.Id}='{i}'"));
        Assert.Equal(Plan, await Sql<string>($"SELECT trim({Ei.PlanHash}) FROM {Ei.Table} WHERE {Ei.Id}='{i}'"));
        Assert.Equal(Digest, await Sql<string>($"SELECT trim({Ei.EvidenceDigest}) FROM {Ei.Table} WHERE {Ei.Id}='{i}'"));
        // hostile caller values (wrong hash, size, plan, digest, time) are replaced, not trusted
        var a2 = Guid.NewGuid(); var i2 = Guid.NewGuid();
        Assert.Null(await FailMessage(RC, Att(a2, s, sha: Hash.Replace('1', '2'), size: 77), $"INSERT INTO {Ei.Table} VALUES ('{i2}','{s}',2,NULL,'{a2}','{WrongHash}',5,'{WrongHash}','{WrongHash}','{U1}',TIMESTAMPTZ '2000-01-01')"));
        Assert.Equal(77L, await Sql<long>($"SELECT {Ei.SizeBytes} FROM {Ei.Table} WHERE {Ei.Id}='{i2}'"));
        Assert.Equal(Hash.Replace('1', '2'), await Sql<string>($"SELECT trim({Ei.ContentSha256}) FROM {Ei.Table} WHERE {Ei.Id}='{i2}'"));            // the attachment's hash, not the caller's WrongHash
        Assert.Equal(Digest, await Sql<string>($"SELECT trim({Ei.EvidenceDigest}) FROM {Ei.Table} WHERE {Ei.Id}='{i2}'"));                          // the stage's digest, not the caller's WrongHash
        Assert.Equal(Plan, await Sql<string>($"SELECT trim({Ei.PlanHash}) FROM {Ei.Table} WHERE {Ei.Id}='{i2}'"));
        Assert.True(await Scalar($"SELECT {Ei.RecordedAtUtc} > TIMESTAMPTZ '2020-01-01' FROM {Ei.Table} WHERE {Ei.Id}='{i2}'"));
    }

    [PostgresFact] public async Task Evidence_is_accepted_only_for_a_stage_in_state_prepared_approved_applied_or_accepted()
    {
        await PrepareB6();
        var draft = Guid.NewGuid(); Assert.Null(await FailMessage(RC, NewStage(draft)));
        var a = Guid.NewGuid(); Assert.Contains("evidence_stage_state", M(await FailMessage(RC, Att(a, draft), Item(Guid.NewGuid(), draft, a))));                       // Draft
        var approved = await ApprovedStage(); Assert.NotEqual(default, (await Evidence(approved)).Item);                                                                    // Approved
        var rejected = await PreparedStage(); Assert.Null(await FailMessage(RC, Event(rejected, 3, 3, 2, 6, A), Upd(rejected, 3, $"{St.State}=6")));
        var b = Guid.NewGuid(); Assert.Contains("evidence_stage_state", M(await FailMessage(RC, Att(b, rejected), Item(Guid.NewGuid(), rejected, b))));                    // Rejected
        var cancelled = await PreparedStage(); Assert.Null(await FailMessage(RC, Event(cancelled, 3, 6, 2, 7, P), Upd(cancelled, 3, $"{St.State}=7")));
        var c = Guid.NewGuid(); Assert.Contains("evidence_stage_state", M(await FailMessage(RC, Att(c, cancelled), Item(Guid.NewGuid(), cancelled, c))));                  // Cancelled
        Assert.Contains("evidence_stage_unknown", M(await FailMessage(RC, Item(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()))));
    }

    [PostgresFact] public async Task Only_an_encrypted_attachment_of_kind_migration_evidence_of_the_same_stage_can_be_evidence()
    {
        await PrepareB6(); var s = await PreparedStage(); var other = await PreparedStage();
        async Task<string> Try(string attInsert, Guid a) => M(await FailMessage(RC, attInsert, Item(Guid.NewGuid(), s, a)));
        var plain = Guid.NewGuid(); Assert.Contains("evidence_attachment_not_encrypted", await Try(Att(plain, s, sensitivity: 1), plain));
        var wrongKind = Guid.NewGuid(); Assert.Contains("evidence_attachment_mismatch", await Try(Att(wrongKind, s, kind: "journal_entry"), wrongKind));
        var wrongSubject = Guid.NewGuid(); Assert.Contains("evidence_attachment_mismatch", await Try(Att(wrongSubject, other), wrongSubject));
        Assert.Contains("evidence_attachment_mismatch", M(await FailMessage(RC, Item(Guid.NewGuid(), s, Guid.NewGuid()))));                                              // unknown attachment
        // (the removed-attachment branch of the guard is unreachable for this kind: the removal trigger refuses first; it stays as defence in depth and is covered by the removal fact)
    }
    [PostgresFact] public async Task Evidence_items_are_append_only_with_no_update_delete_or_truncate()
    {
        await PrepareB6(); var s = await PreparedStage(); var (i, _) = await Evidence(s);
        Assert.Contains("append-only", M(await FailMessage(RC, $"UPDATE {Ei.Table} SET {Ei.SizeBytes}=1 WHERE {Ei.Id}='{i}'")));
        Assert.Contains("append-only", M(await FailMessage(RC, $"DELETE FROM {Ei.Table} WHERE {Ei.Id}='{i}'")));
        Assert.Contains("never deleted or truncated", M(await FailMessage(RC, $"TRUNCATE {Ei.Table} CASCADE")));      // no table references the item table, so the lone TRUNCATE reaches the trigger
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ei.Table}"));
    }
    [PostgresFact] public async Task An_attachment_of_kind_migration_evidence_can_never_be_removed_at_any_isolation_level_but_its_key_can_be_rewrapped_and_other_kinds_are_unaffected()
    {
        await PrepareB6(); var s = await PreparedStage(); var (_, a) = await Evidence(s);
        string Remove(Guid id) => $"UPDATE {At.Table} SET {At.State}=2,{At.RemovedBy}='{P}',{At.RemovedAtUtc}=now(),{At.RemovalReason}='cleanup',{At.Revision}=2 WHERE {At.Id}='{id}'";
        foreach (var level in new[] { RC, IsolationLevel.RepeatableRead, IsolationLevel.Serializable }) Assert.Contains("evidence_attachment_not_removable", M(await FailMessage(level, Remove(a))));
        var free = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Att(free, s)));                                                                                           // never referenced, same kind: also unremovable (preservation default)
        Assert.Contains("evidence_attachment_not_removable", M(await FailMessage(RC, Remove(free))));
        Assert.Null(await FailMessage(RC, $"UPDATE {At.Table} SET {At.KeyId}='k2',{At.Revision}=2 WHERE {At.Id}='{a}'"));                                                   // rotation stays possible
        var ordinary = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Att(ordinary, s, kind: "journal_entry"), Remove(ordinary)));                                        // other kinds keep the 0024 behaviour
        Assert.Equal(1L, await Sql<long>($"SELECT {At.State}::bigint FROM {At.Table} WHERE {At.Id}='{a}'"));                                                                // still active
    }
    [PostgresFact] public async Task One_item_per_attachment_several_originals_and_reports_are_allowed_and_role_and_template_are_tied_by_a_check()
    {
        await PrepareB6(); var s = await PreparedStage(); var (_, a1) = await Evidence(s);
        Assert.Contains("duplicate key", M(await FailMessage(RC, Item(Guid.NewGuid(), s, a1, 1, "other_template"))));                                                      // the same attachment twice
        await Evidence(s); await Evidence(s, 2); await Evidence(s, 2);                                                                                                    // more originals of one template and several reports: additional evidence, no invented limit
        Assert.Equal(4L, await Sql<long>($"SELECT count(*) FROM {Ei.Table} WHERE {Ei.StageId}='{s}'"));
        var bad = Guid.NewGuid(); Assert.Contains("violates check", M(await FailMessage(RC, Att(bad, s), Item(Guid.NewGuid(), s, bad, 2, "x_code"))));                    // role 2 has no template
        var bad2 = Guid.NewGuid(); Assert.Contains("violates check", M(await FailMessage(RC, Att(bad2, s), Item(Guid.NewGuid(), s, bad2, 1, null))));                    // role 1 needs one
        var bad3 = Guid.NewGuid(); Assert.Contains("violates check", M(await FailMessage(RC, Att(bad3, s), Item(Guid.NewGuid(), s, bad3, 3, null))));                    // the role set is closed
    }
    [PostgresFact] public async Task A_withdrawn_and_re_prepared_stage_keeps_the_old_items_and_accepts_items_of_the_new_plan()
    {
        await PrepareB6(); var s = await PreparedStage(); var (old, _) = await Evidence(s);
        Assert.Null(await FailMessage(RC, Event(s, 3, 8, 2, 1, P), Upd(s, 3, $"{St.State}=1,{St.PlanHash}=NULL,{St.EvidenceDigest}=NULL")));
        var a = Guid.NewGuid(); Assert.Contains("evidence_stage_state", M(await FailMessage(RC, Att(a, s), Item(Guid.NewGuid(), s, a))));                                      // Draft again: refused
        Assert.Null(await FailMessage(RC, Event(s, 4, 1, 1, 2, P, Plan2, Digest2), Upd(s, 4, $"{St.State}=2,{St.PlanHash}='{Plan2}',{St.EvidenceDigest}='{Digest2}'")));
        var (fresh, _) = await Evidence(s);                                                                                                                                  // same template, new plan hash: allowed
        Assert.Equal(Plan, await Sql<string>($"SELECT trim({Ei.PlanHash}) FROM {Ei.Table} WHERE {Ei.Id}='{old}'"));
        Assert.Equal(Plan2, await Sql<string>($"SELECT trim({Ei.PlanHash}) FROM {Ei.Table} WHERE {Ei.Id}='{fresh}'"));
    }

    [PostgresFact] public async Task The_legal_hold_flag_alternates_and_a_release_needs_another_user_and_a_reason()
    {
        await PrepareB6(); var s = await PreparedStage(); var held = $"SELECT coalesce((SELECT {Eh.Action} = 1 FROM {Eh.Table} WHERE {Eh.StageId}='{s}' ORDER BY {Eh.Seq} DESC LIMIT 1), false)";
        Assert.False(await Scalar(held));
        Assert.Contains("legal_hold_not_placed", M(await FailMessage(RC, Hold(s, 2, U2))));
        Assert.Null(await FailMessage(RC, Hold(s, 1, U1))); Assert.True(await Scalar(held));
        Assert.Contains("legal_hold_already_placed", M(await FailMessage(RC, Hold(s, 1, U2))));
        Assert.Contains("legal_hold_release_needs_another_user", M(await FailMessage(RC, Hold(s, 2, U1))));
        Assert.Contains("violates check", M(await FailMessage(RC, Hold(s, 2, U2, ""))));                                                                                   // reason is mandatory
        Assert.Null(await FailMessage(RC, Hold(s, 2, U2))); Assert.False(await Scalar(held));
        Assert.Null(await FailMessage(RC, Hold(s, 1, U2))); Assert.True(await Scalar(held));                                                                              // a new hold after the release
        Assert.Contains("hold_stage_unknown", M(await FailMessage(RC, Hold(Guid.NewGuid(), 1, U1))));
        foreach (var level in new[] { IsolationLevel.RepeatableRead, IsolationLevel.Serializable }) Assert.Contains("hold_lock_needs_read_committed", M(await FailMessage(level, Hold(s, 2, U1))));   // the same refusal at every level but READ COMMITTED
    }

    [PostgresFact] public async Task Hold_events_are_numbered_without_gaps_by_the_guard_and_are_append_only()
    {
        await PrepareB6(); var s = await PreparedStage();
        Assert.Null(await FailMessage(RC, Hold(s, 1, U1))); Assert.Null(await FailMessage(RC, Hold(s, 2, U2))); Assert.Null(await FailMessage(RC, Hold(s, 1, U1)));
        Assert.Equal("1,2,3", await Sql<string>($"SELECT string_agg({Eh.Seq}::text, ',' ORDER BY {Eh.Seq}) FROM {Eh.Table} WHERE {Eh.StageId}='{s}'"));
        foreach (var stmt in new[] { $"UPDATE {Eh.Table} SET {Eh.Reason}='x'", $"DELETE FROM {Eh.Table}" }) Assert.Contains("append-only", M(await FailMessage(RC, stmt)));
        Assert.Contains("never deleted or truncated", M(await FailMessage(RC, $"TRUNCATE {Eh.Table} CASCADE")));
        // a hold may be placed on a stage in any state, including a Draft without evidence
        var draft = Guid.NewGuid(); Assert.Null(await FailMessage(RC, NewStage(draft))); Assert.Null(await FailMessage(RC, Hold(draft, 1, U1)));
    }

    [PostgresRoleFact] public async Task A_removal_by_a_snapshot_that_predates_a_committed_evidence_item_is_still_refused()
    {
        // H-1 of the review: the rule depends only on the attachment row, so a REPEATABLE READ or SERIALIZABLE remover whose snapshot was taken BEFORE another session committed the item is refused too (no lock wait is involved)
        await PrepareB6();
        foreach (var level in new[] { IsolationLevel.RepeatableRead, IsolationLevel.Serializable })
        {
            var s = await PreparedStage(); var a = Guid.NewGuid(); Assert.Null(await FailMessage(RC, Att(a, s)));
            await using var remover = await AsRuntime(); await using var tx = await remover.BeginTransactionAsync(level);
            await using (var snap = new NpgsqlCommand($"SELECT count(*) FROM {Ei.Table}", remover, tx)) await snap.ExecuteScalarAsync();                                       // the snapshot is taken here
            Assert.Null(await FailMessage(RC, Item(Guid.NewGuid(), s, a)));                                                                                                  // another session commits the item
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => { await using var rm = new NpgsqlCommand($"UPDATE {At.Table} SET {At.State}=2,{At.RemovedBy}='{P}',{At.RemovedAtUtc}=now(),{At.RemovalReason}='race',{At.Revision}=2 WHERE {At.Id}='{a}'", remover, tx); await rm.ExecuteNonQueryAsync(); });
            Assert.Contains("evidence_attachment_not_removable", ex.MessageText);
            await tx.RollbackAsync();
            Assert.Equal(1L, await Sql<long>($"SELECT {At.State}::bigint FROM {At.Table} WHERE {At.Id}='{a}'"));
        }
    }
    [PostgresFact] public async Task Nothing_is_seeded_and_no_retention_period_object_exists()
    {
        await PrepareB6();
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ei.Table}")); Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Eh.Table}"));
        // no column of either table can carry a period or an expiry: the column lists are exactly the designed ones
        Assert.Equal(11L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name='{Ei.Table}'"));
        Assert.Equal(7L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name='{Eh.Table}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_proc WHERE prosecdef AND proname IN ('{Ei.FnGuard}','{Ei.FnRefuse}','{Ei.FnAttachmentGuard}','{Eh.FnGuard}','{Eh.FnRefuse}')"));
    }

    [PostgresRoleFact] public async Task The_runtime_role_holds_exactly_the_candidate_grants()
    {
        await PrepareB6(); await using var rt = await AsRuntime();
        async Task<bool> T(string table, string priv) => await Scalar(rt, $"SELECT has_table_privilege(current_user, '{table}', '{priv}')");
        async Task<bool> Col(string table, string column, string priv) => await Scalar(rt, $"SELECT has_column_privilege(current_user, '{table}', '{column}', '{priv}')");
        foreach (var t in new[] { Ei.Table, Eh.Table })
        {
            Assert.True(await T(t, "SELECT")); Assert.True(await T(t, "INSERT"));
            foreach (var denied in new[] { "UPDATE", "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER" }) Assert.False(await T(t, denied), $"{t} {denied}");
        }
        foreach (var c in new[] { Ei.RecordedBy, Ei.PlanHash, Ei.EvidenceDigest, Ei.ContentSha256 }) Assert.False(await Col(Ei.Table, c, "UPDATE"), c);
        foreach (var c in new[] { Eh.Reason, Eh.Actor, Eh.Seq }) Assert.False(await Col(Eh.Table, c, "UPDATE"), c);
    }
}
