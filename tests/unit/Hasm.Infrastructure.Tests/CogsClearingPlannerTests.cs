using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 S4d3-2: the PURE COGS clearing planner (no database, no wiring). Invariants: every plan balances, the cumulative attributed cost never exceeds the issued cost, the rounding residual lands exactly once, returns reverse proportionally, determinism.</summary>
public class CogsClearingPlannerTests
{
    private static readonly Guid K = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid R = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid K2 = Guid.Parse("00000000-0000-0000-0000-00000000000d");
    private const int Minor = 2;

    private static CogsDeliveryLineState Line(string key, decimal cost, decimal exec, decimal kQty = 0m, decimal attributed = 0m, decimal returned = 0m, Guid? holder = null, bool reclass = true)
        => new(key, cost, exec, kQty, attributed, returned, holder ?? K, reclass);

    private static decimal Amount(CogsPlan p, Guid debit, Guid credit)
    {
        var l = p.Lines;
        for (var i = 0; i + 1 < l.Count; i += 2) if (l[i].AccountId == debit && l[i + 1].AccountId == credit) return l[i].Debit;
        return 0m;
    }

    private static void AssertBalanced(CogsPlan p)
    {
        Assert.Equal(p.Lines.Sum(x => x.Debit), p.Lines.Sum(x => x.Credit));
        Assert.All(p.Lines, x => Assert.True((x.Debit > 0m) ^ (x.Credit > 0m)));
    }

    private static CogsDeliveryLineState After(CogsDeliveryLineState s, CogsAttribution a, bool isReturn)
        => s with { KConsumedQuantity = s.KConsumedQuantity + a.KQuantity, AttributedCost = s.AttributedCost + a.KAmount, ReturnedQuantity = s.ReturnedQuantity + (isReturn ? a.Quantity : 0m) };

    public static IEnumerable<object[]> LinkCases() =>
    [
        // cost, executed, link quantity, expected Dr C / Cr K
        [100m, 10m, 6m, 60m],
        [100m, 10m, 10m, 100m],            // whole line: the residual rule gives the exact issued cost
        [10m, 3m, 1m, 3.33m],              // rounding down
        [10m, 3m, 2m, 6.67m],              // rounding up
        [0.01m, 2m, 1m, 0.01m],            // 0.005 rounds away from zero
        [0.03m, 2m, 1m, 0.02m],            // 0.015 rounds away from zero
    ];

    [Theory, MemberData(nameof(LinkCases))]
    public void A_single_link_attributes_the_proportional_cost_and_balances(decimal cost, decimal exec, decimal qty, decimal expected)
    {
        var p = CogsClearingPlanner.PlanReclass([new("l1", Line("d1", cost, exec), qty, C)], Minor);
        Assert.Null(p.Refusal);
        Assert.Equal(expected, Amount(p, C, K));
        AssertBalanced(p);
        Assert.Equal(expected, Assert.Single(p.Attributions).KAmount);
    }

    [Fact]
    public void Several_lines_and_several_account_pairs_aggregate_per_pair_in_a_stable_order()
    {
        var p = CogsClearingPlanner.PlanReclass(
        [
            new("l1", Line("d1", 100m, 10m), 10m, C),
            new("l2", Line("d2", 50m, 5m, holder: K2), 5m, C),
            new("l3", Line("d3", 30m, 3m), 3m, C),      // same pair as l1: aggregated
        ], Minor);
        Assert.Equal(130m, Amount(p, C, K));
        Assert.Equal(50m, Amount(p, C, K2));
        Assert.Equal(4, p.Lines.Count);
        AssertBalanced(p);
        Assert.Equal(["l1", "l2", "l3"], p.Attributions.Select(a => a.Key));
    }

    [Fact]
    public void Zero_cost_needs_no_journal_and_is_never_an_empty_journal()
    {
        var p = CogsClearingPlanner.PlanReclass([new("l1", Line("d1", 0m, 5m), 5m, C)], Minor);
        Assert.True(p.NoJournalRequired);
        Assert.Empty(p.Lines);
        Assert.False(p.IsRefused);
    }

