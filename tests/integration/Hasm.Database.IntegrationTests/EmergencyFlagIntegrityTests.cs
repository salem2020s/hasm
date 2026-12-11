using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UI = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserIntegrity;
using UT = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTag;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// D-572: the emergency flag of system migration 0048 is covered by the user-row tag. The database trigger of 0048 stops only the runtime role; these tests show that an OWNER-level write (the administrative
/// account, a restored dump, anything without the key) that sets or clears the flag makes the row fail verification on every path that trusts a user row, that the one legitimate way to set it is a keyed
/// writer that re-tags under the row lock, that the bulk tagging never blesses a flag, that the identity report never marks such a row eligible, and that the approval framework excludes a verified emergency
/// account server-side. Role-capable disposable cluster only.
/// </summary>
public class EmergencyFlagIntegrityTests : RestrictedRuntimeIdentityTestBase
{
    private string OwnerConnection => Options.BuildSystemConnectionString(admin: true);

    /// <summary>A write by the owner account WITHOUT the key and WITHOUT the suite's re-tag hook (the base Exec re-tags users after a write; this must not).</summary>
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

    /// <summary>THE contract for the future S6 writer (emergency-create / rotate): the flag changes only inside <see cref="UserRow.ChangeAsync"/> (row lock, verified row, revision bump, re-tag under the key), as the owner account.</summary>
    private async Task<bool> SetFlagWithKey(Guid id, bool flag)
    {
        await using var conn = new NpgsqlConnection(OwnerConnection);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ok = await UserRow.ChangeAsync(conn, tx, Keys, id, async () =>
        {
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {EF.IsEmergency} = @f WHERE {U.Id} = @id AND {EF.IsEmergency} <> @f", conn, tx);
            up.Parameters.AddWithValue("f", flag); up.Parameters.AddWithValue("id", id);
            return await up.ExecuteNonQueryAsync() == 1;
        }, bump: true, requireValid: true, default);
        await tx.CommitAsync();
        return ok;
    }

    private async Task<(HttpStatusCode Status, string Body)> WebLogin(HttpClient client, string login) =>
        await Send(client, HttpMethod.Post, "/api/v1/auth/login", null, new { login, password = Pw, client = "web" });

    [PostgresRoleFact]
    public async Task Setting_or_clearing_the_flag_by_owner_SQL_without_the_key_makes_the_user_refused_everywhere()
    {
        await StartRestricted();
        using var api = Api(); using var client = NewClient(api);
        var victim = await NewUser("victim");
        await using var store = RuntimeStore();
        var session = Assert.IsType<LoginOutcome.Success>(await RuntimeAuth(store).LoginAsync("victim", Pw, SessionClient.Web, "10.0.0.1"));
        Assert.True(await IsAuthenticated(client, session.Token));
        Assert.Equal(false, (await Load(victim.Id)).TrustedEmergency(Keys));
        // the runtime role is stopped by the 0048 trigger (unchanged); the owner account is not, and that is the gap the tag closes
        Assert.Contains("emergency_flag_owner_only", (await Assert.ThrowsAsync<PostgresException>(() => Attack($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", victim.Id)))).MessageText);
        var before = await Rejections();
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", victim.Id)));
        var row = await Load(victim.Id);
        Assert.True(row.IsEmergency);
        Assert.False(row.IsValid(Keys));
        Assert.Null(row.TrustedEmergency(Keys));
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebLogin(client, "victim")).Status);                         // login
        Assert.False(await IsAuthenticated(client, session.Token));                                                  // the per-request session lookup
        Assert.Equal(MfaState.RecoveryRequired, await store.GetMfaStateAsync(victim.Id));                            // the strictest state
        Assert.True(await Rejections() > before);
        // putting the original value back restores the original bytes, so the original tag verifies again (the flag is just another covered field)
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {EF.IsEmergency} = false WHERE {U.Id} = @i", ("i", victim.Id)));
        Assert.Equal(false, (await Load(victim.Id)).TrustedEmergency(Keys));
        // the other direction: a legitimately set flag, cleared by owner SQL (an emergency account escaping its fixed allow-list), is refused too
        var em = await NewUser("emergency");
        Assert.True(await SetFlagWithKey(em.Id, true));
        var emRow = await Load(em.Id);
        Assert.True(emRow.IsValid(Keys));
        Assert.Equal(true, emRow.TrustedEmergency(Keys));
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {EF.IsEmergency} = false WHERE {U.Id} = @i", ("i", em.Id)));
        Assert.Null((await Load(em.Id)).TrustedEmergency(Keys));
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebLogin(client, "emergency")).Status);
        // and a row that does not verify takes no keyed flag change either (requireValid): it is never blessed
        Assert.False(await SetFlagWithKey(em.Id, true));
        Assert.Null((await Load(em.Id)).TrustedEmergency(Keys));
    }

