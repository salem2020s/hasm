using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>One issued line of the document as the reclassification needs it (per-issued-line record of migration 0051, live chart facts of its holder, the issue journal as it stands now, the issue document date).</summary>
public sealed record CogsReclassIssuedLine(Guid EventId, int EventLineNo, Guid HolderAccountId, CostHolderKind Holder, ClearingAccountFacts? HolderFacts, bool ReclassRequired, decimal IssuedCost, decimal ExecutedQuantity, bool IssueJournalCancelledOrReversed, DateOnly IssueDocumentDate);

/// <summary>The facts of one reclassification, re-read under lock inside the approval transaction: the company counter K, the effective COGS account C with its chart facts, the effective mapping version, the base currency and its minor units, and the issued lines.</summary>
public sealed record CogsReclassFacts(Guid? CompanyCounterId, Guid? CogsAccountId, ClearingAccountFacts? CogsFacts, Guid? MappingVersionId, string? BaseCurrencyCode, int MinorUnits, IReadOnlyList<CogsReclassIssuedLine> Lines);

/// <summary>The seam that supplies the facts. <see cref="DbCogsReclassFactsReader"/> reads them from the company database; a test may supply others to exercise the effect where the database cannot yet hold them (a differing C needs migration 4, S4d3-5k).</summary>
public interface ICogsReclassFactsReader
{
    Task<CogsReclassFacts> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, string docType, CancellationToken ct);
}

