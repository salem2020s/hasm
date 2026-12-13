using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Receivables;

// Phase 3.17 slice R4 (docs/PHASE-3.17.md section 5, Q-R6): the PURE credit-limit evaluation. No I/O, no clock, exact decimal arithmetic, deterministic. The exposure base is the open amount of the customer's approved receivable open items (R1) plus
// the gross total of the document being approved; the limit is the role CreditLimit (company base currency, null = none recorded). No other base is invented (uninvoiced orders and post-dated cheques are NOT counted: Q-R6 is open for them), and
// credit notes are NOT netted (their sign is unresolved, Q-PT-4): the exposure is the conservative gross one.

/// <summary>What the enforcement does when the limit is exceeded. <see cref="WarnOnly"/> is the Q-R6 default (a recorded warning, NO refusal). <see cref="Refuse"/> exists as an explicit policy value only: no default, preset or configuration selects it.</summary>
public enum CreditLimitPolicy : short { WarnOnly = 0, Refuse = 1 }

public static class CreditLimitPolicies
{
    /// <summary>The only policy any default uses (Q-R6 recommended default: record and warn, never refuse).</summary>
    public const CreditLimitPolicy Default = CreditLimitPolicy.WarnOnly;
}

public enum CreditLimitStatus : short { Within = 0, Exceeded = 1, NoLimit = 2, Indeterminate = 3 }

/// <summary>One receivable open item as the evaluator sees it. Only <see cref="CommercialStatus.Approved"/> items count; any other status (draft, submitted, rejected, cancelled = voided) is ignored.</summary>
public sealed record CreditExposureItem(Guid DocumentId, CommercialStatus Status, string Currency, decimal OpenAmount);

public sealed record CreditLimitEvaluationInput(decimal? CreditLimit, string DocumentCurrency, string BaseCurrency, decimal DocumentGrossTotal, decimal RateToBase, IReadOnlyList<CreditExposureItem> OpenItems);

/// <summary>The decision. <see cref="Reason"/> is a stable code for <see cref="CreditLimitStatus.Indeterminate"/> (fail closed: nothing is guessed), else null. Amounts are in the base currency; they are null when not computed.</summary>
public sealed record CreditLimitDecision(CreditLimitStatus Status, string? Reason, decimal? Limit, decimal? ExposureBefore, decimal? DocumentAmountBase, decimal? ExposureAfter, decimal? Excess);

public static class CreditLimitEvaluator
{
    public const string LimitInvalid = "credit_limit_invalid";
    public const string CurrencyInvalid = "credit_limit_currency_invalid";
    public const string CurrencyMixed = "credit_limit_currency_mixed";
    public const string RateInvalid = "credit_limit_rate_invalid";
    public const string AmountInvalid = "credit_limit_amount_invalid";

    public static CreditLimitDecision Evaluate(CreditLimitEvaluationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.CreditLimit is null) return new(CreditLimitStatus.NoLimit, null, null, null, null, null, null);
        var limit = input.CreditLimit.Value;
        if (limit < 0m) return Indeterminate(LimitInvalid);
        if (!ValidCode(input.BaseCurrency) || !ValidCode(input.DocumentCurrency)) return Indeterminate(CurrencyInvalid);
        var baseCode = input.BaseCurrency.Trim();
        var sameAsBase = string.Equals(input.DocumentCurrency.Trim(), baseCode, StringComparison.OrdinalIgnoreCase);
        if (input.RateToBase <= 0m || (sameAsBase && input.RateToBase != 1m)) return Indeterminate(RateInvalid);
        if (input.DocumentGrossTotal < 0m) return Indeterminate(AmountInvalid);
        decimal exposure = 0m;
        foreach (var item in input.OpenItems ?? [])
        {
            if (item.Status != CommercialStatus.Approved) continue;   // draft, submitted, rejected and cancelled (voided) documents are not exposure
            if (!ValidCode(item.Currency) || !string.Equals(item.Currency.Trim(), baseCode, StringComparison.OrdinalIgnoreCase)) return Indeterminate(CurrencyMixed);   // an open item carries no rate: a foreign one cannot be converted exactly
            if (item.OpenAmount < 0m) return Indeterminate(AmountInvalid);
            exposure += item.OpenAmount;
        }
        var documentBase = input.DocumentGrossTotal * input.RateToBase;
        var after = exposure + documentBase;
        return after > limit
            ? new(CreditLimitStatus.Exceeded, null, limit, exposure, documentBase, after, after - limit)
            : new(CreditLimitStatus.Within, null, limit, exposure, documentBase, after, 0m);   // equality with the limit is within
    }

    private static bool ValidCode(string? c) => !string.IsNullOrWhiteSpace(c) && c.Trim().Length == 3;
    private static CreditLimitDecision Indeterminate(string reason) => new(CreditLimitStatus.Indeterminate, reason, null, null, null, null, null);
}
