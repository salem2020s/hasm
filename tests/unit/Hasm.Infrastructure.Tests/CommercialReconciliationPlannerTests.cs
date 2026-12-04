using Hasm.Infrastructure.CommercialAccounting;
using Xunit.Abstractions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-6a: the PURE unbilled reconciliation planner and judge (no database, no wiring, nothing activated). Expectations are written by hand from the S4d-6 design 3.3 / section 4 (I1, I2, I3), D-204 and OQ-2 (a), never taken from the planner;
/// the rounding oracle is an independent decimal computation (<c>decimal.Round</c>, half away from zero), not the production integer code.
/// </summary>
public class CommercialReconciliationPlannerTests(ITestOutputHelper output)
{
    private static readonly Guid Rec = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid U1 = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid U2 = Guid.Parse("00000000-0000-0000-0000-0000000000b3");

    private static RecognizedDeliveryLine Del(string key, decimal qty, decimal net, decimal priorQty = 0m, decimal priorAmount = 0m, Guid? u = null, bool live = true, bool ret = false, Guid? effective = null, Guid? receivable = null)
        => new(key, qty, net, u ?? U1, receivable ?? Rec, effective ?? u ?? U1, live, ret, priorQty, priorAmount);

    private static ReconciliationInvoiceLine Inv(string key, decimal sealed_, params (string Link, string Del, decimal Qty)[] links)
        => new(key, links.Sum(l => l.Qty), sealed_, 0m, links.Select(l => new ReconciliationLink(l.Link, l.Del, l.Qty)).ToList());

    private static string? Refusal(IReadOnlyList<RecognizedDeliveryLine> d, params ReconciliationInvoiceLine[] i) => CommercialReconciliationPlanner.Plan(Rec, true, 2, d, i).Refusal;

    /// <summary>Independent oracle: round half away from zero of net x c / qty in minor units, decimal arithmetic.</summary>
    private static decimal Oracle(decimal net, decimal c, decimal qty, int minor)
    {
        var scale = (decimal)Math.Pow(10, minor);
        return decimal.Round(net * scale * c / qty, 0, MidpointRounding.AwayFromZero) / scale;
    }

