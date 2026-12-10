using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.PurchaseAccounting;

/// <summary>
/// Business-audit event types of the purchase accounting mapping (Phase 3.15 S4a, D-313 Q-P1 A). Persisted, never renumbered, unique across every <c>*AuditEvents</c> class. Range 2320-2329 is reserved for it (2310-2318 commercial
/// accounting mapping). The detail carries identifiers and counts only, never the free texts.
/// </summary>
public static class PurchaseMappingAuditEvents
{
    public const short Drafted = 2320;
    public const short Edited = 2321;
    public const short Submitted = 2322;
    /// <summary>The approval of a version; its SubjectId is the id of the approved version row (the append-only table's guard looks the event up by that).</summary>
    public const short Approved = 2323;
    public const short Rejected = 2324;
    public const short Cancelled = 2325;
}

/// <summary>Status of a purchase mapping draft (the persisted value).</summary>
public enum PurchaseMappingDraftStatus : short { Draft = 1, Submitted = 2, Approved = 3, Rejected = 4, Cancelled = 5 }

/// <summary>
/// The closed set of tax recoverability declarations the mapping stores (D-258 LQ-12, plan section 6, Q-P5): 1 fully recoverable (an input tax account is required), 2 zero-rated or exempt (no account). A non-recoverable (3) or partly
/// recoverable (4) declaration is REFUSED with <c>tax_recoverability_not_supported</c> until a recoverability model is designed and reviewed; tax is never capitalized by this slice.
/// </summary>
public static class TaxRecoverability
{
    public const int FullyRecoverable = 1, ZeroRatedOrExempt = 2, NonRecoverable = 3, PartlyRecoverable = 4;
}

/// <summary>One tax declaration of the company: the tax definition, its recoverability and, when fully recoverable, the input tax account.</summary>
public sealed record PurchaseTaxDeclarationInput(Guid? TaxId, int Recoverability, Guid? InputTaxAccountId);

public sealed record PurchaseMappingDraftInput(string? Note, Guid? GrniAccountId, Guid? ReturnClearingAccountId, Guid? ChargeClearingAccountId, IReadOnlyList<PurchaseTaxDeclarationInput>? Taxes);

public sealed record PurchaseTaxDeclarationView(Guid TaxId, int Recoverability, Guid? InputTaxAccountId);

public sealed record PurchaseMappingDraftView(Guid Id, PurchaseMappingDraftStatus Status, long Revision, string? Note, Guid GrniAccountId, Guid? ReturnClearingAccountId, Guid? ChargeClearingAccountId, Guid CreatedBy,
    DateTimeOffset CreatedAtUtc, Guid LastEditedBy, DateTimeOffset UpdatedAtUtc, Guid? SubmittedBy, DateTimeOffset? SubmittedAtUtc, Guid? DecidedBy, DateTimeOffset? DecidedAtUtc, string? DecisionReason,
    IReadOnlyList<PurchaseTaxDeclarationView> Taxes);

public sealed record PurchaseMappingVersionView(Guid Id, int Version, Guid DraftId, string? Note, Guid GrniAccountId, Guid? ReturnClearingAccountId, Guid? ChargeClearingAccountId, Guid CreatedBy, Guid LastEditedBy,
    Guid SubmittedBy, DateTimeOffset SubmittedAtUtc, Guid ApprovedBy, DateTimeOffset ApprovedAtUtc, string ContentHash, IReadOnlyList<PurchaseTaxDeclarationView> Taxes);

/// <summary>
/// The content hash of an approved purchase mapping version: SHA-256 (lower-case hex) over the version number, the note (prefixed by its UTF-8 byte length, or "-"), the three header accounts ("-" for an absent one) and the tax
/// declarations ordered by tax id text (ordinal), each "taxId,recoverability,account|-" and joined by ";" (empty when none). PostgreSQL recomputes the SAME text at commit (deferred trigger) and refuses a version whose hash differs.
/// </summary>
public static class PurchaseAccountingHash
{
    private static string Opt(Guid? g) => g is { } v ? v.ToString("D") : "-";

    public static string TaxText(PurchaseTaxDeclarationView t) => string.Join(",", t.TaxId.ToString("D"), t.Recoverability, Opt(t.InputTaxAccountId));

    public static string Compute(int version, string? note, Guid grni, Guid? returnClearing, Guid? chargeClearing, IEnumerable<PurchaseTaxDeclarationView> taxes)
    {
        var n = note is null ? "-" : Encoding.UTF8.GetByteCount(note) + ":" + note;
        var header = $"{grni:D},{Opt(returnClearing)},{Opt(chargeClearing)}";
        var text = $"{version}|{n}|{header}|{string.Join(";", taxes.OrderBy(t => t.TaxId.ToString("D"), StringComparer.Ordinal).Select(TaxText))}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