    [Fact]
    public void The_design_example_partial_invoice_return_and_final_invoice_clear_the_holder_in_both_orders()
    {
        // delivery 10 units, cost 100: I1 links 6, a not-yet-recognised return of 3 (T = 30), I2 links 1
        var d = Line("d1", 100m, 10m);
        var i1 = CogsClearingPlanner.PlanReclass([new("i1", d, 6m, C)], Minor);
        Assert.Equal(60m, Amount(i1, C, K));
        d = After(d, i1.Attributions[0], false);
        var ret = CogsClearingPlanner.PlanReturn([new("r1", d, 3m, 30m, R, C)], Minor, 0.01m);
        Assert.Null(ret.Refusal);
        Assert.Equal(30m, Amount(ret, R, K));
        Assert.Equal(0m, Amount(ret, R, C));
        AssertBalanced(ret);
        d = After(d, ret.Attributions[0], true);
        var i2 = CogsClearingPlanner.PlanReclass([new("i2", d, 1m, C)], Minor);
        Assert.Equal(10m, Amount(i2, C, K));   // the residual
        Assert.True(i2.Attributions[0].Final);
        Assert.Equal(100m, Amount(i1, C, K) + Amount(ret, R, K) + Amount(i2, C, K));

        // other order: I2 first, then the return is final and takes the residual
        var e = Line("d1", 100m, 10m);
        var j1 = CogsClearingPlanner.PlanReclass([new("i1", e, 6m, C)], Minor); e = After(e, j1.Attributions[0], false);
        var j2 = CogsClearingPlanner.PlanReclass([new("i2", e, 1m, C)], Minor); e = After(e, j2.Attributions[0], false);
        Assert.Equal(10m, Amount(j2, C, K));
        var r2 = CogsClearingPlanner.PlanReturn([new("r1", e, 3m, 30m, R, C)], Minor, 0.01m);
        Assert.Equal(30m, Amount(r2, R, K));
        Assert.True(r2.Attributions[0].Final);
    }

    [Fact]
    public void Cumulative_rounding_never_exceeds_the_remaining_cost_for_links()
    {
        // cost 0.02, executed 4: three links of 1 (independent rounding would give 0.03)
        var s = Line("d1", 0.02m, 4m);
        decimal total = 0m;
        for (var i = 1; i <= 4; i++)
        {
            var p = CogsClearingPlanner.PlanReclass([new("l", s, 1m, C)], Minor);
            Assert.Null(p.Refusal);
            total += p.Attributions[0].KAmount;
            Assert.True(total <= 0.02m);
            s = After(s, p.Attributions[0], false);
        }
        Assert.Equal(0.02m, total);
    }

    [Fact]
    public void Cumulative_rounding_also_caps_the_k_part_of_returns()
    {
        // H-L1: cost 0.02, executed 4: return 1, link 1, return 1 (T = 0.01 each)
        var s = Line("d1", 0.02m, 4m);
        decimal total = 0m;
        var r1 = CogsClearingPlanner.PlanReturn([new("r1", s, 1m, 0.01m, R, C)], Minor, 0.01m);
        Assert.Null(r1.Refusal); total += r1.Attributions[0].KAmount; s = After(s, r1.Attributions[0], true);
        var l1 = CogsClearingPlanner.PlanReclass([new("l1", s, 1m, C)], Minor);
        total += l1.Attributions[0].KAmount; s = After(s, l1.Attributions[0], false);
        var r2 = CogsClearingPlanner.PlanReturn([new("r2", s, 1m, 0.01m, R, C)], Minor, 0.01m);
        Assert.Null(r2.Refusal); total += r2.Attributions[0].KAmount;
        Assert.True(total <= 0.02m);
    }

    [Fact]
    public void A_return_of_recognised_goods_credits_c_and_the_rows_sum_to_the_stock_in_credit()
    {
        // fully invoiced (K consumed = executed): shape 1 pass-through or fully invoiced shape 2
        var s = Line("d1", 100m, 10m, kQty: 10m, attributed: 100m);
        var p = CogsClearingPlanner.PlanReturn([new("r1", s, 4m, 40m, R, C)], Minor, 0.01m);
        Assert.Null(p.Refusal);
        Assert.Equal(40m, Amount(p, R, C));
        Assert.Equal(0m, Amount(p, R, K));
        AssertBalanced(p);
        Assert.Equal(0m, p.Attributions[0].KQuantity);
    }

