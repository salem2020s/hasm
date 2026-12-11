using Npgsql;
using Hasm.Infrastructure.SystemDatabase;
using SN = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>DRAFT system migrations 0047 (security notice) and 0048 (emergency flag), Phase 4.1 S5/S6, owner-account level facts on the isolated cluster. Branch-only, not authorized.</summary>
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
    public async Task A_security_notice_is_append_only_except_one_read_mark_and_needs_an_audience()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var u = await NewUser("notice-u");
        await StartAccess();
        await NewAdmin(await NewCompany());   // writes real chained audit events
        var evt = await Scalar<Guid>($"SELECT {AE.EventId} FROM {AE.Table} ORDER BY {AE.OccurredAtUtc} LIMIT 1");
        var id = Guid.NewGuid();
        await Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceUserId},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (@i,now(),@u,true,7,@e)", ("i", id), ("u", u), ("e", evt));
        var noAudience = await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (gen_random_uuid(),now(),false,7,@e)", ("e", evt)));
        Assert.Equal(SN.CkAudience, noAudience.ConstraintName);
        Assert.Contains("security_notice_identity_immutable", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SN.Table} SET {SN.Code} = 8 WHERE {SN.Id} = @i", ("i", id)))).MessageText);
        Assert.Contains("security_notice_read_once", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = NULL WHERE {SN.Id} = @i", ("i", id)))).MessageText);
        await Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = now() WHERE {SN.Id} = @i", ("i", id));
        Assert.Contains("security_notice_read_once", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = now() WHERE {SN.Id} = @i", ("i", id)))).MessageText);
        Assert.Contains("security_notice_never_deleted", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"DELETE FROM {SN.Table}"))).MessageText);
        Assert.Contains("security_notice_never_deleted", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"TRUNCATE {SN.Table}"))).MessageText);
    }
}

/// <summary>The emergency flag guard against the ACTUAL restricted runtime role (draft 0048).</summary>
public class S5S6RuntimeRoleTests : RestrictedRuntimeIdentityTestBase
{
    [PostgresRoleFact]
    public async Task The_runtime_role_cannot_set_or_clear_the_emergency_flag_but_still_updates_other_columns()
    {
        await StartRestricted();
        await using var store = RuntimeStore();
        var user = (await RuntimeAuth(store).CreateUserAsync("flag-rt", "Flag User", Pw, false)).User!;
        var up = await Assert.ThrowsAsync<PostgresException>(() => Attack($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", user.Id)));
        Assert.Contains("emergency_flag_owner_only", up.MessageText);
        var ins = await Assert.ThrowsAsync<PostgresException>(() => Attack(
            $"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc},{EF.IsEmergency}) VALUES (gen_random_uuid(),'flag-rt2','D',repeat('h',64),1,false,now(),now(),now(),true)"));
        Assert.Contains("emergency_flag_owner_only", ins.MessageText);
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {EF.IsEmergency}"));
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Attack($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceAdmins},{SN.Code},{SN.AuditEventId}) VALUES (gen_random_uuid(),now(),true,1,gen_random_uuid())"))).SqlState);   // read-only for the runtime account
    }
}
