using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.FlowMode;

/// <summary>
/// Business-audit event types of the company mode policy (Phase 3.13 G7, D-314, D-317). Persisted, never renumbered, unique across every <c>*AuditEvents</c> class. Range 2300-2309 is reserved for the flow mode policy
/// (2100-2139 cash, 2200-2201 purchasing). The detail carries identifiers, the flow, the version and the allowed modes only; never the free texts.
/// </summary>
public static class FlowModeAuditEvents
{
    public const short Drafted = 2300;
    public const short Edited = 2301;
    public const short Submitted = 2302;
    /// <summary>The approval of a policy version; its SubjectId is the id of the approved policy row (the append-only table's guard G7a looks the event up by that).</summary>
    public const short Approved = 2303;
    public const short Rejected = 2304;
    public const short Cancelled = 2305;
}

/// <summary>The business flows of the company mode policy: a CLOSED list owned by code (the anchor table holds exactly these rows, the PostgreSQL CHECK pins them). Adding a flow is a code and migration change, never data.</summary>
public static class BusinessFlows
{
    public const string SalesOutbound = "sales_outbound";
    public const string PurchaseInbound = "purchase_inbound";
    public static IReadOnlyList<string> All { get; } = [SalesOutbound, PurchaseInbound];
    public static bool IsKnown(string? flow) => flow is not null && All.Contains(flow);
}

/// <summary>Status of a policy draft (the persisted value).</summary>
public enum FlowModeDraftStatus : short { Draft = 1, Submitted = 2, Approved = 3, Rejected = 4, Cancelled = 5 }

/// <summary>The input of a draft: the allowed mode set (at least one), a required reason and, when BOTH modes are allowed, the acknowledgement of the residual risk RR-1 of the design.</summary>
public sealed record FlowModeDraftInput(string? Flow, bool AllowDirect, bool AllowSeparate, string? Reason, string? AcknowledgementText);

public sealed record FlowModeDraftView(Guid Id, string Flow, bool AllowDirect, bool AllowSeparate, string Reason, string? AcknowledgementText, FlowModeDraftStatus Status, long Revision,
    Guid CreatedBy, DateTimeOffset CreatedAtUtc, Guid LastEditedBy, DateTimeOffset UpdatedAtUtc, Guid? SubmittedBy, DateTimeOffset? SubmittedAtUtc, Guid? DecidedBy, DateTimeOffset? DecidedAtUtc, string? DecisionReason);

public sealed record FlowModePolicyView(Guid Id, string Flow, int Version, bool AllowDirect, bool AllowSeparate, string Reason, string? AcknowledgementText, Guid CreatedBy, Guid LastEditedBy, Guid SubmittedBy,
    DateTimeOffset SubmittedAtUtc, Guid ApprovedBy, DateTimeOffset ApprovedAtUtc, Guid DraftId, string ContentHash);

/// <summary>
/// The content hash of an approved policy version: SHA-256 (lower-case hex) over a canonical, unambiguous text of flow, version, the two flags (0 or 1), and the reason and acknowledgement each prefixed by their UTF-8 byte length.
/// PostgreSQL (guard G7a) recomputes the SAME text with <c>sha256(convert_to(..., 'UTF8'))</c> and refuses a row whose hash differs, so the stored hash is never taken on trust.
/// </summary>
public static class FlowModeContentHash
{
    public static string Compute(string flow, int version, bool allowDirect, bool allowSeparate, string reason, string? acknowledgement)
    {
        static string Part(string s) => Encoding.UTF8.GetByteCount(s) + ":" + s;
        var text = $"{flow}|{version}|{(allowDirect ? 1 : 0)}|{(allowSeparate ? 1 : 0)}|{Part(reason)}|{(acknowledgement is null ? "-" : Part(acknowledgement))}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}

/// <summary>Validation of a draft's content (shared by create, edit and submit).</summary>
public static class FlowModeValidation
{
    public const int MaxReason = 500, MaxAcknowledgement = 1000;

    /// <summary>Field errors of a draft input; <paramref name="forSubmit"/> additionally requires the acknowledgement when both modes are allowed. The texts are trimmed by the caller.</summary>
    public static List<FieldError> Check(FlowModeDraftInput input, bool forSubmit)
    {
        var errors = new List<FieldError>();
        if (!BusinessFlows.IsKnown(input.Flow)) errors.Add(new("flow", "unknown_flow"));
        if (!input.AllowDirect && !input.AllowSeparate) errors.Add(new("allowedModes", "at_least_one_mode"));
        var reason = input.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) errors.Add(new("reason", "required"));
        else if (reason.Length > MaxReason || reason.Any(char.IsControl)) errors.Add(new("reason", "invalid_text"));
        var both = input.AllowDirect && input.AllowSeparate;
        var ack = input.AcknowledgementText?.Trim();
        if (!both && !string.IsNullOrEmpty(ack)) errors.Add(new("acknowledgementText", "only_when_both_modes"));
        else if (!string.IsNullOrEmpty(ack) && (ack.Length > MaxAcknowledgement || ack.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))) errors.Add(new("acknowledgementText", "invalid_text"));
        if (both && forSubmit && string.IsNullOrEmpty(ack)) errors.Add(new("acknowledgementText", "acknowledgement_required"));
        return errors;
    }
}
