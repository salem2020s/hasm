using Hasm.Infrastructure.PurchaseAccounting;
namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the purchase return planning (Phase 3.15 S8). Part of the future API contract; persisted nowhere yet.</summary>
public static class PurchaseReturnRefusal
{
    public const string OriginalRequired = "original_document_required";
    public const string CostUnprovable = "purchase_return_cost_not_provable";
    public const string QuantityExceedsReturnable = "quantity_exceeds_returnable";
    public const string NonPositiveQuantity = "quantity_not_positive";
    public const string PeriodNotOpen = "period_not_open";
    public const string CreditDiffersFromCost = "purchase_return_credit_differs_from_cost";
    public const string FxDifferenceNotSupported = "fx_difference_not_supported";
    public const string SpansInvoicedAndUninvoiced = "purchase_return_spans_invoiced_and_uninvoiced";
    public const string TaxRecoverabilityUndeclared = "tax_recoverability_undeclared";
    public const string TaxRecoverabilityNotSupported = "tax_recoverability_not_supported";
    public const string TaxAccountMissing = "tax_account_missing";
    public const string MappingMissing = "purchase_accounting_mapping_missing";
    public const string SupplierControlAccountMissing = "supplier_control_account_missing";
}

/// <summary>
/// The original receipt (or direct invoice) line a return refers to. <c>OriginalCost</c> and <c>OriginalTax</c> are the amounts of the ORIGINAL posted cost entry (owner decision O3-A, D-336: readable, not reversed). <c>QuantityInvoiced</c> is the part of the
/// received quantity already cleared against supplier invoices (always the full quantity for a direct invoice). <c>ReturnedQuantity/Cost/Tax</c> are earlier returns of this line.
/// </summary>
public sealed record PurchaseReturnOriginal(Guid DocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, decimal Quantity, decimal OriginalCost, decimal OriginalTax, Guid? TaxId,
    bool CostEntryReadable, bool CostEntryReversed, decimal QuantityInvoiced, decimal ReturnedQuantity, decimal ReturnedCost, decimal ReturnedTax, Guid InventoryAccountId);

/// <summary>The return as entered. <c>SupplierCredit</c> is the credit the supplier granted for the line (base currency, including tax); it must equal cost plus tax.</summary>
public sealed record PurchaseReturnInput(Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, int MinorUnits, bool PeriodOpen, decimal Quantity, decimal SupplierCredit);

public sealed record PurchaseReturnPlan(decimal Cost, decimal Tax, bool IsFinalReturn, bool InvoicedState, IReadOnlyList<JournalEntryLine> Journal);

public sealed record PurchaseReturnPlanResult(PurchaseReturnPlan? Plan, string? RefusalCode)
{
    public bool Accepted => Plan is not null;
    public static PurchaseReturnPlanResult Refuse(string code) => new(null, code);
}

/// <summary>
/// Pure planning of a purchase return (Phase 3.15 S8, D-203, O3-A). INERT: no caller, no persistence, creates no stock out itself. Requires the original line, enforces the remaining returnable quantity, values the stock out at the ORIGINAL cost
/// proportionally with ONE rounding (half away from zero, base minor units) and the residual on the final return (the D-204 pattern, so all returns add up to the original exactly), refuses a supplier credit that differs from that cost plus
/// tax (Q-P3 A). Journal: still in GRNI (nothing invoiced) Dr GRNI, Cr inventory; already invoiced Dr supplier control account, Cr inventory, Cr input tax (fully recoverable only). A return that spans invoiced and uninvoiced quantity is
/// REFUSED (open question S8-2: which quantity is returned first is a policy). Cross-currency and cross-rate refused (3.18). The "engine issue cost equals the original cost" proof of the plan row is delivered by the O3-A conditions
/// (<c>CostEntryReadable</c>, not reversed): the stock-out is made AT the original cost entry, never at the moving-average or FIFO issue cost, so no engine reading is needed here; wiring it to the engine is not built.
/// </summary>
public static class PurchaseReturnPlanner
{
    public static PurchaseReturnPlanResult Plan(PurchaseReturnOriginal? o, PurchaseReturnInput r, IReadOnlyDictionary<Guid, TaxDeclaration> taxes, Guid? grniAccountId, Guid? supplierControlAccountId)
    {
        if (o is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.OriginalRequired);
        if (r.Quantity <= 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.NonPositiveQuantity);
        if (!r.PeriodOpen) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.PeriodNotOpen);
        if (!o.CostEntryReadable || o.CostEntryReversed || o.OriginalCost < 0m || o.Quantity <= 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.CostUnprovable);
        if (o.SupplierId != r.SupplierId || !string.Equals(o.CurrencyCode, r.CurrencyCode, StringComparison.Ordinal) || o.ExchangeRate != r.ExchangeRate) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.FxDifferenceNotSupported);
        if (o.ReturnedQuantity + r.Quantity > o.Quantity) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.QuantityExceedsReturnable);
        if (supplierControlAccountId is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.SupplierControlAccountMissing);

        // Returned quantity is taken from the uninvoiced part first only when the whole return fits in it; invoiced only when the whole return fits in the invoiced part that has not been returned. Anything else is refused.
        var uninvoicedLeft = o.Quantity - o.QuantityInvoiced - o.ReturnedQuantity;   // returns so far are assumed to have used the uninvoiced part first (the only rule this planner permits)
        bool invoiced;
        if (uninvoicedLeft >= r.Quantity) invoiced = false;
        else if (uninvoicedLeft <= 0m) invoiced = true;
        else return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.SpansInvoicedAndUninvoiced);
        if (!invoiced && grniAccountId is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.MappingMissing);

        var cost = ReceiptValuationDerivation.Derive(o.OriginalCost, o.Quantity, r.Quantity, o.ReturnedQuantity, o.ReturnedCost, r.MinorUnits);
        decimal tax = 0m;
        Guid? taxAccount = null;
        if (invoiced && (o.OriginalTax > 0m || o.TaxId is not null))
        {
            if (o.TaxId is null || !taxes.TryGetValue(o.TaxId.Value, out var d)) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.TaxRecoverabilityUndeclared);
            if (d.Recoverability == TaxRecoverability.FullyRecoverable)
            {
                if (o.OriginalTax > 0m && d.InputTaxAccountId is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.TaxAccountMissing);
                taxAccount = d.InputTaxAccountId;
            }
            else if (d.Recoverability != TaxRecoverability.ZeroRatedOrExempt || o.OriginalTax != 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.TaxRecoverabilityNotSupported);
            tax = o.OriginalTax == 0m ? 0m : ReceiptValuationDerivation.Derive(o.OriginalTax, o.Quantity, r.Quantity, o.ReturnedQuantity, o.ReturnedTax, r.MinorUnits).Amount;
        }
        if (r.SupplierCredit != cost.Amount + tax) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.CreditDiffersFromCost);

        var journal = new List<JournalEntryLine>();
        if (invoiced)
        {
            journal.Add(new(supplierControlAccountId.Value, cost.Amount + tax, 0m));
            journal.Add(new(o.InventoryAccountId, 0m, cost.Amount));
            if (tax > 0m) journal.Add(new(taxAccount!.Value, 0m, tax));
        }
        else
        {
            journal.Add(new(grniAccountId!.Value, cost.Amount, 0m));
            journal.Add(new(o.InventoryAccountId, 0m, cost.Amount));
        }
        return new(new PurchaseReturnPlan(cost.Amount, tax, cost.IsResidual, invoiced, journal), null);
    }
}
