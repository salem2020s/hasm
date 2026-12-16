using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Recurring;

/// <summary>Outcome of a draft seam: a value, or a stable refusal code (never exception text). Exactly one of the two is set.</summary>
public sealed record RecurringSeamResult<TValue>
{
    public TValue? Value { get; }
    public string? RefusalCode { get; }
    public bool IsOk => RefusalCode is null;

    private RecurringSeamResult(TValue? value, string? code) { Value = value; RefusalCode = code; }

    public static RecurringSeamResult<TValue> Ok(TValue value) => new(value, null);
    public static RecurringSeamResult<TValue> Refuse(string code) => new(default, string.IsNullOrWhiteSpace(code) ? RecurringDraftSeamCodes.SeamResultInvalid : code);
}

/// <summary>Stable codes of the scheduled-draft seams (M2-REC-01a). R-M2-01 (payload source, actor identity) stays a Cloud decision: the defaults refuse.</summary>
public static class RecurringDraftSeamCodes
{
    public const string PayloadSourceNotRegistered = "recurring_payload_source_not_registered";
    public const string ActorNotRegistered = "recurring_draft_actor_not_registered";
    public const string RequestInvalid = "recurring_draft_seam_request_invalid";
    public const string SeamResultInvalid = "recurring_draft_seam_result_invalid";
}

/// <summary>
/// Resolves the opaque template <c>PayloadRef</c> of a company and document type into an EXPLICIT commercial draft input, or a stable refusal. The payload shape, numbering and prices are the registered source's business:
/// nothing in this module parses <c>payloadRef</c>. The returned input must not carry an idempotency key (the cycle identity is applied by the adapter, M2-REC-02).
/// </summary>
public interface IRecurringDraftPayloadSource
{
    Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct);
}

/// <summary>Resolves the identity that owns the drafts a company's schedule creates, or a stable refusal. No actor is ever guessed.</summary>
public interface IRecurringDraftActorSource
{
    Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct);
}

/// <summary>Fail-closed default: no payload source is registered.</summary>
public sealed class UnregisteredRecurringDraftPayloadSource : IRecurringDraftPayloadSource
{
    public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct) =>
        Task.FromResult(RecurringSeamResult<CommercialDocumentInput>.Refuse(RecurringDraftSeamCodes.PayloadSourceNotRegistered));
}

/// <summary>Fail-closed default: no actor identity of scheduled drafts is registered.</summary>
public sealed class UnregisteredRecurringDraftActorSource : IRecurringDraftActorSource
{
    public Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct) =>
        Task.FromResult(RecurringSeamResult<Guid>.Refuse(RecurringDraftSeamCodes.ActorNotRegistered));
}

/// <summary>
/// Calls the seams with validated arguments and validates what they answer: null or empty arguments refuse BEFORE the seam is called; a seam that answers success with no value (or an empty actor), or that throws, is refused fail-closed.
/// A valid registered answer is passed through unchanged.
/// </summary>
public static class RecurringDraftSeamCaller
{
    public static async Task<RecurringSeamResult<CommercialDocumentInput>> ResolvePayloadAsync(IRecurringDraftPayloadSource? source, Guid companyId, string? documentType, string? payloadRef, CancellationToken ct)
    {
        if (companyId == Guid.Empty || string.IsNullOrWhiteSpace(documentType) || string.IsNullOrWhiteSpace(payloadRef)) return RecurringSeamResult<CommercialDocumentInput>.Refuse(RecurringDraftSeamCodes.RequestInvalid);
        if (source is null) return RecurringSeamResult<CommercialDocumentInput>.Refuse(RecurringDraftSeamCodes.PayloadSourceNotRegistered);
        RecurringSeamResult<CommercialDocumentInput>? answer;
        try { answer = await source.ResolveAsync(companyId, documentType, payloadRef, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return RecurringSeamResult<CommercialDocumentInput>.Refuse(RecurringDraftSeamCodes.SeamResultInvalid); }
        if (answer is null) return RecurringSeamResult<CommercialDocumentInput>.Refuse(RecurringDraftSeamCodes.SeamResultInvalid);
        if (!answer.IsOk) return answer;
        return answer.Value is null ? RecurringSeamResult<CommercialDocumentInput>.Refuse(RecurringDraftSeamCodes.SeamResultInvalid) : answer;
    }

    public static async Task<RecurringSeamResult<Guid>> ResolveActorAsync(IRecurringDraftActorSource? source, Guid companyId, CancellationToken ct)
    {
        if (companyId == Guid.Empty) return RecurringSeamResult<Guid>.Refuse(RecurringDraftSeamCodes.RequestInvalid);
        if (source is null) return RecurringSeamResult<Guid>.Refuse(RecurringDraftSeamCodes.ActorNotRegistered);
        RecurringSeamResult<Guid>? answer;
        try { answer = await source.ResolveAsync(companyId, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return RecurringSeamResult<Guid>.Refuse(RecurringDraftSeamCodes.SeamResultInvalid); }
        if (answer is null) return RecurringSeamResult<Guid>.Refuse(RecurringDraftSeamCodes.SeamResultInvalid);
        if (!answer.IsOk) return answer;
        return answer.Value == Guid.Empty ? RecurringSeamResult<Guid>.Refuse(RecurringDraftSeamCodes.SeamResultInvalid) : answer;
    }
}
