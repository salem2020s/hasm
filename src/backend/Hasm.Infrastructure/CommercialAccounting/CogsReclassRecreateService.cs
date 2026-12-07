using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>The result of a re-creation: the new attempt number (the revision of the record), the new Draft journal and the cancelled journal it replaces.</summary>
public sealed record CogsReclassRecreateView(Guid DocumentId, int Attempt, Guid JournalEntryId, Guid PreviousJournalEntryId);

/// <summary>
/// The manual RE-CREATION of a cancelled cost of goods sold reclassification journal (Phase 3.13 S4d3-5j, plan OQ-7 of D-336, owner decision P1-2 of D-471; no migration). Never automatic. NO authorization here by design: <see cref="CogsReclassRecreateManagementService"/> wraps it.
/// One company transaction: the document row FOR UPDATE first (the 0052 attempt guard locks the same row), then the latest record attempt is read; it must equal the attempt the caller saw (optimistic concurrency), its journal row is locked FOR UPDATE (a concurrent manual journal
/// action on it serialises) and must be CANCELLED (a Reversed journal keeps its key and is never re-created; a Draft, Approved or Posted one needs no re-creation). Then EVERY check of the original reclassification is re-run on the live facts by the shared <see cref="CogsReclassWriter"/> (judge, planner, period gate),
/// a new DRAFT journal is created under the freed key, attempt n+1 of the record is written and the audit event 2318 is appended; any refusal aborts the whole transaction. A second call with the same expected attempt finds attempt n+1 and is refused as stale; with the new attempt it finds a
/// live journal and is refused: the unique key and the 0052 attempt guard are the database backstop of a race. Fail closed when the clearing flag is off (production). The new journal is posted through the ordinary workflow and its posting guard.
/// </summary>
public sealed class CogsReclassRecreateService(CompanyAuditedTransactions transactions, JournalService journal, ICogsReclassFactsReader reader, CommercialClearingOptions options)
{
    private sealed class Abort(ConfigStatus status, string code, long? revision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => ConfigResult<T>.Fail(status, code, revision);
    }

    public async Task<ConfigResult<CogsReclassRecreateView>> RecreateAsync(Guid actor, Guid companyId, Guid documentId, long? expectedAttempt, CancellationToken ct = default)
    {
        if (expectedAttempt is null) return ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.PreconditionRequired, "if_match_required");
        try
        {
            return ConfigResult<CogsReclassRecreateView>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                if (!options.ClearingEnabled) throw new Abort(ConfigStatus.Conflict, "clearing_not_enabled");
                var doc = await CommercialDocumentService.LoadForUpdateInWorkAsync(work, documentId, ct) ?? throw new Abort(ConfigStatus.NotFound, "document_not_found");
                if (doc.Status != CommercialStatus.Approved) throw new Abort(ConfigStatus.Conflict, "document_not_approved");
                int attempt; Guid previous;
                await using (var q = new NpgsqlCommand($"SELECT {AER.Attempt}, {AER.JournalEntryId} FROM {AER.Table} WHERE {AER.DocumentId} = @d AND {AER.EventKind} = 1 ORDER BY {AER.Attempt} DESC LIMIT 1", work.Connection, work.Transaction))
                {
                    q.Parameters.AddWithValue("d", documentId);
                    await using var r = await q.ExecuteReaderAsync(ct);
                    if (!await r.ReadAsync(ct)) throw new Abort(ConfigStatus.Conflict, "no_reclass_record");
                    attempt = r.GetInt32(0); previous = r.GetGuid(1);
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
                var outcome = await CogsReclassWriter.WriteAsync(work, journal, reader, doc, doc.DocType, actor, attempt + 1, CommercialAccountingAuditEvents.CogsReclassRecreated, $"cost of goods sold reclassification re-created previous={previous:N}", ct);
                if (outcome.Refusal is { } refused) throw new Abort(ConfigStatus.Conflict, refused.Code!);
                if (!outcome.Wrote) throw new Abort(ConfigStatus.Conflict, "nothing_to_recreate");
                return new CogsReclassRecreateView(documentId, attempt + 1, outcome.JournalId, previous);
            }, ct));
        }
        catch (Abort a) { return a.To<CogsReclassRecreateView>(); }
        catch (JournalService.Abort a) { return a.To<CogsReclassRecreateView>(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException || ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent); }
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