    // ---- shapes (hand-written) ----
    [Fact]
    public void Full_invoice_of_one_delivery_line_debits_receivable_and_credits_unbilled_only()
    {
        var p = CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 90m)], [Inv("i1", 90m, ("k1", "d1", 10m))]);
        Assert.Null(p.Refusal);
        Assert.Equal([new RevenuePlanLine(Rec, 90m, 0m), new RevenuePlanLine(U1, 0m, 90m)], p.Lines);
        Assert.Equal(new ReconciliationAttribution("i1", "k1", "d1", 10m, 90m, true), Assert.Single(p.Attributions));
    }

    [Fact]
    public void Revenue_is_never_credited_and_only_receivable_and_unbilled_accounts_appear()
    {
        for (var q = 1; q <= 6; q++)
            for (var parts = 1; parts <= Math.Min(3, q); parts++)
            {
                var plans = PlanSequence(q, 7.35m, parts, 2);
                foreach (var p in plans)
                {
                    Assert.All(p.Lines, l => Assert.Contains(l.AccountId, new[] { Rec, U1 }));
                    Assert.Equal(p.Lines.Sum(l => l.Debit), p.Lines.Sum(l => l.Credit));
                    Assert.All(p.Lines, l => Assert.True((l.Debit > 0m) ^ (l.Credit > 0m)));
                }
            }
    }

    [Fact]
    public void Two_deliveries_and_two_unbilled_accounts_credit_each_account_once_and_debit_the_receivable_once()
    {
        // d1: 4 units net 40.00 (U1), d2: 2 units net 10.01 (U2); one invoice line of 6 units linked to both: 40.00 + 10.01
        var d = new[] { Del("d1", 4m, 40m), Del("d2", 2m, 10.01m, u: U2, effective: U2) };
        var p = CommercialReconciliationPlanner.Plan(Rec, true, 2, d, [Inv("i1", 50.01m, ("k1", "d1", 4m), ("k2", "d2", 2m))]);
        Assert.Null(p.Refusal);
        Assert.Equal([new RevenuePlanLine(Rec, 50.01m, 0m), new RevenuePlanLine(U1, 0m, 40m), new RevenuePlanLine(U2, 0m, 10.01m)], p.Lines);
        Assert.Equal([true, true], p.Attributions.Select(a => a.Final));
    }

    [Fact]
    public void Two_links_of_one_delivery_line_in_one_invoice_credit_that_account_once_with_the_sum()
    {
        var p = CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 100m)], [Inv("i1", 30m, ("k1", "d1", 1m), ("k2", "d1", 2m))]);
        Assert.Null(p.Refusal);
        Assert.Equal([new RevenuePlanLine(Rec, 30m, 0m), new RevenuePlanLine(U1, 0m, 30m)], p.Lines);
        Assert.Equal([10m, 20m], p.Attributions.Select(a => a.Amount));
    }

    [Fact]
    public void Several_invoice_lines_advance_one_running_cumulative_quantity_of_the_same_delivery_line()
    {
        // d1: qty 5 net 3.00. Invoice lines of 1 unit each in ONE invoice: releases 0.60 -> round(0.6)=... in minor units (cents): R(c)=round(300c/5): 60,120,180,240,300 exactly
        var p = CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 5m, 3m)],
            [Inv("i1", 0.60m, ("k1", "d1", 1m)), Inv("i2", 0.60m, ("k2", "d1", 1m)), Inv("i3", 1.80m, ("k3", "d1", 3m))]);
        Assert.Null(p.Refusal);
        Assert.Equal(3m, p.Lines[0].Debit);
        Assert.Equal([false, false, true], p.Attributions.Select(a => a.Final));
    }

    // ---- THE rounding invariant (I2): qty 5 / net 3 (whole units), four 1-unit links ----
    [Fact]
    public void Qty5_net3_four_one_unit_links_cumulative_rounding_never_exceeds_net_and_is_exact_at_the_final_link()
    {
        // hand-written: R(c) = round(3c/5), half away from zero: R(1)=round(.6)=1, R(2)=round(1.2)=1, R(3)=round(1.8)=2, R(4)=round(2.4)=2, R(5)=3.
        // so the five 1-unit links release 1, 0, 1, 0, 1 (cumulative 1, 1, 2, 2, 3). Per-link rounding would release round(.6)=1 four times = 4 > 3 after the fourth link (review PR 438 M3).
        decimal[] expectedLink = [1m, 0m, 1m, 0m, 1m]; decimal[] expectedCumulative = [1m, 1m, 2m, 2m, 3m];
        decimal priorQty = 0m, priorAmount = 0m;
        for (var i = 0; i < 5; i++)
        {
            var p = CommercialReconciliationPlanner.Plan(Rec, true, 0, [Del("d1", 5m, 3m, priorQty, priorAmount)], [Inv("i", expectedLink[i], ("k", "d1", 1m))]);
            Assert.Null(p.Refusal);
            var a = Assert.Single(p.Attributions);
            Assert.Equal(expectedLink[i], a.Amount);
            Assert.Equal(i == 4, a.Final);
            priorQty += 1m; priorAmount += a.Amount;
            Assert.Equal(expectedCumulative[i], priorAmount);
            Assert.True(priorAmount <= 3m, "the cumulative release never exceeds the recognised net");
        }
        Assert.Equal(3m, priorAmount);
    }

    [Fact]
    public void Qty5_net3_four_links_judged_ok_by_the_judge_and_the_per_link_amounts_are_judged_inconsistent_or_exceeding()
    {
        Assert.True(CommercialReconciliationJudge.Judge(5m, 3m, 0, [new(1m, 1m, false), new(1m, 0m, false), new(1m, 1m, false), new(1m, 0m, false), new(1m, 1m, true)]).IsOk);
        // the rejected per-link method: 1, 1, 1, 1 releases 4 > 3
        var j = CommercialReconciliationJudge.Judge(5m, 3m, 0, [new(1m, 1m, false), new(1m, 1m, false), new(1m, 1m, false), new(1m, 1m, false)]);
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, j.Refusal);   // link 2 is already not the cumulative release (0)
    }

    [Fact]
    public void Every_split_of_qty_1_to_6_over_1_to_3_invoices_for_minor_units_0_and_2_keeps_cumulative_bounds_and_is_exact_at_the_final_link()
    {
        decimal[] nets0 = [1m, 2m, 3m, 4m, 5m, 7m, 10m, 11m, 13m, 100m];
        decimal[] nets2 = [0.01m, 0.02m, 0.03m, 0.07m, 0.99m, 3.00m, 7.35m, 10.01m, 99.99m, 1234.56m];
        var checkedSplits = 0;
        foreach (var (minor, nets) in new[] { (0, nets0), (2, nets2) })
            foreach (var net in nets)
                for (var q = 1; q <= 6; q++)
                    foreach (var split in Splits(q, 3))
                    {
                        decimal cq = 0m, ca = 0m;
                        var state = new List<ReconciledLinkState>();
                        for (var s = 0; s < split.Length; s++)
                        {
                            var oracleAmount = Oracle(net, cq + split[s], q, minor) - Oracle(net, cq, q, minor);
                            var p = CommercialReconciliationPlanner.Plan(Rec, true, minor, [Del("d", q, net, cq, ca)], [Inv("i", oracleAmount, ("k", "d", split[s]))]);
                            Assert.Null(p.Refusal);
                            var a = Assert.Single(p.Attributions);
                            Assert.Equal(oracleAmount, a.Amount);
                            cq += split[s]; ca += a.Amount;
                            Assert.True(ca <= net, $"net {net} qty {q} split [{string.Join(',', split)}]: cumulative {ca} exceeds net");
                            Assert.Equal(cq == q, a.Final);
                            state.Add(new(split[s], a.Amount, a.Final));
                        }
                        Assert.Equal(net, ca);   // exact at the final link: the residual lands there
                        Assert.True(CommercialReconciliationJudge.Judge(q, net, minor, state).IsOk);
                        checkedSplits++;
                    }
        Assert.True(checkedSplits > 500);
    }

    [Fact]
    public void Production_cumulative_release_equals_the_independent_decimal_oracle()
    {
        foreach (var minor in new[] { 0, 2, 3 })
            foreach (var net in new[] { 0m, 0.01m, 1m, 3m, 7.35m, 99.99m })
            {
                if (decimal.Round(net, minor) != net) continue;
                for (var q = 1; q <= 9; q++)
                    for (var c = 0; c <= q; c++) Assert.Equal(Oracle(net, c, q, minor), CommercialReconciliationPlanner.CumulativeRelease(net, c, q, minor));
            }
        // half-way cases round away from zero: 1 x 1 / 2 = 0.5 -> 1 ; 3 x 1 / 2 = 1.5 -> 2
        Assert.Equal(1m, CommercialReconciliationPlanner.CumulativeRelease(1m, 1m, 2m, 0));
        Assert.Equal(2m, CommercialReconciliationPlanner.CumulativeRelease(3m, 1m, 2m, 0));
    }

    [Fact]
    public void Reachability_report_helper_cumulative_formula_matches_the_production_release_on_the_whole_grid()
    {
        // the report counts with an inline integer copy of the formula (speed); this pins it to the production definition
        for (var n = 0; n <= 40; n++)
            for (var q = 1; q <= 6; q++)
                for (var c = 0; c <= q; c++)
                    Assert.Equal((2L * n * c + q) / (2L * q), (long)CommercialReconciliationPlanner.CumulativeRelease(n, c, q, 0));
    }

    // ---- refusals, hand-written ----
    [Fact]
    public void Foreign_currency_and_tax_are_refused_first_in_that_order()
    {
        var d = new[] { Del("d1", 10m, 90m) };
        var taxed = new ReconciliationInvoiceLine("i1", 10m, 90m, 5m, [new("k1", "d1", 10m)]);
        Assert.Equal(CommercialRevenueRefusals.CurrencyNotSupported, CommercialReconciliationPlanner.Plan(Rec, false, 2, d, [taxed]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.TaxNotSupported, CommercialReconciliationPlanner.Plan(Rec, true, 2, d, [taxed]).Refusal);
    }

    [Fact]
    public void Missing_accounts_are_configuration_missing_and_equal_accounts_are_configuration_invalid()
    {
        var i = Inv("i1", 90m, ("k1", "d1", 10m));
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialReconciliationPlanner.Plan(Guid.Empty, true, 2, [Del("d1", 10m, 90m)], [i]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 90m, u: Guid.Empty, effective: Guid.Empty)], [i]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 90m, u: Rec, effective: Rec)], [i]).Refusal);
    }

    [Fact]
    public void A_delivery_line_without_a_live_posted_recognition_or_unknown_is_refused_not_posted()
    {
        var i = Inv("i1", 90m, ("k1", "d1", 10m));
        Assert.Equal(CommercialReconciliationRefusals.RecognitionNotPosted, Refusal([Del("d1", 10m, 90m, live: false)], i));
        Assert.Equal(CommercialReconciliationRefusals.RecognitionNotPosted, Refusal([Del("other", 10m, 90m)], i));
    }

    [Fact]
    public void A_delivery_line_with_a_return_link_is_refused()
        => Assert.Equal(CommercialReconciliationRefusals.ReturnNotSupported, Refusal([Del("d1", 10m, 90m, ret: true)], Inv("i1", 90m, ("k1", "d1", 10m))));

    [Fact]
    public void Quantity_above_recognized_and_prior_state_above_recognized_are_refused_exceeds()
    {
        Assert.Equal(CommercialReconciliationRefusals.ExceedsRecognized, Refusal([Del("d1", 10m, 90m, 8m, 72m)], Inv("i1", 27m, ("k1", "d1", 3m))));
        Assert.Equal(CommercialReconciliationRefusals.ExceedsRecognized, Refusal([Del("d1", 10m, 90m)], Inv("i1", 99m, ("k1", "d1", 5m), ("k2", "d1", 6m))));
        Assert.Equal(CommercialReconciliationRefusals.ExceedsRecognized, Refusal([Del("d1", 10m, 90m, 5m, 91m)], Inv("i1", 45m, ("k1", "d1", 5m))));
        // two invoice lines of one invoice that together over-reconcile the line
        Assert.Equal(CommercialReconciliationRefusals.ExceedsRecognized, Refusal([Del("d1", 10m, 90m, 6m, 54m)], Inv("i1", 18m, ("k1", "d1", 2m)), Inv("i2", 18m, ("k2", "d1", 3m))));
    }

    [Fact]
    public void Account_changes_on_either_side_are_refused_account_changed()
    {
        var i = Inv("i1", 90m, ("k1", "d1", 10m));
        Assert.Equal(CommercialReconciliationRefusals.AccountChanged, Refusal([Del("d1", 10m, 90m, u: U1, effective: U2)], i));   // the delivery line's unbilled account changed
        Assert.Equal(CommercialReconciliationRefusals.AccountChanged, Refusal([Del("d1", 10m, 90m, receivable: U2)], i));   // the invoice receivable differs from the one checked at delivery
    }

    [Fact]
    public void An_invoice_amount_that_differs_from_the_reconciled_sum_is_refused_mismatch_even_by_one_minor_unit()
    {
        Assert.Equal(CommercialReconciliationRefusals.Mismatch, Refusal([Del("d1", 10m, 90m)], Inv("i1", 90.01m, ("k1", "d1", 10m))));
        Assert.Equal(CommercialReconciliationRefusals.Mismatch, Refusal([Del("d1", 10m, 90m)], Inv("i1", 89.99m, ("k1", "d1", 10m))));
    }

    [Fact]
    public void Qty5_net3_with_the_D204_invoice_amounts_of_four_one_unit_invoices_is_unapprovable_the_OQ2b_class()
    {
        // D-204 prorates each invoice per quantity: 3 x 1 / 5 = 0.6 -> 1; the reconciliation releases 1, 0, 1, 0: the second invoice (sealed 1, release 0) is refused (literal Q1)
        string? Whole(RecognizedDeliveryLine d, ReconciliationInvoiceLine i) => CommercialReconciliationPlanner.Plan(Rec, true, 0, [d], [i]).Refusal;   // whole currency units: minor units 0
        Assert.Null(Whole(Del("d", 5m, 3m), Inv("i", 1m, ("k", "d", 1m))));
        Assert.Equal(CommercialReconciliationRefusals.Mismatch, Whole(Del("d", 5m, 3m, 1m, 1m), Inv("i", 1m, ("k", "d", 1m))));
    }

    [Fact]
    public void Links_that_do_not_cover_the_invoice_line_quantity_exactly_are_refused()
    {
        var d = new[] { Del("d1", 10m, 90m) };
        Assert.Equal(CommercialReconciliationRefusals.LinkMissing, Refusal(d, new ReconciliationInvoiceLine("i1", 10m, 90m, 0m, [])));
        Assert.Equal(CommercialReconciliationRefusals.LinkMissing, Refusal(d, new ReconciliationInvoiceLine("i1", 10m, 90m, 0m, [new("k1", "d1", 6m)])));
        Assert.Equal(CommercialReconciliationRefusals.LinkMissing, Refusal(d, new ReconciliationInvoiceLine("i1", 4m, 90m, 0m, [new("k1", "d1", 6m)])));
    }

    [Fact]
    public void A_stored_prior_amount_that_is_not_the_cumulative_release_of_the_prior_quantity_is_refused_inconsistent()
    {
        // qty 5 net 3: prior quantity 1 must have released 1; 2 (or 0) is not what the method produces
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, Refusal([Del("d", 5m, 3m, 1m, 2m)], Inv("i", 0m, ("k", "d", 1m))));
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, Refusal([Del("d", 5m, 3m, 1m, 0m)], Inv("i", 1m, ("k", "d", 1m))));
    }

    [Fact]
    public void The_planner_alone_returns_no_journal_for_a_zero_total_release_the_zero_net_delivery_state_itself_is_an_open_6c_6d_item()
    {
        // PLANNER-LEVEL ONLY: whether a zero-net delivery line can ever have a live Posted recognition, and what a zero-total reconciliation records, are OPEN 6c/6d items (design section 8); this test does not assert a reachable production state
        var p = CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 3m, 0m)], [Inv("i1", 0m, ("k1", "d1", 3m))]);
        Assert.Null(p.Refusal);
        Assert.True(p.NoJournalRequired);
        Assert.Equal(new ReconciliationAttribution("i1", "k1", "d1", 3m, 0m, true), Assert.Single(p.Attributions));
    }

    [Fact]
    public void Refusal_check_order_is_stable()
    {
        // not posted AND return AND account changed AND mismatch at once: recognition first, then return, then accounts, then bounds, then amount
        var d = Del("d1", 10m, 90m, live: false, ret: true, u: U1, effective: U2);
        Assert.Equal(CommercialReconciliationRefusals.RecognitionNotPosted, Refusal([d], Inv("i1", 1m, ("k1", "d1", 10m))));
        d = Del("d1", 10m, 90m, ret: true, u: U1, effective: U2);
        Assert.Equal(CommercialReconciliationRefusals.ReturnNotSupported, Refusal([d], Inv("i1", 1m, ("k1", "d1", 10m))));
        d = Del("d1", 10m, 90m, u: U1, effective: U2);
        Assert.Equal(CommercialReconciliationRefusals.AccountChanged, Refusal([d], Inv("i1", 1m, ("k1", "d1", 10m))));
        Assert.Equal(CommercialReconciliationRefusals.Mismatch, Refusal([Del("d1", 10m, 90m)], Inv("i1", 1m, ("k1", "d1", 10m))));
    }

    [Fact]
    public void A_refusal_returns_no_lines_and_no_attributions_and_the_plan_is_deterministic()
    {
        var refused = CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 90m)], [Inv("i1", 1m, ("k1", "d1", 10m))]);
        Assert.True(refused.IsRefused); Assert.Empty(refused.Lines); Assert.Empty(refused.Attributions);
        var d = new[] { Del("d1", 4m, 40m), Del("d2", 2m, 10.01m, u: U2, effective: U2) }; var i = new[] { Inv("i1", 50.01m, ("k1", "d1", 4m), ("k2", "d2", 2m)) };
        var a = CommercialReconciliationPlanner.Plan(Rec, true, 2, d, i); var b = CommercialReconciliationPlanner.Plan(Rec, true, 2, d, i);
        Assert.Equal(a.Lines, b.Lines); Assert.Equal(a.Attributions, b.Attributions);
    }

    [Fact]
    public void Malformed_input_throws_and_is_never_a_refusal()
    {
        var d = new[] { Del("d1", 10m, 90m) }; var i = Inv("i1", 90m, ("k1", "d1", 10m));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, d, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 9, d, [i]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 90m), Del("d1", 10m, 90m)], [i]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, d, [i, i]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, d, [Inv("i1", 90m, ("k1", "d1", 5m)), Inv("i2", 0m, ("k1", "d1", 5m))]));   // duplicate link key
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, d, [Inv("i1", 90m, ("k1", "d1", 0m))]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 0m, 0m)], [i]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, -1m)], [i]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 90.001m)], [i]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, [Del("d1", 10m, 2_000_000_000_000_000m)], [i]));
        Assert.Throws<ArgumentNullException>(() => CommercialReconciliationPlanner.Plan(Rec, true, 2, null!, [i]));
        Assert.Throws<ArgumentException>(() => CommercialReconciliationJudge.Judge(0m, 1m, 2, []));
    }

    // ---- the judge ----
    [Fact]
    public void Judge_refuses_each_rule_with_its_code()
    {
        Assert.True(CommercialReconciliationJudge.Judge(10m, 90m, 2, []).IsOk);   // nothing reconciled yet
        Assert.True(CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(4m, 36m, false), new(6m, 54m, true)]).IsOk);
        Assert.Equal(CommercialReconciliationRefusals.ExceedsRecognized, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(11m, 99m, true)]).Refusal);   // quantity above recognized
        Assert.Equal(CommercialReconciliationRefusals.ExceedsRecognized, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(4m, 91m, false)]).Refusal);   // amount above net
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(4m, 36.01m, false)]).Refusal);   // not the cumulative release
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(10m, 90m, false)]).Refusal);   // final flag missing at the whole quantity
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(4m, 36m, true)]).Refusal);   // final flag set early
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(0m, 0m, false)]).Refusal);   // zero quantity link
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(4m, 36m, false), new(6m, 53.99m, true)]).Refusal);   // final leaves a stranded cent
        Assert.Equal(CommercialReconciliationRefusals.ExceedsRecognized, CommercialReconciliationJudge.Judge(10m, 90m, 2, [new(4m, 36m, false), new(6m, 54.01m, true)]).Refusal);   // final over-releases
    }

    [Fact]
    public void The_shared_currency_tax_and_configuration_codes_equal_the_revenue_planner_codes()
    {
        Assert.Equal(CommercialRevenueRefusals.CurrencyNotSupported, CommercialReconciliationRefusals.CurrencyNotSupported);
        Assert.Equal(CommercialRevenueRefusals.TaxNotSupported, CommercialReconciliationRefusals.TaxNotSupported);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialReconciliationRefusals.ConfigurationMissing);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialReconciliationRefusals.ConfigurationInvalid);
    }

    [Fact]
    public void The_planner_and_judge_are_inert_pure_and_referenced_in_production_only_by_the_reconciliation_effect()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var sep = Path.DirectorySeparatorChar;
        var src = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        var own = src.Where(f => Path.GetFileName(f) is "CommercialReconciliationPlanner.cs" or "CommercialReconciliationJudge.cs").ToList();
        Assert.Equal(2, own.Count);
        // S4d-6d: the reconciliation effect file is the ONE production referrer (the unbilled reconciliation behind the seam, reached only through CommercialRevenueAccountingEffect with reconcileSeparateInvoices: true; production registers no accounting effect until S4d-8)
        var referrers = new List<string>();
        foreach (var f in src.Except(own))
        {
            var text = File.ReadAllText(f);
            if (Path.GetFileName(f) == "CommercialReconciliationEffect.cs") { referrers.Add(Path.GetFileName(f)); continue; }
            Assert.DoesNotContain("CommercialReconciliationPlanner", text, StringComparison.Ordinal);
            Assert.DoesNotContain("CommercialReconciliationJudge", text, StringComparison.Ordinal);
            Assert.DoesNotContain("CommercialReconciliationRefusals", text, StringComparison.Ordinal);
        }
        Assert.Equal(["CommercialReconciliationEffect.cs"], referrers);
        foreach (var f in own)
        {
            var text = File.ReadAllText(f);
            foreach (var banned in new[] { "Npgsql", "NpgsqlConnection", "DateTime", "Guid.NewGuid", "Random", "HttpClient", "File.", "Environment." }) Assert.DoesNotContain(banned, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_refusal_code_has_an_arabic_and_an_english_ca_error_text()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "src", "frontend", "apps", "web", "src", "messages.commercialaccounting.ts"));
        var split = text.IndexOf("export const commercialAccountingEn", StringComparison.Ordinal);
        Assert.True(split > 0);
        foreach (var code in CommercialReconciliationRefusals.All)
            foreach (var part in new[] { text[..split], text[split..] })
            {
                var m = System.Text.RegularExpressions.Regex.Match(part, $"\"ca\\.error\\.{code}\": \"([^\"]+)\"");
                Assert.True(m.Success && m.Groups[1].Value.Length > 10, code);
            }
        Assert.Equal(CommercialReconciliationRefusals.All.Count, CommercialReconciliationRefusals.All.Distinct().Count());
    }

    // ---- exhaustive reachability report (OQ-2): numbers pinned in docs/PHASE-3.13-S4D-6A-REACHABILITY-REPORT.md ----
    [Fact]
    public void Reachability_report_cumulative_method_never_over_releases_and_never_strands_while_per_link_does()
    {
        var r = ReconciliationReachability.Run(6, 12);
        output.WriteLine(r.ToString());
        output.WriteLine("cumulative: " + r.Cumulative);
        output.WriteLine("per-link: " + r.PerLink);
        // pinned counts of the report (docs/PHASE-3.13-S4D-6A-REACHABILITY-REPORT.md): any change of the planners, of the release method or of the enumeration must be re-reviewed with the report
        Assert.Equal(2_596_324, r.Scenarios);
        Assert.Equal((1_422_208, 3_161_213, 0, 0, 1_725_143), (r.Cumulative.ScenariosWithInvoiceMismatch, r.Cumulative.MismatchedInvoices, r.Cumulative.ScenariosWithOverRelease, r.Cumulative.ScenariosWithStrandedFinal, r.Cumulative.ScenariosWithZeroAmountLink));
        Assert.Equal((1_572_431, 3_127_340, 832_383, 909_812, 1_535_534), (r.PerLink.ScenariosWithInvoiceMismatch, r.PerLink.MismatchedInvoices, r.PerLink.ScenariosWithOverRelease, r.PerLink.ScenariosWithStrandedFinal, r.PerLink.ScenariosWithZeroAmountLink));
        Assert.Equal((5670, 399, 399), (r.DeliveryCompositions, r.DeliveryCompositionsRefused, r.DeliveryRefusedOnNonFinalEvent));
        Assert.Equal((721_719, 332_177), (r.ScenariosSkippedDeliveryRefused, r.ScenariosSkippedInvoiceRefused));
        // I2: the production method never exceeds the recognised net and always ends exactly on it
        Assert.Equal(0, r.Cumulative.ScenariosWithOverRelease);
        Assert.Equal(0, r.Cumulative.ScenariosWithStrandedFinal);
        // the rejected method does exceed (qty 5 / net 3 and others)
        Assert.True(r.PerLink.ScenariosWithOverRelease > 0);
        Assert.True(r.PerLink.ScenariosWithStrandedFinal > 0);
        // a second band of larger amounts (gross 100..103 minor units) for the report
        var band = ReconciliationReachability.Run(6, 103, 100);
        output.WriteLine("band 100..103: " + band);
        Assert.Equal(16_246_712, band.Scenarios);
        Assert.Equal((10_750_722, 24_907_353, 0, 0, 868_250), (band.Cumulative.ScenariosWithInvoiceMismatch, band.Cumulative.MismatchedInvoices, band.Cumulative.ScenariosWithOverRelease, band.Cumulative.ScenariosWithStrandedFinal, band.Cumulative.ScenariosWithZeroAmountLink));
        Assert.Equal((11_574_615, 24_538_265, 5_811_152, 6_345_680, 759_373), (band.PerLink.ScenariosWithInvoiceMismatch, band.PerLink.MismatchedInvoices, band.PerLink.ScenariosWithOverRelease, band.PerLink.ScenariosWithStrandedFinal, band.PerLink.ScenariosWithZeroAmountLink));
        Assert.Equal((25_830, 124, 124), (band.DeliveryCompositions, band.DeliveryCompositionsRefused, band.DeliveryRefusedOnNonFinalEvent));
        Assert.Equal((246_504, 135_564), (band.ScenariosSkippedDeliveryRefused, band.ScenariosSkippedInvoiceRefused));
    }

    // ---- helpers ----
    /// <summary>Plans the invoices of one delivery line split into <paramref name="parts"/> near-equal quantities, each invoice sealed with the oracle amount.</summary>
    private static List<ReconciliationPlan> PlanSequence(int q, decimal net, int parts, int minor)
    {
        var split = Enumerable.Range(0, parts).Select(i => q / parts + (i < q % parts ? 1 : 0)).Where(x => x > 0).ToArray();
        var plans = new List<ReconciliationPlan>(); decimal cq = 0m, ca = 0m;
        foreach (var x in split)
        {
            var amount = Oracle(net, cq + x, q, minor) - Oracle(net, cq, q, minor);
            var p = CommercialReconciliationPlanner.Plan(Rec, true, minor, [Del("d", q, net, cq, ca)], [Inv("i", amount, ("k", "d", x))]);
            Assert.Null(p.Refusal);
            plans.Add(p); cq += x; ca += amount;
        }
        return plans;
    }

    private static IEnumerable<int[]> Splits(int q, int maxParts)
    {
        IEnumerable<int[]> Go(int left, int partsLeft)
        {
            if (left == 0) { yield return []; yield break; }
            if (partsLeft == 0) yield break;
            for (var p = 1; p <= left; p++)
                foreach (var rest in Go(left - p, partsLeft - 1)) yield return [p, .. rest];
        }
        return Go(q, maxParts);
    }
}
