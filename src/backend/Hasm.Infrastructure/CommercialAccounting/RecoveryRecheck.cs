using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>The recheck result (design 5.1): the dry-run outcome that was observed and the classification derived from it. Valid only for the facts read in the recheck transaction.</summary>
public sealed record RecoveryRecheckResult(RecoveryDryRunKind DryRun, string? DryRunCode, RecoveryClassification Classification);

/// <summary>
/// Phase 3.13 S4d-8 slice R2 (docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md 5.1; decision D-555, reworked after the independent review of batch 1). INERT: nothing calls it before R3, and production registers no accounting effect, so it answers "no effect" for every type. It adds no accounting rule: it re-enters the SAME registered
/// <see cref="ICommercialAccountingEffect"/> (never a copy of its logic) in a NORMAL company transaction that is ALWAYS rolled back (<c>RollbackAsync</c> in a finally, the sources contain no commit and no audited-transaction wrapper), so every refusal the real effect can produce (judge, planner, period gate, journal service validation such as an inactive account, unique key)
/// is produced here by the real code, and WouldPost means "the real effect would have created its journal or record": it returned a non-replayed Journaled or ZeroValueRecorded result before the rollback. A READ ONLY transaction was REJECTED: PostgreSQL raises 25006 for FOR SHARE / FOR UPDATE too, and the effects take the period row FOR SHARE before their period verdict, so a closed period would have been reported as WouldPost.
/// Consequences, stated honestly: the effect WRITES (journal, lines, records, audit event, within the transaction) and takes row locks (period FOR SHARE, key and stream locks) until the rollback; none of it survives (no commit, no anchoring: that happens only in the audited-transaction commit path this class never calls). The only residue of a rolled-back transaction are consumed sequence values (journal and record ids are Guids; no gapless number is issued by these effects, numbers are issued at posting/approval),
/// pinned by the integration tests (byte-identical state, no locks left). A lock timeout (<c>lock_timeout</c> 5 s) or deadlock surfaces as the PostgreSQL exception for R3 to map to <c>recovery_busy</c>. The caller (R3) supplies the S4b derived reason and the typed sealed quote (<see cref="SealedQuoteReader"/>). Permission and company scope are the caller's, as for the S4b report.
/// </summary>
public sealed class RecoveryRecheck(CompanyDatabaseResolver resolver, AuditTrail trail, TimeProvider clock, ICommercialAccountingEffectRegistry registry)
{
    public async Task<RecoveryRecheckResult> RecheckAsync(Guid companyId, CommercialDocumentView document, SealedAccountingQuote quote, string? derivedReason, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(quote);
        // design 5.2 precondition 1 (also the gate of the recheck): only an Approved document of a registered type is ever classified; anything else is not applicable and never reaches the effect
        if (document.Status != CommercialStatus.Approved) return NotApplicable(derivedReason);
        var effect = registry.EffectOf(document.DocType);
        if (effect is null) return Result(RecoveryDryRunKind.NoEffect, null, derivedReason, false);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            await using (var lt = new NpgsqlCommand("SET LOCAL lock_timeout = '5s'", conn, tx)) await lt.ExecuteNonQueryAsync(ct);   // a held lock fails the recheck instead of waiting for ever
            var work = new CompanyAuditedWork(companyId, conn, tx, trail, clock);
            var reversed = await KeyJournalReversedAsync(conn, tx, document.Id, ct);
            var applied = await effect.ApplyAsync(work, document, quote, document.ApprovedBy ?? Guid.Empty, ct);
            return applied.Kind switch
            {
                AccountingEffectKind.None => Result(RecoveryDryRunKind.NoEffect, null, derivedReason, reversed),
                AccountingEffectKind.Pending => Result(RecoveryDryRunKind.Pending, applied.Code, derivedReason, reversed),
                AccountingEffectKind.Refused => Result(RecoveryDryRunKind.Refused, applied.Code, derivedReason, reversed),
                AccountingEffectKind.Journaled or AccountingEffectKind.ZeroValueRecorded => Result(applied.Replayed ? RecoveryDryRunKind.AlreadyExists : RecoveryDryRunKind.WouldPost, null, derivedReason, reversed),
                _ => throw new InvalidOperationException("Unknown accounting effect outcome."),
            };
        }
        finally { await tx.RollbackAsync(CancellationToken.None); }   // ALWAYS: nothing the effect wrote may survive; a failed rollback surfaces (the connection is then discarded)
    }

    private static RecoveryRecheckResult Result(RecoveryDryRunKind kind, string? code, string? derived, bool reversed) =>
        new(kind, code, RecoveryClassifier.Classify(new RecoveryProbe(derived, kind, code, reversed)));

    private static RecoveryRecheckResult NotApplicable(string? derived) =>
        new(RecoveryDryRunKind.NotRun, null, new RecoveryClassification(RecoveryClass.Unclassified, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable, derived));

    /// <summary>True when the journal that holds the revenue key is Reversed (a Reversed journal keeps the key, D-327; Cancelled frees it).</summary>
    private static async Task<bool> KeyJournalReversedAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid documentId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.SourceKey} = @k AND {JE.Status} <> {(short)JournalStatus.Cancelled}", conn, tx);
        q.Parameters.AddWithValue("k", CommercialAccountingEventKey.Of(documentId, CommercialAccountingEventKey.Revenue));
        return await q.ExecuteScalarAsync(ct) is short s && s == (short)JournalStatus.Reversed;
    }
}
