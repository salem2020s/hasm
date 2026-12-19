using System.Net;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Npgsql;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.IdentityAnchor;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UT = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTag;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Identity integrity S-2c part 2 (owner decision OD-3 and its 2026-11-23 disposition) against real PostgreSQL: the reviewed tagging binds to the report hash, tags only matched, non-administrator, non-emergency users
/// that carry an explicit recorded acceptance, refuses a disposition that names anybody else (nothing is half-applied), never touches a row that already has a tag, audits one event per tagged user, and is idempotent.
/// Written for the lead's class-exact run (NOT RUN by the author). Role-capable disposable cluster only.
/// </summary>
public class IdentityReviewedTaggingTests : RestrictedRuntimeIdentityTestBase
{
    private string OwnerConnection => Options.BuildSystemConnectionString(admin: true);

    private async Task<int> OwnerSql(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(OwnerConnection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>A user as an upgraded installation has it: a real creation event, and no tag (the one-time tagging has not run).</summary>
    private async Task<Guid> LegacyUser(string login, bool admin = false)
    {
        await using var store = RuntimeStore();
        var auth = RuntimeAuth(store);
        var id = (admin ? (await auth.BootstrapAdministratorAsync(login, login, Pw))!.User! : (await auth.CreateUserAsync(login, login, Pw, false)).User!).Id;
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {UT.KeyId} = NULL, {UT.Tag} = NULL WHERE {U.Id} = @i", ("i", id)));
        // A genuinely legacy row predates the keyed writers: it has no identity anchor. Creating it through the keyed writer wrote one, and an untagged row with
        // an anchor is (correctly) MISMATCH_TAG_REMOVED, so the fixture removes the anchors of this user only (owner connection, append-only trigger disabled for the statement).
        await OwnerSql($"ALTER TABLE {A.Table} DISABLE TRIGGER {A.TrAppendOnly}; DELETE FROM {A.Table} WHERE {A.SubjectId} = @i; ALTER TABLE {A.Table} ENABLE TRIGGER {A.TrAppendOnly};", ("i", id));
        return id;
    }

    private async Task<IdentityAuditReportResult> Report()
    {
        var connection = OwnerConnection;
        return await IdentityAuditReport.BuildAsync(connection, new AuditVerifier(connection, AuditKeys, AuditCheckpoints), Keys);
    }

    private async Task<ReviewedOutcome> Tag(string hash, string dispositions, string? op = "ops.reviewer")
    {
        var connection = OwnerConnection;
        var r = await IdentityReviewedTagging.TagReviewedAsync(connection, connection, new AuditVerifier(connection, AuditKeys, AuditCheckpoints), Keys, Clock, Audit, hash, IdentityDispositions.Parse(dispositions), op);
        return new ReviewedOutcome(r);
    }

    private sealed record ReviewedOutcome(IdentityReviewedTagging.ReviewedResult Result)
    {
        public string? Refusal => Result.Refusal;
    }

    private Task<bool> IsTagged(Guid id) => Scalar<bool>($"SELECT {UT.Tag} IS NOT NULL FROM {U.Table} WHERE {U.Id} = @i", ("i", id));

    [PostgresRoleFact]
    public async Task Only_the_accepted_matched_users_are_tagged_one_audit_event_each_and_the_summary_names_the_report()
    {
        await StartRestricted();
        var alice = await LegacyUser("alice"); var bob = await LegacyUser("bob"); var carol = await LegacyUser("carol");
        var report = await Report();
        Assert.False(report.Refused, report.Refusal);
        Assert.All(report.Entries, e => Assert.Equal("untagged", e.Tag));
        var outcome = await Tag(report.Hash, $"{alice} accept identity confirmed with the department head\n{bob:N} accept confirmed by the owner in person");
        Assert.Null(outcome.Refusal);
        Assert.Equal(2, outcome.Result.Tagged);
        Assert.Equal(1, outcome.Result.NoDisposition);                                                                    // carol: matched but no recorded acceptance
        Assert.True(await IsTagged(alice)); Assert.True(await IsTagged(bob)); Assert.False(await IsTagged(carol));
        using var api = Api(); using var client = NewClient(api);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/auth/login", null, new { login = "alice", password = Pw, client = "web" })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(client, HttpMethod.Post, "/api/v1/auth/login", null, new { login = "carol", password = Pw, client = "web" })).Status);
        Assert.Equal(2L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.EventType} = {MfaAuditEvents.IdentityRecordsTagged} AND {Ev.Detail} LIKE 'identity-tag (reviewed): user tagged%' AND {Ev.Detail} LIKE '%operator: ops.reviewer; reason:%'"));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.EventType} = {MfaAuditEvents.IdentityRecordsTagged} AND {Ev.Detail} LIKE '%2 user(s) tagged%' AND {Ev.Detail} LIKE '%' || @h || '%' AND {Ev.Detail} LIKE '%operator ops.reviewer%'", ("h", report.Hash)));
    }

