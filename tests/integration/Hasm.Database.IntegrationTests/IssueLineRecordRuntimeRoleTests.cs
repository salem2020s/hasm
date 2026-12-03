using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The record table and its guards as the REAL per-company runtime role (role-capable disposable cluster only): the role holds exactly SELECT and INSERT on the new table (SELECT is also what the commit-time completeness check on the physical event line table
/// needs, as the invoker), nothing for PUBLIC, no violation and no missing access; UPDATE, DELETE, TRUNCATE, switching a trigger off, dropping one and changing session_replication_role are all refused; an INSERT reaches the structural guard (it is refused
/// by the guard, not by a missing privilege) and so does a COPY.
/// </summary>
public class IssueLineRecordRuntimeRoleTests : IssueCounterTestBase
{
    protected override bool RolesRequired => true;

    private CompanyRuntimeProvisioner Provisioner() => new(Configured(useRoleAdmin: true), Registry);

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_table_is_insert_only_every_bypass_is_refused_and_the_guard_answers_an_insert_and_a_copy()
    {
        await PrepareIc();
        await Provisioner().GrantAsync(Co.Id);
        var role = CompanyRuntimeRole.NameFor(Db);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Co.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Db, credential.Username, credential.Password)) { Pooling = false };
        await using var rt = new NpgsqlConnection(cs.ConnectionString);
        await rt.OpenAsync();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal("INSERT,SELECT", await InCompany<string>(Db, $"SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{IR.Table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}')"));
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{IR.Table}'::regclass)) WHERE grantee = 0"));   // nothing for PUBLIC
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {IR.Table}"));

        // an INSERT as the role reaches the structural guard (P0001: the event was not written in this transaction), it is not stopped by a missing privilege
        var insert = $"INSERT INTO {IR.Table} ({IR.EventId}, {IR.EventLineNo}, {IR.StockDocumentId}, {IR.PostingLineNo}, {IR.JournalEntryId}, {IR.HolderAccountId}, {IR.ReclassRequired}, {IR.MappingVersionId}, {IR.IssuedCost}, {IR.ExecutedQuantity}, {IR.RecordedAtUtc}) " +
                     "VALUES (gen_random_uuid(), 1, gen_random_uuid(), 1, NULL, NULL, false, NULL, 0, 1, now())";
        Assert.Equal(Guard, (await Commit(rt, insert)).State);
        // the guard's own reads as the invoker: the role can read what the guard and the completeness check read
        Assert.Equal((null, ""), await Commit(rt, $"SELECT count(*) FROM {IR.Table}", $"SELECT count(*) FROM {PEL.Table}", $"SELECT count(*) FROM {CompanySchema.DocumentPhysicalEvent.Table}", $"SELECT count(*) FROM {CompanySchema.StockPosting.Table}",
            $"SELECT count(*) FROM {CompanySchema.StockPostingLine.Table}", $"SELECT count(*) FROM {CompanySchema.InventoryAccountingVersion.Table}", $"SELECT count(*) FROM {CompanySchema.JournalLine.Table}"));
        // COPY as the role: refused by the same guard
        var copy = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var importer = await rt.BeginBinaryImportAsync($"COPY {IR.Table} ({IR.EventId}, {IR.EventLineNo}, {IR.StockDocumentId}, {IR.PostingLineNo}, {IR.ReclassRequired}, {IR.IssuedCost}, {IR.ExecutedQuantity}, {IR.RecordedAtUtc}) FROM STDIN (FORMAT BINARY)");
            await importer.StartRowAsync();
            await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync(1, NpgsqlDbType.Integer); await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync(1, NpgsqlDbType.Integer);
            await importer.WriteAsync(false, NpgsqlDbType.Boolean); await importer.WriteAsync(0m, NpgsqlDbType.Numeric); await importer.WriteAsync(1m, NpgsqlDbType.Numeric); await importer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
            await importer.CompleteAsync();
        });
        Assert.Equal(Guard, copy.SqlState);
        // the role cannot update, delete or truncate, switch a trigger off or drop it, drop the table, or change how triggers fire
        foreach (var sql in new[] { $"UPDATE {IR.Table} SET {IR.IssuedCost} = 0", $"DELETE FROM {IR.Table}", $"TRUNCATE {IR.Table}", $"ALTER TABLE {IR.Table} DISABLE TRIGGER {IR.TrRow}", $"ALTER TABLE {IR.Table} DISABLE TRIGGER {IR.TrConsistency}",
                     $"ALTER TABLE {PEL.Table} DISABLE TRIGGER {IR.TrComplete}", $"DROP TRIGGER {IR.TrRow} ON {IR.Table}", $"DROP TRIGGER {IR.TrComplete} ON {PEL.Table}", $"DROP TABLE {IR.Table}", "SET session_replication_role = replica" })
            Assert.Equal("42501", (await Commit(rt, sql)).State);
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgenabled <> 'O' AND tgname IN ('{IR.TrRow}', '{IR.TrTruncate}', '{IR.TrConsistency}', '{IR.TrComplete}')"));
    }
}
