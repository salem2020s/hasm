namespace Hasm.Infrastructure.Cash;

// Phase 3.14 slice S2a (docs/PHASE-3.14.md; owner decisions D-211, D-214): cash vouchers WITHOUT any financial posting. A voucher here is a draft, a submitted draft or a cancelled one. Nothing in this slice approves a
// voucher, gives it an official number, creates a journal entry or changes a balance: financial posting for cash and bank stays closed until the reviews D-214 requires are recorded.

/// <summary>Business audit events of cash vouchers (company stream, inside the block 2100-2199 of Phase 3.14; 2100-2107 are the cash account master). Persisted codes: never renumber.
/// 2113 is deliberately UNUSED (no withdrawal exists: the approved state machine has no submitted -> draft transition); it is left free, not reused for another event. 2115 and 2116 are the S2b approval and reverse events; 2117-2129 are left free.</summary>
public static class CashVoucherAuditEvents
{
    public const short Created = 2110;
    public const short Updated = 2111;
    public const short Submitted = 2112;
    public const short Cancelled = 2114;
    /// <summary>S2b (D-522, inert behind D-214): an independent approver approved the voucher, it received its official number and its journal entry was created in the same transaction.</summary>
    public const short Approved = 2115;
    /// <summary>S2b: the privileged voucher-level reverse action voided the voucher (its pending entry cancelled) or reversed its posted entry. 2116 is the last code of S2b; 2117-2129 stay free.</summary>
    public const short Reversed = 2116;
}

/// <summary>A receipt (money comes into the cash or bank account) or a payment (money leaves it). Stored as a smallint.</summary>
public enum CashVoucherKind : short { Receipt = 1, Payment = 2 }

/// <summary>The states this slice implements. 3 (approved) and 4 (rejected) are reserved by the plan for the slice that adds approval (S2b); PostgreSQL refuses them here and no code of this slice reaches them.</summary>
public enum CashVoucherStatus : short { Draft = 1, Submitted = 2, Cancelled = 5 }

/// <summary>1 created, 2 updated, 3 submitted, 5 cancelled. 4 is not used (there is no withdrawal) and PostgreSQL refuses it.</summary>
public enum CashVoucherEventKind : short { Created = 1, Updated = 2, Submitted = 3, Cancelled = 5 }

/// <summary>A counter line: the explicitly chosen counter account (D-211 Q3) and a positive amount in the voucher currency. Line numbers are assigned by position; the line's branch is always the voucher's (Q11), so it is not an input.</summary>
public sealed record CashVoucherLineInput(Guid? AccountId, decimal? Amount, string? Description);

/// <summary>
/// Create and update body. On create <see cref="Kind"/> ("receipt" or "payment"), <see cref="CashAccountId"/> and <see cref="IdempotencyKey"/> are required. On update the kind, the cash account and the key never change (null or
/// equal); the date, party, reference, note and the whole line set are replaced (draft only). The branch and the currency are the cash account's and are never an input.
/// </summary>
public sealed record CashVoucherInput(string? Kind, Guid? CashAccountId, DateOnly? VoucherDate, Guid? PartyId, string? Reference, string? Note, string? IdempotencyKey, IReadOnlyList<CashVoucherLineInput>? Lines);

public sealed record CashVoucherLineView(int LineNo, Guid AccountId, decimal Amount, string? Description);

public sealed record CashVoucherEventView(CashVoucherEventKind Kind, CashVoucherStatus? FromStatus, CashVoucherStatus ToStatus, long Revision, Guid ActorUserId, string? Reason, DateTimeOffset AtUtc);

/// <summary>A voucher as read. <see cref="Total"/> is the sum of the current lines (derived, never stored). There is no official number, no approver and no accounting state in this slice.</summary>
/// <summary>The accounting state of an approved voucher, DERIVED from the approval, the void row and the status of its journal entry (nothing stores it): the entry is pending in the journal workflow, posted, voided (the pending entry was cancelled by the privileged reverse action), reversal pending (the reversal entry is not posted yet) or reversed. Inconsistent is a failure state that no code path produces (PostgreSQL refuses it); it is shown rather than guessed.</summary>
public enum CashVoucherAccountingState { NotApproved = 0, Pending = 1, Posted = 2, Voided = 3, ReversalPending = 4, Reversed = 5, Inconsistent = 6 }