    [PostgresRoleFact]
    public async Task A_stale_or_wrong_report_hash_and_a_row_changed_after_the_review_tag_nothing()
    {
        await StartRestricted();
        var alice = await LegacyUser("alice");
        var report = await Report();
        var line = $"{alice} accept identity confirmed with the department head";
        Assert.Equal("report_hash_malformed", (await Tag("not-a-hash", line)).Refusal);
        Assert.Equal("report_changed", (await Tag(new string('0', 64), line)).Refusal);
        Assert.False(await IsTagged(alice));
        // the covered state changes AFTER the review (a password hash rewritten by the runtime role): the report hash no longer matches
        Assert.Equal(1, await Attack($"UPDATE {U.Table} SET {U.PasswordHash} = @h WHERE {U.Id} = @i", ("h", Passwords.Hash("Another-Passphrase-9")), ("i", alice)));
        Assert.Equal("report_changed", (await Tag(report.Hash, line)).Refusal);
        Assert.False(await IsTagged(alice));
    }

    [PostgresRoleFact]
    public async Task An_administrator_a_flagged_row_a_tagged_row_and_an_unknown_user_cannot_be_accepted_and_the_whole_run_is_refused_untouched()
    {
        await StartRestricted();
        var boss = await LegacyUser("boss", admin: true); var alice = await LegacyUser("alice");
        var report = await Report();
        var good = $"{alice} accept identity confirmed with the department head";
        // the administrator is never tagged by this command (owner default: password reset and second-factor re-enrolment)
        Assert.Equal("disposition_not_applicable", (await Tag(report.Hash, good + $"\n{boss} accept the administrator was verified in person")).Refusal);
        Assert.Equal("disposition_unknown_user", (await Tag(report.Hash, good + $"\n{Guid.NewGuid()} accept a user that does not exist at all")).Refusal);
        Assert.False(await IsTagged(alice)); Assert.False(await IsTagged(boss));                                            // nothing half-applied
        var withoutAdmin = await Tag(report.Hash, good);
        Assert.Null(withoutAdmin.Refusal);
        Assert.Equal(1, withoutAdmin.Result.RefusedAdministrator);
        Assert.False(await IsTagged(boss));
        // a row that already has a tag (here a tampered one) is never blessed, and naming it refuses the run
        var again = await Report();
        Assert.Equal("disposition_not_applicable", (await Tag(again.Hash, $"{alice} accept identity confirmed with the department head")).Refusal);
        await OwnerSql($"UPDATE {U.Table} SET {U.State} = 1 WHERE {U.Id} = @i", ("i", alice));
        var tampered = await Report();
        Assert.Equal("untagged", tampered.Entries.Single(e => e.UserId == boss).Tag);
        Assert.Equal("invalid", tampered.Entries.Single(e => e.UserId == alice).Tag);
        var third = await Tag(tampered.Hash, "# nothing accepted\n");
        Assert.Null(third.Refusal);
        Assert.Equal(1, third.Result.InvalidTag);
        Assert.Equal(0, third.Result.Tagged);
    }

