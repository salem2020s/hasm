using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring.Policy;

namespace Hasm.Infrastructure.Recurring;

/// <summary>The boundary of the existing server draft-creation path (a fake in unit tests; the real one is <see cref="CommercialDocumentServiceDraftBoundary"/>).</summary>
public interface IRecurringCommercialDraftService
{
    Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct);
}

/// <summary>Delegation to <c>CommercialDocumentService.CreateAsync</c>, the only call this adapter ever makes: no submit, approve, post or price handling.</summary>
public sealed class CommercialDocumentServiceDraftBoundary(CommercialDocumentService service) : IRecurringCommercialDraftService
{
    public Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct) => service.CreateAsync(actor, companyId, input, ct);
}

/// <summary>Stable refusal codes of the scheduled draft adapter (M2-REC-01b/02). Exception text never reaches an outcome.</summary>
public static class RecurringDraftAdapterCodes
{
    public const string TypeNotRegistered = "recurring_draft_type_not_registered";
    public const string ModeNotSupported = "recurring_draft_mode_not_supported";
    public const string PayloadTypeMismatch = "recurring_draft_payload_type_mismatch";
    public const string PayloadCarriesKey = "recurring_draft_payload_carries_key";
    public const string CreatedTypeMismatch = "recurring_draft_created_type_mismatch";
    public const string IdempotencyConflict = "recurring_draft_idempotency_conflict";
    public const string ServiceFailed = "recurring_draft_service_failed";
    public const string ServiceRefused = "recurring_draft_service_refused";
}

/// <summary>
/// M2-REC-01b/02: <see cref="IRecurringDraftPort"/> over the existing server draft creation. DRAFT ONLY (one call to create, nothing else; <c>SubmitIntoApproval</c> is refused: the approval composition is Cloud, M2-REC-03).
/// Order is fixed: registered type, mode, payload seam, actor seam, type agreement, create. The input comes ONLY from the seams; the cycle idempotency key (<c>Request.IdempotencyKey</c>) is applied UNCHANGED, so a replay with the same payload
/// returns the existing draft as a success and a replay with a changed payload is refused as <see cref="RecurringDraftAdapterCodes.IdempotencyConflict"/> (never a second draft). INERT: unregistered, no DI.
/// </summary>
public sealed class Master2RecurringDraftAdapter(
    IRecurringCommercialDraftService service, IRecurringDraftPayloadSource? payloads, IRecurringDraftActorSource? actors, IEnumerable<string> registeredTypes) : IRecurringDraftPort
{
    private readonly IReadOnlySet<string> _types = (registeredTypes ?? throw new ArgumentNullException(nameof(registeredTypes))).ToHashSet(StringComparer.Ordinal);

    public async Task<RecurringDocumentOutcome> CreateDraftAsync(RecurringDraftCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var type = command.Snapshot.DocumentType;
        if (!_types.Contains(type)) return RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.TypeNotRegistered);
        if (command.Mode != RecurringGateMode.DraftOnly) return RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.ModeNotSupported);

        var company = command.Request.CompanyId;
        var payload = await RecurringDraftSeamCaller.ResolvePayloadAsync(payloads, company, type, command.Snapshot.PayloadRef, ct);
        if (!payload.IsOk) return RecurringDocumentOutcome.Failure(payload.RefusalCode!);
        var actor = await RecurringDraftSeamCaller.ResolveActorAsync(actors, company, ct);
        if (!actor.IsOk) return RecurringDocumentOutcome.Failure(actor.RefusalCode!);

        var input = payload.Value!;
        if (!string.Equals(input.DocType?.Trim(), type, StringComparison.Ordinal)) return RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.PayloadTypeMismatch);
        if (input.IdempotencyKey is not null) return RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.PayloadCarriesKey);

        ConfigResult<CommercialDocumentView> result;
        try { result = await service.CreateAsync(actor.Value, company, input with { IdempotencyKey = command.Request.IdempotencyKey }, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.ServiceFailed); }

        if (result is null) return RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.ServiceFailed);
        if (!result.IsOk || result.Value is null)
            return RecurringDocumentOutcome.Failure(result.Code == "idempotency_key_reused" ? RecurringDraftAdapterCodes.IdempotencyConflict
                : string.IsNullOrWhiteSpace(result.Code) ? RecurringDraftAdapterCodes.ServiceRefused : result.Code);
        var view = result.Value;
        if (view.Id == Guid.Empty) return RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.ServiceFailed);
        return string.Equals(view.DocType, type, StringComparison.Ordinal)
            ? RecurringDocumentOutcome.Success(view.DocType, view.Id)
            : RecurringDocumentOutcome.Failure(RecurringDraftAdapterCodes.CreatedTypeMismatch);
    }
}