    [Fact]
    public void A_return_beyond_the_unrecognised_quantity_splits_into_a_k_part_and_a_c_part_that_sum_to_t()
    {
        // executed 10, 8 invoiced (cost 80 cleared): return 4 = 2 not yet recognised (K) + 2 recognised (C)
        var s = Line("d1", 100m, 10m, kQty: 8m, attributed: 80m);
        var p = CogsClearingPlanner.PlanReturn([new("r1", s, 4m, 40m, R, C)], Minor, 0.01m);
        Assert.Null(p.Refusal);
        Assert.Equal(20m, Amount(p, R, K));      // final: the residual of K
        Assert.Equal(20m, Amount(p, R, C));      // T minus the K part
        Assert.Equal(40m, p.Lines.Sum(l => l.Debit));
        AssertBalanced(p);
    }

    [Fact]
    public void A_final_residual_may_exceed_the_proportional_comparison_but_other_mismatches_are_refused()
    {
        var s = Line("d1", 100m, 3m);   // 33.33 each; returning all three is the final residual 100
        Assert.Null(CogsClearingPlanner.PlanReturn([new("r1", s, 3m, 100m, R, C)], Minor, 0.01m).Refusal);
        var mismatch = CogsClearingPlanner.PlanReturn([new("r1", Line("d1", 100m, 10m), 3m, 35m, R, C)], Minor, 0.01m);
        Assert.Equal(CogsClearingRefusals.ReturnValueMismatch, mismatch.Refusal);
        Assert.Empty(mismatch.Lines);
        // T far below the K part: beyond the tolerance, refused (not a rounding difference)
        var low = CogsClearingPlanner.PlanReturn([new("r1", Line("d1", 100m, 10m), 3m, 10m, R, C)], Minor, 0.01m);
        Assert.Equal(CogsClearingRefusals.ReturnValueMismatch, low.Refusal);
    }

    [Fact]
    public void An_inflated_t_is_refused_even_when_the_k_part_takes_the_final_residual()
    {
        // H-1: cost 100, executed 10, 8 invoiced, return 4 with T = 1000 (the old exemption accepted Dr R 1000 / Cr K 20 / Cr C 980)
        var p = CogsClearingPlanner.PlanReturn([new("r1", Line("d1", 100m, 10m, kQty: 8m, attributed: 80m), 4m, 1000m, R, C)], Minor, 0.01m);
        Assert.Equal(CogsClearingRefusals.ReturnValueMismatch, p.Refusal);
        Assert.Empty(p.Lines);
        // an issue_on_company_k line returning everything with T = 5000
        var q = CogsClearingPlanner.PlanReturn([new("r1", Line("d1", 100m, 10m, reclass: false), 10m, 5000m, R, null)], Minor, 0.01m);
        Assert.Equal(CogsClearingRefusals.ReturnValueMismatch, q.Refusal);
    }

    [Fact]
    public void A_rounding_difference_of_the_k_residual_lands_in_c_as_a_reverse_line_and_balances()
    {
        // cost 100.00, executed 3: one 1-unit link took 33.33; a not-yet-recognised return of 1 takes the cumulative 33.34 (round(66.67) - 33.33); stock-in credit R 33.33
        var s = Line("d1", 100m, 3m, kQty: 1m, attributed: 33.33m);
        var p = CogsClearingPlanner.PlanReturn([new("r1", s, 1m, 33.33m, R, C)], Minor, 0.01m);
        Assert.Null(p.Refusal);
        Assert.Equal(33.33m, Amount(p, R, K));
        Assert.Equal(0.01m, Amount(p, C, K));   // Dr C by the difference
        Assert.Equal(33.34m, p.Lines.Where(l => l.AccountId == K).Sum(l => l.Credit));
        Assert.Equal(-0.01m, p.Attributions[0].OtherAmount);
        AssertBalanced(p);
        // beyond the tolerance it is refused
        Assert.Equal(CogsClearingRefusals.ReturnValueMismatch, CogsClearingPlanner.PlanReturn([new("r1", s, 1m, 33.30m, R, C)], Minor, 0.01m).Refusal);
    }