/// <summary>The real reader: lines from the per-issued-line records (migration 0051, legacy lines without a row read as issued on K), C and the mapping version from the effective commercial mapping, K from the latest inventory accounting version. Locks (FOR SHARE, id order): the accounts it returns facts for.</summary>
public sealed class DbCogsReclassFactsReader : ICogsReclassFactsReader
{
    public async Task<CogsReclassFacts> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, string docType, CancellationToken ct)
    {
        var versions = await CommercialAccountingService.ReadEffectiveVersionsAsync(work.Connection, work.Transaction, ct);
        var line = CommercialEffectJudge.EffectiveLine(versions, docType);
        var counter = await CommercialAccountingService.ReadIssueCounterAsync(work.Connection, work.Transaction, ct);
        var rows = await IssueLineRecordReader.ReadDocumentAsync(work.Connection, work.Transaction, document.Id, ct);
        var ids = new SortedSet<Guid>();
        if (line?.CogsAccountId is { } c) ids.Add(c);
        if (counter.IssueCounterAccountId is { } k) ids.Add(k);
        foreach (var r in rows) if (r.Row?.HolderAccountId is { } h) ids.Add(h);
        var facts = new Dictionary<Guid, ClearingAccountFacts>();
        if (ids.Count > 0)
        {
            await using var q = new NpgsqlCommand($"SELECT {A.Id}, {A.Type}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.CurrencyCode} FROM {A.Table} WHERE {A.Id} = ANY(@ids) ORDER BY {A.Id} FOR SHARE", work.Connection, work.Transaction);
            q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = ids.ToArray() });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) facts[r.GetGuid(0)] = new ClearingAccountFacts(r.GetGuid(0), (AccountType)r.GetInt16(1), r.GetBoolean(2), r.GetBoolean(3), (AccountCurrencyPolicy)r.GetInt16(4), r.IsDBNull(5) ? null : r.GetString(5).Trim());
        }
        string? baseCode;
        await using (var bq = new NpgsqlCommand($"SELECT {CC.Code} FROM {CC.Table} WHERE {CC.IsBase}", work.Connection, work.Transaction)) baseCode = (await bq.ExecuteScalarAsync(ct))?.ToString()?.Trim();
        var minor = await CommercialRevenueAccountingEffect.BaseMinorUnitsAsync(work, ct) ?? -1;   // no precision is invented: the effect refuses a value outside 0..8 (L-2)
        var lines = new List<CogsReclassIssuedLine>();
        foreach (var l in rows)
        {
            if (l.Row is not { } row || !row.ReclassRequired || row.HolderAccountId is not { } holder) { lines.Add(new(l.EventId, l.EventLineNo, Guid.Empty, CostHolderKind.CompanyCounter, null, false, l.Row?.IssuedCost ?? 0m, l.Row?.ExecutedQuantity ?? 0m, false, default)); continue; }
            // fail closed (M-2): a missing issue journal or stock document row, or a reclass-required line with cost but no issue journal, is reported as an unreadable issue source (the judge refuses it), never as a pass
            bool bad = true; DateOnly issued = default;
            DateOnly? stockDate = null; short? journalStatus = null;
            await using (var sq = new NpgsqlCommand($"SELECT {SD.DocumentDate} FROM {SD.Table} WHERE {SD.Id} = @s", work.Connection, work.Transaction))
            {
                sq.Parameters.AddWithValue("s", row.StockDocumentId);
                stockDate = await sq.ExecuteScalarAsync(ct) switch { DateOnly d => d, DateTime dt => DateOnly.FromDateTime(dt), _ => null };
            }
            if (row.JournalEntryId is { } jid)
            {
                await using var jq = new NpgsqlCommand($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.Id} = @j", work.Connection, work.Transaction);
                jq.Parameters.AddWithValue("j", jid);
                if (await jq.ExecuteScalarAsync(ct) is short st) journalStatus = st;
            }
            if (stockDate is { } sd2 && (journalStatus is { } js ? js is not (5 or 6) : row.JournalEntryId is null && row.IssuedCost == 0m)) { bad = false; issued = sd2; }
            // L-3: the 0051 row records the holder account only, not its kind (the commercial counter KC is not stored before migration 4, S4d3-5k). The kind is therefore derived FAIL-CLOSED: the company counter only when the holder IS the current K; every other holder is judged as a commercial counter (the stricter K-class rule), so a K changed after the issue can only make the judge refuse, never skip a rule. Recording the kind is a follow-up of 5k.
            facts.TryGetValue(holder, out var hf);
            lines.Add(new(l.EventId, l.EventLineNo, holder, counter.IssueCounterAccountId == holder ? CostHolderKind.CompanyCounter : CostHolderKind.CommercialCounter, hf, true, row.IssuedCost, row.ExecutedQuantity, bad, issued));
        }
        facts.TryGetValue(line?.CogsAccountId ?? Guid.Empty, out var cf);
        return new CogsReclassFacts(counter.IssueCounterAccountId, line?.CogsAccountId, cf, lines.Any(x => x.ReclassRequired) ? versions.OrderByDescending(v => v.Version).FirstOrDefault()?.Id : null, baseCode, minor, lines);
    }
}

/// <summary>
/// The cost of goods sold RECLASSIFICATION of a direct-mode invoice (Phase 3.13 S4d3-5h, shape 1; plan `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md`, design C3/C4; D-417 and D-419). A decorator over the revenue effect, composed in the TEST composition only (production registers no
/// accounting effect and <see cref="CommercialClearingOptions.ClearingEnabled"/> is false there, so nothing here runs). After the inner effect: with clearing off, or when no issued line is reclass-required, NOTHING happens (the legacy <c>issue_on_company_k</c> path). Otherwise, in this transaction: the facts re-read
/// under lock, the effect-time judge (<see cref="CogsClearingEffectJudge.JudgeEffectTime"/>, C, K, the holders, the issue journals, the date order), the planner (<see cref="CogsClearingPlanner.PlanReclass"/>, the whole executed quantity of every reclass-required line, cumulative with the residual), the period gate of
/// the document date, a DRAFT journal Dr C / Cr holder under <c>commdoc:&lt;id&gt;:accounting:cogs</c>, the event record (header, attempt 1, and one attribution line per issued line, written outside any savepoint after the journal) and an audit event. Any refusal aborts the whole approval. A Pending or zero-value revenue outcome does NOT skip the reclassification (owner mandate (4), H-1). A zero total cost
/// writes no journal and no record (the header needs a journal). The header names ONE (K, C) pair: the holder of the LOWEST event line; the holder of every line stays in its own 0051 row.
/// </summary>
public sealed class CommercialCogsReclassEffect(ICommercialAccountingEffect inner, JournalService journal, ICogsReclassFactsReader reader, CommercialClearingOptions options) : ICommercialAccountingEffect
{
    public string DocType => inner.DocType;

