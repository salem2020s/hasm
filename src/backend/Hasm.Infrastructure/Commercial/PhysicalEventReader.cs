using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// The READ-ONLY access of the link service to the physical event tables (3.13-S3d, review M1 of PR 271). This file is the ONLY exemption of the source-scan guard besides the effect and the schema dictionary, and that guard
/// asserts that this file contains no write statement of any kind. It runs inside the caller's transaction and takes no lock.
/// </summary>
internal static class PhysicalEventReader
{
    /// <summary>Whether the commercial document line has a line of an outbound (kind 1) physical event.</summary>
    internal static async Task<bool> HasOutboundEventAsync(CompanyAuditedWork work, Guid documentLineId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {PEL.Table} l JOIN {PE.Table} e ON e.{PE.Id} = l.{PEL.EventId} WHERE l.{PEL.DocumentLineId} = @a AND e.{PE.Kind} = 1)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("a", documentLineId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>The executed quantity of a document line: the sum of its outbound and inbound (kinds 1 and 2) physical event lines (the quantity of rule G4 and of the derived delivered quantity; zero when none).</summary>
    internal static async Task<decimal> ExecutedQuantityAsync(CompanyAuditedWork work, Guid documentLineId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT COALESCE(sum(l.{PEL.Quantity}), 0) FROM {PEL.Table} l JOIN {PE.Table} e ON e.{PE.Id} = l.{PEL.EventId} WHERE l.{PEL.DocumentLineId} = @a AND e.{PE.Kind} IN (1, 2)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("a", documentLineId);
        return (decimal)(await q.ExecuteScalarAsync(ct))!;
    }
}
