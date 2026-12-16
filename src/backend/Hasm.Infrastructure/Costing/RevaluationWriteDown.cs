using System.Collections.Immutable;
using System.Numerics;

namespace Hasm.Infrastructure.Costing;

/// <summary>One open FIFO layer of the position, oldest first: remaining quantity and remaining amount.</summary>
internal sealed record RevaluationLayer(decimal Quantity, decimal Amount);

/// <summary>The write-down of one layer: its share <see cref="WriteDown"/> and the amount it keeps (<see cref="NewAmount"/> = amount - share).</summary>
internal sealed record RevaluationLayerResult(decimal WriteDown, decimal NewAmount);

/// <summary>The write-down of a position. <see cref="Target"/> is T = round_half_away(Q x u); for FIFO <see cref="Layers"/> holds one entry per input layer, in the same order; for the average method it is empty.</summary>
internal sealed record RevaluationWriteDownResult(decimal Target, decimal WriteDown, ImmutableArray<RevaluationLayerResult> Layers);

/// <summary>
/// PURE arithmetic of the revaluation write-down per item/warehouse position (revaluation contract section 9.1 and 9.2; owner decision RQ-5 option (b) and RQ-6 write-down only, D-255). No database, no journal, no
/// posting, no permission and no caller: revaluation EXECUTION stays CLOSED (the document, its storage, the accounts mapping, the codes and the RQ-9 representation are not built), so this is a tested building block only.
/// All arithmetic is EXACT: quantities, unit values and amounts are scaled to integers (<see cref="BigInteger"/>), so no precision is lost and no overflow occurs; remainders are compared exactly (review M-1).
/// <list type="bullet">
/// <item>Target amount T = round_half_away(quantity x unit value) to the currency's minor units (unit value at most 10 decimals, contract 9.1).</item>
/// <item>Write-down never increases an amount (section 9.2 first line): W = max(0, V - T).</item>
/// <item>Moving weighted average: V' = min(V, T); no layers. A position without quantity is refused (<c>nothing_to_revalue</c>, contract section 13).</item>
/// <item>FIFO, per position: W is allocated only to layers whose amount exceeds their own target T_i = round_half_away(q_i x u), in proportion to the excess e_i = a_i - T_i (E = sum of positive excesses; W is first
/// limited to E), by the largest-remainder rule: shares floor(W x e_i / E) in minor units, the missing minor units one each to the largest EXACT remainders, the OLDER layer first on a tie (step 3). A layer without
/// quantity is not cycled (share 0, amount unchanged, not part of the position's figures); a position whose layers hold no quantity is refused.</item>
/// </list>
/// Properties: shares add up to exactly W; 0 &lt;= w_i &lt;= e_i; no layer falls below its own target; the result depends only on the figures and their order. Every refusal is a <see cref="CostingException"/>
/// (<c>revaluation_input_invalid</c>, <c>nothing_to_revalue</c>, <c>revaluation_allocation_inconsistent</c>); the exception of the arithmetic itself is never an <see cref="OverflowException"/>.
/// </summary>
internal static class RevaluationWriteDown
{
    internal const int MaxUnitValueDecimals = 10;

    internal static decimal Target(decimal quantity, decimal unitValue, int minorUnits)
    {
        CheckMinor(minorUnits); CheckUnit(unitValue); if (quantity < 0m) throw Invalid();
        return FromUnits(TargetUnits(quantity, unitValue, minorUnits), minorUnits);
    }

    internal static RevaluationWriteDownResult Average(decimal quantity, decimal value, decimal unitValue, int minorUnits)
    {
        CheckMinor(minorUnits); CheckUnit(unitValue); CheckAmount(value, minorUnits); if (quantity < 0m) throw Invalid();
        if (quantity == 0m) throw new CostingException("nothing_to_revalue");
        var target = TargetUnits(quantity, unitValue, minorUnits);
        return new(FromUnits(target, minorUnits), FromUnits(BigInteger.Max(BigInteger.Zero, Units(value, minorUnits) - target), minorUnits), []);
    }

