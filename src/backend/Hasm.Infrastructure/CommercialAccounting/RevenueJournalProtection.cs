using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Stable codes of the journal-path protection of the unbilled reconciliation (Phase 3.13 S4d-6d; texts AR/EN under <c>jrn.error.*</c>, the codes the journal paths raise).</summary>
public static class RevenueJournalProtectionCodes
{
    /// <summary>REFUSED on a journal path: the recognition journal of a delivery line is referenced by a LIVE reconciliation line; it can neither be cancelled, withdrawn, edited, rejected nor reversed (design 3.5a).</summary>
    public const string JournalHasDependents = "accounting_journal_has_dependents";
    /// <summary>REFUSED on a journal path: a journal under the key of an event that already has a LIVE zero-value (outcome 2) record: a zero event cannot have a journal (addendum 6, OQ-6).</summary>
    public const string RecordJournalConflict = "accounting_record_journal_conflict";
}

/// <summary>
/// The CODE RULE of design 3.5a (option (a), chosen) and addendum 6: the journal paths that could take away the recognition a reconciliation depends on, or put a journal beside a zero-value record, refuse. A ledger trigger is NOT used (S4d3-5 OQ-C precedent); direct SQL is DETECTED by the derived S4b findings, not prevented.
/// <para>SCOPE (review 3 L3-2): every check runs ONLY when the journal concerned (for a reversal ENTRY: the journal it reverses) carries a <c>commdoc:&lt;id&gt;:accounting:revenue</c> key (or, for creation, a revenue or reconciliation key); for every other key, including the <c>stock_document:&lt;id&gt;</c> journals that the stock code cancels and reverses, it is a no-op with no query and no lock.</para>
/// <para>LOCK and PLACEMENT (reviews 2 H2-1, 3 M3-1): each named path calls <see cref="GuardMutationAsync"/> IMMEDIATELY after <c>RequireAsync</c> (the journal row is FOR UPDATE), before the fiscal period gate, numbering, approval records and any audit append: the delivery document row FOR SHARE and then its lines FOR NO KEY UPDATE in id order (the 0030/0045 order), the locks the invoice approval holds on the same lines from its step 4 before it reads any journal status, so
/// the two serialise (FOR SHARE alone would not conflict with the approval's share lock) and no path holds the audit stream lock while waiting for a line. Only AFTER the locks are the dependents read (READ COMMITTED: a writer that committed first is seen).</para>
/// </summary>
internal static class RevenueJournalProtection
{
    private static readonly Regex RevenueKey = new(@"^commdoc:(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}):accounting:revenue$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex EventKey = new(@"^commdoc:(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}):accounting:(?<ev>revenue|reconciliation)$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static bool TryDocument(string? key, out Guid document)
    {
        document = Guid.Empty;
        return key is not null && RevenueKey.Match(key) is { Success: true } m && Guid.TryParseExact(m.Groups["id"].Value, "D", out document);
    }

