namespace Hasm.Infrastructure.Cash;

// Phase 3.14 slice S3a (docs/PHASE-3.14.md section 5b; owner decisions D-211 Q7, D-214; team decision D-269): cash transfers WITHOUT any financial posting. A transfer here is a draft, a submitted draft or a cancelled one.
// Nothing in this slice approves a transfer, gives it an official number, creates a journal entry or changes a balance: financial posting for cash and bank stays closed until the reviews D-214 requires are recorded.

/// <summary>Business audit events of cash transfers (company stream, inside the block 2100-2199 of Phase 3.14; 2100-2107 are the cash account master, 2110-2114 the vouchers, 2115-2129 are left to the later voucher slice).
/// Persisted codes: never renumber. 2134-2139 are left to the later transfer slice.</summary>
public static class CashTransferAuditEvents
{
    public const short Created = 2130;
    public const short Updated = 2131;
    public const short Submitted = 2132;
    public const short Cancelled = 2133;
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

/// <summary>A transfer as read. There is no official number, no approver and no accounting state in this slice.</summary>
public sealed record CashTransferView(Guid Id, Guid FromAccountId, Guid ToAccountId, Guid BranchId, string Currency, DateOnly TransferDate, decimal Amount, string? Reference, string? Note, CashTransferStatus Status,
    Guid? SubmittedBy, Guid UpdatedBy, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, IReadOnlyList<CashTransferEventView> Events, bool Replayed = false);

/// <summary><see cref="CashAccountId"/> matches a transfer that names the account as source OR as target.</summary>
public sealed record CashTransferFilter(CashTransferStatus? Status = null, Guid? CashAccountId = null, Guid? BranchId = null, IReadOnlyList<Guid>? AllowedBranches = null, int Limit = 50, int Offset = 0);

public static class CashTransferRules
{
    public const int MaxReferenceLength = 100, MaxTextLength = 500;

    /// <summary>The amount rule: positive, within the range of a journal line and with no more decimals than the base currency has minor units. Null when the amount is acceptable.</summary>
    public static string? AmountError(decimal? amount, int minorUnits) =>
        amount is null ? "required" : amount <= 0 || amount > CashVoucherRules.MaxAmount ? "out_of_range" : amount != decimal.Round(amount.Value, minorUnits) ? "too_many_decimals" : null;
}
