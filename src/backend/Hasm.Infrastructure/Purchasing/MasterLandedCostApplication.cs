namespace Hasm.Infrastructure.Purchasing;

/// <summary>An at-receipt landed-cost charge as entered. <c>Amount</c> is signed (cost positive, reduction negative) and must agree with the sign of the contract charge type.</summary>
public sealed record LandedCostApplicationRequest(string ChargeType, string SourceDocumentKey, decimal SourceStatedTotal, Guid LandedCostDocumentId, decimal Amount, int MinorUnits, AllocationBase Base,
    bool IsAtReceipt, bool IsForeignCurrency, IReadOnlyList<AllocationLine> Lines);

public sealed record LandedCostApplicationPlan(IReadOnlyList<(int LineNo, decimal Share, decimal LineAmount)> Shares, int ContractVersion, string ContractHash, LandedCostClearingReport ClearingReport);

public sealed record LandedCostApplicationResult(LandedCostApplicationPlan? Plan, string? RefusalCode)
{
    public bool Accepted => Plan is not null;
    public static LandedCostApplicationResult Refuse(string code) => new(null, code);
}

/// <summary>
/// M-PUR-06: application-level NON-POSTING landed-cost plan. Composes the B2 approved contract version (no approved version = refusal), the charge register as a read-only view (a duplicate (type, source) and an over-draw of the source total are refused
/// from the register's current rows), the unchanged <see cref="LandedCostAllocator"/> (deterministic exact allocation; late charges, foreign currency and settling-negative-stock lines refused there) and the K13 clearing reconciliation, which is REPORTED
/// for the company's current open items against the supplied clearing balances (it never refuses here and invents no write-off). The plan is a value: this method registers nothing (the register stays untouched), posts nothing and persists nothing; durable
/// persistence of contract versions and charges has no authorized schema in this scope. INERT, unregistered.
/// </summary>
public sealed class MasterLandedCostApplication(LandedCostContractVersions contracts, LandedCostChargeRegister register)
{
    public const string SignMismatch = "landed_cost_charge_sign_mismatch";

    public LandedCostApplicationResult Plan(LandedCostApplicationRequest q, IReadOnlyDictionary<string, decimal> clearingBalanceByType)
    {
        ArgumentNullException.ThrowIfNull(q); ArgumentNullException.ThrowIfNull(clearingBalanceByType);
        var current = contracts.CurrentApproved();
        if (current is null) return LandedCostApplicationResult.Refuse(LandedCostContractCodes.Missing);
        var type = current.Types.FirstOrDefault(t => string.Equals(t.Code, q.ChargeType, StringComparison.Ordinal));
        if (type is null) return LandedCostApplicationResult.Refuse(LandedCostContractCodes.TypeNotCapitalisable);
        if (!type.PermittedBases.Contains(q.Base)) return LandedCostApplicationResult.Refuse(LandedCostContractCodes.BaseNotPermitted);
        if (q.Amount == 0m || string.IsNullOrWhiteSpace(q.SourceDocumentKey) || q.SourceStatedTotal <= 0m || q.LandedCostDocumentId == Guid.Empty) return LandedCostApplicationResult.Refuse(LandedCostChargeRegisterCodes.Invalid);
        if ((type.Sign == LandedChargeSign.Cost) != (q.Amount > 0m)) return LandedCostApplicationResult.Refuse(SignMismatch);

        var rows = register.Snapshot();
        if (rows.Any(r => r.ChargeType == q.ChargeType && r.SourceDocumentKey == q.SourceDocumentKey)) return LandedCostApplicationResult.Refuse(LandedCostChargeRegisterCodes.SourceDuplicate);
        var same = rows.Where(r => r.SourceDocumentKey == q.SourceDocumentKey).ToList();
        if (same.Any(r => r.SourceStatedTotal != q.SourceStatedTotal)) return LandedCostApplicationResult.Refuse(LandedCostChargeRegisterCodes.SourceTotalMismatch);

        var charge = new LandedCharge(q.Amount, q.MinorUnits, q.Base, q.IsAtReceipt, q.IsForeignCurrency, TypeApproved: true, HasSourceDocument: true, q.SourceStatedTotal, same.Sum(r => r.Amount));
        var alloc = LandedCostAllocator.Allocate(charge, q.Lines);
        if (!alloc.Accepted) return LandedCostApplicationResult.Refuse(alloc.RefusalCode!);
        return new(new LandedCostApplicationPlan(alloc.Shares!, current.Number, current.ContentHash, LandedCostClearingReconciliation.Reconcile(clearingBalanceByType, register.OpenItems())), null);
    }
}
