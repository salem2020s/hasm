namespace Hasm.Infrastructure.Recurring.Policy;

/// <summary>What a cycle may produce. DraftOnly is the default (SRS 12); SubmitIntoApproval is allowed (D-634 D4).</summary>
public enum RecurringGateMode { DraftOnly = 0, SubmitIntoApproval = 1 }

public sealed record RecurringEligibilityRequest(string? DocumentTypeId, RecurringGateMode Mode = RecurringGateMode.DraftOnly, bool AutoApprove = false, bool AutoPost = false);

public sealed record RecurringEligibilityVerdict(bool Allowed, string? Code, RecurringGateMode Mode);

/// <summary>
/// B2-REC-4: pure policy. Auto-approval and auto-posting are ACCEPTED as input but ALWAYS refused fail-closed (owner question OQ-B2-1, D-214 posting closed).
/// Payment-execution and bank-transfer types are refused by a caller-supplied deny list; a type that is not in the caller-supplied registered set is refused.
/// </summary>
public static class RecurringDocumentEligibility
{
    public const string AutoApproveNotDecided = "recurring_auto_approve_not_decided";
    public const string AutoPostNotDecided = "recurring_auto_post_not_decided";
    public const string PaymentTypeForbidden = "recurring_payment_type_forbidden";
    public const string TypeNotRegistered = "recurring_document_type_not_registered";
    public const string ModeInvalid = "recurring_gate_mode_invalid";

    public static RecurringEligibilityVerdict Evaluate(RecurringEligibilityRequest request, IReadOnlySet<string> registeredTypes, IReadOnlySet<string> paymentDenyList)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(registeredTypes); ArgumentNullException.ThrowIfNull(paymentDenyList);
        RecurringEligibilityVerdict No(string c) => new(false, c, request.Mode);
        var type = request.DocumentTypeId?.Trim();
        if (string.IsNullOrEmpty(type)) return No(TypeNotRegistered);
        if (paymentDenyList.Contains(type)) return No(PaymentTypeForbidden);
        if (!registeredTypes.Contains(type)) return No(TypeNotRegistered);
        if (!Enum.IsDefined(request.Mode)) return No(ModeInvalid);
        if (request.AutoPost) return No(AutoPostNotDecided);
        if (request.AutoApprove) return No(AutoApproveNotDecided);
        return new(true, null, request.Mode);
    }
}
