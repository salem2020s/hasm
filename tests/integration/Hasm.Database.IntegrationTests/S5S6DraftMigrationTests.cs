using Npgsql;
using Hasm.Infrastructure.SystemDatabase;
using SN = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>DRAFT system migrations 0047 (security notice) and 0048 (emergency flag), Phase 4.1 S5/S6, owner-account level facts on the isolated cluster. Branch-only, not authorized.</summary>
public class S5S6DraftMigrationTests : PostgresTestBase
{
    private async Task<Guid> NewUser(string login)
    {
        var id = Guid.NewGuid();
        await Exec($"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc}) VALUES (@i,@l,'D','h',1,false,now(),now(),now())", ("i", id), ("l", login));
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
    public async Task A_role_without_references_on_the_user_table_cannot_change_the_flag()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var a = await NewUser("flag-c");
        var role = "hasm_s56_" + Guid.NewGuid().ToString("N")[..8];
        await Exec($"CREATE ROLE {role} NOLOGIN");
        try
        {
            await Exec($"GRANT SELECT, INSERT, UPDATE ON {U.Table} TO {role}");   // the runtime catalog grant of the user table
            await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
            await conn.OpenAsync();
            await using (var set = new NpgsqlCommand($"SET ROLE {role}", conn)) await set.ExecuteNonQueryAsync();
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", conn);
            up.Parameters.AddWithValue("i", a);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => up.ExecuteNonQueryAsync());
            Assert.Contains("emergency_flag_owner_only", ex.MessageText);
            await using var ins = new NpgsqlCommand($"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc},{EF.IsEmergency}) VALUES (gen_random_uuid(),'flag-d','D','h',1,false,now(),now(),now(),true)", conn);
            Assert.Contains("emergency_flag_owner_only", (await Assert.ThrowsAsync<PostgresException>(() => ins.ExecuteNonQueryAsync())).MessageText);
            await using var plain = new NpgsqlCommand($"UPDATE {U.Table} SET {U.DisplayName} = 'E' WHERE {U.Id} = @i", conn);   // other columns stay updatable
            plain.Parameters.AddWithValue("i", a);
            Assert.Equal(1, await plain.ExecuteNonQueryAsync());
        }
        finally { await Exec($"REVOKE ALL ON {U.Table} FROM {role}"); await Exec($"DROP ROLE {role}"); }
    }

    [PostgresFact]
    public async Task A_security_notice_is_append_only_except_one_read_mark_and_needs_an_audience()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var u = await NewUser("notice-u");
        var evt = Guid.NewGuid();
        await Exec($"INSERT INTO {AE.Table} ({AE.StreamKey},{AE.Seq},{AE.EventId},{AE.OccurredAtUtc},{AE.EventType},{AE.FormatVersion},{AE.KeyId},{AE.PrevHash},{AE.Hash},{AE.Mac}) VALUES ('system',1,@e,now(),1,1,'k1',@h,@h,@h)", ("e", evt), ("h", new byte[32]));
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
