using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Preferences;
using Npgsql;
using P = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserPreference;

namespace Hasm.Database.IntegrationTests;

/// <summary>Per-user preferences (P1 backend, D-297) with the ACTUAL restricted system runtime role (a real LOGIN role granted by the real <c>grant-system-runtime</c>): the service works with exactly the catalog's privileges, and the role cannot change the identity columns of a row, add rows that break the shape, or truncate. Role-capable disposable cluster only.</summary>
public class UserPreferenceRuntimeRoleTests : RestrictedRuntimeIdentityTestBase
{
    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [PostgresRoleFact]
    public async Task The_service_works_with_the_catalog_privileges_alone_and_survives_a_new_instance()
    {
        await StartRestricted();
        await using var store = RuntimeStore();
        var auth = RuntimeAuth(store);
        var user = (await auth.CreateUserAsync("pref-user", "Pref User", Pw, false)).User!;
        await using (var svc = new UserPreferenceService(RuntimeConnection, Clock))
        {
            Assert.True((await svc.PutAsync(user.Id, "language", null, null, 0, J("\"ar\""))).IsOk);
            Assert.True((await svc.PutAsync(user.Id, "language", null, null, 1, J("\"en\""))).IsOk);
            Assert.True((await svc.PutAsync(user.Id, "columns", null, "items.list", 0, J("""{"visible":["a"]}"""))).IsOk);
            Assert.Equal(2, (await svc.ListAsync(user.Id, new PreferenceFilter(null, null, false))).Value!.Count);
            Assert.Equal(1, (await svc.ResetAsync(user.Id, new PreferenceFilter(null, "items.list", false))).Value);
            Assert.True((await svc.DeleteAsync(user.Id, "language", null, null, 2)).IsOk);
        }
        await using var again = new UserPreferenceService(RuntimeConnection, Clock);
        Assert.Empty((await again.ListAsync(user.Id, new PreferenceFilter(null, null, false))).Value!);
        Assert.True((await again.PutAsync(user.Id, "focusMode", null, null, 0, J("true"))).IsOk);
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_cannot_rewrite_the_identity_columns_or_truncate()
    {
        await StartRestricted();
        await using var store = RuntimeStore();
        var user = (await RuntimeAuth(store).CreateUserAsync("pref-user2", "Pref User", Pw, false)).User!;
        var other = (await RuntimeAuth(store).CreateUserAsync("pref-user3", "Pref Other", Pw, false)).User!;
        await using var svc = new UserPreferenceService(RuntimeConnection, Clock);
        Assert.True((await svc.PutAsync(user.Id, "language", null, null, 0, J("\"ar\""))).IsOk);
        foreach (var column in new[] { P.UserId, P.PrefKey, P.CompanyId, P.Screen, P.Id, P.CreatedAtUtc })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Attack($"UPDATE {P.Table} SET {column} = {column}"));
            Assert.Equal("42501", ex.SqlState);                                                                      // insufficient_privilege: the column is not in the UPDATE grant
        }
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Attack($"TRUNCATE {P.Table}"))).SqlState);
        // a row that breaks the shape is refused by the table even when written by the runtime role
        var bad = await Assert.ThrowsAsync<PostgresException>(() => Attack(
            $"INSERT INTO {P.Table} ({P.Id},{P.UserId},{P.PrefKey},{P.Screen},{P.Value},{P.Revision},{P.CreatedAtUtc},{P.UpdatedAtUtc}) VALUES (gen_random_uuid(),@u,'Bad Key','','1'::jsonb,1,now(),now())", ("u", other.Id)));
        Assert.Equal(P.CkKey, bad.ConstraintName);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {P.Table}"));
    }
}
