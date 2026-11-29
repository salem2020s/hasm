using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Inventory;

/// <summary>
/// In-work (ambient-transaction) entries of the stock document life cycle (Phase 3.13 S3-0): create, submit and approve INSIDE a company transaction supplied by the caller (a commercial-document approval
/// executes its stock document in the SAME transaction), the same refactor pattern as <see cref="StockPostingService.PostInWorkAsync"/>. Validation, locks, revision fence, fiscal-period gate, number issue at approval,
/// history and audit are exactly those of the public <c>CreateAsync/SubmitAsync/ApproveAsync</c> (the same code, only the transaction owner differs). The caller owns the commit; nothing is committed here.
/// No authorization here: the caller authorizes. Refusals are thrown as <see cref="Abort"/> (the caller maps or lets them abort its transaction).
/// <para><b>Atomic on its own:</b> each call runs under a SAVEPOINT; on any exception the savepoint is rolled back (undoing every write, the number issued, the history row and the audit receipts of the failed attempt)
/// and the exception is rethrown. If that cleanup itself fails the work is poisoned and never commits.</para>
/// <para><b>Lock order (deadlock avoidance):</b> each entry first takes the company's branch-change advisory lock (<c>CompanyBranchService.LockKey1/LockKey2</c>), then row locks on the document, and the audit stream lock
/// last. The advisory lock is taken BEFORE the savepoint (so a refusal never releases it) and is re-entrant inside one transaction. A caller that already holds row locks of its own must call EARLY or take that advisory
/// lock FIRST; taking its row locks first and the advisory lock afterwards inverts the order against a concurrent posting or branch change and can deadlock (PostgreSQL 40P01).</para>
/// </summary>
public sealed partial class StockDocumentService
{
    /// <summary>Creates a draft stock document inside the caller's transaction. Invalid input is refused with an <see cref="Abort"/> of status Invalid (<c>validation_failed</c>).</summary>
    internal Task<StockDocumentView> CreateInWorkAsync(CompanyAuditedWork work, Guid actor, StockDocumentInput? input, CancellationToken ct = default) =>
        InWorkAsync(work, "create", async () =>
        {
            if (!StockDocumentValidation.TryNormalize(input, null, out var h, out var lines, out var errors)) throw new Abort(ConfigStatus.Invalid, "validation_failed", errors);
            return await CreateCoreAsync(work, actor, h, lines, ct);
        }, ct);

    /// <summary>Draft to submitted inside the caller's transaction, fenced by <paramref name="expectedRevision"/>.</summary>
    internal Task<StockDocumentView> SubmitInWorkAsync(CompanyAuditedWork work, Guid actor, Guid id, long expectedRevision, CancellationToken ct = default) =>
        InWorkAsync(work, "submit", () => TransitionCoreAsync(work, id, expectedRevision, StockDocStatus.Draft, (w, cur) => SubmitBodyAsync(w, actor, id, cur, ct), ct), ct);

    /// <summary>Submitted to approved inside the caller's transaction by someone other than the submitter; issues the official number in this transaction.</summary>
    internal Task<StockDocumentView> ApproveInWorkAsync(CompanyAuditedWork work, Guid actor, Guid id, long expectedRevision, CancellationToken ct = default) =>
        InWorkAsync(work, "approve", () => TransitionCoreAsync(work, id, expectedRevision, StockDocStatus.Submitted, (w, cur) => ApproveBodyAsync(w, actor, id, cur, ct), ct), ct);

    private async Task<T> InWorkAsync<T>(CompanyAuditedWork work, string tag, Func<Task<T>> body, CancellationToken ct)
    {
        try { await LockBranchChangesAsync(work, ct); }                                 // first lock, outside the savepoint: rolling a savepoint back would release it
        catch
        {
            // a failed lock statement (lock_timeout 55P03, deadlock 40P01, cancellation) leaves the ambient transaction aborted and there is no savepoint to roll back to:
            // a caller that catches this and carries on would otherwise "commit" a transaction PostgreSQL silently rolled back (lost audit event, anchor ahead of the stream)
            work.Poison();
            throw;
        }
        var savepoint = $"hasm_stockdoc_{tag}_inwork_" + Guid.NewGuid().ToString("N");  // unique, so nested or repeated calls in one transaction never clash
        var mark = work.ReceiptMark;
        AuditTouchedMark touchedMark;
        try
        {
            // M-1 of the delta confirmation: these two statements also run outside the savepoint; a failure (cancellation, statement_timeout) aborts the ambient transaction with nothing to roll back to,
            // so the work is poisoned exactly as for the lock above: the caller's commit refuses instead of "succeeding" on a transaction PostgreSQL rolled back
            if (work.CleanupProbe is { } p1) await p1("touched");
            touchedMark = await work.TouchedMarkAsync(ct);
            if (work.CleanupProbe is { } p2) await p2("savepoint");
            await work.Transaction.SaveAsync(savepoint, ct);
        }
        catch
        {
            work.Poison();
            throw;
        }
        try
        {
            var view = await body();
            await work.Transaction.ReleaseAsync(savepoint, ct);
            return view;
        }
        catch
        {
            work.InvalidateTouched();                                                  // first, and it cannot fail: the next audit append re-runs the full first-touch check
            try
            {
                if (work.CleanupProbe is { } probe) await probe("rollback");
                await work.Transaction.RollbackAsync(savepoint, CancellationToken.None);
                work.DiscardReceiptsSince(mark);
                if (work.CleanupProbe is { } probe2) await probe2("restore");
                await work.RestoreTouchedAsync(touchedMark, CancellationToken.None);
            }
            catch (Exception) { work.Poison(); }                                       // the cleanup failed: partial effects may remain, so the work must never commit
            throw;
        }
    }
}