    [PostgresRoleFact]
    public async Task The_keyed_writer_is_the_only_way_and_a_row_inserted_with_the_flag_under_an_old_style_tag_never_verifies()
    {
        await StartRestricted();
        var user = await NewUser("promoted");
        var revision = await Scalar<long>($"SELECT {UI.SecurityRevision} FROM {U.Table} WHERE {U.Id} = @u", ("u", user.Id));
        Assert.True(await SetFlagWithKey(user.Id, true));
        Assert.Equal(revision + 1, await Scalar<long>($"SELECT {UI.SecurityRevision} FROM {U.Table} WHERE {U.Id} = @u", ("u", user.Id)));   // a security change: one bump, one anchor
        Assert.Equal(true, (await Load(user.Id)).TrustedEmergency(Keys));
        Assert.True(await SetFlagWithKey(user.Id, false));                                                            // demotion through the same writer
        Assert.Equal(false, (await Load(user.Id)).TrustedEmergency(Keys));
        // a future writer that forgets the flag: it inserts a row with the flag true but tags it as a NEW (non-emergency) user. The row never verifies.
        var forgot = UserRow.ForNewUser(Keys, Guid.NewGuid(), "forgetful", Passwords.Hash(Pw), administrator: false);
        Assert.Equal(1, await OwnerSql(
            $"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc},{UT.KeyId},{UT.Tag},{EF.IsEmergency}) " +
            "VALUES (@i,@l,'F',@h,0,false,now(),now(),now(),@k,@t,true)", ("i", forgot.Id), ("l", forgot.Login), ("h", forgot.PasswordHash), ("k", forgot.KeyId), ("t", forgot.Tag)));
        Assert.Null((await Load(forgot.Id)).TrustedEmergency(Keys));
        using var api = Api(); using var client = NewClient(api);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebLogin(client, "forgetful")).Status);
    }

    [PostgresRoleFact]
    public async Task Restoring_a_dump_whose_emergency_flag_was_edited_is_refused_and_the_unedited_dump_restores_valid()
    {
        // ROW-LEVEL restore simulation (the exact column bytes a dump carries, written back by the owner account as pg_restore would); not a pg_dump/pg_restore run
        await StartRestricted();
        var em = await NewUser("sealed"); var plain = await NewUser("ordinary");
        Assert.True(await SetFlagWithKey(em.Id, true));
        await OwnerSql($"CREATE TABLE emac_dump AS SELECT {U.Id} AS id, {EF.IsEmergency} AS flag, {UT.KeyId} AS key_id, {UT.Tag} AS tag FROM {U.Table} WHERE {U.Id} IN (@a, @b)", ("a", em.Id), ("b", plain.Id));
        const string restore = $"UPDATE {U.Table} u SET {EF.IsEmergency} = d.flag, {UT.KeyId} = d.key_id, {UT.Tag} = d.tag FROM emac_dump d WHERE u.{U.Id} = d.id";
        // the dump is edited: the emergency marker moved from the sealed account to an ordinary user (tags untouched: the editor has no key)
        Assert.Equal(1, await OwnerSql("UPDATE emac_dump SET flag = false WHERE id = @a", ("a", em.Id)));
        Assert.Equal(2, await OwnerSql(restore));
        Assert.Equal(1, await OwnerSql("UPDATE emac_dump SET flag = true WHERE id = @b", ("b", plain.Id)));
        Assert.Equal(1, await OwnerSql(restore.Replace("WHERE", "WHERE d.id = @b AND"), ("b", plain.Id)));
        Assert.Null((await Load(em.Id)).TrustedEmergency(Keys));
        Assert.Null((await Load(plain.Id)).TrustedEmergency(Keys));
        using var api = Api(); using var client = NewClient(api);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebLogin(client, "ordinary")).Status);
        // the UNEDITED dump restores rows that verify again (same key ring, same revision)
        Assert.Equal(1, await OwnerSql($"UPDATE {U.Table} SET {EF.IsEmergency} = false WHERE {U.Id} = @b", ("b", plain.Id)));   // free the one-row unique index first, as a restore into an empty table would
        Assert.Equal(2, await OwnerSql("UPDATE emac_dump SET flag = (id = @a)", ("a", em.Id)));
        Assert.Equal(2, await OwnerSql(restore));
        Assert.Equal(true, (await Load(em.Id)).TrustedEmergency(Keys));
        Assert.Equal(false, (await Load(plain.Id)).TrustedEmergency(Keys));
        Assert.Equal(HttpStatusCode.OK, (await WebLogin(client, "ordinary")).Status);
        await OwnerSql("DROP TABLE emac_dump");
    }

    [PostgresRoleFact]
    public async Task The_bulk_tagging_never_blesses_an_untagged_emergency_row_and_the_report_never_marks_it_eligible()
    {
        await StartRestricted();
        await using (var store = RuntimeStore()) await RuntimeAuth(store).CreateUserAsync("genuine", "Genuine", Pw, false);   // a real, authenticated event, so the audit stream verifies
        var id = Guid.NewGuid();
        Assert.Equal(1, await OwnerSql(
            $"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc},{EF.IsEmergency}) " +
            "VALUES (@i,'planted','P',@h,0,false,now(),now(),now(),true)", ("i", id), ("h", Passwords.Hash(Pw))));
        var report = await IdentityAuditReport.BuildAsync(OwnerConnection, new AuditVerifier(OwnerConnection, AuditKeys, AuditCheckpoints), Keys);
        Assert.False(report.Refused, report.Refusal);
        var entry = report.Entries.Single(e => e.UserId == id);
        Assert.False(entry.Eligible);
        Assert.Contains("emergency=True", entry.Detail);
        var result = await IdentityTagging.TagUntaggedUsersAsync(OwnerConnection, Keys, Clock, Audit);
        Assert.Equal(1, result.RefusedEmergency);
        Assert.Equal(0, result.Tagged);
        Assert.Null((await Load(id)).Tag);                                                                            // still untagged, still no user
        using var api = Api(); using var client = NewClient(api);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebLogin(client, "planted")).Status);
    }

    [PostgresRoleFact]
    public async Task The_approval_framework_excludes_a_verified_emergency_account_server_side_whatever_the_session_says()
    {
        await StartRestricted();
        await using var mfa = new MfaStore(OwnerConnection, Clock, Audit, new TotpSecretProtector(ring), keys: Keys);
        var admin = await NewUser("emadmin", admin: true);
        var pending = await mfa.CreatePendingAsync(admin.Id, Totp.GenerateSecret(), null);
        Assert.True(await mfa.ActivatePendingAsync(admin.Id, pending, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        await using var approvals = new ApprovalService(OwnerConnection, Clock, Audit, AuditKeys, Keys);
        async Task<bool> AnyEligible()
        {
            await using var conn = new NpgsqlConnection(OwnerConnection);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            return await approvals.AnyEligibleApproverAsync(conn, tx, [], default);
        }
        Assert.True(await AnyEligible());                                                                             // control: an enrolled administrator is an eligible approver
        Assert.True(await SetFlagWithKey(admin.Id, true));
        Assert.Equal(true, (await Load(admin.Id)).TrustedEmergency(Keys));
        Assert.False(await AnyEligible());                                                                            // the verified emergency account is never an approver (M5, D-105)
        var target = await NewUser("someone");
        var actor = new ApprovalActor(admin.Id, Clock.GetUtcNow());                                                  // the session flag says "not emergency": the row decides
        var refused = await approvals.RequestAsync(actor, ApprovalOperation.RoleGrantSensitive, ApprovalPayload.RoleGrant(Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001"), PresetRoles.FiscalApproverId, target.Id));
        Assert.False(refused.IsOk);
        Assert.Equal("approver_not_eligible", refused.Code);
    }
}
