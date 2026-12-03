using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-6a: the exhaustive rounding-reachability report of OQ-2 (test-only; reads nothing, writes nothing). Scenario space: ONE order line of quantity Q (1..6), gross G (1..MaxGross) and discount D (0..G) in whole minor units (integer arithmetic is identical at every scale, so scale 0 and 2 differ only in formatting),
/// delivered in every composition of Q (delivery lines, each recognised by <see cref="CommercialRevenuePlanner"/> as a DELIVERY event on the approved original terms, OQ-1) and invoiced in every composition of Q (invoice amounts = the D-204 planner amounts as INVOICE events),
/// linked in EVERY contingency table (links x[l,j] >= 0 with row sums = invoice quantities, column sums = delivery quantities), invoices approved in order l, links of an invoice in order j.
/// For BOTH release methods (CUMULATIVE rounding = the production method; PER-LINK rounding = round(net_j x q / qty_j), the rejected alternative, kept ONLY here) it counts: scenarios whose released amount differs from the D-204 invoice amount for some invoice (that invoice would be permanently unapprovable under literal Q1),
/// scenarios where the cumulative release of a delivery line exceeds its recognised net at some point, and scenarios where the final cumulative release differs from the recognised net (a stranded or over-released unbilled balance).
/// It also counts, per (Q, G, D), the delivery compositions that are PERMANENTLY Pending under the OQ-1 allocation (the planner refuses a non-final or final delivery event: D-353 M1) and the invoice compositions the D-204 planner itself refuses.
/// </summary>
internal static class ReconciliationReachability
{
    internal sealed record MethodResult(long ScenariosWithInvoiceMismatch, long MismatchedInvoices, long ScenariosWithOverRelease, long ScenariosWithStrandedFinal, long ScenariosWithZeroAmountLink);

    internal sealed record Report(long Scenarios, MethodResult Cumulative, MethodResult PerLink, long DeliveryCompositions, long DeliveryCompositionsRefused, long DeliveryRefusedOnNonFinalEvent,
        long InvoiceCompositions, long InvoiceCompositionsRefused, long ScenariosSkippedInvoiceRefused, long ScenariosSkippedDeliveryRefused);

    private static readonly Guid Rev = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Rec = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid Unb = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid Dis = Guid.Parse("00000000-0000-0000-0000-0000000000a4");

    public static Report Run(int maxQuantity, int maxGross, int minGross = 1)
    {
        long scenarios = 0, dc = 0, dcRefused = 0, dcNonFinal = 0, ic = 0, icRefused = 0, skipInv = 0, skipDel = 0;
        long[] cum = new long[5], per = new long[5];
        for (var q = 1; q <= maxQuantity; q++)
        {
            var comps = Compositions(q);
            var tables = new Dictionary<(int, int), List<int[]>>();
            for (var di = 0; di < comps.Count; di++)
                for (var ii = 0; ii < comps.Count; ii++) tables[(di, ii)] = Tables(comps[di], comps[ii]);
            for (var g = minGross; g <= maxGross; g++)
                for (var d = 0; d <= g; d++)
                {
                    var dNet = new long[comps.Count][]; var iNet = new long[comps.Count][];
                    for (var c = 0; c < comps.Count; c++)
                    {
                        dc++; ic++;
                        dNet[c] = Events(RecognitionTriggers.DeliveryApproval, q, g, d, comps[c], out var delRefusedAt);
                        if (dNet[c] is null) { dcRefused++; if (delRefusedAt < comps[c].Length - 1) dcNonFinal++; }
                        iNet[c] = Events(RecognitionTriggers.InvoiceApproval, q, g, d, comps[c], out _);
                        if (iNet[c] is null) icRefused++;
                    }
                    for (var di = 0; di < comps.Count; di++)
                        for (var ii = 0; ii < comps.Count; ii++)
                        {
                            if (dNet[di] is null) { skipDel += tables[(di, ii)].Count; continue; }
                            if (iNet[ii] is null) { skipInv += tables[(di, ii)].Count; continue; }
                            foreach (var t in tables[(di, ii)])
                            {
                                scenarios++;
                                Judge(comps[di], comps[ii], dNet[di], iNet[ii], t, cumulative: true, cum);
                                Judge(comps[di], comps[ii], dNet[di], iNet[ii], t, cumulative: false, per);
                            }
                        }
                }
        }
        return new(scenarios, new(cum[0], cum[1], cum[2], cum[3], cum[4]), new(per[0], per[1], per[2], per[3], per[4]), dc, dcRefused, dcNonFinal, ic, icRefused, skipInv, skipDel);
    }

