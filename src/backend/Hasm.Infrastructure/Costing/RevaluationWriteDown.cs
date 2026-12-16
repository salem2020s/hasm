using System.Collections.Immutable;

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
/// <list type="bullet">
/// <item>Target amount T = round_half_away(quantity x unit value) to the currency's minor units, computed exactly (decimal).</item>
/// <item>Write-down never increases an amount (section 9.2 first line): W = max(0, V - T).</item>
/// <item>Moving weighted average: V' = min(V, T); no layers.</item>
/// <item>FIFO, per position: W is allocated only to layers whose amount exceeds their own target T_i = round_half_away(q_i x u), in proportion to the excess e_i = a_i - T_i (E = sum of positive excesses; W is first
/// limited to E), by the largest-remainder rule: shares floor(W x e_i / E) to minor units, the missing minor units one each to the largest fractional parts, the OLDER layer first on a tie. Properties:
/// shares add up to exactly W; 0 &lt;= w_i &lt;= e_i; no layer falls below its own target; the result depends only on the figures and their order.</item>
/// </list>
/// Inputs are refused (<c>revaluation_input_invalid</c>) when a quantity or amount is negative, the unit value is negative, minor units are outside 0..6, an amount has more decimals than the currency,. For FIFO the position's quantity and value are the sums of the layers (the caller reads the layers under the position lock).
/// </summary>
internal static class RevaluationWriteDown
{
    internal static decimal Target(decimal quantity, decimal unitValue, int minorUnits) => decimal.Round(quantity * unitValue, minorUnits, MidpointRounding.AwayFromZero);

    internal static RevaluationWriteDownResult Average(decimal quantity, decimal value, decimal unitValue, int minorUnits)
    {
        Validate(quantity, value, unitValue, minorUnits);
        var target = Target(quantity, unitValue, minorUnits);
        return new(target, Math.Max(0m, value - target), []);
    }

    internal static RevaluationWriteDownResult Fifo(IReadOnlyList<RevaluationLayer> layers, decimal unitValue, int minorUnits)
    {
        var quantity = layers.Sum(l => l.Quantity); var value = layers.Sum(l => l.Amount);
        Validate(quantity, value, unitValue, minorUnits);
        foreach (var l in layers) Validate(l.Quantity, l.Amount, unitValue, minorUnits);
        var target = Target(quantity, unitValue, minorUnits);
        var w = Math.Max(0m, value - target);
        var shares = new decimal[layers.Count];
        if (w > 0m)
        {
            var excess = layers.Select(l => Math.Max(0m, l.Amount - Target(l.Quantity, unitValue, minorUnits))).ToArray();
            var e = excess.Sum();
            w = Math.Min(w, e);                                                                        // the rounding of the targets can make V - T exceed E by minor units
            if (w > 0m)
            {
                var unit = Unit(minorUnits);
                var exact = excess.Select(x => w * x / e).ToArray();
                for (var i = 0; i < shares.Length; i++) shares[i] = decimal.Floor(exact[i] / unit) * unit;
                var missing = (int)decimal.Round((w - shares.Sum()) / unit, 0);
                // the largest fractional part first; the older layer (lower index) first on a tie; only layers with an excess can receive a unit
                var order = Enumerable.Range(0, shares.Length).Where(i => excess[i] > 0m)
                    .OrderByDescending(i => exact[i] - shares[i]).ThenBy(i => i).Take(missing).ToArray();
                if (order.Length != missing) throw new CostingException("revaluation_allocation_inconsistent");
                foreach (var i in order) shares[i] += unit;
            }
        }
        var result = layers.Select((l, i) => new RevaluationLayerResult(shares[i], l.Amount - shares[i])).ToImmutableArray();
        // invariants as a fail-closed backstop (each is also a unit test)
        if (result.Sum(r => r.WriteDown) != w || result.Any(r => r.WriteDown < 0m)) throw new CostingException("revaluation_allocation_inconsistent");
        for (var i = 0; i < result.Length; i++)
            if (result[i].WriteDown > Math.Max(0m, layers[i].Amount - Target(layers[i].Quantity, unitValue, minorUnits))) throw new CostingException("revaluation_allocation_inconsistent");
        return new(target, w, result);
    }

    private static decimal Unit(int minorUnits) { var u = 1m; for (var i = 0; i < minorUnits; i++) u /= 10m; return u; }

    private static void Validate(decimal quantity, decimal amount, decimal unitValue, int minorUnits)
    {
        if (minorUnits is < 0 or > 6 || quantity < 0m || amount < 0m || unitValue < 0m || decimal.Round(amount, minorUnits) != amount) throw new CostingException("revaluation_input_invalid");
    }
}