    internal static RevaluationWriteDownResult Fifo(IReadOnlyList<RevaluationLayer> layers, decimal unitValue, int minorUnits)
    {
        CheckMinor(minorUnits); CheckUnit(unitValue);
        foreach (var l in layers) { if (l.Quantity < 0m) throw Invalid(); CheckAmount(l.Amount, minorUnits); }
        var active = Enumerable.Range(0, layers.Count).Where(i => layers[i].Quantity > 0m).ToArray();        // a layer without quantity is not cycled
        if (active.Length == 0) throw new CostingException("nothing_to_revalue");
        var quantity = active.Sum(i => layers[i].Quantity);
        var value = active.Aggregate(BigInteger.Zero, (s, i) => s + Units(layers[i].Amount, minorUnits));
        var target = TargetUnits(quantity, unitValue, minorUnits);
        var w = BigInteger.Max(BigInteger.Zero, value - target);
        var shares = new BigInteger[layers.Count];
        if (w > 0)
        {
            var excess = new BigInteger[layers.Count];
            foreach (var i in active) excess[i] = BigInteger.Max(BigInteger.Zero, Units(layers[i].Amount, minorUnits) - TargetUnits(layers[i].Quantity, unitValue, minorUnits));
            var e = excess.Aggregate(BigInteger.Zero, (s, x) => s + x);
            w = BigInteger.Min(w, e);                                                                  // the rounding of the targets can make V - T exceed E by minor units
            if (w > 0)
            {
                var remainder = new BigInteger[layers.Count];
                foreach (var i in active) shares[i] = BigInteger.DivRem(w * excess[i], e, out remainder[i]);   // floor share and its EXACT remainder (compared as integers: remainder / e)
                var missing = (int)(w - shares.Aggregate(BigInteger.Zero, (s, x) => s + x));
                var order = active.Where(i => excess[i] > 0).OrderByDescending(i => remainder[i]).ThenBy(i => i).Take(missing).ToArray();   // larger remainder first; the OLDER layer (lower index) on a tie
                if (order.Length != missing) throw new CostingException("revaluation_allocation_inconsistent");
                foreach (var i in order) shares[i] += 1;
                for (var i = 0; i < shares.Length; i++)
                    if (shares[i] < 0 || shares[i] > excess[i]) throw new CostingException("revaluation_allocation_inconsistent");
            }
        }
        if (shares.Aggregate(BigInteger.Zero, (s, x) => s + x) != w) throw new CostingException("revaluation_allocation_inconsistent");
        var result = layers.Select((l, i) => new RevaluationLayerResult(FromUnits(shares[i], minorUnits), l.Amount - FromUnits(shares[i], minorUnits))).ToImmutableArray();
        return new(FromUnits(target, minorUnits), FromUnits(w, minorUnits), result);
    }

    private static CostingException Invalid() => new("revaluation_input_invalid");
    private static void CheckMinor(int minorUnits) { if (minorUnits is < 0 or > 6) throw Invalid(); }
    private static void CheckUnit(decimal unitValue) { if (unitValue < 0m || Scale(unitValue) > MaxUnitValueDecimals) throw Invalid(); }
    private static void CheckAmount(decimal amount, int minorUnits) { if (amount < 0m || (Scale(amount) > minorUnits && decimal.Round(amount, minorUnits) != amount)) throw Invalid(); }
    private static int Scale(decimal d) => (decimal.GetBits(d)[3] >> 16) & 0xFF;

    private static (BigInteger Mantissa, int Scale) Parts(decimal d)
    {
        var bits = decimal.GetBits(d);
        var m = new BigInteger((uint)bits[0]) | (new BigInteger((uint)bits[1]) << 32) | (new BigInteger((uint)bits[2]) << 64);
        return (m, (bits[3] >> 16) & 0xFF);
    }

    /// <summary>The amount in whole minor units (the amount has no more decimals than the currency: checked by <see cref="CheckAmount"/>).</summary>
    private static BigInteger Units(decimal amount, int minorUnits)
    {
        var (m, s) = Parts(amount);
        return s <= minorUnits ? m * BigInteger.Pow(10, minorUnits - s) : m / BigInteger.Pow(10, s - minorUnits);
    }

    /// <summary>round_half_away(quantity x unit value) in whole minor units, exactly.</summary>
    private static BigInteger TargetUnits(decimal quantity, decimal unitValue, int minorUnits)
    {
        var (qm, qs) = Parts(quantity); var (um, us) = Parts(unitValue);
        var num = qm * um * BigInteger.Pow(10, minorUnits);
        var den = BigInteger.Pow(10, qs + us);
        return (2 * num + den) / (2 * den);                                                            // non-negative operands: half away from zero
    }

    private static decimal FromUnits(BigInteger units, int minorUnits)
    {
        if (units > new BigInteger(decimal.MaxValue)) throw Invalid();
        var d = (decimal)units;
        for (var i = 0; i < minorUnits; i++) d /= 10m;
        return d;
    }
}
