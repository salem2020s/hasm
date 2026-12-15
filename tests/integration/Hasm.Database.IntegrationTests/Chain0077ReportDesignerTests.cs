using Npgsql;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesignVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>Statement builders of the company migration 0077 tables; the version hash is computed by the statement, as an honest writer would.</summary>
public abstract class DesignerSqlBase : ChainPgTestBase
{
    protected static string InsDesign(Guid id, int visibility = 1, int currentVersion = 1, int revision = 1) =>
        $"INSERT INTO {D.Table} ({D.Id}, {D.OwnerUserId}, {D.NameAr}, {D.NameEn}, {D.BaseDefinitionId}, {D.Visibility}, {D.IsDisabled}, {D.CurrentVersion}, {D.Revision}, {D.CreatedAtUtc}, {D.UpdatedAtUtc}) " +
        $"VALUES ('{id}', '{Guid.NewGuid()}', 'تقرير', 'Report', 'trial-balance', {visibility}, false, {currentVersion}, {revision}, now(), now())";

    protected static string InsVersion(Guid design, int number, string body = "{\"columns\":[1]}", string? hash = null) =>
        $"INSERT INTO {V.Table} ({V.DesignId}, {V.Number}, {V.SchemaVersion}, {V.BodyJson}, {V.BodySha256}, {V.AuthorUserId}, {V.CreatedAtUtc}) " +
        $"VALUES ('{design}', {number}, 1, '{body}', {(hash is null ? $"encode(sha256(convert_to('{body}', 'UTF8')), 'hex')" : $"'{hash}'")}, '{Guid.NewGuid()}', now())";

    protected static string Bump(Guid design, long newRevision, int newVersion, string? names = null) =>
        $"UPDATE {D.Table} SET {D.CurrentVersion} = {newVersion}, {D.Revision} = {newRevision}, {D.UpdatedAtUtc} = now(){(names is null ? "" : $", {D.NameEn} = '{names}'")} WHERE {D.Id} = '{design}'";

    protected async Task<Guid> Design()
    {
        var id = Guid.NewGuid();
        await Committed(InsDesign(id), InsVersion(id, 1));
        return id;
    }
}

/// <summary>Company migration 0077 (report designer persistence) as the OWNER: header and highest version agree at commit, contiguous immutable versions with a database-checked hash, the frozen header columns, and one mutant per key guard.</summary>
public class Chain0077ReportDesignerTests : DesignerSqlBase
{
    [PostgresFact]
    public async Task D78_01_a_header_and_its_first_version_are_written_together_and_the_current_version_is_the_highest_at_commit()
    {
        await PrepareInventory();
        var id = await Design();
        Assert.Equal((1, 1L), (await Sql<int>($"SELECT {D.CurrentVersion} FROM {D.Table} WHERE {D.Id} = '{id}'"), await Sql<long>($"SELECT count(*) FROM {V.Table} WHERE {V.DesignId} = '{id}'")));
        await Refused(Guard, "highest version", InsDesign(Guid.NewGuid()));   // a header with no version fails at commit
        await Refused(Guard, "starts at revision 1", InsDesign(Guid.NewGuid(), currentVersion: 2), InsVersion(Guid.NewGuid(), 1));
        await Refused(Check, null, InsDesign(Guid.NewGuid(), visibility: 3));
        // a new version needs the header at the same number in the same transaction
        await Committed(InsVersion(id, 2), Bump(id, 2, 2, names: "Renamed"));
        await Refused(Guard, "highest version", InsVersion(id, 3));   // version without a header update
        await Refused(Guard, "highest version", Bump(id, 3, 3));   // header update without a version
        Assert.Equal(2, await Sql<int>($"SELECT {D.CurrentVersion} FROM {D.Table} WHERE {D.Id} = '{id}'"));
    }

