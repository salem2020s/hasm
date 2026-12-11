namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// The pure derivation of a goods receipt line valuation from the SEALED purchase order line (Phase 3.15 slice S5, D-313 Q-P4 b1; design docs/PHASE-3.15-S5-RECEIPT-VALUATION-DESIGN.md section 2). INERT: nothing calls it in production;
/// company migration 0067 (not authorized, branch only) re-derives the same value in PostgreSQL and refuses any other. Rounding is half away from zero to the minor units of the BASE CURRENCY, never the default banker's rounding.
/// A line that completes the order line carries <c>round(LineNet) - sum already valued</c>; a short-closed line is never completed, so its rounding residue stays unvalued (owner decision Q-S5-1, 2026-12-10).
/// </summary>
public static class ReceiptValuationDerivation
{
    public sealed record Result(decimal Amount, bool IsResidual);

    /// <summary>Throws <see cref="ArgumentOutOfRangeException"/> for a quantity that is not positive, a valued quantity beyond the ordered quantity, or minor units outside 0-6 (the guard refuses the same cases).</summary>
    public static Result Derive(decimal sealedLineNet, decimal orderedQuantity, decimal quantityReceived, decimal quantityAlreadyValued, decimal amountAlreadyValued, int minorUnits)
    {
        if (orderedQuantity <= 0m) throw new ArgumentOutOfRangeException(nameof(orderedQuantity));
        if (quantityReceived <= 0m) throw new ArgumentOutOfRangeException(nameof(quantityReceived));
        if (quantityAlreadyValued < 0m || quantityAlreadyValued + quantityReceived > orderedQuantity) throw new ArgumentOutOfRangeException(nameof(quantityAlreadyValued));
        if (minorUnits is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(minorUnits));
        var residual = quantityAlreadyValued + quantityReceived == orderedQuantity;
        var amount = residual
            ? Math.Round(sealedLineNet, minorUnits, MidpointRounding.AwayFromZero) - amountAlreadyValued
            : Math.Round(sealedLineNet * quantityReceived / orderedQuantity, minorUnits, MidpointRounding.AwayFromZero);
        if (amount < 0m) throw new ArgumentOutOfRangeException(nameof(amountAlreadyValued));
        return new(amount, residual);
    }
}