    /// <summary>Plays one scenario: counts[0] scenarios with an invoice mismatch, [1] mismatched invoices, [2] scenarios with a release above the net at some point, [3] scenarios whose final release differs from the net, [4] scenarios with a link that releases an amount of ZERO (the design 3.4 line guard refuses a zero amount).</summary>
    private static void Judge(int[] del, int[] inv, long[] delNet, long[] invNet, int[] table, bool cumulative, long[] counts)
    {
        var m = del.Length;
        var cq = new int[m]; var cr = new long[m];
        var mismatched = 0; var over = false; var zero = false;
        for (var l = 0; l < inv.Length; l++)
        {
            long released = 0;
            for (var j = 0; j < m; j++)
            {
                var x = table[l * m + j];
                if (x == 0) continue;
                var amount = cumulative
                    ? Round(delNet[j] * (cq[j] + x), del[j]) - Round(delNet[j] * cq[j], del[j])
                    : Round(delNet[j] * x, del[j]);
                if (amount == 0) zero = true;
                cq[j] += x; cr[j] += amount; released += amount;
                if (cr[j] > delNet[j]) over = true;
            }
            if (released != invNet[l]) mismatched++;
        }
        var stranded = false;
        for (var j = 0; j < m; j++) if (cr[j] != delNet[j]) stranded = true;
        if (mismatched > 0) { counts[0]++; counts[1] += mismatched; }
        if (over) counts[2]++;
        if (stranded) counts[3]++;
        if (zero) counts[4]++;
    }

    /// <summary>Half away from zero of numerator / denominator (non-negative operands).</summary>
    private static long Round(long numerator, long denominator) => (2 * numerator + denominator) / (2 * denominator);

    /// <summary>The D-204 / OQ-1 event nets of a composition, each from the production revenue planner (priors from the earlier events); null when the planner refuses any event (<paramref name="refusedAt"/> = index of the first refused event).</summary>
    private static long[]? Events(int trigger, int q, int g, int d, int[] comp, out int refusedAt)
    {
        refusedAt = -1;
        var mapping = new RevenueMapping(trigger, RecognitionTriggers.NoTaxRecognition, RecognitionTriggers.GrossWithDiscountAccount, Rev, Rec, trigger == RecognitionTriggers.DeliveryApproval ? Unb : null, Dis);
        var nets = new long[comp.Length];
        decimal prior = 0m, priorGross = 0m, priorDisc = 0m;
        for (var e = 0; e < comp.Length; e++)
        {
            var line = new RevenueEventLine("1", q, g, d, g - d, 0m, comp[e], prior, priorGross, priorDisc);
            var plan = CommercialRevenuePlanner.Plan(trigger, mapping, true, 0, [line]);
            if (plan.IsRefused) { refusedAt = e; return null; }
            var a = plan.Attributions[0];
            nets[e] = (long)a.Net; prior += comp[e]; priorGross += a.Gross; priorDisc += a.Discount;
        }
        return nets;
    }

    private static List<int[]> Compositions(int n)
    {
        var all = new List<int[]>();
        void Go(int left, List<int> acc)
        {
            if (left == 0) { all.Add([.. acc]); return; }
            for (var p = 1; p <= left; p++) { acc.Add(p); Go(left - p, acc); acc.RemoveAt(acc.Count - 1); }
        }
        Go(n, []);
        return all;
    }

    /// <summary>Every non-negative integer matrix (row-major, invoices x deliveries) with the given row sums and column sums.</summary>
    private static List<int[]> Tables(int[] del, int[] inv)
    {
        var all = new List<int[]>();
        var cell = new int[inv.Length * del.Length]; var colLeft = (int[])del.Clone();
        void Row(int l)
        {
            if (l == inv.Length) { if (colLeft.All(c => c == 0)) all.Add((int[])cell.Clone()); return; }
            void Col(int j, int left)
            {
                if (j == del.Length - 1)
                {
                    if (left > colLeft[j]) return;
                    cell[l * del.Length + j] = left; colLeft[j] -= left; Row(l + 1); colLeft[j] += left; cell[l * del.Length + j] = 0; return;
                }
                for (var x = 0; x <= Math.Min(left, colLeft[j]); x++)
                {
                    cell[l * del.Length + j] = x; colLeft[j] -= x; Col(j + 1, left - x); colLeft[j] += x; cell[l * del.Length + j] = 0;
                }
            }
            Col(0, inv[l]);
        }
        Row(0);
        return all;
    }
}
