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
/// Phase 3.13 S4d-8 slice R2 (docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md 5.1): the READ-ONLY recheck. INERT: nothing calls it before R3 (the endpoint), and production registers no accounting effect, so it answers "no effect" for every type. It adds no accounting rule: it re-enters the SAME registered
/// <see cref="ICommercialAccountingEffect"/> (never a copy of its logic) inside a PostgreSQL <c>READ ONLY</c> transaction that is NEVER committed (always rolled back by disposal; the sources contain no commit), so the database itself refuses every write. The outcome maps to the R1 <see cref="RecoveryProbe"/> and <see cref="RecoveryClassifier"/>:
/// the effect's Pending and Refused outcomes are taken as returned; a replay (journal or live zero-value record) is AlreadyExists; the effect's first write is the journal INSERT, which comes only AFTER the judge, planner and period gate have passed (the journal service validates before it inserts), so the database refusal
/// <c>25006 read_only_sql_transaction</c> raised by ApplyAsync means "everything passed and the draft journal WOULD be created" = WouldPost. Valid for effects whose first write follows every judgment (the revenue effect; pinned by the integration tests). No audit event is written (a pure read), no lock beyond the shared row locks the effect itself takes.
/// The caller (R3) supplies the S4b derived reason (the candidate set) and the typed sealed quote; how the quote is rebuilt from the stored snapshots is an open point of the design (section 14, Q11). Permission and company scope are the caller's, as for the S4b report (<c>company.reconciliation.view</c>).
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
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);   // first statement of the transaction: the database refuses every write from here on
        var work = new CompanyAuditedWork(companyId, conn, tx, trail, clock);
        var reversed = await KeyJournalReversedAsync(conn, tx, document.Id, ct);
        AccountingEffectResult applied;
        try { applied = await effect.ApplyAsync(work, document, quote, document.ApprovedBy ?? Guid.Empty, ct); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ReadOnlySqlTransaction) { return Result(RecoveryDryRunKind.WouldPost, null, derivedReason, reversed); }
        // a Journaled non-replay or a recorded zero value would have WRITTEN: impossible in a read-only transaction; fail closed rather than guess
        return applied.Kind switch
        {
            AccountingEffectKind.None => Result(RecoveryDryRunKind.NoEffect, null, derivedReason, reversed),
            AccountingEffectKind.Pending => Result(RecoveryDryRunKind.Pending, applied.Code, derivedReason, reversed),
            AccountingEffectKind.Refused => Result(RecoveryDryRunKind.Refused, applied.Code, derivedReason, reversed),
            AccountingEffectKind.Journaled when applied.Replayed => Result(RecoveryDryRunKind.AlreadyExists, null, derivedReason, reversed),
            AccountingEffectKind.ZeroValueRecorded when applied.Replayed => Result(RecoveryDryRunKind.AlreadyExists, null, derivedReason, reversed),
            _ => throw new InvalidOperationException("The accounting effect reported a write inside a read-only recheck transaction."),
        };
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
