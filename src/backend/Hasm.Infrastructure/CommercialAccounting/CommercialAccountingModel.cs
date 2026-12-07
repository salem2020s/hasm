using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// Business-audit event types of the commercial accounting mapping (Phase 3.13 S4a, D-322). Persisted, never renumbered, unique across every <c>*AuditEvents</c> class. Range 2310-2319 is reserved for it
/// (2300-2305 flow mode policy). The detail carries identifiers and counts only, never the free texts.
/// </summary>
public static class CommercialAccountingAuditEvents
{
    public const short Drafted = 2310;
    public const short Edited = 2311;
    public const short Submitted = 2312;
    /// <summary>The approval of a version; its SubjectId is the id of the approved version row (the append-only table's guard looks the event up by that).</summary>
    public const short Approved = 2313;
    public const short Rejected = 2314;
    public const short Cancelled = 2315;
    /// <summary>S4d-6d (addendum 5.2): a legitimate zero-value unbilled reconciliation was RECORDED without a journal (outcome 2 record); the detail names the document, the event kind, the outcome and the reason code. SubjectId is the document.</summary>
    public const short ZeroValueRecorded = 2316;
    /// <summary>S4d3-5h (plan 5h): the cost of goods sold reclassification of a document was DRAFTED in its approval transaction (journal under the cogs key and its event record).</summary>
    public const short CogsReclassed = 2317;
    /// <summary>S4d3-5j (D-473): a CANCELLED cost of goods sold reclassification was manually RE-CREATED by a holder of <c>company.commercialaccounting.recreate</c> (new attempt, new Draft journal under the freed key).</summary>
    public const short CogsReclassRecreated = 2318;
}

/// <summary>Status of a mapping draft (the persisted value).</summary>
public enum MappingDraftStatus : short { Draft = 1, Submitted = 2, Approved = 3, Rejected = 4, Cancelled = 5 }

/// <summary>The closed sets of the owner decisions D-322.</summary>
public static class RecognitionTriggers
{
    public const int InvoiceApproval = 1, DeliveryApproval = 2;
    /// <summary>Tax recognition: 0 means no tax recognition is supported for the type (a document carrying tax must then fail closed).</summary>
    public const int NoTaxRecognition = 0;
    public const int GrossWithDiscountAccount = 1, Net = 2;
}

/// <summary>One document type's mapping and policies (D-322): revenue trigger, INDEPENDENT tax trigger, discount presentation and the accounts they need.</summary>
public sealed record MappingLineInput(string? DocType, int RevenueTrigger, int TaxTrigger, int DiscountPresentation, Guid? RevenueAccountId, Guid? ReceivableAccountId, Guid? UnbilledReceivableAccountId,
    Guid? DiscountAccountId, Guid? TaxOutputAccountId, Guid? CogsAccountId);

public sealed record MappingDraftInput(string? Note, IReadOnlyList<MappingLineInput>? Lines);

public sealed record MappingLineView(string DocType, int RevenueTrigger, int TaxTrigger, int DiscountPresentation, Guid RevenueAccountId, Guid ReceivableAccountId, Guid? UnbilledReceivableAccountId,
    Guid? DiscountAccountId, Guid? TaxOutputAccountId, Guid? CogsAccountId);

public sealed record MappingDraftView(Guid Id, MappingDraftStatus Status, long Revision, string? Note, Guid CreatedBy, DateTimeOffset CreatedAtUtc, Guid LastEditedBy, DateTimeOffset UpdatedAtUtc, Guid? SubmittedBy,
    DateTimeOffset? SubmittedAtUtc, Guid? DecidedBy, DateTimeOffset? DecidedAtUtc, string? DecisionReason, IReadOnlyList<MappingLineView> Lines);

public sealed record MappingVersionView(Guid Id, int Version, Guid DraftId, string? Note, Guid CreatedBy, Guid LastEditedBy, Guid SubmittedBy, DateTimeOffset SubmittedAtUtc, Guid ApprovedBy, DateTimeOffset ApprovedAtUtc,
    string ContentHash, IReadOnlyList<MappingLineView> Lines);

/// <summary>
/// The content hash of an approved version: SHA-256 (lower-case hex) over the version number, the note (prefixed by its UTF-8 byte length, or "-") and the lines ordered by document type (ordinal), each line a comma-joined text
/// ("-" for an absent account). PostgreSQL recomputes the SAME text at commit (deferred trigger) and refuses a version whose hash differs, so the stored hash is never taken on trust.
/// </summary>
public static class CommercialAccountingHash
{
    public static string LineText(MappingLineView l) =>
        string.Join(",", l.DocType, l.RevenueTrigger, l.TaxTrigger, l.DiscountPresentation, l.RevenueAccountId.ToString("D"), l.ReceivableAccountId.ToString("D"), Opt(l.UnbilledReceivableAccountId), Opt(l.DiscountAccountId), Opt(l.TaxOutputAccountId), Opt(l.CogsAccountId));

    private static string Opt(Guid? g) => g is { } v ? v.ToString("D") : "-";

    public static string Compute(int version, string? note, IEnumerable<MappingLineView> lines)
    {
        var n = note is null ? "-" : Encoding.UTF8.GetByteCount(note) + ":" + note;
        var text = $"{version}|{n}|{string.Join(";", lines.OrderBy(l => l.DocType, StringComparer.Ordinal).Select(LineText))}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
