using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using LL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LateLinkGuard;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The two tables and the late-link trigger as the REAL per-company runtime role (role-capable disposable cluster only): the role holds exactly SELECT and INSERT on the new tables (SELECT is also what the late-link guard on the document link table needs, as the invoker),
/// nothing for PUBLIC, no violation and no missing access; the locks the guards take (documents FOR UPDATE and FOR SHARE, lines FOR NO KEY UPDATE) are within its privileges; UPDATE, DELETE, TRUNCATE, switching a trigger off, dropping one and changing
/// session_replication_role are all refused; an INSERT reaches the structural guards (refused by the guard, not by a missing privilege) and so does a COPY.
/// </summary>
public class AccountingEventRecordRuntimeRoleTests : IssueCounterTestBase
{
    protected override bool RolesRequired => true;

    private CompanyRuntimeProvisioner Provisioner() => new(Configured(useRoleAdmin: true), Registry);

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_tables_are_insert_only_every_bypass_is_refused_the_guards_answer_inserts_and_copies_and_the_locks_are_allowed()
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
        foreach (var table in new[] { AER.Table, AERL.Table })
        {
            Assert.Equal("INSERT,SELECT", await InCompany<string>(Db, $"SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}')"));
            Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{table}'::regclass)) WHERE grantee = 0"));   // nothing for PUBLIC
            Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {table}"));
        }

        // INSERTs as the role reach the structural guards (P0001): an unknown document for a header, a header that was not written in this transaction for a line
        var header = $"INSERT INTO {AER.Table} ({AER.DocumentId}, {AER.EventKind}, {AER.Attempt}, {AER.EventKey}, {AER.MappingVersionId}, {AER.HolderAccountId}, {AER.ClearingAccountId}, {AER.JournalEntryId}, {AER.RecordedAtUtc}) " +
                     "VALUES (gen_random_uuid(), 1, 1, 'k', gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), now())";
        var line = $"INSERT INTO {AERL.Table} ({AERL.DocumentId}, {AERL.EventKind}, {AERL.Attempt}, {AERL.LineNo}, {AERL.EventId}, {AERL.EventLineNo}, {AERL.Quantity}, {AERL.KAmount}, {AERL.OtherAmount}, {AERL.IsFinal}) " +
                   "VALUES (gen_random_uuid(), 1, 1, 1, gen_random_uuid(), 1, 1, 0, 0, false)";
        Assert.Equal(Guard, (await Commit(rt, header)).State);
        Assert.Equal(Guard, (await Commit(rt, line)).State);
        // the reads and locks the guards take as the invoker: tables read by the guards and the checks, and the three lock modes of the attempt guard and the late-link guard
        Assert.Equal((null, ""), await Commit(rt, $"SELECT count(*) FROM {AER.Table}", $"SELECT count(*) FROM {AERL.Table}", $"SELECT count(*) FROM {CompanySchema.JournalEntry.Table}", $"SELECT count(*) FROM {CompanySchema.JournalLine.Table}",
            $"SELECT count(*) FROM {CompanySchema.IssueLineRecord.Table}", $"SELECT count(*) FROM {CompanySchema.DocumentPhysicalEvent.Table}", $"SELECT count(*) FROM {CompanySchema.DocumentPhysicalEventLine.Table}",
            $"SELECT count(*) FROM {CompanySchema.StockPosting.Table}", $"SELECT count(*) FROM {DL.Table}",
            $"SELECT 1 FROM {CD.Table} WHERE false FOR UPDATE", $"SELECT 1 FROM {CD.Table} WHERE false FOR SHARE", $"SELECT 1 FROM {CL.Table} WHERE false FOR NO KEY UPDATE"));
        // COPY as the role: refused by the same guards
        var copyHeader = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var importer = await rt.BeginBinaryImportAsync($"COPY {AER.Table} ({AER.DocumentId}, {AER.EventKind}, {AER.Attempt}, {AER.EventKey}, {AER.MappingVersionId}, {AER.HolderAccountId}, {AER.ClearingAccountId}, {AER.JournalEntryId}, {AER.RecordedAtUtc}) FROM STDIN (FORMAT BINARY)");
            await importer.StartRowAsync();
            await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync((short)1, NpgsqlDbType.Smallint); await importer.WriteAsync(1, NpgsqlDbType.Integer); await importer.WriteAsync("k", NpgsqlDbType.Varchar);
            await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
            await importer.CompleteAsync();
        });
        Assert.Equal(Guard, copyHeader.SqlState);
        var copyLine = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var importer = await rt.BeginBinaryImportAsync($"COPY {AERL.Table} ({AERL.DocumentId}, {AERL.EventKind}, {AERL.Attempt}, {AERL.LineNo}, {AERL.EventId}, {AERL.EventLineNo}, {AERL.Quantity}, {AERL.KAmount}, {AERL.OtherAmount}, {AERL.IsFinal}) FROM STDIN (FORMAT BINARY)");
            await importer.StartRowAsync();
            await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync((short)1, NpgsqlDbType.Smallint); await importer.WriteAsync(1, NpgsqlDbType.Integer); await importer.WriteAsync(1, NpgsqlDbType.Integer);
            await importer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid); await importer.WriteAsync(1, NpgsqlDbType.Integer); await importer.WriteAsync(1m, NpgsqlDbType.Numeric); await importer.WriteAsync(0m, NpgsqlDbType.Numeric); await importer.WriteAsync(0m, NpgsqlDbType.Numeric); await importer.WriteAsync(false, NpgsqlDbType.Boolean);
            await importer.CompleteAsync();
        });
        Assert.Equal(Guard, copyLine.SqlState);
        // the role cannot update, delete or truncate, switch a trigger off or drop it (including the late-link trigger on the legacy link table), drop a table, or change how triggers fire
        foreach (var sql in new[] { $"UPDATE {AER.Table} SET {AER.Attempt} = 2", $"UPDATE {AERL.Table} SET {AERL.KAmount} = 0", $"DELETE FROM {AER.Table}", $"DELETE FROM {AERL.Table}", $"TRUNCATE {AER.Table}", $"TRUNCATE {AERL.Table}",
                     $"ALTER TABLE {AER.Table} DISABLE TRIGGER {AER.TrRow}", $"ALTER TABLE {AER.Table} DISABLE TRIGGER {AER.TrCheck}", $"ALTER TABLE {AERL.Table} DISABLE TRIGGER {AERL.TrRow}", $"ALTER TABLE {AERL.Table} DISABLE TRIGGER {AERL.TrCheck}",
                     $"ALTER TABLE {DL.Table} DISABLE TRIGGER {LL.TrGuard}", $"DROP TRIGGER {LL.TrGuard} ON {DL.Table}", $"DROP TRIGGER {AER.TrRow} ON {AER.Table}", $"DROP TABLE {AER.Table}", $"DROP TABLE {AERL.Table}", "SET session_replication_role = replica" })
            Assert.Equal("42501", (await Commit(rt, sql)).State);
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgenabled <> 'O' AND tgname IN ('{AER.TrRow}', '{AER.TrTruncate}', '{AER.TrCheck}', '{AERL.TrRow}', '{AERL.TrTruncate}', '{AERL.TrCheck}', '{LL.TrGuard}')"));
    }
}
