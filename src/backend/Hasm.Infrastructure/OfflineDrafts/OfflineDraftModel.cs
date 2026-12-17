using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.OfflineDrafts;

/// <summary>
/// Phase 4.7 server half (LB-3, S0/S2): the refusal and conflict vocabulary of the offline-draft revalidation. Strings are the wire codes of docs/api-contracts/offline-drafts.md; a conformance test
/// asserts that every code of this class appears in the contract and the reverse. Nothing here persists anything.
/// </summary>
public static class OfflineDraftCodes
{
    // verdict codes
    public const string Ok = "ok";
    public const string Forbidden = "forbidden";
    public const string InvalidRequest = "invalid_request";
    public const string TypeNotEligible = "draft_type_not_eligible";
    public const string SourcesUnsupported = "draft_sources_unsupported";
    public const string Conflict = "draft_conflict";
    public const string NeedsReview = "draft_needs_review";
    /// <summary>D-577 (Q-L43): licence read-only refuses a new draft and an edit (the dry run of it), and approval; the Trial limit refuses approval only. Existing drafts are retained. Reads are never refused.</summary>
    public const string LicenseReadOnly = "draft_license_read_only";
    public const string KeyExists = "draft_key_exists";
    public const string NotFound = "draft_not_found";

    /// <summary>The closed vocabulary of the dry run (order is the contract order).</summary>
    public static readonly IReadOnlyList<string> All =
    [
        Ok, Forbidden, InvalidRequest, TypeNotEligible, SourcesUnsupported, Conflict, NeedsReview, LicenseReadOnly, KeyExists, NotFound,
    ];
}

/// <summary>One offered draft type: a REGISTERED commercial document type and the modes it accepts (1 = with effects when approved, 2 = separate). Derived from the registry, never hard-coded.</summary>
public sealed record EligibleDraftType(string DocType, IReadOnlyList<int> Modes);

/// <summary>
/// A draft the desktop queue wants revalidated. <see cref="DocumentId"/> + <see cref="BaseRevision"/> describe an edit of a server document (the revision the offline copy was based on); both null means a new draft.
/// </summary>
public sealed record OfflineDraftRequest(CommercialDocumentInput? Input, Guid? DocumentId = null, long? BaseRevision = null);

/// <summary>
/// The answer of a dry run. <see cref="Code"/> is one of <see cref="OfflineDraftCodes.All"/>. <see cref="ReplayOfDocumentId"/> is set when the idempotency key already names a document of this creator and type
/// (a real create would replay it, or refuse it as idempotency_key_reused if the payload differs: the dry run cannot know, it never hashes the payload). <see cref="CurrentRevision"/> accompanies a conflict.
/// </summary>
public sealed record OfflineDraftVerdict(bool Accepted, string Code, IReadOnlyList<FieldError> Fields, Guid? ReplayOfDocumentId = null, long? CurrentRevision = null)
{
    public static OfflineDraftVerdict Refuse(string code, params FieldError[] fields) => new(false, code, fields);
}

/// <summary>
/// The neutral licence seam of the draft service (D-577, Q-L43): "may a new draft or an edit be written now?". Defined here, not in the licence folders, because the licence state code stays unreferenced from
/// services until the owner-gated wiring (D-569; scan in LicenceStateTests). The wiring adapter answers it from the licence gate with the draft create-or-edit operation class; it must never throw, and
/// the service treats an exception as a refusal anyway.
/// </summary>
public interface IDraftWriteLicence
{
    bool IsDraftWriteAllowed();
}
