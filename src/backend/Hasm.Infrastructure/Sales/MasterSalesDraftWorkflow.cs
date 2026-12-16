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

/// <summary>
/// Company-scoped read of the lot and serial facts of the tracked items (the 3.8C balance and serial-register reads). No production adapter exists in the admitted scope: Cloud wiring must supply one over the existing tracking ledger
/// reads (REQUEST recorded in docs/evidence/lb-next/n6/PROGRESS.md). A null answer means "cannot answer" and refuses the tracked line. Lots of other warehouses/companies must never be returned.
/// </summary>
public interface ISalesTrackingFactsReader
{
    Task<IReadOnlyList<SalesLotFact>?> ReadLotsAsync(Guid companyId, Guid warehouseId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default);
    Task<IReadOnlyList<SalesSerialFact>?> ReadSerialsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default);
}

public static class SalesWorkflowRefusal
{
    public const string TrackingFactsAmbiguous = "sales_tracking_facts_ambiguous";
    public const string FulfilmentReaderNotConfigured = "sales_fulfilment_reader_not_configured";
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
public sealed class MasterSalesDraftWorkflow(IQuotationReader quotations, ISalesDraftPort drafts, ICreditLimitCheck? creditLimit = null, MasterSalesFulfilmentService? fulfilment = null, ISalesTrackingFactsReader? tracking = null)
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
            [.. p.Lines.Select(l => new CommercialLineInput(l.ItemId, l.UnitId, l.Quantity, null))]);
        return await drafts.CreateDraftAsync(actor, companyId, input, ct);
    }

    /// <summary>
    /// M-SAL-03 on the draft validation path: the delivered and invoiced quantities of the source order line are read through <see cref="MasterSalesFulfilmentService"/> (company-scoped reader, branch scope, Fulfils/Invoices links); the caller supplies only the
    /// identities (company, order, line) and the requested quantity, never a figure. Missing reader, unknown/out-of-scope order or line, and inconsistent link facts refuse; an absent scope denies (F7).
    /// </summary>
    public async Task<ConfigResult<InvoiceBoundVerdict>> CheckInvoiceLineAsync(Guid companyId, Guid orderId, int orderLineNo, SalesBranchScope? scope, decimal requested, bool invoiceCarriesRevenueInSeparateMode = false, CancellationToken ct = default)
    {
        if (fulfilment is null) return ConfigResult<InvoiceBoundVerdict>.Fail(ConfigStatus.Conflict, SalesWorkflowRefusal.FulfilmentReaderNotConfigured);
        var progress = await fulfilment.ProgressAsync(companyId, orderId, scope, ct);
        if (!progress.IsOk) return ConfigResult<InvoiceBoundVerdict>.Fail(progress.Status, progress.Code!);
        var line = progress.Value!.Lines.FirstOrDefault(l => l.LineNo == orderLineNo);
        if (line is null) return ConfigResult<InvoiceBoundVerdict>.Fail(ConfigStatus.NotFound, MasterSalesFulfilmentService.NotFound);   // an unknown line is indistinguishable from an unknown document
        return ConfigResult<InvoiceBoundVerdict>.Ok(SalesInvoiceQuantityBound.Check(progress.Value.Mode, line.Delivered, line.Invoiced, requested, invoiceCarriesRevenueInSeparateMode));
    }

    /// <summary>
    /// M-SAL-05 on the draft validation path: lot and serial facts are read through <see cref="ISalesTrackingFactsReader"/> (company, source warehouse and the lines' items bound by the call), never taken from the caller. A tracked line with no reader, or a reader
    /// that cannot answer, refuses with <see cref="SalesWorkflowRefusal.TrackingFactsMissing"/>; facts about other items are discarded before planning. Nothing is posted and no serial is changed.
    /// </summary>
    public async Task<SalesTrackedPlanResult> ValidateTrackedDeliveryAsync(Guid companyId, Guid sourceWarehouseId, IReadOnlyList<SalesTrackedLine> lines, DateOnly operativeDate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (companyId == Guid.Empty || sourceWarehouseId == Guid.Empty) return SalesTrackedPlanResult.Refuse(SalesWorkflowRefusal.TrackingFactsMissing);
        var items = lines.Where(l => l.IsTracked).Select(l => l.ItemId).Distinct().ToList();
        IReadOnlyList<SalesLotFact> lots = [];
        IReadOnlyList<SalesSerialFact> serials = [];
        if (items.Count > 0)
        {
            if (tracking is null) return SalesTrackedPlanResult.Refuse(SalesWorkflowRefusal.TrackingFactsMissing);
            var l = await tracking.ReadLotsAsync(companyId, sourceWarehouseId, items, ct);
            var s = await tracking.ReadSerialsAsync(companyId, items, ct);
            if (l is null || s is null) return SalesTrackedPlanResult.Refuse(SalesWorkflowRefusal.TrackingFactsMissing);
            lots = [.. l.Where(x => items.Contains(x.ItemId))]; serials = [.. s.Where(x => items.Contains(x.ItemId))];
        }
        // the B1 planner takes the FIRST matching fact; contradictory or duplicate facts for one identity are ambiguous and refuse before planning
        if (lots.GroupBy(x => (x.ItemId, x.LotCode)).Any(g => g.Count() > 1) || serials.GroupBy(x => (x.ItemId, x.Serial)).Any(g => g.Count() > 1)) return SalesTrackedPlanResult.Refuse(SalesWorkflowRefusal.TrackingFactsAmbiguous);
        return SalesTrackedLinePlanner.PlanDelivery(lines, sourceWarehouseId, lots, serials, operativeDate);
    }

    public async Task<SalesApprovalPreparation> PrepareApprovalAsync(CompanyAuditedWork work, SalesFeatureRequest features, CreditLimitRequest creditRequest, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work); ArgumentNullException.ThrowIfNull(features); ArgumentNullException.ThrowIfNull(creditRequest);
        var verdict = SalesUnsupportedFeatureGuard.Evaluate(features);
        if (!verdict.Supported) return new(false, verdict.Codes, null);
        var outcome = await (creditLimit ?? NoOpCreditLimitCheck.Instance).EvaluateAsync(work, creditRequest, ct);
        if (outcome != CreditLimitOutcome.NotEvaluated) return new(false, [UnsupportedCreditOutcome], null);
        return new(true, [], outcome);
    }
}
