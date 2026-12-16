using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// ONE read session of one company on ONE connection and transaction (opened by the caller's composition, which owns the connection; this file touches no database API). It supplies the keys of the company's approved receipt lines and the
/// clearing-register reader (<see cref="IClearingFactsReader"/>, e.g. <c>SqlSupplierInvoiceClearingReader</c> over the session's connection and transaction). Read only.
/// </summary>
public interface IGrniReadSession : IAsyncDisposable
{
    IClearingFactsReader ClearingReader { get; }
    Task<IReadOnlyList<(Guid ReceiptDocumentId, int LineNo)>> ReceiptLineKeysAsync(CancellationToken ct);
}

/// <summary>
/// A read session that can also read the company trial balance on the SAME connection and transaction (M-04). Wiring preconditions (R-M2-02): the session's transaction MUST run at REPEATABLE READ (or stronger) so the register reads and the ledger read share one snapshot, and the <c>companyId</c> passed to <see cref="TrialBalanceAsync"/> MUST equal the session's own company (the implementation refuses any other). The composition implements it over <c>LedgerReportService.TrialBalanceAsync(connection, transaction, scope, includeZero, ct)</c>.
/// </summary>
public interface IGrniLedgerReadSession : IGrniReadSession
{
    Task<TrialBalanceView> TrialBalanceAsync(Guid companyId, ReportScope scope, bool includeZero, CancellationToken ct);
}

public interface IGrniReadSessionFactory
{
    Task<IGrniReadSession> BeginAsync(Guid companyId, CancellationToken ct);
}

/// <summary>A fact with no authoritative reader or an unreadable source: the whole read refuses (the read port has no partial answer).</summary>
public sealed class Master2GrniReadRefusedException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <summary>
/// M2-PUR-01b: <see cref="IGrniReadSource"/> composing the receipt lines with their retained valuation, the cleared and returned quantities and amounts of the clearing register (one session: one connection and transaction) and the ledger facts of
/// <see cref="Master2GrniLedgerFactsReader"/> into ONE read per company. Nothing is zeroed, inferred or omitted: a receipt key without a register fact, a foreign or unexpected fact, an unreadable source or a ledger fact that cannot be read refuses the whole read with a stable code
/// (<see cref="Master2GrniReadRefusedException"/>; <see cref="TryReadAsync"/> returns the code instead). When the session implements <see cref="IGrniLedgerReadSession"/> the ledger facts are read on the session's connection and transaction; otherwise the existing company-scoped report read is used on its own connection (not snapshot-consistent). Company-bound, read only, INERT.
/// </summary>
/// <summary>The company's business date (its local calendar date) for the GRNI as-of date (L-05); null means "not known" and the UTC date is used.</summary>
public delegate DateOnly? GrniBusinessDate(Guid companyId);

public sealed class Master2GrniReadAdapter(IGrniReadSessionFactory sessions, Master2GrniLedgerFactsReader ledger, TimeProvider? clock = null, GrniBusinessDate? businessDate = null) : IGrniReadSource
{
    public const string RequestInvalid = "grni_read_request_invalid";
    public const string SourceUnreadable = "grni_read_source_unreadable";
    public const string ReceiptFactMissing = "grni_receipt_fact_missing";
    public const string ReceiptFactUnexpected = "grni_receipt_fact_unexpected";
    public const string ReceiptFactDuplicate = "grni_receipt_fact_duplicate";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<GrniReadFacts> ReadAsync(Guid companyId, CancellationToken ct = default)
    {
        var (facts, code) = await TryReadAsync(companyId, ct);
        return facts ?? throw new Master2GrniReadRefusedException(code!);
    }

    public async Task<(GrniReadFacts? Facts, string? RefusalCode)> TryReadAsync(Guid companyId, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty) return (null, RequestInvalid);
        IReadOnlyList<GrniReceiptLine> lines;
        Master2GrniLedgerFactsResult? ledgerFacts = null;
        var asOf = businessDate?.Invoke(companyId) ?? DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        IGrniReadSession session;
        try { session = await sessions.BeginAsync(companyId, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return (null, SourceUnreadable); }
        await using (session)
        {
            try
            {
                var keys = (await session.ReceiptLineKeysAsync(ct)).Distinct().ToList();
                var read = session.ClearingReader.ReadReceiptFacts(keys);
                if (read is null) return (null, SourceUnreadable);
                var expected = keys.ToHashSet();
                var seen = new HashSet<(Guid, int)>();
                var mapped = new List<GrniReceiptLine>(read.Count);
                foreach (var f in read)
                {
                    if (!expected.Contains((f.ReceiptDocumentId, f.LineNo))) return (null, ReceiptFactUnexpected);
                    if (!seen.Add((f.ReceiptDocumentId, f.LineNo))) return (null, ReceiptFactDuplicate);
                    mapped.Add(new GrniReceiptLine(f.ReceiptDocumentId, f.LineNo, f.SupplierId, f.CurrencyCode, f.QuantityReceived, f.RetainedValuation, f.QuantityAlreadyCleared, f.AmountAlreadyCleared, f.QuantityReturned, f.AmountReturned));
                }
                if (seen.Count != expected.Count) return (null, ReceiptFactMissing);   // a receipt line without an authoritative register fact is never omitted or zeroed
                lines = mapped;
                // M-04: a session that can read the ledger does so INSIDE its own transaction, so register and ledger figures share one snapshot
                if (session is IGrniLedgerReadSession ledgerSession)
                    ledgerFacts = await ledger.ReadAsync(companyId, asOf, (c, scope, zero, token) => ledgerSession.TrialBalanceAsync(c, scope, zero, token), ct);
            }
            catch (OperationCanceledException) { throw; }
            catch { return (null, SourceUnreadable); }
        }

        // a session without the ledger seam falls back to the existing report read on its own connection (NOT snapshot-consistent; the production composition must supply IGrniLedgerReadSession before R-M2-02 wiring)
        ledgerFacts ??= await ledger.ReadAsync(companyId, asOf, ct);
        if (!ledgerFacts.IsOk) return (null, ledgerFacts.RefusalCode);
        return (new GrniReadFacts(lines, ledgerFacts.Facts!.LedgerBalanceCreditPositive, ledgerFacts.Facts.PendingPurchaseAccountingEntries), null);
    }
}
