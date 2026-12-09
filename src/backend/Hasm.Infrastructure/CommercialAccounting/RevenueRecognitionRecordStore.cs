using System.Globalization;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>A live KIND 1 (revenue recognition) line of a delivery line as read from the record (migration 0053): which attempt and line it is, its outcome, the recognized quantity and NET, the accounts recorded at delivery and the state of its journal.</summary>
internal sealed record StoredRecognition(Guid DeliveryLineId, Guid DeliveryDocumentId, string DeliveryDocType, int Attempt, int LineNo, short Outcome, decimal Quantity, decimal Net, Guid? UnbilledAccountId, Guid ReceivableAccountId, short? JournalStatus, bool ReversalInFlight)
{
    /// <summary>The "recognition is live" test of design 3.5a and addendum 4.4 / 5.3: an outcome 2 record exists (there is no journal to lose); an outcome 1 record needs a POSTED journal that no journal which is not cancelled reverses (the four conditions: record exists, journal Posted, not Reversed, no reversal in flight).</summary>
    public bool IsLive => Outcome == 2 || (Outcome == 1 && JournalStatus == 4 && !ReversalInFlight);
}

/// <summary>A Fulfils link (kind 1) into a delivery line (S4d-5b): the order line it executes, the order document and the link quantity.</summary>
internal sealed record StoredFulfilsLink(Guid LinkId, Guid DeliveryLineId, Guid OrderDocumentId, Guid OrderLineId, decimal Quantity);

/// <summary>
/// What the kind 1 lines already recognised against ONE order line (S4d-5b): the sum over EVERY non-cancelled kind 1 line (outcome 2, or a journal that is not Cancelled, so Draft and Reversed count) of the delivery lines that fulfil it. <paramref name="Unattributable"/> counts the
/// recognition lines whose delivery line does not carry exactly one Fulfils link (their amounts cannot be attributed to one order line: the caller stays Pending).
/// </summary>
internal sealed record StoredPriorRecognition(Guid OrderLineId, decimal Quantity, decimal Gross, decimal Discount, int Unattributable);

/// <summary>An Invoices link (kind 2) into a line of the invoice being approved, with the delivery line it leaves.</summary>
internal sealed record StoredInvoiceLink(Guid LinkId, Guid FromDocumentId, Guid FromLineId, Guid InvoiceLineId, int InvoiceLineNo, decimal Quantity);

/// <summary>One stored LIVE reconciliation link of a delivery line, in chronological order (what earlier invoices reconciled).</summary>
internal sealed record StoredReconciledLink(Guid DeliveryLineId, decimal Quantity, decimal Amount, bool Final);

/// <summary>The live header of a reconciliation (kind 2) of an invoice, if any: its outcome and its journal.</summary>
internal sealed record StoredLiveHeader(short Outcome, Guid? JournalId);

/// <summary>
/// Reads and writes the revenue recognition / unbilled reconciliation record of migration 0053 for the unbilled reconciliation effect (Phase 3.13 S4d-6d). Every statement runs in the caller's transaction (the approval); nothing here commits, rolls back, locks beyond what the 0053 guards take themselves, or touches an inventory table.
/// The reads happen AFTER the approval's own locks (the invoice row FOR UPDATE, the delivery lines FOR NO KEY UPDATE of its link step), so each read statement sees what every earlier writer of the same delivery line committed (READ COMMITTED). "Live" is exactly the database's notion: an outcome 2 header, or an outcome 1 header whose journal is not Cancelled.
/// </summary>
internal static class RevenueRecognitionRecordStore
{
    private static NpgsqlParameter Uuids(string name, IReadOnlyCollection<Guid> ids) => new(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() };

    private static string Live(string header, string journal) => $"({header}.{RR.Outcome} = 2 OR {journal}.{JE.Status} <> 6)";

