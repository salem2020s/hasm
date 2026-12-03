using Npgsql;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// One row of the per-issued-line record (Phase 3.13 S4d3-5e, company migration 0051; plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md): WHERE the cost of ONE issued commercial line (an outbound physical event line) went. <paramref name="HolderAccountId"/> and
/// <paramref name="JournalEntryId"/> are null together for a zero-cost issue (it books nothing); <paramref name="MappingVersionId"/> is set exactly when <paramref name="ReclassRequired"/> is true. A FACT: it posts nothing and changes no journal.
/// </summary>
public sealed record IssueLineRecordRow(Guid EventId, int EventLineNo, Guid StockDocumentId, int PostingLineNo, Guid? JournalEntryId, Guid? HolderAccountId, bool ReclassRequired, Guid? MappingVersionId, decimal IssuedCost, decimal ExecutedQuantity);

/// <summary>Where a reading came from: a recorded row, or the absence of a row, which means exactly "issued before migration 0051" (the commit-time completeness constraint guarantees no later line lacks a row).</summary>
public enum IssueLineSource { Recorded = 1, IssuedBeforeRecord = 2 }

/// <summary>
/// The reading of one issued line (the ONE reader rule, plan S4d3-5e H-3 / M-1, conforming to D-336 OQ-2): a line WITH a row reads H and <c>reclass_required</c> from the row; a line WITHOUT a row is a line issued before the record existed and is read as
/// <c>issue_on_company_k</c> (<see cref="ReclassRequired"/> false, <see cref="HolderAccountId"/> null: its holder is read from its issue journal only where a return needs it, slice S4d3-6, never here). So the reclass and invoicing paths never read such a line's journal and never refuse because of it.
/// </summary>
public sealed record IssueLineReading(IssueLineSource Source, bool ReclassRequired, Guid? HolderAccountId, Guid? MappingVersionId)
{
    /// <summary><c>issue_on_company_k</c> (design OQ-2): the cost sits on the company counter K and nothing has to be reclassified. True for every pre-record line and for every row written with the clearing off.</summary>
    public bool IssueOnCompanyK => !ReclassRequired;
}

/// <summary>The legacy-aware reader rule as a PURE function (no I/O) plus the database reader of the lines of one commercial document.</summary>
public static class IssueLineRecordReader
{
    /// <summary>A row: its own facts. No row: the pre-record reading (company counter K, no reclassification, nothing refused).</summary>
    public static IssueLineReading Resolve(IssueLineRecordRow? row) => row is null
        ? new IssueLineReading(IssueLineSource.IssuedBeforeRecord, false, null, null)
        : new IssueLineReading(IssueLineSource.Recorded, row.ReclassRequired, row.HolderAccountId, row.MappingVersionId);

    /// <summary>One outbound event line of a commercial document with its reading (the row when it exists).</summary>
    public sealed record Line(Guid EventId, int EventLineNo, Guid DocumentLineId, IssueLineRecordRow? Row, IssueLineReading Reading);

    /// <summary>The outbound (kind 1) event lines of a commercial document, each with its row or its pre-record reading, ordered by event ordinal and line number. Read only.</summary>
    public static async Task<IReadOnlyList<Line>> ReadDocumentAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid commercialDocumentId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var result = new List<Line>();
        await using var q = new NpgsqlCommand(
            $"SELECT l.{PEL.EventId}, l.{PEL.LineNo}, l.{PEL.DocumentLineId}, r.{IR.StockDocumentId}, r.{IR.PostingLineNo}, r.{IR.JournalEntryId}, r.{IR.HolderAccountId}, r.{IR.ReclassRequired}, r.{IR.MappingVersionId}, r.{IR.IssuedCost}, r.{IR.ExecutedQuantity}, r.{IR.EventId} " +
            $"FROM {PE.Table} e JOIN {PEL.Table} l ON l.{PEL.EventId} = e.{PE.Id} LEFT JOIN {IR.Table} r ON r.{IR.EventId} = l.{PEL.EventId} AND r.{IR.EventLineNo} = l.{PEL.LineNo} " +
            $"WHERE e.{PE.DocumentId} = @d AND e.{PE.Kind} = 1 ORDER BY e.{PE.Ordinal}, l.{PEL.LineNo}", connection, transaction);
        q.Parameters.AddWithValue("d", commercialDocumentId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var eventId = r.GetGuid(0);
            var lineNo = r.GetInt32(1);
            IssueLineRecordRow? row = r.IsDBNull(11) ? null
                : new IssueLineRecordRow(eventId, lineNo, r.GetGuid(3), r.GetInt32(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetGuid(6), r.GetBoolean(7), r.IsDBNull(8) ? null : r.GetGuid(8), r.GetDecimal(9), r.GetDecimal(10));
            result.Add(new Line(eventId, lineNo, r.GetGuid(2), row, Resolve(row)));
        }
        return result;
    }
}
