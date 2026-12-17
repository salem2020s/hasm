using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// S-2: opens <see cref="SqlGrniReadSession"/>s over the company database of the resolver (the per-company runtime role). Each session is its own connection and transaction (REPEATABLE READ, READ ONLY). INERT: not registered
/// (registration is a Cloud wiring step, R-M2-02).
/// </summary>
public sealed class SqlGrniReadSessionFactory(CompanyDatabaseResolver resolver, LedgerReportService ledger) : IGrniReadSessionFactory
{
    public async Task<IGrniReadSession> BeginAsync(Guid companyId, CancellationToken ct)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("grni_read_request_invalid", nameof(companyId));
        var conn = await resolver.OpenAsync(companyId, ct);
        try
        {
            var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
            try
            {
                await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);
                return new SqlGrniReadSession(companyId, conn, tx, ledger);
            }
            catch { await tx.DisposeAsync(); throw; }
        }
        catch { await conn.DisposeAsync(); throw; }
    }
}
