using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using IV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>What the clearing decision needs from the commercial accounting mapping (supplied by the caller; S4d3-3 will provide the real source): the shape of the revenue event, the COGS account C of the mapping line of the type that CARRIES the issue (null = none) and the id of the mapping version it came from.</summary>
public sealed record IssueClearingFacts(ClearingShape Shape, Guid? CogsAccountId, Guid? MappingVersionId);

/// <summary>Source of <see cref="IssueClearingFacts"/> inside the approval transaction. Needed ONLY when the clearing flag is on (a test composition); production composition has the flag off and no provider.</summary>
public interface IIssueClearingFactsProvider
{
    Task<IssueClearingFacts> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default);
}

/// <summary>
/// The ALWAYS-ON writer of the per-issued-line record (S4d3-5e): called by the commercial outbound effect inside the approval transaction, AFTER the physical event and its lines were inserted in that same transaction (the structural guard of migration 0051 refuses
/// a row otherwise). One row per issued line; it posts nothing, moves nothing and changes no journal. A failure (including a database guard) propagates and aborts the whole approval (fail closed).
/// </summary>
internal static class IssueLineRecordWriter
{
    /// <summary>The company issue counter K of an accounting version (null when the version is unknown). Read only; versions are immutable.</summary>
    internal static async Task<Guid?> CompanyCounterOfVersionAsync(CompanyAuditedWork work, Guid versionId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {IV.IssueCounterAccountId} FROM {IV.Table} WHERE {IV.Id} = @v", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("v", versionId);
        var value = await q.ExecuteScalarAsync(ct);
        return value is Guid g ? g : null;
    }

    /// <summary>
    /// Writes the rows of one outbound event. <paramref name="quantities"/> are the executed quantities of the event lines in event-line order (1..n), which are the stock posting lines in line order. <paramref name="choice"/> is the selector's choice when the clearing
    /// decided before the posting (flag on); null means the always-on default: the holder is the company counter K of the accounting version the posting used and nothing is reclassified (the selector is still called, with the flag off).
    /// </summary>
    internal static async Task WriteAsync(CompanyAuditedWork work, Guid eventId, StockPostingView posted, IReadOnlyList<decimal> quantities, IssueClearingChoice? choice, Guid? mappingVersionId, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(posted);
        ArgumentNullException.ThrowIfNull(quantities);
        var lines = posted.Lines.OrderBy(l => l.LineNo).ToList();
        if (lines.Count != quantities.Count) throw new InvalidOperationException("The issue record lines are not the lines of the stock posting.");   // a programming error: the event lines are exactly the lines of the stock document
        Guid? holder = null;
        var reclass = false;
        Guid? mapping = null;
        if (posted.JournalEntryId is not null)
        {
            if (posted.AccountingVersionId is not { } version) throw new InvalidOperationException("A stock posting with a journal names its accounting version.");   // a journal always names its accounting version
            var k = await CompanyCounterOfVersionAsync(work, version, ct);
            var decided = choice ?? IssueCounterSelector.Select(new IssueSelectorInput(false, ClearingShape.Unresolved, null, k, null));   // flag off: the selector answers issue_on_company_k
            if (decided.IsRefused) throw new InvalidOperationException(decided.Refusal);
            holder = decided.HolderAccountId;
            reclass = decided.ReclassRequired;
            mapping = reclass ? mappingVersionId ?? throw new InvalidOperationException("A reclass-required issue record names its mapping version.") : null;
        }
        for (var i = 0; i < lines.Count; i++)
        {
            await using var ins = new NpgsqlCommand(
                $"INSERT INTO {IR.Table} ({IR.EventId}, {IR.EventLineNo}, {IR.StockDocumentId}, {IR.PostingLineNo}, {IR.JournalEntryId}, {IR.HolderAccountId}, {IR.ReclassRequired}, {IR.MappingVersionId}, {IR.IssuedCost}, {IR.ExecutedQuantity}, {IR.RecordedAtUtc}) " +
                "VALUES (@e, @n, @sd, @pl, @j, @h, @r, @m, @c, @q, @t)", work.Connection, work.Transaction);
            ins.Parameters.AddWithValue("e", eventId); ins.Parameters.AddWithValue("n", i + 1); ins.Parameters.AddWithValue("sd", posted.DocumentId); ins.Parameters.AddWithValue("pl", lines[i].LineNo);
            ins.Parameters.AddWithValue("j", (object?)posted.JournalEntryId ?? DBNull.Value); ins.Parameters.AddWithValue("h", (object?)holder ?? DBNull.Value);
            ins.Parameters.AddWithValue("r", reclass); ins.Parameters.AddWithValue("m", (object?)mapping ?? DBNull.Value);
            ins.Parameters.AddWithValue("c", lines[i].Amount); ins.Parameters.AddWithValue("q", quantities[i]); ins.Parameters.AddWithValue("t", now);
            await ins.ExecuteNonQueryAsync(ct);
        }
    }
}
