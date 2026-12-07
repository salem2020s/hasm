using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// H-1 of the review of PR 592 (OQ-7 of D-336, design C2: the re-creation "reads the recorded event data", "using the recorded version and K of the event"; the obligation follows what was recorded, never the current mapping): decorates the facts reader so that the mapping version and the cost of goods
/// sold account C are those RECORDED in the header of the previous attempt; the live facts of that recorded C are still re-read under lock and re-judged by the shared writer (class, active, postable, currency, C different from the holder). A holder that differs from the recorded one is refused.
/// </summary>
internal sealed class RecordedCogsFactsReader(ICogsReclassFactsReader inner, Guid version, Guid cogs, Guid holder) : ICogsReclassFactsReader
{
    internal sealed class Changed() : Exception("recorded_event_changed");

    public async Task<CogsReclassFacts> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, string docType, CancellationToken ct)
    {
        var facts = await inner.ReadAsync(work, document, docType, ct);
        var required = facts.Lines.Where(l => l.ReclassRequired).OrderBy(l => l.EventId).ThenBy(l => l.EventLineNo).FirstOrDefault();
        if (required is null) return facts;
        if (required.HolderAccountId != holder) throw new Changed();
        ClearingAccountFacts? live = null;
        await using (var q = new NpgsqlCommand($"SELECT {A.Id}, {A.Type}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.CurrencyCode} FROM {A.Table} WHERE {A.Id} = @c FOR SHARE", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("c", cogs);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) live = new ClearingAccountFacts(r.GetGuid(0), (AccountType)r.GetInt16(1), r.GetBoolean(2), r.GetBoolean(3), (AccountCurrencyPolicy)r.GetInt16(4), r.IsDBNull(5) ? null : r.GetString(5).Trim());
        }
        return facts with { CogsAccountId = cogs, CogsFacts = live, MappingVersionId = version };
    }
}

/// <summary>The result of a re-creation: the new attempt number (the revision of the record), the new Draft journal and the cancelled journal it replaces.</summary>
public sealed record CogsReclassRecreateView(Guid DocumentId, int Attempt, Guid JournalEntryId, Guid PreviousJournalEntryId);

/// <summary>
/// The manual RE-CREATION of a cancelled cost of goods sold reclassification journal (Phase 3.13 S4d3-5j, plan OQ-7 of D-336, owner decision P1-2 of D-471; no migration). Never automatic. NO authorization here by design: <see cref="CogsReclassRecreateManagementService"/> wraps it.
/// One company transaction: the document row FOR UPDATE first (the 0052 attempt guard locks the same row), then the latest record attempt is read; it must equal the attempt the caller saw (optimistic concurrency), its journal row is locked FOR UPDATE (a concurrent manual journal
/// action on it serialises) and must be CANCELLED (a Reversed journal keeps its key and is never re-created; a Draft, Approved or Posted one needs no re-creation). Then EVERY check of the original reclassification is re-run on the live facts by the shared <see cref="CogsReclassWriter"/> (judge, planner, period gate),
/// a new DRAFT journal is created under the freed key, attempt n+1 of the record is written and the audit event 2318 is appended; any refusal aborts the whole transaction. A second call with the same expected attempt finds attempt n+1 and is refused as stale; with the new attempt it finds a
/// live journal and is refused: the unique key and the 0052 attempt guard are the database backstop of a race. Fail closed when the clearing flag is off (production). The new journal is posted through the ordinary workflow and its posting guard.
/// </summary>
public class CogsReclassRecreateService(CompanyAuditedTransactions transactions, JournalService journal, ICogsReclassFactsReader reader, CommercialClearingOptions options)
{
    private sealed class Abort(ConfigStatus status, string code, long? revision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => ConfigResult<T>.Fail(status, code, revision);
    }