    [PostgresFact]
    public async Task D78_02_a_version_is_contiguous_hash_checked_a_json_object_immutable_and_only_for_an_enabled_design()
    {
        await PrepareInventory();
        var id = await Design();
        await Refused(Guard, "contiguously", InsVersion(id, 3), Bump(id, 2, 3));
        await Refused(Guard, "does not match", InsVersion(id, 2, hash: new string('a', 64)), Bump(id, 2, 2));
        await Refused(Guard, "JSON object", InsVersion(id, 2, body: "[1]"), Bump(id, 2, 2));
        await Refused("22P02", null, InsVersion(id, 2, body: "not json"), Bump(id, 2, 2));
        await Refused(Guard, "does not match", InsVersion(id, 2, hash: "ABC"), Bump(id, 2, 2));   // the pattern CHECK is behind the hash guard
        await Refused(Guard, "immutable", $"UPDATE {V.Table} SET {V.BodyJson} = '{{}}' WHERE {V.DesignId} = '{id}'");
        await Refused(Guard, "immutable", $"DELETE FROM {V.Table} WHERE {V.DesignId} = '{id}'");
        await Refused(Guard, "versions are immutable", $"TRUNCATE {V.Table} CASCADE");
        await Committed($"UPDATE {D.Table} SET {D.IsDisabled} = true, {D.Revision} = 2, {D.UpdatedAtUtc} = now() WHERE {D.Id} = '{id}'");
        await Refused(Guard, "enabled", InsVersion(id, 2), Bump(id, 3, 2));
        // mutants: the hash check and the immutability trigger removed
        await Off(V.Table, V.TrRow);
        await Committed($"UPDATE {D.Table} SET {D.IsDisabled} = false, {D.Revision} = 3, {D.UpdatedAtUtc} = now() WHERE {D.Id} = '{id}'", InsVersion(id, 2, hash: new string('a', 64)), Bump(id, 4, 2));
        await Off(V.Table, V.TrUpdate);
        await Committed($"UPDATE {V.Table} SET {V.BodyJson} = '{{}}' WHERE {V.DesignId} = '{id}' AND {V.Number} = 1");
    }

    [PostgresFact]
    public async Task D78_03_the_header_freezes_owner_base_and_creation_changes_names_only_with_a_new_version_by_one_revision_and_is_never_deleted()
    {
        await PrepareInventory();
        var id = await Design();
        await Refused(Guard, "never change", $"UPDATE {D.Table} SET {D.OwnerUserId} = '{Guid.NewGuid()}', {D.Revision} = 2 WHERE {D.Id} = '{id}'");
        await Refused(Guard, "never change", $"UPDATE {D.Table} SET {D.BaseDefinitionId} = 'other', {D.Revision} = 2 WHERE {D.Id} = '{id}'");
        await Refused(Guard, "never change", $"UPDATE {D.Table} SET {D.CreatedAtUtc} = now() - interval '1 day', {D.Revision} = 2 WHERE {D.Id} = '{id}'");
        await Refused(Guard, "advances by one", $"UPDATE {D.Table} SET {D.IsDisabled} = true, {D.Revision} = 3 WHERE {D.Id} = '{id}'");
        await Refused(Guard, "only together with a new version", $"UPDATE {D.Table} SET {D.NameEn} = 'Renamed', {D.Revision} = 2 WHERE {D.Id} = '{id}'");
        await Refused(Guard, "at most one", Bump(id, 2, 3));
        await Committed($"UPDATE {D.Table} SET {D.Visibility} = 2, {D.IsDisabled} = true, {D.Revision} = 2, {D.UpdatedAtUtc} = now() WHERE {D.Id} = '{id}'");
        await Refused(Guard, "never deleted", $"DELETE FROM {D.Table} WHERE {D.Id} = '{id}'");
        await Refused(Guard, "report designs are never deleted", $"TRUNCATE {D.Table} CASCADE");
        await Off(D.Table, D.TrRow);   // mutant: the owner can then be reassigned
        await Committed($"UPDATE {D.Table} SET {D.OwnerUserId} = '{Guid.NewGuid()}', {D.Revision} = 3 WHERE {D.Id} = '{id}'");
    }
}

/// <summary>Company migration 0077 as the REAL runtime role: the seven-column header UPDATE, and the FOR NO KEY UPDATE lock of the version guard that needs it.</summary>
public class Chain0077ReportDesignerRuntimeRoleTests : DesignerSqlBase
{
    protected override bool RolesRequired => true;

    [PostgresRoleFact]
    public async Task D78_R1_the_runtime_role_saves_a_new_version_and_changes_only_the_mutable_header_columns_and_never_a_version()
    {
        await PrepareInventory();
        await using var rt = await AsRuntime();
        await AssertGrants(rt);
        var id = Guid.NewGuid();
        Assert.Equal((null, null), await RunOn(rt, InsDesign(id), InsVersion(id, 1)));
        Assert.Equal((null, null), await RunOn(rt, InsVersion(id, 2), Bump(id, 2, 2, names: "Renamed")));   // the version guard locks the header FOR NO KEY UPDATE
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {D.Table} SET {D.OwnerUserId} = '{Guid.NewGuid()}' WHERE {D.Id} = '{id}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {D.Table} SET {D.BaseDefinitionId} = 'x' WHERE {D.Id} = '{id}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {V.Table} SET {V.BodyJson} = '{{}}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {V.Table}")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {D.Table}")).State);
    }
}