    /// <summary>The live kind 2 header of the document (at most one: the database refuses a second), or null.</summary>
    public static Task<StoredLiveHeader?> LiveReconciliationAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct) => LiveHeaderAsync(work, documentId, 2, ct);

    /// <summary>The live header of the document for an event kind (1 = revenue recognition, 2 = reconciliation; at most one: the database refuses a second), or null. Live is the database notion: outcome 2, or a journal that is not Cancelled.</summary>
    public static async Task<StoredLiveHeader?> LiveHeaderAsync(CompanyAuditedWork work, Guid documentId, short kind, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT h.{RR.Outcome}, h.{RR.JournalEntryId} FROM {RR.Table} h LEFT JOIN {JE.Table} j ON j.{JE.Id} = h.{RR.JournalEntryId} WHERE h.{RR.DocumentId} = @d AND h.{RR.EventKind} = @k AND {Live("h", "j")} ORDER BY h.{RR.Attempt} DESC LIMIT 1", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId); q.Parameters.AddWithValue("k", kind);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new StoredLiveHeader(r.GetInt16(0), r.IsDBNull(1) ? null : r.GetGuid(1)) : null;
    }

    /// <summary>A journal under the reconciliation key of the document that is not Cancelled (a Cancelled one frees the key), or null.</summary>
    public static async Task<Guid?> KeyJournalAsync(CompanyAuditedWork work, string key, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = @k AND {JE.Status} <> 6", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("k", key);
        return await q.ExecuteScalarAsync(ct) as Guid?;
    }

    /// <summary>
    /// EVERY Invoices link into a line of the invoice, in a deterministic order (invoice line number, source document id, source line number, link id): the approval has created them from the stored sources before the effect runs and the late-link guards (service and 0053) forbid any later one,
    /// so this read, taken after the invoice lock, is the complete set (0052 L-5 precedent: the database does not enforce that every link has a reconciliation line, so the service reads them all).
    /// </summary>
    public static async Task<IReadOnlyList<StoredInvoiceLink>> InvoiceLinksAsync(CompanyAuditedWork work, Guid invoiceId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT k.{DL.Id}, k.{DL.FromDocumentId}, k.{DL.FromLineId}, k.{DL.ToLineId}, tl.{CL.LineNo}, k.{DL.Quantity} FROM {DL.Table} k JOIN {CL.Table} tl ON tl.{CL.Id} = k.{DL.ToLineId} JOIN {CL.Table} fl ON fl.{CL.Id} = k.{DL.FromLineId} " +
            $"WHERE k.{DL.ToDocumentId} = @d AND k.{DL.Kind} = 2 ORDER BY tl.{CL.LineNo}, k.{DL.FromDocumentId}, fl.{CL.LineNo}, k.{DL.Id}", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", invoiceId);
        var rows = new List<StoredInvoiceLink>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add(new StoredInvoiceLink(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetInt32(4), r.GetDecimal(5)));
        return rows;
    }

    /// <summary>The live kind 1 line of each delivery line that has one (guards: at most one live line per document line).</summary>
    public static async Task<IReadOnlyDictionary<Guid, StoredRecognition>> RecognitionsAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> deliveryLines, CancellationToken ct)
    {
        var result = new Dictionary<Guid, StoredRecognition>();
        if (deliveryLines.Count == 0) return result;
        await using var q = new NpgsqlCommand(
            $"SELECT l.{RRL.DocumentLineId}, h.{RR.DocumentId}, d.{CD.DocType}, h.{RR.Attempt}, l.{RRL.LineNo}, h.{RR.Outcome}, l.{RRL.Quantity}, l.{RRL.Amount}, h.{RR.UnbilledAccountId}, h.{RR.ReceivableAccountId}, j.{JE.Status}, " +
            $"EXISTS (SELECT 1 FROM {JE.Table} rj WHERE rj.{JE.Reverses} = h.{RR.JournalEntryId} AND rj.{JE.Status} <> 6) " +
            $"FROM {RRL.Table} l JOIN {RR.Table} h ON h.{RR.DocumentId} = l.{RRL.DocumentId} AND h.{RR.EventKind} = l.{RRL.EventKind} AND h.{RR.Attempt} = l.{RRL.Attempt} JOIN {CD.Table} d ON d.{CD.Id} = h.{RR.DocumentId} LEFT JOIN {JE.Table} j ON j.{JE.Id} = h.{RR.JournalEntryId} " +
            $"WHERE l.{RRL.EventKind} = 1 AND l.{RRL.DocumentLineId} = ANY(@lines) AND {Live("h", "j")}", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", deliveryLines));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            result[r.GetGuid(0)] = new StoredRecognition(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetInt16(5), r.GetDecimal(6), r.GetDecimal(7),
                r.IsDBNull(8) ? null : r.GetGuid(8), r.GetGuid(9), r.IsDBNull(10) ? null : r.GetInt16(10), r.GetBoolean(11));
        return result;
    }

    /// <summary>
    /// The LIVE reconciliation links of the delivery lines, in CHRONOLOGICAL order. The order is the order of the INSERTs, which is the order of the delivery line lock: a later writer reads the earlier one's committed rows only after it holds the line lock, and its record is stamped with the database clock
    /// (<c>clock_timestamp()</c>, see <see cref="InsertHeaderAsync"/>) at the insert, so the stamps grow with the lock order (the earlier writer inserted before it committed, the later one after). Ties break by document id and line number. The pure judge re-derives every amount from this order and FAILS CLOSED
    /// (<c>accounting_unbilled_inconsistent</c>) if the stored history is not what the release method produces in it, so a wrong order could never post, only refuse.
    /// </summary>
    public static async Task<IReadOnlyList<StoredReconciledLink>> HistoryAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> deliveryLines, CancellationToken ct)
    {
        var rows = new List<StoredReconciledLink>();
        if (deliveryLines.Count == 0) return rows;
        await using var q = new NpgsqlCommand(
            $"SELECT r.{RRL.DocumentLineId}, l2.{RRL.Quantity}, l2.{RRL.Amount}, l2.{RRL.IsFinal} FROM {RRL.Table} l2 " +
            $"JOIN {RRL.Table} r ON r.{RRL.DocumentId} = l2.{RRL.RecDocumentId} AND r.{RRL.EventKind} = l2.{RRL.RecEventKind} AND r.{RRL.Attempt} = l2.{RRL.RecAttempt} AND r.{RRL.LineNo} = l2.{RRL.RecLineNo} " +
            $"JOIN {RR.Table} h2 ON h2.{RR.DocumentId} = l2.{RRL.DocumentId} AND h2.{RR.EventKind} = l2.{RRL.EventKind} AND h2.{RR.Attempt} = l2.{RRL.Attempt} LEFT JOIN {JE.Table} j2 ON j2.{JE.Id} = h2.{RR.JournalEntryId} " +
            $"WHERE l2.{RRL.EventKind} = 2 AND r.{RRL.DocumentLineId} = ANY(@lines) AND {Live("h2", "j2")} ORDER BY h2.{RR.RecordedAtUtc}, h2.{RR.TxId}, h2.{RR.DocumentId}, l2.{RRL.LineNo}", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", deliveryLines));
        await using var rd = await q.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) rows.Add(new StoredReconciledLink(rd.GetGuid(0), rd.GetDecimal(1), rd.GetDecimal(2), rd.GetBoolean(3)));
        return rows;
    }

    /// <summary>EVERY Fulfils link (kind 1) into the given delivery lines, in a deterministic order. The approval created them from the stored sources before the effect runs; the effect requires exactly one per delivery line (S4d-5b design section 4).</summary>
    public static async Task<IReadOnlyList<StoredFulfilsLink>> FulfilsLinksAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> deliveryLines, CancellationToken ct)
    {
        var rows = new List<StoredFulfilsLink>();
        if (deliveryLines.Count == 0) return rows;
        await using var q = new NpgsqlCommand($"SELECT k.{DL.Id}, k.{DL.ToLineId}, k.{DL.FromDocumentId}, k.{DL.FromLineId}, k.{DL.Quantity} FROM {DL.Table} k WHERE k.{DL.ToLineId} = ANY(@lines) AND k.{DL.Kind} = 1 ORDER BY k.{DL.ToLineId}, k.{DL.FromLineId}, k.{DL.Id}", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", deliveryLines));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add(new StoredFulfilsLink(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4)));
        return rows;
    }

    /// <summary>
    /// The PRIOR recognition of each given order line (S4d-5b design 5.1 step 4): every non-cancelled kind 1 line whose delivery line fulfils (Kind 1 link) the order line. "Non-cancelled" is the database notion of the 0053 guards and of <c>Live</c>: an outcome 2 header, or a header whose journal is not Cancelled.
    /// A Draft and a Reversed journal therefore COUNT (a Draft one already consumed the quantity; a Reversed one stays prior until the return or recovery path decides): this is deliberately NOT <see cref="StoredRecognition.IsLive"/>, which is the Posted-and-not-reversed test of the reconciliation. Read AFTER the id-ordered line lock of the approval.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, StoredPriorRecognition>> PriorRecognitionsAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> orderLines, CancellationToken ct)
    {
        var result = new Dictionary<Guid, StoredPriorRecognition>();
        if (orderLines.Count == 0) return result;
        await using var q = new NpgsqlCommand(
            $"SELECT k.{DL.FromLineId}, COALESCE(sum(l.{RRL.Quantity}), 0), COALESCE(sum(l.{RRL.Gross}), 0), COALESCE(sum(l.{RRL.Discount}), 0), " +
            $"count(*) FILTER (WHERE (SELECT count(*) FROM {DL.Table} k2 WHERE k2.{DL.ToLineId} = l.{RRL.DocumentLineId} AND k2.{DL.Kind} = 1) <> 1) " +
            $"FROM {RRL.Table} l JOIN {RR.Table} h ON h.{RR.DocumentId} = l.{RRL.DocumentId} AND h.{RR.EventKind} = l.{RRL.EventKind} AND h.{RR.Attempt} = l.{RRL.Attempt} " +
            $"JOIN {DL.Table} k ON k.{DL.ToLineId} = l.{RRL.DocumentLineId} AND k.{DL.Kind} = 1 LEFT JOIN {JE.Table} j ON j.{JE.Id} = h.{RR.JournalEntryId} " +
            $"WHERE l.{RRL.EventKind} = 1 AND k.{DL.FromLineId} = ANY(@lines) AND {Live("h", "j")} GROUP BY k.{DL.FromLineId}", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", orderLines));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) result[r.GetGuid(0)] = new StoredPriorRecognition(r.GetGuid(0), r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3), (int)r.GetInt64(4));
        return result;
    }

    /// <summary>The delivery lines (of the given ones) that carry a return link (kind 3): G4 counts the returned quantity, so such a line can never reach its final condition (OQ-8).</summary>
    public static async Task<IReadOnlySet<Guid>> ReturnLinkedAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> deliveryLines, CancellationToken ct)
    {
        var set = new HashSet<Guid>();
        if (deliveryLines.Count == 0) return set;
        await using var q = new NpgsqlCommand($"SELECT DISTINCT k.{DL.FromLineId} FROM {DL.Table} k WHERE k.{DL.FromLineId} = ANY(@lines) AND k.{DL.Kind} = 3", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", deliveryLines));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetGuid(0));
        return set;
    }

    /// <summary>The ids of the document's lines by line number.</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> LineIdsAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {CL.LineNo}, {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = @d", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId);
        var map = new Dictionary<int, Guid>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetInt32(0)] = r.GetGuid(1);
        return map;
    }

    /// <summary>The next attempt number of a (document, kind): the database requires attempts contiguous from 1 and a new one only after a journaled attempt whose journal is Cancelled.</summary>
    public static async Task<int> NextAttemptAsync(CompanyAuditedWork work, Guid documentId, short kind, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT COALESCE(max({RR.Attempt}), 0) + 1 FROM {RR.Table} WHERE {RR.DocumentId} = @d AND {RR.EventKind} = @k", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId); q.Parameters.AddWithValue("k", kind);
        return Convert.ToInt32(await q.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Inserts ONE header. The record time is the DATABASE clock at the insert (<c>clock_timestamp()</c>), the stamp the chronological order of <see cref="HistoryAsync"/> relies on; the transaction id column keeps its default (<c>txid_current()</c>, the 0053 guard compares it with the writing transaction).
    /// A journal is given for an outcome 1 record and NULL (with a zero reason) for an outcome 2 record: the database CHECK refuses any other combination.
    /// </summary>
    public static async Task InsertHeaderAsync(CompanyAuditedWork work, Guid documentId, short kind, int attempt, string eventKey, short outcome, short? zeroReason, short mode, short presentation, Guid mappingVersionId, Guid receivable, Guid? unbilled, Guid? journal, Guid createdBy, CancellationToken ct)
    {
        await using var c = new NpgsqlCommand(
            $"INSERT INTO {RR.Table} ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt}, {RR.EventKey}, {RR.Outcome}, {RR.ZeroReason}, {RR.Mode}, {RR.Presentation}, {RR.MappingVersionId}, {RR.ReceivableAccountId}, {RR.UnbilledAccountId}, {RR.JournalEntryId}, {RR.CreatedBy}, {RR.RecordedAtUtc}) " +
            "VALUES (@d, @k, @a, @key, @o, @z, @m, @p, @mv, @r, @u, @j, @by, clock_timestamp())", work.Connection, work.Transaction);
        c.Parameters.AddWithValue("d", documentId); c.Parameters.AddWithValue("k", kind); c.Parameters.AddWithValue("a", attempt); c.Parameters.AddWithValue("key", eventKey);
        c.Parameters.AddWithValue("o", outcome); c.Parameters.Add(new NpgsqlParameter("z", NpgsqlDbType.Smallint) { Value = (object?)zeroReason ?? DBNull.Value });
        c.Parameters.AddWithValue("m", mode); c.Parameters.AddWithValue("p", presentation); c.Parameters.AddWithValue("mv", mappingVersionId); c.Parameters.AddWithValue("r", receivable);
        c.Parameters.Add(new NpgsqlParameter("u", NpgsqlDbType.Uuid) { Value = (object?)unbilled ?? DBNull.Value }); c.Parameters.Add(new NpgsqlParameter("j", NpgsqlDbType.Uuid) { Value = (object?)journal ?? DBNull.Value });
        c.Parameters.AddWithValue("by", createdBy);
        await c.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Inserts ONE kind 1 line (S4d-5b): the delivery line recognised with its WHOLE quantity (the 0053 guard), the outbound physical event line for a stock-bearing (goods) line and NULL for a service line, the gross, the discount, the net (gross minus discount) and the final flag. No link, no reconciled line.
    /// </summary>
    public static async Task InsertRecognitionLineAsync(CompanyAuditedWork work, Guid deliveryId, int attempt, int lineNo, Guid deliveryLineId, Guid? eventId, int? eventLineNo, decimal quantity, decimal gross, decimal discount, decimal net, bool final, CancellationToken ct)
    {
        await using var c = new NpgsqlCommand(
            $"INSERT INTO {RRL.Table} ({RRL.DocumentId}, {RRL.EventKind}, {RRL.Attempt}, {RRL.LineNo}, {RRL.DocumentLineId}, {RRL.EventId}, {RRL.EventLineNo}, {RRL.Quantity}, {RRL.Gross}, {RRL.Discount}, {RRL.Amount}, {RRL.IsFinal}) " +
            "VALUES (@d, 1, @a, @n, @dl, @e, @en, @q, @g, @disc, @net, @f)", work.Connection, work.Transaction);
        c.Parameters.AddWithValue("d", deliveryId); c.Parameters.AddWithValue("a", attempt); c.Parameters.AddWithValue("n", lineNo); c.Parameters.AddWithValue("dl", deliveryLineId);
        c.Parameters.Add(new NpgsqlParameter("e", NpgsqlDbType.Uuid) { Value = (object?)eventId ?? DBNull.Value }); c.Parameters.Add(new NpgsqlParameter("en", NpgsqlDbType.Integer) { Value = (object?)eventLineNo ?? DBNull.Value });
        c.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Numeric) { Value = quantity }); c.Parameters.Add(new NpgsqlParameter("g", NpgsqlDbType.Numeric) { Value = gross });
        c.Parameters.Add(new NpgsqlParameter("disc", NpgsqlDbType.Numeric) { Value = discount }); c.Parameters.Add(new NpgsqlParameter("net", NpgsqlDbType.Numeric) { Value = net }); c.Parameters.AddWithValue("f", final);
        await c.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Inserts ONE kind 2 line: the invoice line, the Invoices link, the reconciled kind 1 line (document, attempt, line number), the link quantity, the released amount (0 allowed) and the final flag.</summary>
    public static async Task InsertReconciliationLineAsync(CompanyAuditedWork work, Guid invoiceId, int attempt, int lineNo, Guid invoiceLineId, Guid linkId, StoredRecognition recognition, decimal quantity, decimal amount, bool final, CancellationToken ct)
    {
        await using var c = new NpgsqlCommand(
            $"INSERT INTO {RRL.Table} ({RRL.DocumentId}, {RRL.EventKind}, {RRL.Attempt}, {RRL.LineNo}, {RRL.DocumentLineId}, {RRL.LinkId}, {RRL.RecDocumentId}, {RRL.RecEventKind}, {RRL.RecAttempt}, {RRL.RecLineNo}, {RRL.Quantity}, {RRL.Amount}, {RRL.IsFinal}) " +
            "VALUES (@d, 2, @a, @n, @il, @lk, @rd, 1, @ra, @rl, @q, @amt, @f)", work.Connection, work.Transaction);
        c.Parameters.AddWithValue("d", invoiceId); c.Parameters.AddWithValue("a", attempt); c.Parameters.AddWithValue("n", lineNo); c.Parameters.AddWithValue("il", invoiceLineId); c.Parameters.AddWithValue("lk", linkId);
        c.Parameters.AddWithValue("rd", recognition.DeliveryDocumentId); c.Parameters.AddWithValue("ra", recognition.Attempt); c.Parameters.AddWithValue("rl", recognition.LineNo);
        c.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Numeric) { Value = quantity }); c.Parameters.Add(new NpgsqlParameter("amt", NpgsqlDbType.Numeric) { Value = amount }); c.Parameters.AddWithValue("f", final);
        await c.ExecuteNonQueryAsync(ct);
    }
}
