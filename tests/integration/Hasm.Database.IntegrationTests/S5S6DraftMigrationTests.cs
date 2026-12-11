using Npgsql;
using Hasm.Infrastructure.SystemDatabase;
using SN = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using SR = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNoticeRead;

namespace Hasm.Database.IntegrationTests;

/// <summary>system migrations 0047 (security notice) and 0048 (emergency flag), Phase 4.1 S5/S6, owner-account level facts on the isolated cluster. Owner-authorized 2026-12-11 (exact SQL bytes).</summary>
public class S5S6DraftMigrationTests : AuditTestBase
{
    private async Task<Guid> NewUser(string login)
    {
        var id = Guid.NewGuid();
        await Exec($"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc}) VALUES (@i,@l,'D',repeat('h',64),1,false,now(),now(),now())", ("i", id), ("l", login));
        return id;
    }

    [PostgresFact]
    public async Task The_emergency_flag_defaults_to_false_and_at_most_one_row_can_hold_true()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var a = await NewUser("flag-a"); var b = await NewUser("flag-b");
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {EF.IsEmergency}"));
        await Exec($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", a));   // the owner account (this suite's connection) may
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", b)));
        Assert.Equal(EF.UqEmergency, ex.ConstraintName);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {EF.IsEmergency}"));
    }

    [PostgresFact]
    public async Task A_security_notice_has_one_audience_is_append_only_and_admin_reads_are_per_reader_receipts()
    {
        await StartAccess();
        var u = await NewUser("notice-u");
        var admin1 = await NewUser("notice-a1"); var admin2 = await NewUser("notice-a2");
        await NewAdmin(await NewCompany());   // writes real chained audit events
        var evt = await Scalar<Guid>($"SELECT {AE.EventId} FROM {AE.Table} ORDER BY {AE.OccurredAtUtc} LIMIT 1");
        var userNotice = Guid.NewGuid(); var adminNotice = Guid.NewGuid();
        await Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceUserId},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (@i,now(),@u,false,7,@e)", ("i", userNotice), ("u", u), ("e", evt));
        await Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (@i,now(),true,7,@e)", ("i", adminNotice), ("e", evt));
        // exactly one audience: none, or both, is refused
        Assert.Equal(SN.CkAudience, (await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (gen_random_uuid(),now(),false,7,@e)", ("e", evt)))).ConstraintName);
        Assert.Equal(SN.CkAudience, (await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceUserId},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (gen_random_uuid(),now(),@u,true,7,@e)", ("u", u), ("e", evt)))).ConstraintName);
        // an admin-audience row can never carry a read mark: no single reader can hide it from the others
        Assert.Equal(SN.CkAdminRead, (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = now() WHERE {SN.Id} = @i", ("i", adminNotice)))).ConstraintName);
        // user-audience row: identity immutable, one read mark, no delete, no truncate
        Assert.Contains("security_notice_identity_immutable", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SN.Table} SET {SN.Code} = 8 WHERE {SN.Id} = @i", ("i", userNotice)))).MessageText);
        Assert.Contains("security_notice_read_once", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = NULL WHERE {SN.Id} = @i", ("i", userNotice)))).MessageText);
        await Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = now() WHERE {SN.Id} = @i", ("i", userNotice));
        Assert.Contains("security_notice_read_once", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = now() WHERE {SN.Id} = @i", ("i", userNotice)))).MessageText);
        Assert.Contains("security_notice_never_deleted", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"DELETE FROM {SN.Table}"))).MessageText);
        await Assert.ThrowsAsync<PostgresException>(() => Exec($"TRUNCATE {SN.Table}"));   // refused (by the FK from the receipts, and by the statement guard)
        // per-administrator receipts: each reader has its own row; the other administrator still sees the notice unread
        await Exec($"INSERT INTO {SR.Table} ({SR.NoticeId},{SR.UserId},{SR.ReadAtUtc}) VALUES (@n,@a,now())", ("n", adminNotice), ("a", admin1));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {SR.Table} WHERE {SR.NoticeId} = @n AND {SR.UserId} = @a", ("n", adminNotice), ("a", admin2)));
        await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {SR.Table} ({SR.NoticeId},{SR.UserId},{SR.ReadAtUtc}) VALUES (@n,@a,now())", ("n", adminNotice), ("a", admin1)));   // one receipt per reader
        Assert.Contains("security_notice_read_receipt_admin_audience_only", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {SR.Table} ({SR.NoticeId},{SR.UserId},{SR.ReadAtUtc}) VALUES (@n,@a,now())", ("n", userNotice), ("a", admin1)))).MessageText);
        Assert.Contains("security_notice_read_never_changed", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SR.Table} SET {SR.ReadAtUtc} = now()"))).MessageText);
        Assert.Contains("security_notice_read_never_changed", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"DELETE FROM {SR.Table}"))).MessageText);
        Assert.Contains("security_notice_read_never_changed", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"TRUNCATE {SR.Table}"))).MessageText);
    }
}

