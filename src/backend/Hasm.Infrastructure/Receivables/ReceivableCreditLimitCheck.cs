using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Receivables;

// Phase 3.17 slice R4: the ENFORCEMENT implementation of the 3.16 credit-limit seam. Registered in FinanceCompositionSetup (Hasm.Api) with the explicit CreditLimitPolicy.WarnOnly and a null warning sink, so it never refuses (M1-R L1, 2026-12-19), no persistent warning store exists (a table is a migration request) and the seam
// contract is unchanged: the document service still refuses any outcome other than NotEvaluated, so under the default policy (warn-only, Q-R6) this check records and returns NotEvaluated and the document approves exactly as before.
// It only READS (open items) and never writes a document, an allocation or a journal entry: concurrency-neutral.

/// <summary>Read-only source of the customer's receivable exposure (approved open items). The caller names the receivable types; none is registered in production, so the default source is empty.</summary>
public interface IReceivableExposureSource
{
    Task<IReadOnlyList<CreditExposureItem>> ExposureAsync(Guid companyId, Guid customerId, Guid excludeDocumentId, CancellationToken ct);
}

/// <summary>Open items of the R1 reader as exposure. Items are approved by construction (the reader lists approved documents only). The document being approved is excluded by id. Unsealed due dates do not matter here (exposure, not ageing).</summary>
public sealed class OpenItemExposureSource(OpenItemReader reader, IReadOnlyCollection<string> receivableTypes) : IReceivableExposureSource
{
    public async Task<IReadOnlyList<CreditExposureItem>> ExposureAsync(Guid companyId, Guid customerId, Guid excludeDocumentId, CancellationToken ct)
    {
        var items = await reader.ListAsync(companyId, receivableTypes, customerId, null, ct);
        return [.. items.Where(i => i.DocumentId != excludeDocumentId && i.OpenAmount > 0m).Select(i => new CreditExposureItem(i.DocumentId, CommercialStatus.Approved, i.Currency, i.OpenAmount))];
    }
}

/// <summary>The recorded warning (what an operator would see). Never contains a customer name or text, only identifiers and amounts.</summary>
public sealed record CreditLimitWarning(Guid CompanyId, Guid DocumentId, Guid CustomerId, CreditLimitDecision Decision, CreditLimitPolicy Policy);

/// <summary>Where a warning goes. The only implementation shipped is the null sink: persistence needs a company table (migration request lw-m2 3.17 MIGRATION-REQUEST-1).</summary>
public interface ICreditLimitWarningSink
{
    Task RecordAsync(CreditLimitWarning warning, CancellationToken ct);
}

public sealed class NullCreditLimitWarningSink : ICreditLimitWarningSink
{
    public static NullCreditLimitWarningSink Instance { get; } = new();
    public Task RecordAsync(CreditLimitWarning warning, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Raised ONLY under <see cref="CreditLimitPolicy.Refuse"/> when the limit is exceeded or cannot be decided (fail closed): it aborts the approval transaction (nothing is written). Mapping it to a response body needs a change of the document service (outside this package).</summary>
public sealed class CreditLimitExceededException(CreditLimitDecision decision) : Exception("credit_limit_exceeded")
{
    public const string Code = "credit_limit_exceeded";
    public CreditLimitDecision Decision { get; } = decision;
}

/// <summary>
/// The enforcement seam. Default policy is warn-only: a Within, NoLimit, Exceeded or Indeterminate decision is returned to nobody; Exceeded and Indeterminate (fail closed on currency) are RECORDED as warnings, the outcome is always
/// <see cref="CreditLimitOutcome.NotEvaluated"/> (the pinned 3.16 contract). The policy <see cref="CreditLimitPolicy.Refuse"/> can only be passed explicitly to the constructor; nothing in the product does.
/// </summary>
public sealed class ReceivableCreditLimitCheck(IReceivableExposureSource exposure, ICreditLimitWarningSink? sink = null, CreditLimitPolicy policy = CreditLimitPolicies.Default) : ICreditLimitCheck
{
    public const string ExposureUnavailableCode = "credit_limit_exposure_unavailable";
    private readonly ICreditLimitWarningSink warnings = sink ?? NullCreditLimitWarningSink.Instance;

    public Task<CreditLimitOutcome> EvaluateAsync(CompanyAuditedWork work, CreditLimitRequest request, CancellationToken ct) => DecideAsync(work.CompanyId, request, ct);

    /// <summary>The same logic without the work object (testable).</summary>
    public async Task<CreditLimitOutcome> DecideAsync(Guid companyId, CreditLimitRequest request, CancellationToken ct)
    {
        IReadOnlyList<CreditExposureItem> items;
        try { items = request.CreditLimit is null ? [] : await exposure.ExposureAsync(companyId, request.CustomerId, request.DocumentId, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // exposure source failure: warn-only never blocks an approval (Q-R6 "no refusal"): record Indeterminate and do not evaluate; under Refuse fail closed
            var unavailable = new CreditLimitDecision(CreditLimitStatus.Indeterminate, ExposureUnavailableCode, null, null, null, null, null);
            await warnings.RecordAsync(new CreditLimitWarning(companyId, request.DocumentId, request.CustomerId, unavailable, policy), ct);
            if (policy == CreditLimitPolicy.Refuse) throw new CreditLimitExceededException(unavailable);
            return CreditLimitOutcome.NotEvaluated;
        }
        var decision = CreditLimitEvaluator.Evaluate(new CreditLimitEvaluationInput(request.CreditLimit, request.DocumentCurrency, request.BaseCurrency, request.DocumentGrossTotal, request.RateToBase, items));
        if (decision.Status is CreditLimitStatus.Exceeded or CreditLimitStatus.Indeterminate)
        {
            await warnings.RecordAsync(new CreditLimitWarning(companyId, request.DocumentId, request.CustomerId, decision, policy), ct);
            if (policy == CreditLimitPolicy.Refuse) throw new CreditLimitExceededException(decision);   // Exceeded, or Indeterminate (fail closed: an undecidable limit is not approved under Refuse)
        }
        return CreditLimitOutcome.NotEvaluated;
    }
}
