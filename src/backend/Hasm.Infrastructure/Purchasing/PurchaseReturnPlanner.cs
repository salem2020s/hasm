using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PurchaseAccounting;
namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the purchase return planning (Phase 3.15 S8). Part of the future API contract; persisted nowhere yet.</summary>
public static class PurchaseReturnRefusal
{
    public const string OriginalRequired = "original_document_required";
    public const string CostUnprovable = "purchase_return_cost_not_provable";
    public const string StatutoryPolicyUnconfirmed = "purchase_return_statutory_policy_unconfirmed";
    public const string QuantityExceedsReturnable = "quantity_exceeds_returnable";
    public const string NonPositiveQuantity = "quantity_not_positive";
    public const string PeriodNotOpen = "period_not_open";
    public const string CreditDiffersFromCost = "purchase_return_credit_differs_from_cost";
    public const string CreditNotApplicable = "purchase_return_credit_not_applicable_uninvoiced";
    public const string PartyDiffers = "party_differs_from_receipt";
    public const string FxDifferenceNotSupported = "fx_difference_not_supported";
    public const string InvalidExchangeRate = ExchangeRateValidator.InvalidCode;
    public const string SpansInvoicedAndUninvoiced = "purchase_return_spans_invoiced_and_uninvoiced";
    public const string OriginalInconsistent = "original_line_inconsistent";
    public const string TaxRecoverabilityUndeclared = "tax_recoverability_undeclared";
    public const string TaxRecoverabilityNotSupported = "tax_recoverability_not_supported";
    public const string TaxAccountMissing = "tax_account_missing";
    public const string MappingMissing = "purchase_accounting_mapping_missing";
    public const string SupplierControlAccountMissing = "supplier_control_account_missing";
    public const string SupplierControlAccountPartyMismatch = PurchaseAccountRefusal.SupplierControlAccountPartyMismatch;
}

/// <summary>
/// The original receipt (or direct invoice) line a return refers to, as the plan row S8 needs it. <c>RetainedValuation</c> and <c>ExpectedTax</c> are the sealed valuation and tax of the receipt line. Two separate series exist per line:
/// UNINVOICED returns (they consume the same rounding series as invoices, S6: <c>QuantityInvoiced + ReturnedUninvoicedQuantity</c> against <c>RetainedValuation</c>; their tax share is virtual, never posted) and INVOICED returns (a series over the
/// invoiced quantity, <c>AmountInvoiced</c> and <c>TaxInvoiced</c> only; earlier uninvoiced returns never enter it). A direct invoice has <c>QuantityInvoiced = Quantity</c>.
/// </summary>
public sealed record PurchaseReturnOriginal(Guid DocumentId, int LineNo, Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, decimal Quantity, decimal RetainedValuation, decimal ExpectedTax, Guid? TaxId,
    bool CostEntryReadable, bool CostEntryReversed, decimal QuantityInvoiced, decimal AmountInvoiced, decimal TaxInvoiced,
    decimal ReturnedUninvoicedQuantity, decimal ReturnedUninvoicedAmount, decimal ReturnedUninvoicedTaxShare,
    decimal ReturnedInvoicedQuantity, decimal ReturnedInvoicedAmount, decimal ReturnedInvoicedTax, Guid InventoryAccountId);

/// <summary>
/// The return as entered. <c>EngineIssueCost</c> is the cost the costing engine would issue the returned quantity at (its moving-average or FIFO issue cost, read by the future wiring); the stock-out is allowed only where it provably equals the
/// original cost of that quantity (D-256 CQ-10: no specific-identification costing). <c>StatutoryPolicyConfirmed</c> is the company's explicit, audited policy confirmation (D-336 section 3). <c>SupplierCredit</c> is the credit note amount incl. tax
/// for a return of INVOICED goods (null while nothing is invoiced: no credit exists yet).
/// </summary>
public sealed record PurchaseReturnInput(Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, string BaseCurrency, int MinorUnits, bool PeriodOpen, decimal Quantity, decimal EngineIssueCost, bool StatutoryPolicyConfirmed, decimal? SupplierCredit);

