using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Sales;

/// <summary>Port over the existing server commercial draft creation (<c>CommercialDocumentService.CreateAsync</c>, which prices through the server quote path at submit). The adapter is a one-line delegation owned by Cloud wiring.</summary>
public interface ISalesDraftPort
{
    Task<ConfigResult<CommercialDocumentView>> CreateDraftAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct = default);
}

/// <summary>Company-scoped read of the quotation facts; null for an unknown or other-company quotation (indistinguishable).</summary>
public interface IQuotationReader
{
    Task<QuotationFact?> ReadAsync(Guid companyId, Guid quotationId, CancellationToken ct = default);
}

public static class SalesWorkflowRefusal
{
    public const string QuotationNotFound = "quotation_not_found";
    public const string TrackingFactsMissing = "sales_tracking_facts_missing";
}

public sealed record SalesApprovalPreparation(bool Ready, IReadOnlyList<string> Codes, CreditLimitOutcome? CreditLimit);

/// <summary>
/// Application-level, INERT sales draft workflows composing the delivered planners with the existing ports. Nothing here approves, posts, activates an effect or invents a price or credit rule; new components stay unregistered.
/// (M-SAL-01) approved quotation to a NEW order draft: the quotation number travels as reference text in the note, party/branch/currency from the quotation, no price copied and no link created.
/// (M-SAL-03) the separate-mode invoice bound judged on the ACTUAL delivered/invoiced quantities of the source order line; shape 2 stays closed.
/// (M-SAL-05) tracked-line delivery validation through the B1 planner (read facts supplied by the 3.8C read contracts).
/// (M-SAL-07) approval preparation: unsupported features refused first, then the existing credit-limit seam is called (default no-op) and any outcome other than NotEvaluated is refused fail-closed.
/// </summary>
public sealed class MasterSalesDraftWorkflow(IQuotationReader quotations, ISalesDraftPort drafts, ICreditLimitCheck? creditLimit = null)
{
    public const string UnsupportedCreditOutcome = "credit_limit_outcome_unsupported";

    public async Task<ConfigResult<CommercialDocumentView>> ConvertQuotationAsync(Guid actor, Guid companyId, Guid quotationId, CommercialMode mode, DateOnly documentDate, string? idempotencyKey, CancellationToken ct = default)
    {
        var fact = await quotations.ReadAsync(companyId, quotationId, ct);
        if (fact is null) return ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.NotFound, SalesWorkflowRefusal.QuotationNotFound);
        var plan = QuotationConversionPlanner.Plan(fact);
        if (!plan.Accepted) return ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.Conflict, plan.RefusalCode!);
        var p = plan.Plan!;
        var input = new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, p.Header.BranchId, p.Header.CustomerId, p.Header.CurrencyCode, documentDate, (int)mode, p.Header.ReferenceText, idempotencyKey,
            [.. p.Lines.Select(l => new CommercialLineInput(l.ItemId, null, l.Quantity, null))]);
        return await drafts.CreateDraftAsync(actor, companyId, input, ct);
    }

    /// <summary>Separate-mode invoice line check from the order line's real Fulfils/Invoices facts (the figures come from the link reader, never from the caller).</summary>
    public static InvoiceBoundVerdict CheckInvoiceLine(CommercialMode mode, LineQuantityView orderLine, decimal requested, bool invoiceCarriesRevenueInSeparateMode = false) =>
        SalesInvoiceQuantityBound.Check(mode, orderLine.Fulfilled, orderLine.Invoiced, requested, invoiceCarriesRevenueInSeparateMode);

    public static SalesTrackedPlanResult ValidateTrackedDelivery(IReadOnlyList<SalesTrackedLine> lines, Guid sourceWarehouseId, IReadOnlyList<SalesLotFact>? lots, IReadOnlyList<SalesSerialFact>? serials, DateOnly operativeDate)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Any(l => l.IsTracked) && (lots is null || serials is null)) return SalesTrackedPlanResult.Refuse(SalesWorkflowRefusal.TrackingFactsMissing);
        return SalesTrackedLinePlanner.PlanDelivery(lines, sourceWarehouseId, lots ?? [], serials ?? [], operativeDate);
    }

    public async Task<SalesApprovalPreparation> PrepareApprovalAsync(CompanyAuditedWork work, SalesFeatureRequest features, CreditLimitRequest creditRequest, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(features); ArgumentNullException.ThrowIfNull(creditRequest);
        var verdict = SalesUnsupportedFeatureGuard.Evaluate(features);
        if (!verdict.Supported) return new(false, verdict.Codes, null);
        var outcome = await (creditLimit ?? NoOpCreditLimitCheck.Instance).EvaluateAsync(work, creditRequest, ct);
        if (outcome != CreditLimitOutcome.NotEvaluated) return new(false, [UnsupportedCreditOutcome], null);
        return new(true, [], outcome);
    }
}