    [Fact]
    public void Return_and_reclass_agree_on_the_account_check()
    {
        var s = Line("d1", 100m, 10m, kQty: 10m, attributed: 100m);
        Assert.Equal(CogsClearingRefusals.AccountChanged, CogsClearingPlanner.PlanReturn([new("r1", s, 1m, 10m, R, K)], Minor, 0.01m).Refusal);
    }

    [Fact]
    public void Duplicate_keys_and_amounts_finer_than_the_currency_are_malformed()
    {
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("a", Line("d1", 100m, 10m), 1m, C), new("a", Line("d2", 100m, 10m), 1m, C)], Minor));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReturn([new("a", Line("d1", 100m, 10m), 1m, 10m, R, C), new("a", Line("d2", 100m, 10m), 1m, 10m, R, C)], Minor, 0.01m));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("a", Line("d1", 100.005m, 10m), 1m, C)], Minor));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReturn([new("a", Line("d1", 100m, 10m), 1m, 10.001m, R, C)], Minor, 0.01m));
    }

    [Fact]
    public void A_line_recorded_issue_on_company_k_returns_entirely_against_its_holder_and_is_invoiced_without_a_reclass()
    {
        var s = Line("d1", 100m, 10m, reclass: false);
        var inv = CogsClearingPlanner.PlanReclass([new("l1", s, 5m, C)], Minor);
        Assert.True(inv.NoJournalRequired);
        var p = CogsClearingPlanner.PlanReturn([new("r1", s, 5m, 50m, R, null)], Minor, 0.01m);
        Assert.Null(p.Refusal);
        Assert.Equal(50m, Amount(p, R, K));
        Assert.Equal(2, p.Lines.Count);   // never C
    }

    [Fact]
    public void A_part_whose_return_account_equals_the_account_to_credit_posts_no_line()
    {
        var s = Line("d1", 100m, 10m, kQty: 10m, attributed: 100m);
        var p = CogsClearingPlanner.PlanReturn([new("r1", s, 4m, 40m, C, C)], Minor, 0.01m);   // R = C
        Assert.True(p.NoJournalRequired);
        var q = CogsClearingPlanner.PlanReturn([new("r1", Line("d1", 100m, 10m, reclass: false), 4m, 40m, K, null)], Minor, 0.01m);   // R = H
        Assert.True(q.NoJournalRequired);
    }

    [Fact]
    public void Refusals_are_stable_codes_with_no_lines()
    {
        var over = CogsClearingPlanner.PlanReclass([new("l1", Line("d1", 100m, 10m, kQty: 8m, attributed: 80m), 3m, C)], Minor);
        Assert.Equal(CogsClearingRefusals.InvoiceExceedsUnrecognised, over.Refusal);
        Assert.Empty(over.Lines);
        var twice = CogsClearingPlanner.PlanReclass([new("a", Line("d1", 100m, 10m), 6m, C), new("b", Line("d1", 100m, 10m), 5m, C)], Minor);   // running state within one plan
        Assert.Equal(CogsClearingRefusals.InvoiceExceedsUnrecognised, twice.Refusal);
        var ret = CogsClearingPlanner.PlanReturn([new("r", Line("d1", 100m, 10m, returned: 8m), 3m, 30m, R, C)], Minor, 0.01m);
        Assert.Equal(CogsClearingRefusals.ReturnExceedsExecuted, ret.Refusal);
        var same = CogsClearingPlanner.PlanReclass([new("l1", Line("d1", 100m, 10m), 1m, K)], Minor);
        Assert.Equal(CogsClearingRefusals.AccountChanged, same.Refusal);
    }

    [Fact]
    public void Malformed_input_throws()
    {
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("l1", Line("d1", 100m, 10m), 0m, C)], Minor));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("l1", Line("d1", 100m, 0m), 1m, C)], Minor));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("l1", Line("d1", -1m, 10m), 1m, C)], Minor));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("l1", Line("d1", 100m, 10m, attributed: 101m), 1m, C)], Minor));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("a", Line("d1", 100m, 10m), 1m, C), new("b", Line("d1", 200m, 10m), 1m, C)], Minor));
        Assert.Throws<ArgumentOutOfRangeException>(() => CogsClearingPlanner.PlanReclass([], 9));
    }

    [Fact]
    public void The_plan_is_deterministic_and_independent_of_the_input_order()
    {
        CogsLinkInput[] links =
        [
            new("l3", Line("d3", 30.01m, 3m, holder: K2), 2m, C), new("l1", Line("d1", 100m, 7m), 3m, C), new("l2", Line("d2", 12.34m, 5m), 4m, C), new("l4", Line("d1", 100m, 7m), 2m, C),
        ];
        var a = CogsClearingPlanner.PlanReclass(links, Minor);
        var b = CogsClearingPlanner.PlanReclass(links.Reverse().ToArray(), Minor);
        var c = CogsClearingPlanner.PlanReclass(links, Minor);
        Assert.Equal(a.Lines, b.Lines);
        Assert.Equal(a.Lines, c.Lines);
        Assert.Equal(a.Attributions, b.Attributions);
        AssertBalanced(a);
    }

    [Fact]
    public void Property_random_sequences_balance_never_exceed_the_cost_and_place_the_residual_exactly_once()
    {
        var rnd = new Random(20261202);
        for (var iter = 0; iter < 300; iter++)
        {
            var exec = rnd.Next(1, 13);
            var cost = rnd.Next(0, 100000) / 100m;
            var s = Line("d", cost, exec);
            decimal total = 0m; var finals = 0;
            while (s.KConsumedQuantity < s.ExecutedQuantity)
            {
                var room = s.ExecutedQuantity - s.KConsumedQuantity;
                var q = rnd.Next(1, (int)room + 1);
                CogsPlan p;
                if (rnd.Next(2) == 0 && s.ReturnedQuantity + q <= s.ExecutedQuantity)
                {
                    // a not-yet-recognised return whose T is the proportional cost (the final one may differ: exempt)
                    var t = decimal.Round(cost * q / exec, Minor, MidpointRounding.AwayFromZero);
                    p = CogsClearingPlanner.PlanReturn([new("e", s, q, t, R, C)], Minor, 0.01m);
                    Assert.Null(p.Refusal);   // |T - proportional| <= 0.01 is always accepted
                    s = After(s, p.Attributions[0], true);
                }
                else
                {
                    p = CogsClearingPlanner.PlanReclass([new("e", s, q, C)], Minor);
                    Assert.Null(p.Refusal);
                    s = After(s, p.Attributions[0], false);
                }
                AssertBalanced(p);
                total += p.Attributions[0].KAmount;
                Assert.True(total <= cost, $"cost {cost} exec {exec}");
                if (p.Attributions[0].Final) finals++;
            }
            Assert.Equal(cost, total);   // the residual landed exactly, exactly once
            Assert.Equal(1, finals);
        }
    }

    [Fact]
    public void Repeated_recognised_returns_follow_the_cumulative_rule_and_cannot_over_credit_c()
    {
        // M-3: cost 0.02, executed 4, fully recognised; a return of 1 with T 0.01 four times, tolerance 0
        var s = Line("d1", 0.02m, 4m, kQty: 4m, attributed: 0.02m);
        decimal total = 0m;
        for (var i = 0; i < 4; i++)
        {
            var p = CogsClearingPlanner.PlanReturn([new("r", s, 1m, 0.01m, R, C)], Minor, 0m);
            if (p.IsRefused) { Assert.Equal(CogsClearingRefusals.ReturnValueMismatch, p.Refusal); Assert.Equal(1, i); break; }
            total += Amount(p, R, C);
            s = After(s, p.Attributions[0], true);
        }
        Assert.True(total <= 0.02m);
    }

    [Fact]
    public void A_line_state_that_is_not_the_cumulative_rules_result_is_malformed()
    {
        // M-4: 8 of 10 consumed but nothing attributed
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReturn([new("r", Line("d1", 100m, 10m, kQty: 8m, attributed: 0m), 4m, 40m, R, C)], Minor, 0.01m));
        Assert.Throws<ArgumentException>(() => CogsClearingPlanner.PlanReclass([new("l", Line("d1", 100m, 10m, kQty: 10m, attributed: 90m), 1m, C)], Minor));
    }
}
