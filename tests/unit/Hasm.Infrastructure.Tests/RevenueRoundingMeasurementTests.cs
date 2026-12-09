using Hasm.Infrastructure.CommercialAccounting;
using Xunit.Abstractions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 OR-2 (i) MEASUREMENT (backlog A-1; deterministic, test-only, no database): over the exhaustive band-1 space of the reachability report (quantity 1..6, gross 1..12, discount 0..gross, every composition of the quantity into deliveries)
/// it counts the compositions that are permanently Pending (some event refused) under option A (per-event rounding, the production planner), option B (cumulative gross and discount rounded separately, the planner variant, cross-checked against an independent integer oracle)
/// and option C (cumulative rounding of the NET only: the non-negativity property only; its gross/discount split rule is NOT designed, D-351, so nothing is implemented for C). Exact integer arithmetic, round half away from zero.
/// </summary>
public sealed class RevenueRoundingMeasurementTests(ITestOutputHelper output)
{
    private static readonly Guid Rev = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid Rec = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly Guid Unb = Guid.Parse("00000000-0000-0000-0000-0000000000b3");
    private static readonly Guid Dis = Guid.Parse("00000000-0000-0000-0000-0000000000b4");

    private static long Round(long n, long d) => (2 * n + d) / (2 * d);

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

    /// <summary>The planner outcome of one composition: null when every event is planned, else the index of the first refused event (later events are never reached: they are Pending too).</summary>
    private static int? PlannerRefusedAt(RevenueRounding rounding, int q, int g, int d, int[] comp)
    {
        var mapping = new RevenueMapping(RecognitionTriggers.DeliveryApproval, RecognitionTriggers.NoTaxRecognition, RecognitionTriggers.GrossWithDiscountAccount, Rev, Rec, Unb, Dis);
        decimal prior = 0m, pg = 0m, pd = 0m;
        for (var e = 0; e < comp.Length; e++)
        {
            var plan = CommercialRevenuePlanner.Plan(RecognitionTriggers.DeliveryApproval, mapping, true, 0, [new RevenueEventLine("1", q, g, d, g - d, 0m, comp[e], prior, pg, pd)], rounding);
            if (plan.IsRefused) return e;
            var a = plan.Attributions[0];
            prior += comp[e]; pg += a.Gross; pd += a.Discount;
        }
        return null;
    }

    /// <summary>Independent oracle of option B: cumulative gross and discount rounded separately; refused when a part is negative or a running bound fails (net above the document's included).</summary>
    private static int? OracleB(int q, int g, int d, int[] comp)
    {
        long cq = 0, pg = 0, pd = 0;
        for (var e = 0; e < comp.Length; e++)
        {
            cq += comp[e]; var final = cq == q;
            var cg = final ? g : Round((long)g * cq, q); var cd = final ? d : Round((long)d * cq, q);
            var eg = cg - pg; var ed = cd - pd;
            if (eg < 0 || ed < 0 || ed > eg || cg > g || cd > d || cg - cd > g - d) return e;
            pg = cg; pd = cd;
        }
        return null;
    }

    private static int? OracleC(int q, int g, int d, int[] comp)
    {
        long cq = 0, pn = 0, net = g - d;
        for (var e = 0; e < comp.Length; e++)
        {
            cq += comp[e];
            var cn = cq == q ? net : Round(net * cq, q);
            if (cn - pn < 0 || cn > net) return e;
            pn = cn;
        }
        return null;
    }

    [Fact]
    public void Band1_refused_composition_counts_of_options_A_B_C_are_pinned()
    {
        long total = 0, a = 0, aNonFinal = 0, b = 0, bNonFinal = 0, c = 0, bRefusedAlsoA = 0, bRefusedNotA = 0;
        for (var q = 1; q <= 6; q++)
        {
            var comps = Compositions(q);
            for (var g = 1; g <= 12; g++)
                for (var d = 0; d <= g; d++)
                    foreach (var comp in comps)
                    {
                        total++;
                        var ra = PlannerRefusedAt(RevenueRounding.PerEvent, q, g, d, comp);
                        var rb = PlannerRefusedAt(RevenueRounding.CumulativeGrossAndDiscount, q, g, d, comp);
                        Assert.Equal(OracleB(q, g, d, comp), rb);   // the planner variant equals the independent oracle in every composition
                        if (OracleC(q, g, d, comp) is not null) c++;
                        if (ra is not null) { a++; if (ra < comp.Length - 1) aNonFinal++; }
                        if (rb is not null) { b++; if (rb < comp.Length - 1) bNonFinal++; if (ra is not null) bRefusedAlsoA++; else bRefusedNotA++; }
                    }
        }
        output.WriteLine($"compositions={total} A={a} (non-final {aNonFinal}) B={b} (non-final {bNonFinal}) C={c} B-and-A={bRefusedAlsoA} B-not-A={bRefusedNotA}");
        Assert.Equal(5670, total);
        Assert.Equal((399L, 399L), (a, aNonFinal));    // the figure of the reachability report, re-measured
        Assert.Equal(0L, c);                           // a cumulative rounding of a non-negative net never gives a negative part (the split into gross and discount is NOT designed)
        Assert.Equal((168L, 168L, 80L, 88L), (b, bNonFinal, bRefusedNotA, bRefusedAlsoA));   // B is NOT a subset of A: 80 compositions that A plans are refused by B
    }


