using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UI = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserIntegrity;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.IdentityAnchor;
using UT = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTag;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Identity integrity S-4 (plan section 8, owner decision OD-6) against real PostgreSQL: the read-only key usage report and the controlled re-tagging of the user rows from a previous accepted key to the active key.
/// The re-tagging verifies each row first (an untagged or tampered row is counted and never blessed), changes no covered field and no security revision, is idempotent, reports observable completion, and after it a
/// strict ring (no previous key) still honours every row. Written for the lead's class-exact run (NOT RUN by the author). Role-capable disposable cluster only.
/// </summary>
public class IdentityRotationTests : RestrictedRuntimeIdentityTestBase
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

    private async Task<UserRow> Load(Guid id)
    {
        await using var conn = new NpgsqlConnection(OwnerConnection);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        return (await UserRow.LoadAsync(conn, tx, id, false, default))!;
    }

    private void Rotate() { ring.Add("k2", System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)); ring.Activate("k2"); }

    [PostgresRoleFact]
    public async Task The_usage_report_names_every_row_still_under_the_old_key_and_retagging_moves_them_without_changing_a_field_or_a_revision()
    {
        await StartRestricted();
        var alice = await NewUser("alice"); var bob = await NewUser("bob");
        var before = await Load(alice.Id);
        Rotate();
        var rotating = new IdentityKeys(ring, ["k1"]);
        var (usage, _, _) = await IdentityRotation.ReadUsageAsync(OwnerConnection, rotating, Clock);
        Assert.Equal("k2", usage.ActiveKeyId);
        Assert.Equal(2, usage.UsersUnderOtherKeys);
        Assert.Equal(2, usage.UsersByOtherKey["k1"]);
        Assert.False(usage.NoLiveReferenceTo("k1", new Dictionary<string, int>(), new Dictionary<string, int>()));
        Assert.Contains("STILL REFERENCED", IdentityRotation.Render(usage, new Dictionary<string, int>(), new Dictionary<string, int>()));

        var run = await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, "ops.rotator");
        Assert.True(run.Completed);
        Assert.Equal(2, run.Retagged);
        var after = await Load(alice.Id);
        Assert.Equal("k2", after.KeyId);
        Assert.Equal((before with { KeyId = "k2" }).ReportDigest(), after.ReportDigest());                                    // only the key id and the tag changed: no covered field (digest compares byte arrays by content), not the revision
        Assert.Equal(before.Revision, after.Revision);
        Assert.True(after.IsValid(new IdentityKeys(ring)));                                                                 // a STRICT ring (no previous key) honours it now
        Assert.NotEqual(before.Tag, after.Tag);
        var (done, sessions, challenges) = await IdentityRotation.ReadUsageAsync(OwnerConnection, rotating, Clock);
        Assert.Equal(0, done.UsersUnderOtherKeys);
        Assert.True(done.NoLiveReferenceTo("k1", sessions, challenges));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.Detail} LIKE 'identity-retag: finished: 2 user(s) re-tagged under key k2%operator: ops.rotator'"));
        Assert.Equal(2L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.Detail} LIKE 'identity-retag: user re-tagged from key k1 to key k2; operator: ops.rotator'"));   // one event per row, inside its transaction
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.Detail} LIKE 'identity-retag: started under active key k2%operator: ops.rotator'"));
        _ = bob;
    }

    [PostgresRoleFact]
    public async Task Retagging_is_idempotent_never_blesses_a_tampered_or_untagged_row_and_reports_it_as_not_completed()
    {
        await StartRestricted();
        var good = await NewUser("good"); var tampered = await NewUser("tampered"); var legacy = await NewUser("legacy");
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @i", ("i", tampered.Id)));   // a write without the key: the tag no longer verifies
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {UT.KeyId} = NULL, {UT.Tag} = NULL WHERE {U.Id} = @i", ("i", legacy.Id)));
        Rotate();
        var rotating = new IdentityKeys(ring, ["k1"]);
        var first = await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, "ops.rotator");
        Assert.Equal(1, first.Retagged);
        Assert.Equal(1, first.InvalidNotRetagged);
        Assert.Equal(1, first.Untagged);
        Assert.Equal(1, first.Remaining);                                                                                    // the tampered row still names k1
        Assert.False(first.Completed);
        Assert.Equal("k1", (await Load(tampered.Id)).KeyId);
        Assert.False((await Load(tampered.Id)).IsValid(rotating));                                                           // never blessed
        Assert.Null((await Load(legacy.Id)).Tag);
        Assert.Equal("k2", (await Load(good.Id)).KeyId);
        var second = await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, "ops.rotator");
        Assert.Equal(0, second.Retagged);
        Assert.Equal(1, second.AlreadyActive);
        Assert.False(second.Completed);
    }

    [PostgresRoleFact]
    public async Task Retagging_without_a_previous_key_is_refused_and_a_concurrent_change_is_never_overwritten()
    {
        await StartRestricted();
        var alice = await NewUser("alice");
        var strict = new IdentityKeys(ring);
        Assert.Equal("no_previous_key_configured", (await IdentityRotation.RetagUsersAsync(OwnerConnection, strict, Clock, Audit, "ops.rotator")).Refusal);
        Rotate();
        var rotating = new IdentityKeys(ring, ["k1"]);
        // the application changes the user (revision bump, re-tag under the active key) before the retag runs: the row is simply already current
        await using var store = RuntimeStore(rotating);
        await store.UpdatePasswordHashAsync(alice.Id, Passwords.Hash("Replacement-Passphrase-3"), passwordChanged: true);
        var revision = (await Load(alice.Id)).Revision;
        var run = await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, "ops.rotator");
        Assert.Equal(0, run.Retagged);
        Assert.Equal(1, run.AlreadyActive);
        Assert.Equal(revision, (await Load(alice.Id)).Revision);
        Assert.True((await Load(alice.Id)).IsValid(new IdentityKeys(ring)));
    }

    [PostgresRoleFact]
    public async Task A_rolled_back_row_below_its_anchor_bound_is_not_re_signed_and_stays_unusable_once_the_previous_key_is_removed()
    {
        await StartRestricted();
        var victim = await NewUser("victim");
        var stale = await Load(victim.Id);                                                                                   // revision 0, tagged under k1: the copy the attacker keeps
        await using (var store = RuntimeStore()) await RuntimeAuth(store).ChangePasswordAsync((await RuntimeAuth(store).AuthenticateAsync((Assert.IsType<LoginOutcome.Success>(await RuntimeAuth(store).LoginAsync("victim", Pw, SessionClient.Web, "10.0.0.1"))).Token))!, Pw, "Replacement-Passphrase-3");
        var current = await Load(victim.Id);
        Assert.True(current.Revision > stale.Revision);
        // the attacker writes the stale (once valid, k1-tagged) row back: columns the tag covers, with its old tag, under the owner account (no re-tag hook)
        await OwnerSql($"ALTER TABLE {U.Table} DISABLE TRIGGER {UI.TrRevisionGuard}; UPDATE {U.Table} SET {U.PasswordHash} = @h, {UI.SecurityRevision} = @r, {UT.KeyId} = @k, {UT.Tag} = @t WHERE {U.Id} = @i; ALTER TABLE {U.Table} ENABLE TRIGGER {UI.TrRevisionGuard};", ("h", stale.PasswordHash), ("r", stale.Revision), ("k", stale.KeyId), ("t", stale.Tag), ("i", victim.Id));
        Rotate();
        var rotating = new IdentityKeys(ring, ["k1"]);
        var run = await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, "ops.rotator");
        Assert.Equal(0, run.Retagged);
        Assert.Equal(1, run.BelowAnchor);
        Assert.Equal(1, run.Remaining);
        Assert.False(run.Completed);                                                                                          // the old key stays referenced
        Assert.Equal("k1", (await Load(victim.Id)).KeyId);                                                                    // never re-signed
        var (usage, sessions, challenges) = await IdentityRotation.ReadUsageAsync(OwnerConnection, rotating, Clock);
        Assert.False(usage.NoLiveReferenceTo("k1", sessions, challenges));
        using var api = Api(); using var client = NewClient(api);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await Send(client, HttpMethod.Post, "/api/v1/auth/login", null, new { login = "victim", password = Pw, client = "web" })).Status);   // below the anchor bound
    }

    [PostgresRoleFact]
    public async Task The_usage_report_does_not_call_a_key_unreferenced_while_the_rollback_bound_of_users_depends_on_its_anchors()
    {
        await StartRestricted();
        await NewUser("alice");
        Rotate();
        var rotating = new IdentityKeys(ring, ["k1"]);
        Assert.True((await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, "ops.rotator")).Completed);
        var (usage, sessions, challenges) = await IdentityRotation.ReadUsageAsync(OwnerConnection, rotating, Clock);
        Assert.Equal(1, usage.AnchorBoundUnder("k1"));
        var text = IdentityRotation.Render(usage, sessions, challenges);
        Assert.Contains("WARNING 1 user(s) have their newest valid anchor", text);
        Assert.DoesNotContain("NO live reference", text);
    }

    [PostgresRoleFact]
    public async Task Retagging_without_a_named_operator_is_refused()
    {
        await StartRestricted();
        await NewUser("alice");
        Rotate();
        var rotating = new IdentityKeys(ring, ["k1"]);
        Assert.Equal("operator_required", (await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, null)).Refusal);
        Assert.Equal("operator_required", (await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, " ")).Refusal);
        Assert.Equal("k1", (await Load((await Scalar<Guid>($"SELECT {U.Id} FROM {U.Table} WHERE {U.Login} = 'alice'")))).KeyId);
    }

    [PostgresRoleFact]
    public async Task A_row_with_an_unknown_anchor_bound_is_not_re_signed_and_the_usage_report_lists_it()
    {
        await StartRestricted();
        var user = await NewUser("alice");
        await OwnerSql($"ALTER TABLE {A.Table} DISABLE TRIGGER {A.TrCurrentRevision}; " +
            $"INSERT INTO {A.Table} ({A.Id},{A.Kind},{A.SubjectId},{A.Revision},{A.KeyId},{A.Tag},{A.CreatedAtUtc}) SELECT gen_random_uuid(),1,@s,g,'k1',decode(repeat('ab',32),'hex'),now() FROM generate_series(1,{IdentityAnchors.ScanLimit + 5}) g; " +
            $"ALTER TABLE {A.Table} ENABLE TRIGGER {A.TrCurrentRevision};", ("s", user.Id));
        Rotate();
        var rotating = new IdentityKeys(ring, ["k1"]);
        var run = await IdentityRotation.RetagUsersAsync(OwnerConnection, rotating, Clock, Audit, "ops.rotator");
        Assert.Equal(0, run.Retagged);
        Assert.Equal(1, run.BelowAnchor);
        Assert.False(run.Completed);
        Assert.Equal("k1", (await Load(user.Id)).KeyId);
        var (usage, sessions, challenges) = await IdentityRotation.ReadUsageAsync(OwnerConnection, rotating, Clock);
        Assert.Equal(1, usage.AnchorBoundUnder(IdentityRotation.UnknownBound));                                              // one bound reader: the Unknown user is visible in the per-key anchor warning
        Assert.Contains("UNKNOWN anchor bound", IdentityRotation.Render(usage, sessions, challenges));
    }
}
