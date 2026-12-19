namespace Hasm.Infrastructure.Purchasing;

/// <summary>One earlier return of the original line, as recorded on an authoritative linked row of the company: which pool it consumed (<see cref="ReturnTarget"/>), its quantity, amount and tax (share for an uninvoiced return).</summary>
public sealed record EarlierReturnRow(Guid ReturnDocumentId, Guid OriginalDocumentId, int OriginalLineNo, ReturnTarget Pool, decimal Quantity, decimal Amount, decimal Tax);

/// <summary>
/// The company-scoped lineage answer for one original line. <see cref="Authoritative"/> is true only when the source can vouch that <see cref="Rows"/> is the COMPLETE set of earlier returns (an empty complete set is the genuine first return);
/// a stale, partial or absent lineage is reported as not authoritative (or null) and is never read as "no earlier returns".
/// </summary>
public sealed record ReturnLineageFacts(bool Authoritative, IReadOnlyList<EarlierReturnRow> Rows);

public interface IReturnLineageRows
{
    Task<ReturnLineageFacts?> ReadAsync(Guid companyId, Guid originalDocumentId, int originalLineNo, CancellationToken ct);
}

/// <summary>The cumulative earlier-return figures of the two pools of one original line (the series of <see cref="PurchaseReturnOriginal"/>).</summary>
public sealed record Master2ReturnedFigures(decimal ReturnedUninvoicedQuantity, decimal ReturnedUninvoicedAmount, decimal ReturnedUninvoicedTaxShare, decimal ReturnedInvoicedQuantity, decimal ReturnedInvoicedAmount, decimal ReturnedInvoicedTax);

public sealed record Master2ReturnLineageResult(Master2ReturnedFigures? Figures, string? RefusalCode)
{
    public bool Refused => RefusalCode is not null;
}

/// <summary>
/// M2-PUR-04: ASYNCHRONOUS prefetch of the cumulative earlier-returned quantities and amounts of one original line, summed ONLY from authoritative linked rows of the company (no new link kind, no synthetic balance). A lineage the source cannot vouch for
/// (absent, stale or partial) refuses; a row that belongs to another line, repeats a return, or carries a negative figure refuses; the figures are reproducible from the stored rows (partial then final return series). INERT.
/// </summary>
public sealed class Master2PurchaseReturnLineageLoader(IReturnLineageRows rows)
{
    public const string RequestInvalid = "return_lineage_request_invalid";
    public const string StaleOrAbsent = "return_lineage_stale_or_absent";
    public const string SourceUnreadable = "return_lineage_source_unreadable";
    public const string RowInvalid = "return_lineage_row_invalid";

    public async Task<Master2ReturnLineageResult> LoadAsync(Guid companyId, Guid originalDocumentId, int originalLineNo, CancellationToken ct)
    {
        if (companyId == Guid.Empty || originalDocumentId == Guid.Empty || originalLineNo < 1) return new(null, RequestInvalid);
        ReturnLineageFacts? facts;
        try { facts = await rows.ReadAsync(companyId, originalDocumentId, originalLineNo, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return new(null, SourceUnreadable); }
        if (facts is null || !facts.Authoritative || facts.Rows is null) return new(null, StaleOrAbsent);

        decimal uq = 0m, ua = 0m, ut = 0m, iq = 0m, ia = 0m, it = 0m;
        var seen = new HashSet<(Guid, ReturnTarget)>();
        foreach (var r in facts.Rows)
        {
            if (r is null || r.ReturnDocumentId == Guid.Empty || r.OriginalDocumentId != originalDocumentId || r.OriginalLineNo != originalLineNo
                || !Enum.IsDefined(r.Pool) || r.Quantity <= 0m || r.Amount < 0m || r.Tax < 0m || !seen.Add((r.ReturnDocumentId, r.Pool))) return new(null, RowInvalid);
            if (r.Pool == ReturnTarget.Uninvoiced) { uq += r.Quantity; ua += r.Amount; ut += r.Tax; }
            else { iq += r.Quantity; ia += r.Amount; it += r.Tax; }
        }
        return new(new Master2ReturnedFigures(uq, ua, ut, iq, ia, it), null);
    }
}
