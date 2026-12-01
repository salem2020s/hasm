using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Notes;
using Npgsql;
using N = Hasm.Infrastructure.SystemDatabase.SystemSchema.PersonalNote;

namespace Hasm.Database.IntegrationTests;

/// <summary>Personal notes (W2-S8, D-306) with the ACTUAL restricted system runtime role (a real LOGIN role granted by the real <c>grant-system-runtime</c>): the service works with exactly the catalog's privileges, and the role cannot change owner, company or creation time of a note, or truncate. Role-capable disposable cluster only.</summary>
public class PersonalNoteRuntimeRoleTests : RestrictedRuntimeIdentityTestBase
{
    [PostgresRoleFact]
    public async Task The_service_works_with_the_catalog_privileges_alone_and_survives_a_new_instance()
    {
        await StartRestricted();
        await using var store = RuntimeStore();
        var user = (await RuntimeAuth(store).CreateUserAsync("note-user", "Note User", Pw, false)).User!;
        Guid id;
        await using (var svc = new PersonalNoteService(RuntimeConnection, Clock))
        {
            var n = (await svc.CreateAsync(user.Id, null, "First", "text")).Value!;
            id = n.Id;
            Assert.True((await svc.UpdateAsync(user.Id, id, 1, "First!", "text 2")).IsOk);
            Assert.Single((await svc.ListAsync(user.Id, new PersonalNoteFilter(null, false))).Value!);
        }
        await using var again = new PersonalNoteService(RuntimeConnection, Clock);
        Assert.Equal("text 2", (await again.GetAsync(user.Id, id)).Value!.Body);
        Assert.True((await again.DeleteAsync(user.Id, id, 2)).IsOk);
        Assert.Empty((await again.ListAsync(user.Id, new PersonalNoteFilter(null, false))).Value!);
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_cannot_rewrite_the_identity_columns_or_truncate()
    {
        await StartRestricted();
        await using var store = RuntimeStore();
        var user = (await RuntimeAuth(store).CreateUserAsync("note-user2", "Note User", Pw, false)).User!;
        await using var svc = new PersonalNoteService(RuntimeConnection, Clock);
        Assert.True((await svc.CreateAsync(user.Id, null, "T", "B")).IsOk);
        foreach (var column in new[] { N.UserId, N.CompanyId, N.Id, N.CreatedAtUtc })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Attack($"UPDATE {N.Table} SET {column} = {column}"));
            Assert.Equal("42501", ex.SqlState);                                                                      // insufficient_privilege: the column is not in the UPDATE grant
        }
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Attack($"TRUNCATE {N.Table}"))).SqlState);
        var bad = await Assert.ThrowsAsync<PostgresException>(() => Attack(
            $"INSERT INTO {N.Table} ({N.Id},{N.UserId},{N.Title},{N.Body},{N.Revision},{N.CreatedAtUtc},{N.UpdatedAtUtc}) VALUES (gen_random_uuid(),@u,'','',1,now(),now())", ("u", user.Id)));
        Assert.Equal(N.CkTitle, bad.ConstraintName);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {N.Table}"));
    }
}
