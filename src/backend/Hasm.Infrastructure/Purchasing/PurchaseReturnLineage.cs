namespace Hasm.Infrastructure.Purchasing;

public enum ReturnTarget { Uninvoiced = 1, Invoiced = 2 }

/// <summary>Stable refusal codes of the return lineage (owner decision E-1, D-601; V-43). Ambiguity is refused, never resolved by an invented order.</summary>
public static class ReturnLineageRefusal
{
    /// <summary>Both an uninvoiced and an invoiced pool could take the quantity and the return names none: ambiguous, fail closed pending evidence and independent accounting review.</summary>
    public const string Ambiguous = "return_lineage_ambiguous";
    public const string DoesNotMatchOriginal = "return_lineage_does_not_match_original";
    public const string IncompleteInvoicedLineage = "return_lineage_invoice_reference_missing";
    public const string UninvoicedWithInvoiceReference = "return_lineage_uninvoiced_with_invoice_reference";
    public const string TargetCannotTakeQuantity = "return_lineage_target_cannot_take_quantity";
}

/// <summary>The explicit original transaction a return refers to: the receipt line (always) and, for an INVOICED return, the supplier invoice line whose cleared quantity is being returned.</summary>
public sealed record ReturnLineage(Guid OriginalDocumentId, int OriginalLineNo, ReturnTarget Target, Guid? InvoiceDocumentId, int? InvoiceLineNo);

public sealed record ReturnLineageResult(bool? Invoiced, string? RefusalCode)
{
    public bool Accepted => Invoiced is not null;
}

/// <summary>
/// E-1 / V-43: decides which pool of a receipt line a return consumes from explicit lineage only. Rules (no universal invoiced-first or uninvoiced-first order): (1) a lineage that names another line than the original is refused; (2) a named
/// pool must hold the whole returned quantity; an INVOICED target must name the invoice line, an UNINVOICED target must not; (3) without lineage, the UNINVOICED pool is chosen only when it is the only pool with returnable quantity; an invoiced return always needs the invoice line (M-2); when both pools have returnable quantity and no lineage is given the return is ambiguous and refused. Whether the invoice line named for an invoiced return really holds the quantity is checked by the wiring against the register
/// (not modelled here). INERT.
/// </summary>
public static class PurchaseReturnLineageResolver
{
    public static ReturnLineageResult Resolve(PurchaseReturnOriginal o, decimal quantity, ReturnLineage? lineage)
    {
        var uninvoiced = o.Quantity - o.QuantityInvoiced - o.ReturnedUninvoicedQuantity;
        var invoiced = o.QuantityInvoiced - o.ReturnedInvoicedQuantity;
        if (lineage is null)
        {
            if (uninvoiced > 0m && invoiced > 0m) return new(null, ReturnLineageRefusal.Ambiguous);
            // review M-2: an INVOICED return always names the supplier invoice line (which invoice and credit note it relates to is otherwise unsubstantiated when a receipt line was cleared by several invoice lines)
            if (invoiced > 0m) return new(null, ReturnLineageRefusal.IncompleteInvoicedLineage);
            return quantity <= uninvoiced ? new(false, null) : new(null, ReturnLineageRefusal.TargetCannotTakeQuantity);
        }
        if (lineage.OriginalDocumentId != o.DocumentId || lineage.OriginalLineNo != o.LineNo) return new(null, ReturnLineageRefusal.DoesNotMatchOriginal);
        if (lineage.Target == ReturnTarget.Invoiced)
        {
            if (lineage.InvoiceDocumentId is null || lineage.InvoiceLineNo is null or < 1) return new(null, ReturnLineageRefusal.IncompleteInvoicedLineage);
            return quantity <= invoiced ? new(true, null) : new(null, ReturnLineageRefusal.TargetCannotTakeQuantity);
        }
        if (lineage.InvoiceDocumentId is not null || lineage.InvoiceLineNo is not null) return new(null, ReturnLineageRefusal.UninvoicedWithInvoiceReference);
        return quantity <= uninvoiced ? new(false, null) : new(null, ReturnLineageRefusal.TargetCannotTakeQuantity);
    }

    /// <summary>The lineage-driven planning entry: resolves the pool from lineage (refusing ambiguity) and then runs the unchanged S8 planner for that pool.</summary>
    public static PurchaseReturnPlanResult PlanWithLineage(PurchaseReturnOriginal? o, PurchaseReturnInput r, ReturnLineage? lineage, IReadOnlyDictionary<Guid, TaxDeclaration> taxes,
        Guid? grniAccountId, ValidatedSupplierLiabilityAccount? supplierControlAccount)
    {
        if (o is null) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.OriginalRequired);
        if (r.Quantity <= 0m) return PurchaseReturnPlanResult.Refuse(PurchaseReturnRefusal.NonPositiveQuantity);
        var l = Resolve(o, r.Quantity, lineage);
        return l.Accepted ? PurchaseReturnPlanner.Plan(o, r, taxes, grniAccountId, supplierControlAccount, l.Invoiced) : PurchaseReturnPlanResult.Refuse(l.RefusalCode!);
    }
}