/// <summary>The void row of an approved voucher: kind 1 voided (the pending draft entry was cancelled), kind 2 reversed (the posted entry was reversed by <see cref="ReversalEntryId"/>).</summary>
public sealed record CashVoucherVoidView(short Kind, string Reason, Guid ActorId, DateTimeOffset AtUtc, Guid? ReversalEntryId);

/// <summary>The approval of a voucher: who, when, at which revision, the official number (allocated at approval and never reused, also when the voucher is voided later), its ONE journal entry and the derived accounting state.</summary>
public sealed record CashVoucherApprovalView(Guid ApprovedBy, DateTimeOffset ApprovedAtUtc, long ApprovedRevision, string OfficialNumber, Guid JournalEntryId, short JournalEntryStatus, CashVoucherAccountingState AccountingState, CashVoucherVoidView? Void);

public sealed record CashVoucherView(Guid Id, CashVoucherKind Kind, Guid CashAccountId, Guid BranchId, string Currency, DateOnly VoucherDate, Guid? PartyId, string? Reference, string? Note, CashVoucherStatus Status,
    Guid? SubmittedBy, Guid UpdatedBy, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, decimal Total, IReadOnlyList<CashVoucherLineView> Lines, IReadOnlyList<CashVoucherEventView> Events, bool Replayed = false, CashVoucherApprovalView? Approval = null);

public sealed record CashVoucherFilter(CashVoucherStatus? Status = null, CashVoucherKind? Kind = null, Guid? CashAccountId = null, Guid? BranchId = null, IReadOnlyList<Guid>? AllowedBranches = null, int Limit = 50, int Offset = 0);

public static class CashVoucherRules
{
    /// <summary>The source key of the ONE journal entry of a voucher (docs/PHASE-3.14.md section 3, principle 1). Lower-case canonical form of the id, so PostgreSQL can compare it with the voucher id as text.</summary>
    public static string JournalKey(Guid voucherId) => "cashvoucher:" + voucherId.ToString("D");

    /// <summary>Derives the accounting state (see <see cref="CashVoucherAccountingState"/>) from what is stored. <paramref name="voidKind"/> is null when no void row exists; <paramref name="entryStatus"/> is the journal status (1 draft ... 6 cancelled).</summary>
    public static CashVoucherAccountingState Derive(bool approved, short entryStatus, short? voidKind) => !approved ? CashVoucherAccountingState.NotApproved
        : voidKind == 1 ? (entryStatus == 6 ? CashVoucherAccountingState.Voided : CashVoucherAccountingState.Inconsistent)
        : voidKind == 2 ? (entryStatus == 5 ? CashVoucherAccountingState.Reversed : entryStatus == 4 ? CashVoucherAccountingState.ReversalPending : CashVoucherAccountingState.Inconsistent)
        : entryStatus is 1 or 2 or 3 ? CashVoucherAccountingState.Pending : entryStatus == 4 ? CashVoucherAccountingState.Posted : entryStatus == 5 ? CashVoucherAccountingState.Reversed : CashVoucherAccountingState.Inconsistent;

    /// <summary>One line less than a journal entry admits (<c>JournalValidation.MaxLines</c>): the later slice turns a voucher into ONE entry with the cash line and these counter lines, so a voucher that could never be posted is not accepted.</summary>
    public const int MaxLines = 499;
    /// <summary>The largest amount a journal line admits; a single line and the voucher total (the cash line of the later entry) both stay within it.</summary>
    public const decimal MaxAmount = 999_999_999_999_999m;
    public const int MaxReferenceLength = 100, MaxTextLength = 500;

    public static CashVoucherKind? ParseKind(string? raw) => raw?.Trim().ToLowerInvariant() switch { "receipt" => CashVoucherKind.Receipt, "payment" => CashVoucherKind.Payment, _ => null };
    public static string KindName(CashVoucherKind kind) => kind == CashVoucherKind.Payment ? "payment" : "receipt";

    /// <summary>Trimmed text, null when empty; false when it is too long or carries a control character.</summary>
    public static bool TryText(string? raw, int max, out string? text)
    {
        text = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
        return text is null || (text.Length <= max && !text.Any(char.IsControl));
    }

    /// <summary>The amount rule of a line: positive, within the journal's range and with no more decimals than the base currency has minor units. Null when the amount is acceptable.</summary>
    public static string? AmountError(decimal? amount, int minorUnits) =>
        amount is null ? "required" : amount <= 0 || amount > MaxAmount ? "out_of_range" : amount != decimal.Round(amount.Value, minorUnits) ? "too_many_decimals" : null;
}