    /// <remarks>Virtual ONLY so that the HTTP test can put a stub behind the real route, authorization and response mapping; nothing in production overrides it.</remarks>
    public virtual async Task<ConfigResult<CogsReclassRecreateView>> RecreateAsync(Guid actor, Guid companyId, Guid documentId, long? expectedAttempt, CancellationToken ct = default)
    {
        if (expectedAttempt is null) return ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.PreconditionRequired, "if_match_required");
        try
        {
            return ConfigResult<CogsReclassRecreateView>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                if (!options.ClearingEnabled) throw new Abort(ConfigStatus.Conflict, "clearing_not_enabled");
                var doc = await CommercialDocumentService.LoadForUpdateInWorkAsync(work, documentId, ct) ?? throw new Abort(ConfigStatus.NotFound, "document_not_found");
                if (doc.Status != CommercialStatus.Approved) throw new Abort(ConfigStatus.Conflict, "document_not_approved");
                int attempt; Guid previous, recVersion, recCogs, recHolder;
                await using (var q = new NpgsqlCommand($"SELECT {AER.Attempt}, {AER.JournalEntryId}, {AER.MappingVersionId}, {AER.CogsAccountId}, {AER.HolderAccountId} FROM {AER.Table} WHERE {AER.DocumentId} = @d AND {AER.EventKind} = 1 ORDER BY {AER.Attempt} DESC LIMIT 1", work.Connection, work.Transaction))
                {
                    q.Parameters.AddWithValue("d", documentId);
                    await using var r = await q.ExecuteReaderAsync(ct);
                    if (!await r.ReadAsync(ct)) throw new Abort(ConfigStatus.Conflict, "no_reclass_record");
                    attempt = r.GetInt32(0); previous = r.GetGuid(1); recVersion = r.GetGuid(2); recCogs = r.GetGuid(3); recHolder = r.GetGuid(4);
                }
                if (expectedAttempt != attempt) throw new Abort(ConfigStatus.PreconditionFailed, "stale_attempt", attempt);
                short status;
                await using (var l = new NpgsqlCommand($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.Id} = @j FOR UPDATE", work.Connection, work.Transaction))
                {
                    l.Parameters.AddWithValue("j", previous);
                    status = (short)(await l.ExecuteScalarAsync(ct) ?? throw new Abort(ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent));
                }
                if (status == 5) throw new Abort(ConfigStatus.Conflict, "reclass_reversed");
                if (status != 6) throw new Abort(ConfigStatus.Conflict, "reclass_not_cancelled");
                var outcome = await CogsReclassWriter.WriteAsync(work, journal, new RecordedCogsFactsReader(reader, recVersion, recCogs, recHolder), doc, doc.DocType, actor, attempt + 1, CommercialAccountingAuditEvents.CogsReclassRecreated, $"cost of goods sold reclassification re-created previous={previous:N}", ct);
                if (outcome.Refusal is { } refused) throw new Abort(ConfigStatus.Conflict, refused.Code!);
                if (!outcome.Wrote) throw new Abort(ConfigStatus.Conflict, "nothing_to_recreate");
                return new CogsReclassRecreateView(documentId, attempt + 1, outcome.JournalId, previous);
            }, ct));
        }
        catch (Abort a) { return a.To<CogsReclassRecreateView>(); }
        catch (JournalService.Abort a) { return a.To<CogsReclassRecreateView>(); }
        catch (RecordedCogsFactsReader.Changed) { return ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.Conflict, "recorded_event_changed"); }
        // L-3 of the review: a lost race or deadlock is retryable (nothing was written), never a 500; trigger and unique refusals keep a stable, fail-closed code
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.LockNotAvailable) { return ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.Conflict, "recreate_retry"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.Conflict, ex.MessageText.Contains("previous attempt is cancelled", StringComparison.Ordinal) ? "reclass_not_cancelled" : CommercialAccountingEffectCodes.EffectInconsistent); }
    }
}

/// <summary>Authorized entry point: the company-scoped <c>company.commercialaccounting.recreate</c> ONLY (independent of view, configure, approve, journal and posting permissions; in no preset role, owner decision P1-2 of D-471).</summary>
public sealed class CogsReclassRecreateManagementService(AccessService access, CogsReclassRecreateService service)
{
    public async Task<ConfigResult<CogsReclassRecreateView>> RecreateAsync(Guid user, Guid company, Guid documentId, long? expectedAttempt, CancellationToken ct = default) =>
        await access.IsAllowedAsync(user, company, PermissionCatalog.Codes.CommercialAccountingRecreate, ScopeTarget.Company, ct)
            ? await service.RecreateAsync(user, company, documentId, expectedAttempt, ct)
            : ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.Forbidden, "forbidden");
}
