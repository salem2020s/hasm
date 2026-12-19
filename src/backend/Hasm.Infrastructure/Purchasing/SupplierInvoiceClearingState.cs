namespace Hasm.Infrastructure.Purchasing;

public enum ReceiptLineClearingState { Uncleared = 1, PartiallyCleared = 2, Cleared = 3, FinalResidualCleared = 4 }

public sealed record ReceiptLineClearingStateResult(ReceiptLineClearingState? State, string? InconsistencyCode);

/// <summary>
/// B2-PUR-5 (PHASE-3.15 S6, D-204): derives the clearing state of a receipt line. Inconsistencies reuse <see cref="GrniInconsistencyCodes"/> via <see cref="GrniRegister.Build"/> (no new code). States are mutually exclusive.
/// FinalResidualCleared = fully cleared where the last clearing was the final-residual share (<paramref name="finalResidualApplied"/>, from <see cref="ClearedLine.IsFinalResidual"/>). The PostgreSQL register (0076) is PENDING-CLOUD.
/// </summary>
public static class SupplierInvoiceClearingState
{
    public static ReceiptLineClearingStateResult Derive(GrniReceiptLine line, string baseCurrency, bool finalResidualApplied = false)
    {
        ArgumentNullException.ThrowIfNull(line);
        var report = GrniRegister.Build([line], baseCurrency);
        if (report.Inconsistencies.Count > 0) return new(null, report.Inconsistencies[0].Code);
        var fullyOpenedOut = report.OpenItems.Count == 0;   // open quantity and value both zero
        if (fullyOpenedOut) return new(finalResidualApplied ? ReceiptLineClearingState.FinalResidualCleared : ReceiptLineClearingState.Cleared, null);
        if (line.QuantityCleared == 0m && line.AmountCleared == 0m) return new(ReceiptLineClearingState.Uncleared, null);
        return new(ReceiptLineClearingState.PartiallyCleared, null);
    }
}