    [Fact]
    public void D353_example_B_still_refuses_delivery_two_and_every_final_event_is_exact()
    {
        // quantity 3, gross 2, discount 1: A refuses delivery 2 (index 1), B takes gross 1 / discount 0, then gross 0 / discount 1 (net -1) and still refuses
        Assert.Equal(1, PlannerRefusedAt(RevenueRounding.PerEvent, 3, 2, 1, [1, 1, 1]));
        Assert.Equal(1, PlannerRefusedAt(RevenueRounding.CumulativeGrossAndDiscount, 3, 2, 1, [1, 1, 1]));
        // 100.00 split 1/1/1 of 3 without discount: 33.33 / 33.34 / 33.33 (the P1-3 example, minor units 2)
        var mapping = new RevenueMapping(RecognitionTriggers.DeliveryApproval, RecognitionTriggers.NoTaxRecognition, RecognitionTriggers.Net, Rev, Rec, Unb, null);
        decimal prior = 0m, pg = 0m; var parts = new List<decimal>();
        foreach (var e in new[] { 1m, 1m, 1m })
        {
            var p = CommercialRevenuePlanner.Plan(RecognitionTriggers.DeliveryApproval, mapping, true, 2, [new RevenueEventLine("1", 3m, 100m, 0m, 100m, 0m, e, prior, pg, 0m)], RevenueRounding.CumulativeGrossAndDiscount);
            Assert.False(p.IsRefused); parts.Add(p.Attributions[0].Net); prior += e; pg += p.Attributions[0].Gross;
        }
        Assert.Equal([33.33m, 33.34m, 33.33m], parts);
        Assert.Equal(100m, parts.Sum());
    }

    [Fact]
    public void Variant_B_is_inert_the_default_is_option_A_and_an_undefined_value_throws()
    {
        var mapping = new RevenueMapping(RecognitionTriggers.DeliveryApproval, RecognitionTriggers.NoTaxRecognition, RecognitionTriggers.Net, Rev, Rec, Unb, null);
        RevenueEventLine[] one = [new("1", 3m, 100m, 0m, 100m, 0m, 1m, 0m, 0m, 0m)];
        var def = CommercialRevenuePlanner.Plan(RecognitionTriggers.DeliveryApproval, mapping, true, 2, one);
        var a = CommercialRevenuePlanner.Plan(RecognitionTriggers.DeliveryApproval, mapping, true, 2, one, RevenueRounding.PerEvent);
        Assert.Equal(def.Attributions, a.Attributions);
        Assert.Throws<ArgumentOutOfRangeException>(() => CommercialRevenuePlanner.Plan(RecognitionTriggers.DeliveryApproval, mapping, true, 2, one, (RevenueRounding)7));
        // no production caller selects B (named member or a cast of the numeric value); the scan must really read files
        string? root = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && root is null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) root = Path.Combine(dir.FullName, "src", "backend");
        Assert.NotNull(root);
        var scanned = 0;
        foreach (var f in Directory.EnumerateFiles(root!, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root!, f).Replace('\\', '/');
            if (rel.StartsWith("obj/") || rel.Contains("/obj/") || rel.StartsWith("bin/") || rel.Contains("/bin/") || rel.EndsWith("CommercialAccounting/CommercialRevenuePlanner.cs")) continue;
            scanned++;
            var text = File.ReadAllText(f);
            Assert.DoesNotContain("CumulativeGrossAndDiscount", text);
            Assert.DoesNotContain("(RevenueRounding)", text);
        }
        Assert.True(scanned > 50, $"only {scanned} files scanned");
    }

    [Fact]
    public void Band1_B_never_over_allocates_final_is_exact_and_parts_sum_to_the_line_total()
    {
        for (var q = 1; q <= 6; q++)
            for (var g = 1; g <= 12; g++)
                for (var d = 0; d <= g; d++)
                    foreach (var comp in Compositions(q))
                    {
                        var mapping = new RevenueMapping(RecognitionTriggers.DeliveryApproval, RecognitionTriggers.NoTaxRecognition, RecognitionTriggers.GrossWithDiscountAccount, Rev, Rec, Unb, Dis);
                        decimal prior = 0m, pg = 0m, pd = 0m; var ok = true;
                        for (var e = 0; e < comp.Length && ok; e++)
                        {
                            var plan = CommercialRevenuePlanner.Plan(RecognitionTriggers.DeliveryApproval, mapping, true, 0, [new RevenueEventLine("1", q, g, d, g - d, 0m, comp[e], prior, pg, pd)], RevenueRounding.CumulativeGrossAndDiscount);
                            if (plan.IsRefused) { ok = false; break; }
                            var a = plan.Attributions[0];
                            prior += comp[e]; pg += a.Gross; pd += a.Discount;
                            Assert.True(pg <= g && pd <= d && pg - pd <= g - d);
                            Assert.Equal(e == comp.Length - 1, a.Final);
                        }
                        if (ok) { Assert.Equal((decimal)g, pg); Assert.Equal((decimal)d, pd); }
                    }
    }
}
