using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using AUE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AuditUploadEvidence;

namespace Hasm.Database.IntegrationTests;

/// <summary>Company migration 0082 (V-58 indexed audit evidence): the partial index exists on the audit table for the upload event type, serves the lookup by subject, and is not used for another event type.</summary>
public class Chain0082AuditEvidenceIndexTests : ChainPgTestBase
{
    [PostgresFact]
    public async Task A86_01_the_partial_index_covers_exactly_the_upload_events_and_serves_the_lookup_by_subject()
    {
        await PrepareInventory();
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_indexes WHERE tablename = '{Audit_.Table}' AND indexname = '{AUE.IxSubject}' AND indexdef LIKE '%1600%'"));
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using (var off = new NpgsqlCommand("SET enable_seqscan = off", conn)) await off.ExecuteNonQueryAsync();
        await using var cmd = new NpgsqlCommand($"EXPLAIN SELECT 1 FROM {Audit_.Table} WHERE {Audit_.SubjectId} = '{Guid.NewGuid()}' AND {Audit_.EventType} = 1600", conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var plan = new List<string>();
        while (await r.ReadAsync()) plan.Add(r.GetString(0));
        Assert.Contains(plan, line => line.Contains(AUE.IxSubject));
        await r.CloseAsync();
        // another event type is not served by the partial index (its predicate is the upload type only)
        await using var other = new NpgsqlCommand($"EXPLAIN SELECT 1 FROM {Audit_.Table} WHERE {Audit_.SubjectId} = '{Guid.NewGuid()}' AND {Audit_.EventType} = 1601", conn);
        await using var r2 = await other.ExecuteReaderAsync();
        var otherPlan = new List<string>();
        while (await r2.ReadAsync()) otherPlan.Add(r2.GetString(0));
        Assert.DoesNotContain(otherPlan, line => line.Contains(AUE.IxSubject));
    }
}