/// <summary><c>UninvoicedTaxShare</c> is the virtual tax share of an uninvoiced return that must be recorded on the line (consumed by S6); it is not posted.</summary>
public sealed record PurchaseReturnPlan(decimal Cost, decimal Tax, bool IsFinalReturn, bool InvoicedState, decimal UninvoicedTaxShare, IReadOnlyList<JournalEntryLine> Journal);

public sealed record PurchaseReturnPlanResult(PurchaseReturnPlan? Plan, string? RefusalCode)
{
    public bool Accepted => Plan is not null;
    public static PurchaseReturnPlanResult Refuse(string code) => new(null, code);
}

/// <summary>
/// Pure planning of a purchase return (Phase 3.15 S8, plan row S8, D-203, D-256 CQ-10, D-336 section 3). INERT: no caller, no persistence, creates no stock out itself. Requires the original line and the remaining returnable quantity; the stock
/// out is allowed ONLY where the engine's issue cost equals the original cost of the returned quantity (else <c>purchase_return_cost_not_provable</c>; no specific identification) AND the company's statutory policy is confirmed (else refused).
/// The original cost is proportional with ONE rounding and the residual on the final return of its series (D-204 pattern). A supplier credit that differs from cost plus tax is refused (Q-P3 A). Journals: nothing invoiced yet, Dr GRNI,
/// Cr inventory (no credit exists, none is accepted); invoiced, Dr supplier control account, Cr inventory, Cr input tax (fully recoverable only). Returns take the UNINVOICED quantity first; a return spanning both is refused (open question
/// S8-2). The mapped <c>ReturnClearingAccountId</c> of S4a is deliberately NOT used: a return before the supplier's credit note arrives is not modelled (open question S8-3). Cross-currency and cross-rate are refused (3.18).
/// </summary>
public static class PurchaseReturnPlanner
{
    public static PurchaseReturnPlanResult Plan(PurchaseReturnOriginal? o, PurchaseReturnInput r, IReadOnlyDictionary<Guid, TaxDeclaration> taxes, Guid? grniAccountId, ValidatedSupplierLiabilityAccount? supplierControlAccount, bool? forcedInvoiced = null)
    {
        if (o is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.OriginalRequired);
        if (r.Quantity <= 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.NonPositiveQuantity);
        if (!r.PeriodOpen) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.PeriodNotOpen);
        if (o.SupplierId != r.SupplierId) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.PartyDiffers);
        if (supplierControlAccount is not null && supplierControlAccount.PartyId != r.SupplierId) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.SupplierControlAccountPartyMismatch);
        if (!string.Equals(o.CurrencyCode, r.CurrencyCode, StringComparison.Ordinal)) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.FxDifferenceNotSupported);
        if (!string.Equals(r.CurrencyCode, r.BaseCurrency, StringComparison.Ordinal) && (!ExchangeRateValidator.IsValid(r.ExchangeRate) || !ExchangeRateValidator.IsValid(o.ExchangeRate)))
            return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.InvalidExchangeRate);
        if (o.ExchangeRate != r.ExchangeRate) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.FxDifferenceNotSupported);
        if (!r.StatutoryPolicyConfirmed) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.StatutoryPolicyUnconfirmed);
        if (!o.CostEntryReadable || o.CostEntryReversed || o.RetainedValuation < 0m || o.Quantity <= 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.CostUnprovable);
        if (o.QuantityInvoiced < 0m || o.ReturnedUninvoicedQuantity < 0m || o.ReturnedInvoicedQuantity < 0m || o.QuantityInvoiced + o.ReturnedUninvoicedQuantity > o.Quantity || o.ReturnedInvoicedQuantity > o.QuantityInvoiced
            || o.AmountInvoiced + o.ReturnedUninvoicedAmount > o.RetainedValuation || o.ReturnedInvoicedAmount > o.AmountInvoiced || o.ReturnedInvoicedTax > o.TaxInvoiced || o.TaxInvoiced + o.ReturnedUninvoicedTaxShare > o.ExpectedTax)
            return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.OriginalInconsistent);
        var uninvoicedAvailable = o.Quantity - o.QuantityInvoiced - o.ReturnedUninvoicedQuantity;
        var invoicedAvailable = o.QuantityInvoiced - o.ReturnedInvoicedQuantity;
        if (r.Quantity > uninvoicedAvailable + invoicedAvailable) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.QuantityExceedsReturnable);
        bool invoiced;
        if (forcedInvoiced is bool forced)
        {
            // E-1 (D-601): the pool is chosen by explicit lineage (PurchaseReturnLineageResolver), never by a built-in order; the chosen pool must hold the whole quantity
            invoiced = forced;
            if (r.Quantity > (forced ? invoicedAvailable : uninvoicedAvailable)) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.QuantityExceedsReturnable);
        }
        else if (uninvoicedAvailable >= r.Quantity) invoiced = false;
        else if (uninvoicedAvailable <= 0m) invoiced = true;
        else return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.SpansInvoicedAndUninvoiced);
        if (supplierControlAccount is null && invoiced) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.SupplierControlAccountMissing);
        if (!invoiced && grniAccountId is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.MappingMissing);

        ReceiptValuationDerivation.Result cost;
        decimal tax = 0m, taxShare = 0m;
        try
        {
            if (invoiced)
            {
                cost = ReceiptValuationDerivation.Derive(o.AmountInvoiced, o.QuantityInvoiced, r.Quantity, o.ReturnedInvoicedQuantity, o.ReturnedInvoicedAmount, r.MinorUnits);
                if (o.TaxInvoiced > 0m) tax = ReceiptValuationDerivation.Derive(o.TaxInvoiced, o.QuantityInvoiced, r.Quantity, o.ReturnedInvoicedQuantity, o.ReturnedInvoicedTax, r.MinorUnits).Amount;
            }
            else
            {
                var consumedQty = o.QuantityInvoiced + o.ReturnedUninvoicedQuantity;
                cost = ReceiptValuationDerivation.Derive(o.RetainedValuation, o.Quantity, r.Quantity, consumedQty, o.AmountInvoiced + o.ReturnedUninvoicedAmount, r.MinorUnits);
                if (o.ExpectedTax > 0m) taxShare = ReceiptValuationDerivation.Derive(o.ExpectedTax, o.Quantity, r.Quantity, consumedQty, o.TaxInvoiced + o.ReturnedUninvoicedTaxShare, r.MinorUnits).Amount;
            }
        }
        catch (ArgumentOutOfRangeException) { return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.OriginalInconsistent); }

        if (r.EngineIssueCost != cost.Amount) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.CostUnprovable);

        Guid? taxAccount = null;
        if (invoiced && (o.TaxInvoiced > 0m || o.TaxId is not null))
        {
            if (o.TaxId is null || !taxes.TryGetValue(o.TaxId.Value, out var d)) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.TaxRecoverabilityUndeclared);
            if (d.Recoverability == TaxRecoverability.FullyRecoverable)
            {
                if (tax > 0m && d.InputTaxAccountId is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.TaxAccountMissing);
                taxAccount = d.InputTaxAccountId;
            }
            else if (d.Recoverability != TaxRecoverability.ZeroRatedOrExempt || o.TaxInvoiced != 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.TaxRecoverabilityNotSupported);
        }
        if (invoiced) { if (r.SupplierCredit != cost.Amount + tax) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.CreditDiffersFromCost); }
        else if (r.SupplierCredit is not null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.CreditNotApplicable);

        var journal = new List<JournalEntryLine>();
        if (invoiced)
        {
            journal.Add(new(supplierControlAccount!.AccountId, cost.Amount + tax, 0m));
            journal.Add(new(o.InventoryAccountId, 0m, cost.Amount));
            if (tax > 0m) journal.Add(new(taxAccount!.Value, 0m, tax));
        }
        else
        {
            journal.Add(new(grniAccountId!.Value, cost.Amount, 0m));
            journal.Add(new(o.InventoryAccountId, 0m, cost.Amount));
        }
        return new(new PurchaseReturnPlan(cost.Amount, tax, cost.IsResidual, invoiced, taxShare, journal), null);
    }
}
