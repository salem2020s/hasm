using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Parties;

namespace Hasm.Infrastructure.Sales;

// Phase 3.16 slice S4 (docs/PHASE-3.16.md section 3 principle 10 and section 5; Q-S5 answered A by D-530): the CREDIT-LIMIT SEAM. A single interface is called in the approval path of a credit or mixed SALES document; the registered default
// is a no-op that answers "not evaluated", and the document approves exactly as it would without the seam. The seam enforces NOTHING (no warn, block or approval requirement, no exposure base: "no sale is blocked by an invented rule", Q-S5);
// the enforcement and its exposure base belong to Phase 3.17 (Q-R6), which replaces the default WITHOUT changing the call site, the request or the pinned contract below.

/// <summary>The answer of a credit-limit check. Only <see cref="NotEvaluated"/> exists in 3.16: the document approves as without the seam. A replacement that returns any other value is refused by the call site (fail closed, <c>credit_limit_outcome_unsupported</c>) until the outcome set is extended together with the 3.17 rule.</summary>
public enum CreditLimitOutcome : short { NotEvaluated = 0 }

/// <summary>
/// What the seam is given (read-only facts of the document being approved, taken from the stored document and the customer's role inside the approval transaction): the document, its type and branch, the customer, the customer's payment
/// mode (Credit or Mixed only; a cash sale never reaches the seam) and credit limit as DATA (null = none recorded), the document gross total in the DOCUMENT currency, the document currency, the base currency and the rate sealed by the quote
/// (1 when the document is in the base currency). No conversion, exposure or open item is computed here.
/// </summary>
public sealed record CreditLimitRequest(Guid DocumentId, string DocType, Guid BranchId, Guid CustomerId, PartyPaymentMode PaymentMode, decimal? CreditLimit, decimal DocumentGrossTotal, string DocumentCurrency, string BaseCurrency, decimal RateToBase);

/// <summary>The credit-limit seam. It runs inside the approval transaction of the document (<paramref name="work"/>), so a later implementation reads and decides with the same locks and snapshot; an exception aborts the whole approval (nothing is written).</summary>
public interface ICreditLimitCheck
{
    Task<CreditLimitOutcome> EvaluateAsync(CompanyAuditedWork work, CreditLimitRequest request, CancellationToken ct);
}

/// <summary>The registered default: answers <see cref="CreditLimitOutcome.NotEvaluated"/> and does nothing else (no read, no write, no refusal).</summary>
public sealed class NoOpCreditLimitCheck : ICreditLimitCheck
{
    public static NoOpCreditLimitCheck Instance { get; } = new();
    public Task<CreditLimitOutcome> EvaluateAsync(CompanyAuditedWork work, CreditLimitRequest request, CancellationToken ct) => Task.FromResult(CreditLimitOutcome.NotEvaluated);
}
