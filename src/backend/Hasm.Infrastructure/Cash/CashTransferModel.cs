namespace Hasm.Infrastructure.Cash;

// Phase 3.14 slice S3a (docs/PHASE-3.14.md section 5b; owner decisions D-211 Q7, D-214; team decision D-269): cash transfers WITHOUT any financial posting. A transfer here is a draft, a submitted draft or a cancelled one.
// Nothing in this slice approves a transfer, gives it an official number, creates a journal entry or changes a balance: financial posting for cash and bank stays closed until the reviews D-214 requires are recorded.

/// <summary>Business audit events of cash transfers (company stream, inside the block 2100-2199 of Phase 3.14; 2100-2107 are the cash account master, 2110-2114 the vouchers, 2115-2129 are left to the later voucher slice).
/// Persisted codes: never renumber. 2134 and 2135 are the S3b approval and reverse events (inert behind D-214); 2136-2139 stay free.</summary>
public static class CashTransferAuditEvents
{
    public const short Created = 2130;
    public const short Updated = 2131;
    public const short Submitted = 2132;
    public const short Cancelled = 2133;
    /// <summary>S3b (inert behind D-214): an independent approver approved the transfer, it received its official number and its two-sided journal entry was created in the same transaction.</summary>
    public const short Approved = 2134;
    /// <summary>S3b: the privileged transfer-level reverse action voided the transfer (its pending entry cancelled) or reversed its posted entry.</summary>
    public const short Reversed = 2135;
}

/// <summary>The states this slice implements. 3 (approved) and 4 (rejected) are reserved by the plan for the slice that adds approval (S3b); PostgreSQL refuses them here and no code of this slice reaches them.</summary>
public enum CashTransferStatus : short { Draft = 1, Submitted = 2, Cancelled = 5 }

/// <summary>1 created, 2 updated, 3 submitted, 5 cancelled. 4 is not used (there is no withdrawal) and PostgreSQL refuses it.</summary>
public enum CashTransferEventKind : short { Created = 1, Updated = 2, Submitted = 3, Cancelled = 5 }

/// <summary>
/// Create and update body. On create <see cref="FromAccountId"/>, <see cref="ToAccountId"/> and <see cref="IdempotencyKey"/> are required. On update the two accounts and the key never change (null or equal); the date, amount,
/// reference and note are replaced (draft only). The branch and the currency are the accounts' and are never an input (D-211 Q7: both accounts are in one branch and in the base currency, otherwise the transfer is refused).
/// </summary>
public sealed record CashTransferInput(Guid? FromAccountId, Guid? ToAccountId, DateOnly? TransferDate, decimal? Amount, string? Reference, string? Note, string? IdempotencyKey);

public sealed record CashTransferEventView(CashTransferEventKind Kind, CashTransferStatus? FromStatus, CashTransferStatus ToStatus, long Revision, Guid ActorUserId, string? Reason, DateTimeOffset AtUtc);

/// <summary>The void row of an approved transfer: kind 1 voided (the pending draft entry was cancelled), kind 2 reversed (the posted entry was reversed by <see cref="ReversalEntryId"/>).</summary>
public sealed record CashTransferVoidView(short Kind, string Reason, Guid ActorId, DateTimeOffset AtUtc, Guid? ReversalEntryId);

/// <summary>The approval of a transfer: who, when, at which revision, the official number (allocated at approval and never reused, also when the transfer is voided later), its ONE two-sided journal entry and the derived accounting state (the same states as a voucher: <see cref="CashVoucherAccountingState"/>).</summary>
public sealed record CashTransferApprovalView(Guid ApprovedBy, DateTimeOffset ApprovedAtUtc, long ApprovedRevision, string OfficialNumber, Guid JournalEntryId, short JournalEntryStatus, CashVoucherAccountingState AccountingState, CashTransferVoidView? Void);

/// <summary>A transfer as read. <see cref="Approval"/> is null until an independent approver approved it (S3b, inert behind D-214); the status of the transfer row itself stays draft, submitted or cancelled.</summary>
public sealed record CashTransferView(Guid Id, Guid FromAccountId, Guid ToAccountId, Guid BranchId, string Currency, DateOnly TransferDate, decimal Amount, string? Reference, string? Note, CashTransferStatus Status,
    Guid? SubmittedBy, Guid UpdatedBy, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, IReadOnlyList<CashTransferEventView> Events, bool Replayed = false, CashTransferApprovalView? Approval = null);

/// <summary><see cref="CashAccountId"/> matches a transfer that names the account as source OR as target.</summary>
public sealed record CashTransferFilter(CashTransferStatus? Status = null, Guid? CashAccountId = null, Guid? BranchId = null, IReadOnlyList<Guid>? AllowedBranches = null, int Limit = 50, int Offset = 0);

public static class CashTransferRules
{
    /// <summary>The source key of the ONE two-sided journal entry of a transfer (docs/PHASE-3.14.md section 3). Lower-case canonical form of the id, so PostgreSQL can compare it with the transfer id as text.</summary>
    public static string JournalKey(Guid transferId) => "cashtransfer:" + transferId.ToString("D");

    public const int MaxReferenceLength = 100, MaxTextLength = 500;

    /// <summary>The amount rule: positive, within the range of a journal line and with no more decimals than the base currency has minor units. Null when the amount is acceptable.</summary>
    public static string? AmountError(decimal? amount, int minorUnits) =>
        amount is null ? "required" : amount <= 0 || amount > CashVoucherRules.MaxAmount ? "out_of_range" : amount != decimal.Round(amount.Value, minorUnits) ? "too_many_decimals" : null;
}
