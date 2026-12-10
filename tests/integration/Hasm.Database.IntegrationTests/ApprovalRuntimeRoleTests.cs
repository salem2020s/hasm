using Npgsql;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval;
using E = Hasm.Infrastructure.SystemDatabase.SystemSchema.RestoreMarker;
using B = Hasm.Infrastructure.SystemDatabase.SystemSchema.CompanyBootstrap;
using AB = Hasm.Infrastructure.SystemDatabase.SystemSchema.AdminBootstrap;

namespace Hasm.Database.IntegrationTests;

/// <summary>The approval tables with the ACTUAL restricted system runtime role (a real LOGIN role granted by the real <c>grant-system-runtime</c>; review L-2): in S4a the runtime account may only READ them. Nothing it runs writes them yet.</summary>
public class ApprovalRuntimeRoleTests : RestrictedRuntimeIdentityTestBase
{
    [PostgresRoleFact]
    public async Task The_runtime_role_can_read_both_approval_tables()
    {
        await StartRestricted();
        Assert.Equal(0L, await RuntimeScalar($"SELECT count(*) FROM {A.Table}"));
        Assert.Equal(0L, await RuntimeScalar($"SELECT count(*) FROM {E.Table}"));
        Assert.Equal(0L, await RuntimeScalar($"SELECT count(*) FROM {B.Table}"));
        Assert.Equal(0L, await RuntimeScalar($"SELECT count(*) FROM {AB.Table}"));
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_cannot_insert_update_delete_or_truncate_either_table()
    {
        await StartRestricted();
        foreach (var sql in new[]
        {
            $"INSERT INTO {E.Table} ({E.Epoch}, {E.EpochId}, {E.RestoredAtUtc}, {E.RecordedBy}) VALUES (1, gen_random_uuid(), now(), 'attacker')",
            $"UPDATE {E.Table} SET {E.RecordedBy} = 'x'", $"DELETE FROM {E.Table}", $"TRUNCATE {E.Table}",
            $"INSERT INTO {A.Table} ({A.Id}) VALUES (gen_random_uuid())",
            $"INSERT INTO {B.Table} ({B.CompanyId}) VALUES (gen_random_uuid())", $"UPDATE {B.Table} SET {B.Mac} = {B.Mac}", $"DELETE FROM {B.Table}", $"TRUNCATE {B.Table}",
            $"INSERT INTO {AB.Table} ({AB.Slot}) VALUES (1)", $"UPDATE {AB.Table} SET {AB.Mac} = {AB.Mac}", $"DELETE FROM {AB.Table}", $"TRUNCATE {AB.Table}",
            $"UPDATE {A.Table} SET {A.Status} = 1", $"UPDATE {A.Table} SET {A.Mac} = {A.Mac}", $"UPDATE {A.Table} SET {A.Payload} = {A.Payload}",
            $"DELETE FROM {A.Table}", $"TRUNCATE {A.Table}",
        })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Attack(sql));
            Assert.Equal("42501", ex.SqlState);                                                                      // insufficient_privilege: nothing in the catalog allows it
        }
    }

    private async Task<long> RuntimeScalar(string sql)
    {
        await using var conn = new NpgsqlConnection(RuntimeConnection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
