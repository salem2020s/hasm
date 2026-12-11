namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the landed cost L1 gates (Phase 3.15 S10, docs/PHASE-3.15-LANDED-COST-CONTRACT.md sections 5, 6, 16). Part of the future API contract; persisted nowhere yet.</summary>
public static class LandedCostRefusal
{
    public const string ChargeTypeNotApproved = "charge_type_not_capitalisable";   // K4
    public const string SourceDocumentMissing = "charge_source_document_missing";        // K4
    public const string SourceAlreadyUsedBeyondTotal = "charge_exceeds_source_document";   // K14
    public const string LateChargeNotSupported = "late_charge_not_supported";            // LQ-4, until L2
    public const string ForeignCurrencyChargeNotSupported = "fx_difference_not_supported"; // LQ-11
    public const string AllocationBaseMixedUnits = "allocation_base_mixed_units";
    public const string NoAllocableLine = "no_allocable_line";
    public const string ReductionExceedsLineAmount = "reduction_exceeds_line_amount";
    public const string ExplicitSharesDoNotSum = "explicit_shares_do_not_sum_to_charge";
    public const string NegativeStockLine = "charge_on_settling_receipt";                // K16, LQ-18
    public const string AmountNotInMinorUnits = "amount_not_in_minor_units";
    public const string ChargeAcrossReceipts = "at_receipt_charge_spans_receipts";        // LQ-17
}

public enum AllocationBase { Value = 1, Quantity = 2, Explicit = 3 }

/// <summary>One receipt line a charge may be allocated over. <c>BaseUnit</c> is the item base unit (quantity base needs a single one); <c>SettlesNegativeStock</c> refuses the line (K16).</summary>
public sealed record AllocationLine(int LineNo, Guid ReceiptDocumentId, decimal GoodsAmount, decimal BaseQuantity, string BaseUnit, bool SettlesNegativeStock, decimal? ExplicitShare = null);

public sealed record LandedCharge(decimal Amount, int MinorUnits, AllocationBase Base, bool IsAtReceipt, bool IsForeignCurrency, bool TypeApproved, bool HasSourceDocument, decimal SourceTotal, decimal SourceAlreadyCharged);

public sealed record LandedCostAllocationResult(IReadOnlyList<(int LineNo, decimal Share, decimal LineAmount)>? Shares, string? RefusalCode)
{
    public bool Accepted => Shares is not null;
    public static LandedCostAllocationResult Refuse(string code) => new(null, code);
}

