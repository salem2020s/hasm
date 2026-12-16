using System.Numerics;

namespace Hasm.Infrastructure.Commercial;

/// <summary>One purchase line as the same-purchase bonus allocation sees it. <see cref="Net"/> is the sealed line net (a bonus line carries 0) and <see cref="Tax"/> its sealed tax.</summary>
public sealed record BonusLineInput(int LineNo, Guid ItemId, Guid UnitId, Guid? WarehouseId, decimal Quantity, decimal Net, decimal Tax);

/// <summary>Outcome of <see cref="BonusCostAllocator.Allocate"/>: either the refusal code (always <c>receipt_amount_required</c>, fail closed) or the per-line receipt amounts of the bonus groups ONLY (lines outside a group are valued by the normal source).</summary>
public sealed record BonusAllocationResult(bool Accepted, string? RefusalCode, IReadOnlyList<ReceiptLineAmount> Amounts)
{
    public static BonusAllocationResult Refused() => new(false, BonusCostAllocator.Refusal, []);
}

/// <summary>
/// Same-purchase bonus allocation (Phase 3.13 S5b Part B, OR-18, owner direction P1-5; <c>docs/PHASE-3.13-S5B-DESIGN.md</c> section 8). INERT AND UNWIRED: a pure function, no caller, nothing is registered in production
/// (production registers no <see cref="IReceiptValuationSource"/>; <c>PhysicalTrackProductionGateTests</c> pins that), no migration. The cost of the whole purchase is spread over ALL units received, bonus units included: 1,000.00 over 100 paid + 10 bonus
/// units. The unit cost (9.0909...) is never computed, stored or rounded before multiplying: each line receives <c>total x lineQuantity / groupQuantity</c> computed EXACTLY in integers and rounded ONCE half away from zero to the money
/// decimals (the one rounding rule of the costing engine, <c>CostingMath.Proportion</c>); the LAST line of the group (highest line number) takes the remainder so the group sum equals the total exactly.
/// <para>Identification (design Q-S5b-3 default, inferred, no marker, no migration): a BONUS line has net 0 and tax 0; it belongs to the paid group of the SAME item, unit and warehouse. Anything not provable is refused
/// (<c>receipt_amount_required</c>), never guessed: a bonus line without a paid line of the same item/unit/warehouse, paid lines of one group at different unit prices, a bonus line with a tax component, a group of more than
/// <see cref="MaxGroupLines"/> lines (team technical default, design 8.2 item 4a), a non-positive quantity or a computed amount that is not strictly positive (including the remainder), a total that has more decimals than the
/// money decimals, and a zero total. Gifts, samples and free goods WITHOUT a paid line stay refused (S3e, D-422; PENDING-EVIDENCE, V-13). A missing price is never read as 0: the caller passes only sealed lines.</para>
/// </summary>
public static class BonusCostAllocator
{
    public const string Refusal = "receipt_amount_required";
    /// <summary>Team technical default for review (not a source rule): the remainder differs from its exact share by under (k-1)/2 minor units, at most one for k up to 3.</summary>
    public const int MaxGroupLines = 3;
    private const int QuantityScale = 6;

    public static BonusAllocationResult Allocate(IReadOnlyList<BonusLineInput>? lines, int moneyDecimals)
    {
        if (lines is null || moneyDecimals < 0 || moneyDecimals > 6) return BonusAllocationResult.Refused();
        if (lines.Select(l => l.LineNo).Distinct().Count() != lines.Count) return BonusAllocationResult.Refused();       // a line number appears once
        var amounts = new List<ReceiptLineAmount>();
        foreach (var bucket in lines.GroupBy(l => (l.ItemId, l.UnitId, l.WarehouseId)))
        {
            var bonus = bucket.Where(l => l.Net == 0m).OrderBy(l => l.LineNo).ToList();
            if (bonus.Count == 0) continue;                                                                         // nothing to allocate for this item: the normal source values it
            var paid = bucket.Where(l => l.Net != 0m).OrderBy(l => l.LineNo).ToList();
            var group = bucket.OrderBy(l => l.LineNo).ToList();
            if (paid.Count == 0 || group.Count > MaxGroupLines) return BonusAllocationResult.Refused();
            if (group.Any(l => l.Net < 0m || l.Tax < 0m || l.Quantity <= 0m)) return BonusAllocationResult.Refused();
            if (bonus.Any(l => l.Tax != 0m)) return BonusAllocationResult.Refused();                                // the tax treatment of free goods is NOT READ (V-13): no rule is added
            if (paid.Any(l => l.Net * paid[0].Quantity != paid[0].Net * l.Quantity)) return BonusAllocationResult.Refused();                                          // two paid lines of the group at different unit prices (compared by cross-multiplication, exact, no division)
            if (!TryUnits(paid.Sum(l => l.Net), moneyDecimals, out var total) || total.Sign <= 0) return BonusAllocationResult.Refused();
            var quantities = new List<BigInteger>();
            foreach (var l in group) { if (!TryUnits(l.Quantity, QuantityScale, out var q)) return BonusAllocationResult.Refused(); quantities.Add(q); }
            var whole = quantities.Aggregate(BigInteger.Zero, (a, b) => a + b);
            var shares = new List<BigInteger>(); var running = BigInteger.Zero;
            for (var i = 0; i < group.Count - 1; i++)
            {
                var share = (2 * total * quantities[i] + whole) / (2 * whole);                                       // floor(x + 1/2) for x >= 0 = half away from zero, ONE rounding per line
                shares.Add(share); running += share;
            }
            shares.Add(total - running);                                                                             // the last line takes the remainder: the sum is the total exactly
            if (shares.Any(s => s.Sign <= 0)) return BonusAllocationResult.Refused();
            for (var i = 0; i < group.Count; i++) amounts.Add(new(group[i].LineNo, ToDecimal(shares[i], moneyDecimals)));
        }
        return new(true, null, amounts.OrderBy(a => a.SourceLineNo).ToList());
    }

    /// <summary>The value as an integer count of 10^-<paramref name="scale"/> units, only when it has at most <paramref name="scale"/> decimals.</summary>
    private static bool TryUnits(decimal value, int scale, out BigInteger units)
    {
        units = BigInteger.Zero;
        var shifted = value;
        for (var i = 0; i < scale; i++) shifted *= 10m;
        if (decimal.Truncate(shifted) != shifted) return false;
        units = new BigInteger(shifted);
        return true;
    }

    private static decimal ToDecimal(BigInteger units, int scale)
    {
        var v = (decimal)units;
        for (var i = 0; i < scale; i++) v /= 10m;
        return v;
    }
}