/// <summary>The emergency flag guard and the notice tables against the ACTUAL restricted runtime role (draft 0047/0048).</summary>
public class S5S6RuntimeRoleTests : RestrictedRuntimeIdentityTestBase
{
    [PostgresRoleFact]
    public async Task The_runtime_role_cannot_set_or_clear_the_emergency_flag_even_with_REFERENCES_or_TRIGGER_granted_and_still_updates_other_columns()
    {
        await StartRestricted();
        await using var store = RuntimeStore();
        var user = (await RuntimeAuth(store).CreateUserAsync("flag-rt", "Flag User", Pw, false)).User!;
        var other = (await RuntimeAuth(store).CreateUserAsync("flag-rt3", "Flag User 3", Pw, false)).User!;
        async Task AssertRefused()
        {
            Assert.Contains("emergency_flag_owner_only", (await Assert.ThrowsAsync<PostgresException>(() => Attack($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", other.Id)))).MessageText);
            Assert.Contains("emergency_flag_owner_only", (await Assert.ThrowsAsync<PostgresException>(() => Attack($"UPDATE {U.Table} SET {EF.IsEmergency} = false WHERE {U.Id} = @i", ("i", user.Id)))).MessageText);   // clearing
            Assert.Contains("emergency_flag_owner_only", (await Assert.ThrowsAsync<PostgresException>(() => Attack(
                $"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc},{EF.IsEmergency}) VALUES (gen_random_uuid(),'flag-rt2','D',repeat('h',64),1,false,now(),now(),now(),true)"))).MessageText);
            Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {EF.IsEmergency}"));
        }
        await Exec($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", user.Id));   // the owner account (this suite's admin connection) sets the one flag
        await AssertRefused();
        // an over-grant of another privilege to the runtime role (drift) must not turn it into an "owner" for the guard
        foreach (var priv in new[] { "REFERENCES", "TRIGGER" })
        {
            await Exec($"GRANT {priv} ON {U.Table} TO {Q(runtimeRole)}");
            try { await AssertRefused(); }
            finally { await Exec($"REVOKE {priv} ON {U.Table} FROM {Q(runtimeRole)}"); }
        }
        // other columns stay updatable by the runtime role: the guard only judges the flag
        Assert.Equal(1, await Attack($"UPDATE {U.Table} SET {U.DisplayName} = 'Renamed' WHERE {U.Id} = @i", ("i", other.Id)));
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_can_only_read_notices_and_receipts()
    {
        await StartRestricted();
        await using var store = RuntimeStore();
        var user = (await RuntimeAuth(store).CreateUserAsync("notice-rt", "Notice User", Pw, false)).User!;
        var evt = await Scalar<Guid>($"SELECT {AE.EventId} FROM {AE.Table} LIMIT 1");
        var id = Guid.NewGuid();
        await Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceUserId},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (@i,now(),@u,false,7,@e)", ("i", id), ("u", user.Id), ("e", evt));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {SN.Table}"));
        foreach (var sql in new[]
        {
            $"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (gen_random_uuid(),now(),true,1,'{evt}')",
            $"UPDATE {SN.Table} SET {SN.ReadAtUtc} = now()", $"DELETE FROM {SN.Table}", $"TRUNCATE {SN.Table}",
            $"INSERT INTO {SR.Table} ({SR.NoticeId},{SR.UserId},{SR.ReadAtUtc}) VALUES ('{id}','{user.Id}',now())", $"UPDATE {SR.Table} SET {SR.ReadAtUtc} = now()", $"DELETE FROM {SR.Table}", $"TRUNCATE {SR.Table}",
        })
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Attack(sql))).SqlState);
    }
}