/// <summary>
/// The deterministic allocation of one at-receipt landed cost charge over the lines of ONE receipt (contract section 6 rule for bases a and b, base c as entered; invariants K1, K2, K3, K4, K14, K15, K16). Pure, INERT: no caller,
/// no persistence, no journal. Rule: shares are computed on |C| in minor units, each line gets the floor of its exact share, the missing minor units go one each to the largest fractions (lower line number first on a tie), the sign
/// of the charge is restored; a reduction may not take a line below zero (refused, never re-spread). Late charges are refused (L2 does not exist); the line amount handed to the engine is goods amount plus share (K3).
/// </summary>
public static class LandedCostAllocator
{
    private static int ScaleOf(decimal x) => (decimal.GetBits(x)[3] >> 16) & 0xFF;
    /// <summary>The exact integer count of 10^-scale units of a non-negative decimal (trailing zeros beyond the scale are dropped; callers pass only values that fit the scale, or a scale at least as large).</summary>
    private static System.Numerics.BigInteger ToBig(decimal x, int scale)
    {
        var bits = decimal.GetBits(x);
        var mantissa = ((System.Numerics.BigInteger)(uint)bits[2] << 64) | ((System.Numerics.BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        var d = scale - ScaleOf(x);
        return d >= 0 ? mantissa * System.Numerics.BigInteger.Pow(10, d) : mantissa / System.Numerics.BigInteger.Pow(10, -d);
    }

    public static LandedCostAllocationResult Allocate(LandedCharge c, IReadOnlyList<AllocationLine> lines)
    {
        if (!c.TypeApproved) return LandedCostAllocationResult.Refuse(LandedCostRefusal.ChargeTypeNotApproved);
        if (!c.HasSourceDocument) return LandedCostAllocationResult.Refuse(LandedCostRefusal.SourceDocumentMissing);
        if (!c.IsAtReceipt) return LandedCostAllocationResult.Refuse(LandedCostRefusal.LateChargeNotSupported);
        if (c.IsForeignCurrency) return LandedCostAllocationResult.Refuse(LandedCostRefusal.ForeignCurrencyChargeNotSupported);
        if (c.MinorUnits is < 0 or > 6 || Math.Round(c.Amount, c.MinorUnits, MidpointRounding.AwayFromZero) != c.Amount) return LandedCostAllocationResult.Refuse(LandedCostRefusal.AmountNotInMinorUnits);
        if (Math.Abs(c.Amount) + c.SourceAlreadyCharged > c.SourceTotal) return LandedCostAllocationResult.Refuse(LandedCostRefusal.SourceAlreadyUsedBeyondTotal);
        if (lines.Count == 0) return LandedCostAllocationResult.Refuse(LandedCostRefusal.NoAllocableLine);
        if (lines.Select(l => l.ReceiptDocumentId).Distinct().Count() > 1) return LandedCostAllocationResult.Refuse(LandedCostRefusal.ChargeAcrossReceipts);
        if (lines.Any(l => l.SettlesNegativeStock)) return LandedCostAllocationResult.Refuse(LandedCostRefusal.NegativeStockLine);
        var ordered = lines.OrderBy(l => l.LineNo).ToList();
        var abs = Math.Abs(c.Amount);
        var sign = c.Amount < 0m ? -1m : 1m;
        var shares = new decimal[ordered.Count];

        if (c.Base == AllocationBase.Explicit)
        {
            if (ordered.Any(l => l.ExplicitShare is null || Math.Round(l.ExplicitShare.Value, c.MinorUnits, MidpointRounding.AwayFromZero) != l.ExplicitShare || l.ExplicitShare < 0m) || ordered.Sum(l => l.ExplicitShare!.Value) != abs)
                return LandedCostAllocationResult.Refuse(LandedCostRefusal.ExplicitSharesDoNotSum);
            for (var i = 0; i < shares.Length; i++) shares[i] = ordered[i].ExplicitShare!.Value;
        }
        else
        {
            if (c.Base == AllocationBase.Quantity && ordered.Select(l => l.BaseUnit).Distinct(StringComparer.Ordinal).Count() > 1) return LandedCostAllocationResult.Refuse(LandedCostRefusal.AllocationBaseMixedUnits);
            var b = ordered.Select(l => c.Base == AllocationBase.Value ? l.GoodsAmount : l.BaseQuantity).ToArray();
            var total = b.Sum();
            if (total <= 0m || b.Any(x => x < 0m)) return LandedCostAllocationResult.Refuse(LandedCostRefusal.NoAllocableLine);
            // Exact integer arithmetic (K2): bases scaled to integers, share units = floor(|C| units x b_i / B), remainders compared as integers, lower line number first on a tie.
            var scale = b.Max(ScaleOf);
            var bi = b.Select(x => ToBig(x, scale)).ToArray();
            var bigTotal = bi.Aggregate(System.Numerics.BigInteger.Zero, (a, x) => a + x);
            var chargeUnits = ToBig(abs, c.MinorUnits);
            var floors = new System.Numerics.BigInteger[b.Length];
            var rems = new System.Numerics.BigInteger[b.Length];
            for (var i = 0; i < b.Length; i++) floors[i] = System.Numerics.BigInteger.DivRem(chargeUnits * bi[i], bigTotal, out rems[i]);
            var missing = (int)(chargeUnits - floors.Aggregate(System.Numerics.BigInteger.Zero, (a, x) => a + x));
            var order = Enumerable.Range(0, b.Length).OrderByDescending(i => rems[i]).ThenBy(i => i).ToList();
            for (var k = 0; k < missing; k++) floors[order[k]] += 1;
            for (var i = 0; i < b.Length; i++) shares[i] = (decimal)floors[i] / (decimal)System.Numerics.BigInteger.Pow(10, c.MinorUnits);
        }

        var result = new List<(int, decimal, decimal)>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var signed = sign * shares[i];
            var amount = ordered[i].GoodsAmount + signed;
            if (amount < 0m) return LandedCostAllocationResult.Refuse(LandedCostRefusal.ReductionExceedsLineAmount);
            result.Add((ordered[i].LineNo, signed, amount));
        }
        return new(result, null);
    }
}