    public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
    {
        var result = await inner.ApplyAsync(work, document, quote, approver, ct);
        // Only a refusal aborts and only a document of another type (None) is skipped. A Pending or zero-value revenue outcome never suppresses the COGS reclassification: the goods were physically issued and the issued cost stays on the holder otherwise (owner mandate (4) of OWNER-S4D-6-ZERO-VALUE ANSWER: a zero sales amount never permits suppressing COGS postings; H-1 of the independent review).
        if (result.IsRefused || result.Kind == AccountingEffectKind.None || !options.ClearingEnabled) return result;
        var outcome = await CogsReclassWriter.WriteAsync(work, journal, reader, document, DocType, approver, 1, CommercialAccountingAuditEvents.CogsReclassed, "cost of goods sold reclassification drafted", ct);
        return outcome.Refusal is { } refused ? refused : result;
    }
}

/// <summary>
/// The shared writer of one attempt of the cost of goods sold reclassification (S4d3-5h, reused by the manual re-creation of S4d3-5j): the replay check, the facts re-read under lock, the effect-time judge, the planner, the period gate, the DRAFT journal under the event key, the event record
/// (header and attribution lines, outside any savepoint, after the journal) and the audit event. Attempt 1 is the approval; attempt n+1 is the re-creation (the 0052 attempt guard refuses it unless the journal of attempt n is Cancelled).
/// </summary>
internal static class CogsReclassWriter
{
    internal sealed record Outcome(AccountingEffectResult? Refusal, bool Wrote, Guid JournalId);

