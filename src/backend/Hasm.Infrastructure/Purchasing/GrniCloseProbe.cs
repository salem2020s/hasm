namespace Hasm.Infrastructure.Purchasing;

public static class GrniCloseCodes
{
    public const string IdentityBroken = "grni_identity_broken";
    public const string PurchaseAccountingPending = "purchase_accounting_pending";
}

public sealed record GrniCloseVerdict(bool Clear, IReadOnlyList<string> Codes, GrniReconciliation Reconciliation, int PendingEntries);

/// <summary>B2-PUR-4 (PHASE-3.15 S9): a period may close only when the GRNI identity holds (reuses <see cref="GrniRegister.Reconcile"/>) and no purchase accounting entry is pending. Both failures are reported together. Pure.</summary>
public static class GrniCloseProbe
{
    public static GrniCloseVerdict Probe(decimal ledgerBalanceCreditPositive, GrniRegisterReport report, int pendingPurchaseAccountingEntries)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (pendingPurchaseAccountingEntries < 0) throw new ArgumentOutOfRangeException(nameof(pendingPurchaseAccountingEntries));
        var rec = GrniRegister.Reconcile(ledgerBalanceCreditPositive, report);
        var codes = new List<string>();
        if (!rec.Holds) codes.Add(GrniCloseCodes.IdentityBroken);
        if (pendingPurchaseAccountingEntries > 0) codes.Add(GrniCloseCodes.PurchaseAccountingPending);
        return new(codes.Count == 0, codes, rec, pendingPurchaseAccountingEntries);
    }
}
