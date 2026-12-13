using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Receivables;

// Phase 3.17 slice R5 (docs/PHASE-3.17.md section 5, Q-R4 default): the CREDIT and DEBIT NOTE skeletons. DEFINITIONS ONLY, INERT: production registers NO note type (D-049; a test pins that no production composition names them); the types are used by the TEST
// composition only. A note is a document of role None (no stock, no ledger effect): there is NO journal, NO posting and NO cash effect (D-214 stays closed; the control-account effect belongs to Block B4). The note links to its original
// sales invoice (link kind Amends) and a credit note is capped by the remaining amount of the original (Q-R4 default). Pure rules, exact decimals.

public static class ReceivableNoteTypes
{
    public const string CreditNote = "credit_note";
    public const string DebitNote = "debit_note";
    public static IReadOnlyList<string> All { get; } = [CreditNote, DebitNote];
    public static bool IsNoteType(string? docType) => docType is not null && All.Contains(docType, StringComparer.Ordinal);
}

/// <summary>The note composition DEFINITIONS (TEST composition only). Both types are role None (no physical effect). The only link pairs: a sales invoice is amended by a credit note or a debit note. No purchase invoice type exists yet, so no payable-side note is defined.</summary>
public static class ReceivableNoteComposition
{
    public static IReadOnlyList<(string DocType, PhysicalRole Role)> Roles { get; } = [.. ReceivableNoteTypes.All.Select(t => (t, PhysicalRole.None))];

    public static IReadOnlyList<(string From, string To, CommercialLinkKind Kind)> LinkPairs { get; } =
    [
        (SalesDocumentTypes.SalesInvoice, ReceivableNoteTypes.CreditNote, CommercialLinkKind.Amends),
        (SalesDocumentTypes.SalesInvoice, ReceivableNoteTypes.DebitNote, CommercialLinkKind.Amends),
    ];
}

/// <summary>
/// The original document a note refers to: its type, status, party and currency, its open amount (R1: sealed gross total minus net allocations) and the total of the OTHER notes already issued against it that are not yet allocated (the caller
/// supplies it: allocated notes are already inside the open amount, so they are not counted twice).
/// </summary>
public sealed record NoteOriginal(string DocType, CommercialStatus Status, Guid PartyId, string Currency, decimal OpenAmount, decimal IssuedUnallocatedNotes);

public sealed record NoteDraft(string NoteType, Guid PartyId, string Currency, decimal Amount);

public static class NoteCapRule
{
    public const string OriginalMissing = "note_original_missing";
    public const string OriginalNotApproved = "note_original_not_approved";
    public const string OriginalTypeNotAllowed = "note_original_type_not_allowed";
    public const string TypeNotSupported = "note_type_not_supported";
    public const string PartyMismatch = "note_party_mismatch";
    public const string CurrencyMismatch = "note_currency_mismatch";
    public const string AmountInvalid = "note_amount_invalid";
    public const string OriginalInvalid = "note_original_invalid";
    public const string ExceedsRemaining = "note_exceeds_remaining";

    /// <summary>The remaining amount a credit note may still take: the open amount of the original minus the other notes issued and not yet allocated, never below zero.</summary>
    public static decimal Remaining(NoteOriginal original) => Math.Max(0m, original.OpenAmount - original.IssuedUnallocatedNotes);

    /// <summary>
    /// The refusal code, or null when the note is acceptable. Fail closed in this order: unsupported note type, missing original, original not a sales invoice, not approved, inconsistent original amounts, party and currency mismatch (the same party and the same
    /// currency, exact string match ignoring case: a cross-currency note is refused, no rate is applied), non-positive amount. A note (credit or debit) above the remaining amount is refused: the literal Q-R4 default has no credit/debit distinction (OPEN owner question; fail closed until answered).
    /// A partial note (amount below the remaining) is allowed, and the sum of notes is limited by the remaining amount at each issue.
    /// </summary>
    public static string? Check(NoteDraft note, NoteOriginal? original)
    {
        if (!ReceivableNoteTypes.IsNoteType(note.NoteType)) return TypeNotSupported;
        if (original is null) return OriginalMissing;
        if (original.DocType != SalesDocumentTypes.SalesInvoice) return OriginalTypeNotAllowed;
        if (original.Status != CommercialStatus.Approved) return OriginalNotApproved;
        if (original.OpenAmount < 0m || original.IssuedUnallocatedNotes < 0m) return OriginalInvalid;
        if (note.PartyId == Guid.Empty || note.PartyId != original.PartyId) return PartyMismatch;
        if (string.IsNullOrWhiteSpace(note.Currency) || string.IsNullOrWhiteSpace(original.Currency) || !string.Equals(note.Currency.Trim(), original.Currency.Trim(), StringComparison.OrdinalIgnoreCase)) return CurrencyMismatch;
        if (note.Amount <= 0m) return AmountInvalid;
        if (note.Amount > Remaining(original)) return ExceedsRemaining;   // PHASE-3.17 Q-R4 literal default: notes (credit AND debit) are capped by the original's remaining amount; OPEN owner question, fail closed meanwhile
        return null;
    }
}