    public static async Task<Outcome> WriteAsync(CompanyAuditedWork work, JournalService journal, ICogsReclassFactsReader reader, CommercialDocumentView document, string docType, Guid actor, int attempt, short auditEvent, string auditDetail, CancellationToken ct)
    {
        var key = CommercialAccountingEventKey.Of(document.Id, CommercialAccountingEventKey.Cogs);
        // replay: a document is approved once, so a journal or a record that exists already is an inconsistency, never ours
        if (await KeyJournalAsync(work, key, ct)) return Refuse(CommercialAccountingEffectCodes.EffectInconsistent);
        var facts = await reader.ReadAsync(work, document, docType, ct);
        var required = facts.Lines.Where(l => l.ReclassRequired).ToList();
        if (required.Count == 0) return new Outcome(null, false, Guid.Empty);
        var judged = CogsClearingEffectJudge.JudgeEffectTime(new EffectClearingInput(facts.CompanyCounterId, facts.CogsAccountId, facts.CogsFacts, facts.BaseCurrencyCode, document.DocumentDate,
            [.. facts.Lines.Select(l => new EffectIssuedLine(l.ReclassRequired, l.HolderAccountId, l.Holder, l.HolderFacts, l.IssueJournalCancelledOrReversed, l.IssueDocumentDate))]));
        if (judged is not null) return Refuse(judged);
        if (facts.MinorUnits is not (>= 0 and <= 8)) return Refuse(CommercialAccountingPendingReasons.ConfigurationMissing);
        var cogs = facts.CogsAccountId!.Value;
        var links = required.Select(l => new CogsLinkInput($"{l.EventId:N}:{l.EventLineNo:D5}", new CogsDeliveryLineState($"{l.EventId:N}:{l.EventLineNo:D5}", l.IssuedCost, l.ExecutedQuantity, 0m, 0m, 0m, l.HolderAccountId, true), l.ExecutedQuantity, cogs)).ToList();
        var plan = CogsClearingPlanner.PlanReclass(links, facts.MinorUnits);
        if (plan.IsRefused) return Refuse(plan.Refusal!);
        if (plan.NoJournalRequired) return new Outcome(null, false, Guid.Empty);
        var gate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction!, document.DocumentDate, false, ct);
        if (!gate.Allowed) return Refuse(gate.Reason!);
        Guid journalId;
        try
        {
            var lines = plan.Lines.Select(l => new JournalLineInput(l.AccountId, null, null, l.Debit > 0m ? l.Debit : null, l.Credit > 0m ? l.Credit : null, document.BranchId, null, null, null)).ToList();
            var entry = await journal.CreateInWorkAsync(work, actor, new JournalInput(document.DocumentDate, $"Cost of goods sold {document.OfficialNumber ?? document.Id.ToString("D")}", document.BranchId, lines, null), false, DocumentSource.Automatic, key, ct);
            journalId = entry.Header.Id;
        }
        catch (JournalService.Abort a) { return Refuse(a.Message == "duplicate_source" ? CommercialAccountingEffectCodes.EffectInconsistent : a.Message); }
        // the record: header (attempt 1) and one attribution line per issued line, in THIS transaction and outside any savepoint (the 0052 guards compare the header's xmin with the transaction id)
        var first = required.OrderBy(l => l.EventId).ThenBy(l => l.EventLineNo).First();
        await using (var h = new NpgsqlCommand($"INSERT INTO {AER.Table} ({AER.DocumentId}, {AER.EventKind}, {AER.Attempt}, {AER.EventKey}, {AER.MappingVersionId}, {AER.HolderAccountId}, {AER.CogsAccountId}, {AER.JournalEntryId}, {AER.RecordedAtUtc}) VALUES (@d, 1, @a, @k, @m, @h, @c, @j, now())", work.Connection, work.Transaction))
        {
            h.Parameters.AddWithValue("d", document.Id); h.Parameters.AddWithValue("a", attempt); h.Parameters.AddWithValue("k", key); h.Parameters.AddWithValue("m", facts.MappingVersionId!.Value); h.Parameters.AddWithValue("h", first.HolderAccountId); h.Parameters.AddWithValue("c", cogs); h.Parameters.AddWithValue("j", journalId);
            await h.ExecuteNonQueryAsync(ct);
        }
        var no = 0;
        foreach (var a in plan.Attributions)
        {
            var src = required.Single(l => $"{l.EventId:N}:{l.EventLineNo:D5}" == a.LineKey);
            await using var il = new NpgsqlCommand($"INSERT INTO {AERL.Table} ({AERL.DocumentId}, {AERL.EventKind}, {AERL.Attempt}, {AERL.LineNo}, {AERL.EventId}, {AERL.EventLineNo}, {AERL.LinkId}, {AERL.Quantity}, {AERL.KAmount}, {AERL.OtherAmount}, {AERL.IsFinal}) VALUES (@d, 1, @a, @n, @e, @en, NULL, @q, @k, @o, @f)", work.Connection, work.Transaction);
            il.Parameters.AddWithValue("d", document.Id); il.Parameters.AddWithValue("a", attempt); il.Parameters.AddWithValue("n", ++no); il.Parameters.AddWithValue("e", src.EventId); il.Parameters.AddWithValue("en", src.EventLineNo);
            il.Parameters.AddWithValue("q", a.Quantity); il.Parameters.AddWithValue("k", a.KAmount); il.Parameters.AddWithValue("o", a.OtherAmount); il.Parameters.AddWithValue("f", a.Final);
            await il.ExecuteNonQueryAsync(ct);
        }
        await work.AppendAuditAsync(new AuditEventData(auditEvent, ActorUserId: actor, SubjectId: document.Id, Detail: $"{auditDetail} journal={journalId:N} attempt={attempt} lines={no}"), ct);
        return new Outcome(null, true, journalId);
    }

    private static Outcome Refuse(string code) => new(AccountingEffectResult.Refused(code), false, Guid.Empty);

    private static async Task<bool> KeyJournalAsync(CompanyAuditedWork work, string key, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {JE.Table} WHERE {JE.SourceKey} = @k AND {JE.Status} <> 6)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("k", key);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }
}
