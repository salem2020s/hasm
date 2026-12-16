using Hasm.Infrastructure.PurchaseAccounting;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// Authoritative facts a return plan needs, read by the (future) adapter from the immutable original receipt / direct invoice rows and the costing engine. The CALLER never supplies the original quantities, valuation, tax or the carrying cost.
/// </summary>
public interface IPurchaseReturnFactsSource
{
    /// <summary>The original receipt (or direct-invoice) line with all cumulative returned/invoiced figures; null when unknown to the company.</summary>
    PurchaseReturnOriginal? ReadOriginal(Guid documentId, int lineNo);
    /// <summary>The cost the costing engine would issue <paramref name="quantity"/> at; null when it cannot be read (then the return is refused as cost-unprovable).</summary>
    decimal? ReadEngineIssueCost(Guid documentId, int lineNo, decimal quantity);
    /// <summary>Whether the company period the return would fall in is open.</summary>
    bool IsPeriodOpen(DateOnly returnDate);
}

/// <summary>A return as entered by the user: identity, quantity and the explicit lineage. No cost, no valuation, no tax.</summary>
public sealed record PurchaseReturnApplicationRequest(Guid DocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, string BaseCurrency, int MinorUnits, DateOnly ReturnDate,
    decimal Quantity, bool StatutoryPolicyConfirmed, decimal? SupplierCredit, ReturnLineage? Lineage,
    IReadOnlyDictionary<Guid, TaxDeclaration> Taxes, Guid? GrniAccountId, ValidatedSupplierLiabilityAccount? SupplierControlAccount);

/// <summary>
/// M-PUR-05: application-level, NON-POSTING planning of a purchase return. Original quantities/values come from <see cref="IPurchaseReturnFactsSource"/> (immutable receipt or direct-invoice facts), the pool from explicit lineage
/// (<see cref="PurchaseReturnLineageResolver"/>), the arithmetic from the unchanged <see cref="PurchaseReturnPlanner"/> (exact carrying-cost equality, proportional cost with the residual on the final return). A missing original, unreadable cost
/// or missing mapping refuses (fail closed). The result is a plan value only: no stock effect, no journal posting; repeated partial returns use the cumulative figures the source reports. INERT, unregistered.
/// </summary>
public sealed class MasterPurchaseReturnApplication(IPurchaseReturnFactsSource facts)
{
    public PurchaseReturnPlanResult Plan(PurchaseReturnApplicationRequest q)
    {
        ArgumentNullException.ThrowIfNull(q);
        if (q.Quantity <= 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.NonPositiveQuantity);
        var original = facts.ReadOriginal(q.DocumentId, q.LineNo);
        if (original is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.OriginalRequired);
        var cost = facts.ReadEngineIssueCost(q.DocumentId, q.LineNo, q.Quantity);
        if (cost is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.CostUnprovable);
        var input = new PurchaseReturnInput(q.SupplierId, q.CurrencyCode, q.ExchangeRate, q.BaseCurrency, q.MinorUnits, facts.IsPeriodOpen(q.ReturnDate), q.Quantity, cost.Value, q.StatutoryPolicyConfirmed, q.SupplierCredit);
        return PurchaseReturnLineageResolver.PlanWithLineage(original, input, q.Lineage, q.Taxes, q.GrniAccountId, q.SupplierControlAccount);
    }
}
