namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the clearing date rule (owner decision E-5, D-605). Persisted nowhere; part of the future API contract.</summary>
public static class ClearingDateRefusal
{
    /// <summary>The clearing journal would be dated before the linked receipt recognition journal (E-5): refused.</summary>
    public const string ClearingBeforeReceiptRecognition = "clearing_before_receipt_recognition";
    /// <summary>The fiscal period of the clearing journal is earlier than the period of the receipt recognition journal.</summary>
    public const string ClearingPeriodBeforeReceiptPeriod = "clearing_period_before_receipt_period";
    /// <summary>The period of the clearing journal is closed or locked: the clearing is never posted into it and no period is reopened automatically.</summary>
    public const string ClearingPeriodNotOpen = "clearing_period_not_open";
    /// <summary>No receipt recognition journal date is known for a cleared receipt: fail closed, a missing date is never treated as "early enough".</summary>
    public const string ReceiptRecognitionUnknown = "receipt_recognition_unknown";
    /// <summary>The clearing date is not inside the period the caller named: refused (a stable code, never an exception).</summary>
    public const string ClearingDateOutsidePeriod = "clearing_date_outside_period";
}

/// <summary>A fiscal period as the date rule needs it (start and end date inclusive, open for posting or not).</summary>
public sealed record ClearingPeriod(DateOnly Start, DateOnly End, bool Open)
{
    public bool Contains(DateOnly d) => d >= Start && d <= End;
}

/// <summary>The effective accounting date and period of the journal that recognised a receipt (Dr inventory, Cr GRNI). <c>null</c> facts mean the date could not be read.</summary>
public sealed record ReceiptRecognitionFact(Guid ReceiptDocumentId, DateOnly? EffectiveDate, ClearingPeriod? Period);

public sealed record ClearingDateResult(string? RefusalCode, Guid? RefusedReceiptDocumentId)
{
    public bool Accepted => RefusalCode is null;
    public static ClearingDateResult Ok { get; } = new(null, null);
    public static ClearingDateResult Refuse(string code, Guid receipt) => new(code, receipt);
}

/// <summary>
/// The E-5 date rule (owner directive 2026-12-13, D-605), for the RECEIPT-MATCHED GRNI clearing path ONLY: the clearing journal is never posted before the effective accounting date or period of the linked receipt recognition journal.
/// Same date is accepted; an earlier date or an earlier period is refused; a later date in a later open period (cross-period) is accepted; a closed or locked clearing period is refused (never reopened here). The ORIGINAL supplier invoice date is a
/// separate fact and is deliberately NOT an input: it never changes the posting date test. This is NOT a prohibition of early invoices, advances or goods in transit (those need their own evidence-backed paths and are not modelled).
/// Pure and INERT: no caller, no persistence; the SQL draft does not carry this rule because no sealed link from a receipt line to its recognition journal exists (see the owner request document).
/// </summary>
public static class ClearingDatePolicy
{
    public static ClearingDateResult Evaluate(DateOnly clearingDate, ClearingPeriod clearingPeriod, IReadOnlyList<ReceiptRecognitionFact> receipts)
    {
        if (!clearingPeriod.Contains(clearingDate)) return ClearingDateResult.Refuse(ClearingDateRefusal.ClearingDateOutsidePeriod, Guid.Empty);
        foreach (var r in receipts.OrderBy(x => x.ReceiptDocumentId))
        {
            if (r.EffectiveDate is null || r.Period is null) return ClearingDateResult.Refuse(ClearingDateRefusal.ReceiptRecognitionUnknown, r.ReceiptDocumentId);
            if (clearingDate < r.EffectiveDate.Value) return ClearingDateResult.Refuse(ClearingDateRefusal.ClearingBeforeReceiptRecognition, r.ReceiptDocumentId);
            if (clearingPeriod.Start < r.Period.Start) return ClearingDateResult.Refuse(ClearingDateRefusal.ClearingPeriodBeforeReceiptPeriod, r.ReceiptDocumentId);
        }
        if (!clearingPeriod.Open) return ClearingDateResult.Refuse(ClearingDateRefusal.ClearingPeriodNotOpen, receipts.Count > 0 ? receipts[0].ReceiptDocumentId : Guid.Empty);
        return ClearingDateResult.Ok;
    }
}