    /// <summary>The recognition journal of the delivery that <paramref name="journal"/> is, or reverses, when that journal carries a delivery revenue key; null for every other journal (no-op).</summary>
    private static async Task<Guid?> RecognitionDocumentAsync(CompanyAuditedWork work, JournalEntrySummary journal, CancellationToken ct)
    {
        var key = journal.SourceKey;
        if (journal.Type == JournalType.Reversal && journal.ReversesId is { } original)
        {
            // a reversal ENTRY is protected on behalf of the journal it reverses (it is what turns the original into Reversed when posted)
            await using var q = new NpgsqlCommand($"SELECT {JE.SourceKey} FROM {JE.Table} WHERE {JE.Id} = @id", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("id", original);
            key = await q.ExecuteScalarAsync(ct) as string;
        }
        return TryDocument(key, out var document) ? document : null;
    }

    /// <summary>
    /// The protected-path check of a journal MUTATION (cancel, withdraw, edit, reject, draft a reversal, post a reversal entry). Throws <see cref="JournalService.Abort"/> with <see cref="RevenueJournalProtectionCodes.JournalHasDependents"/> when a LIVE kind 2 line references the delivery's recognition. A no-op for any other journal.
    /// </summary>
    public static async Task GuardMutationAsync(CompanyAuditedWork work, JournalEntrySummary journal, CancellationToken ct)
    {
        if (journal.SourceKey is null && journal.Type != JournalType.Reversal) return;   // cheap exit: no key, not a reversal entry
        if (await RecognitionDocumentAsync(work, journal, ct) is not { } delivery) return;
        // the locks that CONFLICT with the invoice approval: the delivery row FOR SHARE, then ALL its lines FOR NO KEY UPDATE in id order
        await using (var d = new NpgsqlCommand($"SELECT {CD.Id} FROM {CD.Table} WHERE {CD.Id} = @d FOR SHARE", work.Connection, work.Transaction)) { d.Parameters.AddWithValue("d", delivery); await d.ExecuteScalarAsync(ct); }
        await using (var l = new NpgsqlCommand($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = @d ORDER BY {CL.Id} FOR NO KEY UPDATE", work.Connection, work.Transaction))
        {
            l.Parameters.AddWithValue("d", delivery);
            await using var rd = await l.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) { }
        }
        // only now are the dependents read: a LIVE (outcome 2, or journal not Cancelled) kind 2 line whose reconciled kind 1 line belongs to this delivery
        await using var q = new NpgsqlCommand(
            $"SELECT EXISTS (SELECT 1 FROM {RRL.Table} l2 JOIN {RR.Table} h2 ON h2.{RR.DocumentId} = l2.{RRL.DocumentId} AND h2.{RR.EventKind} = l2.{RRL.EventKind} AND h2.{RR.Attempt} = l2.{RRL.Attempt} LEFT JOIN {JE.Table} j2 ON j2.{JE.Id} = h2.{RR.JournalEntryId} " +
            $"WHERE l2.{RRL.EventKind} = 2 AND l2.{RRL.RecDocumentId} = @d AND (h2.{RR.Outcome} = 2 OR j2.{JE.Status} <> 6))", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", delivery);
        if ((bool)(await q.ExecuteScalarAsync(ct))!) throw new JournalService.Abort(ConfigStatus.Conflict, RevenueJournalProtectionCodes.JournalHasDependents);
    }

    /// <summary>
    /// The check of a journal CREATION under a revenue or reconciliation key (addendum 6, OQ-6): refuses when the event already has a LIVE outcome 2 record (a zero-value event has no journal). The document row is locked FOR UPDATE first (the header guard of 0053 takes the same lock before it looks for a journal under the key, so the two serialise); the approval holds it already. A no-op for every other key.
    /// </summary>
    public static async Task GuardCreateAsync(CompanyAuditedWork work, string? sourceKey, CancellationToken ct)
    {
        if (sourceKey is null || EventKey.Match(sourceKey) is not { Success: true } m || !Guid.TryParseExact(m.Groups["id"].Value, "D", out var document)) return;
        var kind = m.Groups["ev"].Value == "revenue" ? (short)1 : (short)2;
        await using (var d = new NpgsqlCommand($"SELECT {CD.Id} FROM {CD.Table} WHERE {CD.Id} = @d FOR UPDATE", work.Connection, work.Transaction)) { d.Parameters.AddWithValue("d", document); await d.ExecuteScalarAsync(ct); }
        await GuardKeyAsync(work, document, kind, ct);
    }

    /// <summary>The POST check of a journal (not a reversal entry) under a revenue or reconciliation key: refuses when a LIVE outcome 2 record exists for the event. Read only (the journal row is already FOR UPDATE; the creation path took the document lock).</summary>
    public static async Task GuardPostAsync(CompanyAuditedWork work, JournalEntrySummary journal, CancellationToken ct)
    {
        if (journal.SourceKey is null || EventKey.Match(journal.SourceKey) is not { Success: true } m || !Guid.TryParseExact(m.Groups["id"].Value, "D", out var document)) return;
        await GuardKeyAsync(work, document, m.Groups["ev"].Value == "revenue" ? (short)1 : (short)2, ct);
    }

    private static async Task GuardKeyAsync(CompanyAuditedWork work, Guid document, short kind, CancellationToken ct)
    {
        // the record table exists from migration 0053; a database below it has no record and nothing to protect
        if (!await Commercial.PhysicalEventReader.ColumnExistsAsync(work.Connection, work.Transaction, RR.Table, RR.DocumentId, ct)) return;
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {RR.Table} h WHERE h.{RR.DocumentId} = @d AND h.{RR.EventKind} = @k AND h.{RR.Outcome} = 2)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", document); q.Parameters.AddWithValue("k", kind);
        if ((bool)(await q.ExecuteScalarAsync(ct))!) throw new JournalService.Abort(ConfigStatus.Conflict, RevenueJournalProtectionCodes.RecordJournalConflict);
    }
}
