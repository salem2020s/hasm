using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Cheques;

/// <summary>Business audit events of the cheque register (Phase 3.19 b and c; block 2600-2699; 2500-2599 is the sales block of Phase 3.16, renumbered in the batch 3 integration).</summary>
public static class ChequeAuditEvents
{
    public const short Registered = 2600;
    public const short Transitioned = 2601;
    public const short PolicyVersionWritten = 2602;
}

/// <summary>A cheque to register. The identity is direction + bank name + cheque number (a PROPOSAL, open question Q-CHQ-1 of docs/PHASE-3.19.md). No authorization here by design: a management wrapper (not built) would carry the permission.</summary>
public sealed record ChequeInput(ChequeDirection? Direction, Guid? BranchId, string? BankName, string? ChequeNumber, Guid? PartyId, string? CurrencyCode, decimal? Amount, DateOnly? IssueDate, DateOnly? DueDate, string? IdempotencyKey);

public sealed record ChequeView(Guid Id, ChequeDirection Direction, ChequeState State, Guid BranchId, string BankName, string ChequeNumber, Guid? PartyId, string CurrencyCode, decimal Amount,
    DateOnly IssueDate, DateOnly DueDate, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, bool Replayed = false);

public sealed record ChequeTransitionInput(ChequeState? ToState, string? Note, string? IdempotencyKey);

public sealed record ChequeTransitionView(Guid Id, Guid ChequeId, ChequeState FromState, ChequeState ToState, Guid ActorId, DateTimeOffset OccurredAtUtc, string? Note);

public sealed record ChequeTransitionResult(ChequeView Cheque, ChequeTransitionView Transition, bool Replayed);

/// <summary>
/// A per-company cheque policy version (OD-13). No row means DISABLED (fail closed). The account ids are optional mappings validated against the chart; nothing reads them for a posting yet (slice e, D-214 closed).
/// </summary>
public sealed record ChequePolicyInput(bool? Enabled, string? EvidenceReference, Guid? ReceivableAccountId, Guid? UnderCollectionAccountId, Guid? ReturnedAccountId, string? Note, string? IdempotencyKey);

public sealed record ChequePolicyView(long Version, bool Enabled, string? EvidenceReference, Guid? ReceivableAccountId, Guid? UnderCollectionAccountId, Guid? ReturnedAccountId, string? Note,
    Guid? CreatedBy, DateTimeOffset? CreatedAtUtc, bool Replayed = false)
{
    /// <summary>The effective policy of a company that never wrote one: version 0, disabled, nothing mapped.</summary>
    public static ChequePolicyView Disabled { get; } = new(0, false, null, null, null, null, null, null, null);
}

/// <summary>
/// The activation gate of the policy. R-01 / D-550 (legal evidence for cheque handling) is PENDING-EVIDENCE, so a policy can NOT be enabled: the service refuses it. Flipping this constant is a reviewed change that needs the owner's
/// evidence; the database already requires a non-empty evidence reference for an enabled version.
/// </summary>
public static class ChequePolicyGate
{
    public const bool ActivationAuthorized = false;
}