    [PostgresRoleFact]
    public async Task A_row_the_events_do_not_support_is_flagged_and_cannot_be_accepted_and_a_malformed_file_refuses()
    {
        await StartRestricted();
        var alice = await LegacyUser("alice");
        await OwnerSql($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @i", ("i", alice));          // an administrator no creation event supports
        var report = await Report();
        Assert.Equal(IdentityAuditReport.MismatchAdministrator, report.Entries.Single(e => e.UserId == alice).Disposition);
        Assert.Equal("disposition_not_applicable", (await Tag(report.Hash, $"{alice} accept identity confirmed with the department head")).Refusal);
        Assert.False(await IsTagged(alice));
        Assert.Equal("dispositions_line_1_unknown_disposition", (await Tag(report.Hash, $"{alice} revoke identity confirmed with the department head")).Refusal);
        Assert.Equal("dispositions_missing", (await Tag(report.Hash, null!)).Refusal);
        Assert.Equal("dispositions_empty", (await Tag(report.Hash, "  \n")).Refusal);
        Assert.Equal("operator_required", (await Tag(report.Hash, $"# x\n", op: null)).Refusal);
        Assert.Equal("operator_required", (await Tag(report.Hash, $"# x\n", op: "   ")).Refusal);
        Assert.False(await IsTagged(alice));
    }

    [PostgresRoleFact]
    public async Task Tagging_is_idempotent_and_the_second_run_with_a_fresh_report_changes_nothing()
    {
        await StartRestricted();
        var alice = await LegacyUser("alice");
        var line = $"{alice} accept identity confirmed with the department head";
        var first = await Tag((await Report()).Hash, line);
        Assert.Equal(1, first.Result.Tagged);
        var second = await Report();
        Assert.Equal("valid", second.Entries.Single().Tag);
        var run = await Tag(second.Hash, "# nothing further accepted\n");
        Assert.Null(run.Refusal);
        Assert.Equal(0, run.Result.Tagged);
        Assert.Equal(1, run.Result.AlreadyTagged);
    }

    [PostgresRoleFact]
    public async Task An_untagged_row_with_a_valid_anchor_or_an_earlier_reviewed_tagging_event_is_not_eligible_and_one_accept_line_cannot_bless_it()
    {
        await StartRestricted();
        var anchored = (await NewUser("anchored")).Id;                                                                       // created by a keyed writer: a valid anchor exists
        var reviewed = await LegacyUser("reviewed");                                                                          // legacy, then tagged through the reviewed command
        var legacy = await LegacyUser("legacy");
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {UT.KeyId} = NULL, {UT.Tag} = NULL WHERE {U.Id} = @i", ("i", anchored)));   // a write without the key stripped the tag (the attack)
        var first = await Report();
        Assert.Equal(IdentityAuditReport.MismatchTagRemoved, first.Entries.Single(e => e.UserId == anchored).Disposition);
        Assert.Equal(IdentityAuditReport.Matched, first.Entries.Single(e => e.UserId == legacy).Disposition);                // a legacy row has no anchor and no event
        Assert.Equal("disposition_not_applicable", (await Tag(first.Hash, $"{anchored} accept the owner confirmed this account")).Refusal);
        Assert.False(await IsTagged(anchored));
        Assert.Null((await Tag(first.Hash, $"{reviewed} accept confirmed in person with the owner")).Refusal);                // earlier reviewed event now exists for this user
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {UT.KeyId} = NULL, {UT.Tag} = NULL WHERE {U.Id} = @i", ("i", reviewed)));
        var second = await Report();
        Assert.Equal(IdentityAuditReport.MismatchTagRemoved, second.Entries.Single(e => e.UserId == reviewed).Disposition);
        Assert.Equal("disposition_not_applicable", (await Tag(second.Hash, $"{reviewed} accept confirmed in person again today")).Refusal);
    }

    [PostgresRoleFact]
    public async Task A_junk_anchor_flood_that_buries_the_valid_anchor_makes_a_stripped_row_not_eligible_and_one_accept_line_cannot_bless_the_replaced_password()
    {
        await StartRestricted();
        var victim = (await NewUser("victim")).Id;                                                                           // keyed creation: a valid anchor exists
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {UT.KeyId} = NULL, {UT.Tag} = NULL, {U.PasswordHash} = @h WHERE {U.Id} = @i", ("h", Passwords.Hash("Attacker-Chosen-Passphrase-1")), ("i", victim)));
        await OwnerSql($"ALTER TABLE {A.Table} DISABLE TRIGGER {A.TrCurrentRevision}; " +
            $"INSERT INTO {A.Table} ({A.Id},{A.Kind},{A.SubjectId},{A.Revision},{A.KeyId},{A.Tag},{A.CreatedAtUtc}) SELECT gen_random_uuid(),1,@s,g,'k1',decode(repeat('ab',32),'hex'),now() FROM generate_series(1,{IdentityAnchors.ScanLimit + 5}) g; " +
            $"ALTER TABLE {A.Table} ENABLE TRIGGER {A.TrCurrentRevision};", ("s", victim));
        await using (var conn = new NpgsqlConnection(OwnerConnection))
        {
            await conn.OpenAsync();
            Assert.True((await IdentityAnchors.ReadBoundAsync(conn, null, Keys, IdentityAnchors.KindUser, victim, default)).Unknown);   // the precondition: the bound is Unknown
        }
        var report = await Report();
        Assert.Equal(IdentityAuditReport.MismatchTagRemoved, report.Entries.Single(e => e.UserId == victim).Disposition);
        Assert.Equal("disposition_not_applicable", (await Tag(report.Hash, $"{victim} accept the owner confirmed this account")).Refusal);
        Assert.False(await IsTagged(victim));
    }
}
