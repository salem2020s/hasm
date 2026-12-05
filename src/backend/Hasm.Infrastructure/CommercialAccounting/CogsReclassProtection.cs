using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Stable codes of the posting precondition of the cost of goods sold reclassification (Phase 3.13 S4d3-5j; data, AR/EN texts with the slice that wires the screens).</summary>
public static class CogsReclassProtectionCodes
{
    /// <summary>REFUSED at posting: an issue journal the reclassification clears cost from is not Posted (Draft, Approved, Reversed or Cancelled): the reclass may only be posted after every issue it depends on is Posted.</summary>
    public const string IssueJournalNotPosted = "cogs_issue_journal_not_posted";
}

/// <summary>
/// The posting precondition of a journal under a cost of goods sold key <c>commdoc:&lt;id&gt;:accounting:cogs</c> (Phase 3.13 S4d3-5j, plan items (0), (1) and (3); no migration, no trigger on a ledger table, plan OQ-C). A reclass is created as a DRAFT and Draft journal lines stay
/// editable, so the facts it was planned from are re-checked at the moment of POSTING, in the posting transaction, and a failing check REFUSES the posting (the reclass stays a draft): (1) every issue journal referenced by the reclass-required per-issued-line records of the document is
/// Posted (`cogs_issue_journal_not_posted`); (2) the recorded rows still equal the issue journal's debit: the debit on the recorded holder account equals the recorded issued cost of the stock document and nothing is debited elsewhere (`accounting_effect_inconsistent`); (3) the attribution
/// amounts of the record of THIS journal equal its debit total (`accounting_effect_inconsistent`), and a journal under the key without such a record is refused the same way. The issue journals are locked FOR SHARE in id order BEFORE they are read (a concurrent cancel, reversal or edit
/// of one of them waits for this posting or the other way round). Journals that do not carry the key, and reversal entries, are not touched. Read only apart from the locks.
/// </summary>
internal static class CogsReclassProtection
{
    private static readonly Regex CogsKey = new(@"^commdoc:(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}):accounting:cogs$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static async Task GuardPostAsync(CompanyAuditedWork work, JournalEntrySummary journal, CancellationToken ct)
    {
        if (journal.SourceKey is null || journal.Type == JournalType.Reversal || CogsKey.Match(journal.SourceKey) is not { Success: true } m || !Guid.TryParseExact(m.Groups["id"].Value, "D", out var document)) return;
        // the migrations below 0052 have no record tables: nothing exists to protect
        if (!await Commercial.PhysicalEventReader.ColumnExistsAsync(work.Connection, work.Transaction, AER.Table, AER.DocumentId, ct)) return;
        var rows = new List<(Guid Journal, Guid Holder, Guid Stock, decimal Cost)>();
        await using (var q = new NpgsqlCommand($"SELECT r.{IR.JournalEntryId}, r.{IR.HolderAccountId}, r.{IR.StockDocumentId}, r.{IR.IssuedCost} FROM {IR.Table} r JOIN {PE.Table} pe ON pe.{PE.Id} = r.{IR.EventId} WHERE pe.{PE.DocumentId} = @d AND pe.{PE.Kind} = 1 AND r.{IR.ReclassRequired} AND r.{IR.JournalEntryId} IS NOT NULL ORDER BY r.{IR.JournalEntryId}", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("d", document);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) rows.Add((r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetDecimal(3)));
        }
        // no reclass-required issue to clear: only a record of THIS journal (if any) is re-compared; a journal under the key with neither rows nor a record carries no obligation here (it is a derived finding, not a posting refusal)
        var ids = rows.Select(x => x.Journal).Distinct().Order().ToArray();
        var statuses = new Dictionary<Guid, short>();
        await using (var l = new NpgsqlCommand($"SELECT {JE.Id}, {JE.Status} FROM {JE.Table} WHERE {JE.Id} = ANY(@ids) ORDER BY {JE.Id} FOR SHARE", work.Connection, work.Transaction))
        {
            l.Parameters.Add(new NpgsqlParameter("ids", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = ids });
            await using var r = await l.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) statuses[r.GetGuid(0)] = r.GetInt16(1);
        }
        if (rows.Count > 0 && ids.Any(i => !statuses.TryGetValue(i, out var s) || s != 4)) throw new JournalService.Abort(ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted);
        foreach (var row in rows)
        {
            // the debit on the recorded holder equals the recorded cost of the whole stock document, and no other account is debited (the rule of the derived COGS check, here at the moment of posting)
            var expected = rows.Where(x => x.Stock == row.Stock).Sum(x => x.Cost);
            await using var d = new NpgsqlCommand($"SELECT COALESCE(sum({JL.BaseDebit}) FILTER (WHERE {JL.Account} = @h), 0), COALESCE(sum({JL.BaseDebit}) FILTER (WHERE {JL.Account} <> @h), 0) FROM {JL.Table} WHERE {JL.Entry} = @j", work.Connection, work.Transaction);
            d.Parameters.AddWithValue("h", row.Holder); d.Parameters.AddWithValue("j", row.Journal);
            await using var r = await d.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            if (r.GetDecimal(0) != expected || r.GetDecimal(1) != 0m) throw new JournalService.Abort(ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent);
        }
        // the attribution amounts of the record of THIS journal equal this journal's debit total
        await using var a = new NpgsqlCommand($"SELECT (SELECT COALESCE(sum(l.{AERL.KAmount} + l.{AERL.OtherAmount}), 0) FROM {AER.Table} h JOIN {AERL.Table} l ON l.{AERL.DocumentId} = h.{AER.DocumentId} AND l.{AERL.EventKind} = h.{AER.EventKind} AND l.{AERL.Attempt} = h.{AER.Attempt} WHERE h.{AER.JournalEntryId} = @j), " +
            $"(SELECT COALESCE(sum({JL.BaseDebit}), 0) FROM {JL.Table} WHERE {JL.Entry} = @j), (SELECT count(*) FROM {AER.Table} WHERE {AER.JournalEntryId} = @j)", work.Connection, work.Transaction);
        a.Parameters.AddWithValue("j", journal.Id);
        await using var ar = await a.ExecuteReaderAsync(ct);
        await ar.ReadAsync(ct);
        var records = ar.GetInt64(2);
        if (rows.Count == 0 && records == 0) return;
        if (records != 1 || ar.GetDecimal(0) != ar.GetDecimal(1)) throw new JournalService.Abort(ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent);
        await ar.CloseAsync();
        // M-2 of the independent review: the ACCOUNTS as well as the amounts. The journal's lines per account must equal what the record says: Dr the recorded cost of goods sold account C by the attributed total, Cr each recorded holder (the holder of the per-issued-line record the attribution line points at) by its attributed amount, nothing else (a draft edited through the ordinary draft edit with equal totals cannot post)
        var expectedLines = new Dictionary<Guid, (decimal Debit, decimal Credit)>();
        await using (var e = new NpgsqlCommand($"SELECT h.{AER.CogsAccountId}, ir.{IR.HolderAccountId}, sum(l.{AERL.KAmount} + l.{AERL.OtherAmount}) FROM {AER.Table} h JOIN {AERL.Table} l ON l.{AERL.DocumentId} = h.{AER.DocumentId} AND l.{AERL.EventKind} = h.{AER.EventKind} AND l.{AERL.Attempt} = h.{AER.Attempt} " +
            $"JOIN {IR.Table} ir ON ir.{IR.EventId} = l.{AERL.EventId} AND ir.{IR.EventLineNo} = l.{AERL.EventLineNo} WHERE h.{AER.JournalEntryId} = @j GROUP BY h.{AER.CogsAccountId}, ir.{IR.HolderAccountId}", work.Connection, work.Transaction))
        {
            e.Parameters.AddWithValue("j", journal.Id);
            await using var er = await e.ExecuteReaderAsync(ct);
            while (await er.ReadAsync(ct))
            {
                var c = er.GetGuid(0); var holder = er.GetGuid(1); var amount = er.GetDecimal(2);
                expectedLines[c] = expectedLines.TryGetValue(c, out var x) ? (x.Debit + amount, x.Credit) : (amount, 0m);
                expectedLines[holder] = expectedLines.TryGetValue(holder, out var y) ? (y.Debit, y.Credit + amount) : (0m, amount);
            }
        }
        var actualLines = new Dictionary<Guid, (decimal Debit, decimal Credit)>();
        await using (var g = new NpgsqlCommand($"SELECT {JL.Account}, COALESCE(sum({JL.BaseDebit}), 0), COALESCE(sum({JL.BaseCredit}), 0) FROM {JL.Table} WHERE {JL.Entry} = @j GROUP BY {JL.Account}", work.Connection, work.Transaction))
        {
            g.Parameters.AddWithValue("j", journal.Id);
            await using var gr = await g.ExecuteReaderAsync(ct);
            while (await gr.ReadAsync(ct)) actualLines[gr.GetGuid(0)] = (gr.GetDecimal(1), gr.GetDecimal(2));
        }
        var expectedNonZero = expectedLines.Where(x => x.Value != (0m, 0m)).ToDictionary(x => x.Key, x => x.Value);
        var actualNonZero = actualLines.Where(x => x.Value != (0m, 0m)).ToDictionary(x => x.Key, x => x.Value);
        if (expectedNonZero.Count != actualNonZero.Count || expectedNonZero.Any(x => !actualNonZero.TryGetValue(x.Key, out var v) || v != x.Value)) throw new JournalService.Abort(ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent);
    }
}
