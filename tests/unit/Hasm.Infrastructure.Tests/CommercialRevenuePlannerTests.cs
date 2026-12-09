using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-2: the PURE revenue journal planner (no database, no wiring). Expectations are written by hand from D-322, D-325, D-204 and the S4d plan, never computed with the planner.
/// Invariants asserted on every plan: debits equal credits, every line has exactly one positive side, determinism, the set of partial invoices sums to the document, the residual lands exactly once.
/// </summary>
public class CommercialRevenuePlannerTests
{
    private static readonly Guid Rev = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Rec = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid Unb = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid Dis = Guid.Parse("00000000-0000-0000-0000-0000000000a4");
    private const int Inv = RecognitionTriggers.InvoiceApproval, Del = RecognitionTriggers.DeliveryApproval;
    private const int Gross = RecognitionTriggers.GrossWithDiscountAccount, Net = RecognitionTriggers.Net;

    private static RevenueMapping Map(int trigger = Inv, int pres = Gross, int tax = 0) =>
        new(trigger, tax, pres, Rev, Rec, trigger == Del ? Unb : null, pres == Gross ? Dis : null);

    /// <summary>First event of a line (nothing recognised before).</summary>
    private static RevenueEventLine Line(string key, decimal qty, decimal gross, decimal disc, decimal ev, decimal tax = 0m)
        => new(key, qty, gross, disc, gross - disc, tax, ev, 0m, 0m, 0m);

    private static RevenueEventLine Later(string key, decimal qty, decimal gross, decimal disc, decimal ev, decimal priorQty, decimal priorGross, decimal priorDisc)
        => new(key, qty, gross, disc, gross - disc, 0m, ev, priorQty, priorGross, priorDisc);

    private static void AssertBalanced(RevenuePlan p)
    {
        Assert.Equal(p.Lines.Sum(l => l.Debit), p.Lines.Sum(l => l.Credit));
        Assert.All(p.Lines, l => Assert.True((l.Debit > 0m) ^ (l.Credit > 0m)));
        Assert.All(p.Lines, l => Assert.NotEqual(Guid.Empty, l.AccountId));
    }

    private static decimal Dr(RevenuePlan p, Guid a) => p.Lines.Where(l => l.AccountId == a).Sum(l => l.Debit);
    private static decimal Cr(RevenuePlan p, Guid a) => p.Lines.Where(l => l.AccountId == a).Sum(l => l.Credit);

    // ---- journal shapes (hand-written) ----
    [Fact]
    public void Invoice_gross_presentation_debits_receivable_net_and_discount_and_credits_revenue_gross()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 10m, 100m, 10m, 10m)]);
        Assert.Null(p.Refusal);
        Assert.Equal(3, p.Lines.Count);
        Assert.Equal(new RevenuePlanLine(Rec, 90m, 0m), p.Lines[0]);
        Assert.Equal(new RevenuePlanLine(Dis, 10m, 0m), p.Lines[1]);
        Assert.Equal(new RevenuePlanLine(Rev, 0m, 100m), p.Lines[2]);
        AssertBalanced(p);
        var a = Assert.Single(p.Attributions);
        Assert.Equal(new RevenueAttribution("1", 10m, 100m, 10m, 90m, true), a);
    }

    [Fact]
    public void Invoice_net_presentation_posts_net_on_both_sides_and_keeps_gross_and_discount_in_the_attribution()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Line("1", 10m, 100m, 10m, 10m)]);
        Assert.Equal([new RevenuePlanLine(Rec, 90m, 0m), new RevenuePlanLine(Rev, 0m, 90m)], p.Lines);
        Assert.Equal(new RevenueAttribution("1", 10m, 100m, 10m, 90m, true), Assert.Single(p.Attributions));
    }

    [Fact]
    public void Gross_presentation_without_discount_has_no_discount_line()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 2m, 50m, 0m, 2m)]);
        Assert.Equal([new RevenuePlanLine(Rec, 50m, 0m), new RevenuePlanLine(Rev, 0m, 50m)], p.Lines);
    }

    [Fact]
    public void Delivery_event_debits_the_unbilled_receivable_not_the_receivable()
    {
        var p = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Line("1", 10m, 100m, 10m, 10m)]);
        Assert.Null(p.Refusal);
        Assert.Equal(90m, Dr(p, Unb));
        Assert.Equal(0m, Dr(p, Rec));
        Assert.Equal(10m, Dr(p, Dis));
        Assert.Equal(100m, Cr(p, Rev));
        AssertBalanced(p);
    }

    [Fact]
    public void Full_discount_in_gross_presentation_has_no_receivable_line_and_in_net_presentation_no_journal()
    {
        var g = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 1m, 40m, 40m, 1m)]);
        Assert.Equal([new RevenuePlanLine(Dis, 40m, 0m), new RevenuePlanLine(Rev, 0m, 40m)], g.Lines);
        var n = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Line("1", 1m, 40m, 40m, 1m)]);
        Assert.True(n.NoJournalRequired);
        Assert.Equal(40m, Assert.Single(n.Attributions).Gross);
    }

    [Fact]
    public void Zero_amount_document_needs_no_journal_and_is_never_an_empty_journal()
    {
        foreach (var pres in new[] { Gross, Net })
        {
            var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: pres), true, 2, [Line("1", 3m, 0m, 0m, 3m)]);
            Assert.False(p.IsRefused);
            Assert.True(p.NoJournalRequired);
            Assert.Empty(p.Lines);
            Assert.True(Assert.Single(p.Attributions).Final);
        }
    }

    [Fact]
    public void Several_lines_sum_into_one_receivable_one_discount_and_one_revenue_line()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("a", 1m, 100m, 10m, 1m), Line("b", 2m, 20m, 0m, 2m), Line("c", 1m, 5.50m, 0.50m, 1m)]);
        Assert.Equal(3, p.Lines.Count);
        Assert.Equal(115m, Dr(p, Rec));   // 90 + 20 + 5.00
        Assert.Equal(10.50m, Dr(p, Dis));
        Assert.Equal(125.50m, Cr(p, Rev));
        Assert.Equal(["a", "b", "c"], p.Attributions.Select(a => a.LineKey));
        AssertBalanced(p);
    }

    [Fact]
    public void Zero_rated_and_exempt_lines_carry_no_tax_amount_and_post_with_no_tax_line()
    {
        // a zero-rated or exempt line has a zero tax amount: the base is kept, no tax account or line exists
        var p = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 1m, 80m, 0m, 1m, tax: 0m)]);
        Assert.Equal(2, p.Lines.Count);
        Assert.Equal(80m, Dr(p, Rec));
    }

    // ---- rounding (half away from zero, exact) ----
    public static IEnumerable<object[]> ProrateCases() =>
    [
        // minor units, gross total, line quantity, event quantity, expected gross of the (non-final) event
        [2, 10.00m, 3m, 1m, 3.33m],
        [2, 10.00m, 3m, 2m, 6.67m],
        [2, 0.01m, 2m, 1m, 0.01m],      // 0.005 -> 0.01
        [2, 0.03m, 2m, 1m, 0.02m],      // 0.015 -> 0.02
        [2, 1.00m, 8m, 1m, 0.13m],      // 0.125 -> 0.13
        [2, 1.00m, 8m, 3m, 0.38m],      // 0.375 -> 0.38
        [0, 5m, 2m, 1m, 3m],            // 2.5 -> 3
        [0, 7m, 3m, 1m, 2m],            // 2.333 -> 2
        [0, 8m, 3m, 1m, 3m],            // 2.667 -> 3
        [3, 1.000m, 3m, 1m, 0.333m],
        [3, 0.001m, 2m, 1m, 0.001m],    // 0.0005 -> 0.001
        [4, 0.0003m, 2m, 1m, 0.0002m],  // 0.00015 -> 0.0002
        [2, 100.00m, 7m, 3m, 42.86m],   // 42.857 -> 42.86
        [2, 100.00m, 7m, 4m, 57.14m],   // 57.142 -> 57.14
        [2, 33.33m, 1.5m, 0.5m, 11.11m],   // fractional quantities: 33.33 / 3
        [2, 12.34m, 0.0000000003m, 0.0000000001m, 4.11m],   // quantity scale 10: 12.34 / 3 = 4.1133
    ];

    [Theory, MemberData(nameof(ProrateCases))]
    public void A_non_final_event_prorates_the_original_amount_half_away_from_zero(int minor, decimal total, decimal qty, decimal ev, decimal expected)
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, minor, [Line("1", qty, total, 0m, ev)]);
        Assert.Null(p.Refusal);
        var a = Assert.Single(p.Attributions);
        Assert.False(a.Final);
        Assert.Equal(expected, a.Gross);
        Assert.Equal(expected, a.Net);
        Assert.Equal(expected, Cr(p, Rev));
        AssertBalanced(p);
    }

    [Fact]
    public void The_half_boundary_rounds_away_from_zero_at_every_minor_unit_scale_0_to_8()
    {
        for (var minor = 0; minor <= 8; minor++)
        {
            var unit = 1m; for (var i = 0; i < minor; i++) unit /= 10m;   // one minor unit
            // 1 unit x 1/2 = half a unit -> one unit; 3 units x 1/2 = 1.5 units -> 2 units; 5 units x 1/2 = 2.5 -> 3 units
            foreach (var (units, expected) in new[] { (1, 1), (3, 2), (5, 3) })
            {
                var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, minor, [Line("1", 2m, units * unit, 0m, 1m)]);
                Assert.Equal(expected * unit, Assert.Single(p.Attributions).Gross);
            }
            // just below the half: 1 unit x 1/3 -> 0, so a zero amount: no journal
            Assert.True(CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, minor, [Line("1", 3m, unit, 0m, 1m)]).NoJournalRequired);
        }
    }

    [Fact]
    public void Gross_and_discount_are_each_prorated_and_the_net_is_their_difference()
    {
        // gross 10.00, discount 1.00, 1 of 3: gross 3.33, discount 0.33 (0.333), net 3.00
        var p = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 3m, 10.00m, 1.00m, 1m)]);
        Assert.Equal(new RevenueAttribution("1", 1m, 3.33m, 0.33m, 3.00m, false), Assert.Single(p.Attributions));
        Assert.Equal(3.00m, Dr(p, Rec)); Assert.Equal(0.33m, Dr(p, Dis)); Assert.Equal(3.33m, Cr(p, Rev));
        AssertBalanced(p);
    }

    // ---- partial invoicing sequences (D-204) ----
    [Fact]
    public void Three_partial_invoices_of_one_third_take_the_residual_on_the_final_one_and_sum_to_the_document()
    {
        // gross 10.00 discount 1.00 over 3 units. Hand: events 3.33/0.33, 3.33/0.33, final 10.00-6.66 = 3.34 and 1.00-0.66 = 0.34
        var e1 = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 3m, 10.00m, 1.00m, 1m)]);
        var e2 = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 3m, 10.00m, 1.00m, 1m, 1m, 3.33m, 0.33m)]);
        var e3 = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 3m, 10.00m, 1.00m, 1m, 2m, 6.66m, 0.66m)]);
        Assert.Equal(new RevenueAttribution("1", 1m, 3.33m, 0.33m, 3.00m, false), Assert.Single(e1.Attributions));
        Assert.Equal(new RevenueAttribution("1", 1m, 3.33m, 0.33m, 3.00m, false), Assert.Single(e2.Attributions));
        Assert.Equal(new RevenueAttribution("1", 1m, 3.34m, 0.34m, 3.00m, true), Assert.Single(e3.Attributions));
        Assert.Equal(10.00m, new[] { e1, e2, e3 }.Sum(e => Cr(e, Rev)));
        Assert.Equal(1.00m, new[] { e1, e2, e3 }.Sum(e => Dr(e, Dis)));
        Assert.Equal(9.00m, new[] { e1, e2, e3 }.Sum(e => Dr(e, Rec)));
        Assert.Equal(1, new[] { e1, e2, e3 }.Count(e => e.Attributions[0].Final));
        foreach (var e in new[] { e1, e2, e3 }) AssertBalanced(e);
    }

    [Fact]
    public void The_residual_can_also_be_negative_free_when_earlier_events_rounded_down_and_up()
    {
        // 100.00 over 7: events of 3 (42.86 rounded up) then 3 (42.86), final 1 takes 100.00-85.72 = 14.28 (exact share 14.2857 -> 14.29 would be an over-allocation)
        var e2 = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Later("1", 7m, 100m, 0m, 3m, 3m, 42.86m, 0m)]);
        Assert.Equal(42.86m, Assert.Single(e2.Attributions).Gross);
        var e3 = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Later("1", 7m, 100m, 0m, 1m, 6m, 85.72m, 0m)]);
        var a = Assert.Single(e3.Attributions);
        Assert.True(a.Final);
        Assert.Equal(14.28m, a.Gross);
    }

    [Fact]
    public void An_event_that_completes_the_line_in_one_go_takes_the_whole_remainder_even_after_a_first_event()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Later("1", 3m, 10.00m, 0m, 2m, 1m, 3.33m, 0m)]);
        var a = Assert.Single(p.Attributions);
        Assert.True(a.Final);
        Assert.Equal(6.67m, a.Gross);   // 10.00 - 3.33, not the rounded share
    }

    [Fact]
    public void A_non_final_event_that_would_exceed_the_document_amount_is_refused_and_the_remaining_quantity_can_still_complete()
    {
        // 0.02 over 4 units: each unit rounds to 0.01 (0.005); after two events 0.02 is recognised, a third unit event would reach 0.03: refused, no negative amount is ever planned
        var third = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Later("1", 4m, 0.02m, 0m, 1m, 2m, 0.02m, 0m)]);
        Assert.Equal(CommercialRevenueRefusals.ResidualNegative, third.Refusal);
        Assert.Empty(third.Lines);
        // the two remaining units together are the final event and take the remainder 0.00: no journal
        var final = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Later("1", 4m, 0.02m, 0m, 2m, 2m, 0.02m, 0m)]);
        Assert.True(final.NoJournalRequired);
        Assert.True(Assert.Single(final.Attributions).Final);
    }

    [Fact]
    public void H1_a_non_final_event_may_not_take_the_recognised_net_above_the_document_net_and_the_line_can_always_complete()
    {
        // qty 4, gross 0.06, discount 0.05 (net 0.01), 2 minor units. Hand: a unit share is gross 0.015 -> 0.02, discount 0.0125 -> 0.01, net 0.01.
        // Event 1 (1 unit): gross 0.02, discount 0.01, net 0.01 = the whole document net: accepted.
        var e1 = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 4m, 0.06m, 0.05m, 1m)]);
        Assert.Null(e1.Refusal);
        Assert.Equal(0.01m, Dr(e1, Rec));
        // Event 2 (1 unit) would bring the recognised net to 0.02 > 0.01: refused (gross 0.04 and discount 0.02 alone would pass their own bounds)
        var e2 = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 4m, 0.06m, 0.05m, 1m, 1m, 0.02m, 0.01m)]);
        Assert.Equal(CommercialRevenueRefusals.ResidualNegative, e2.Refusal);
        // the remaining 3 units as ONE final event: gross 0.04, discount 0.04, net 0.00, accepted, so the line completes and the receivable total is exactly the document net
        var fin = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 4m, 0.06m, 0.05m, 3m, 1m, 0.02m, 0.01m)]);
        Assert.Null(fin.Refusal);
        Assert.Equal(new RevenueAttribution("1", 3m, 0.04m, 0.04m, 0.00m, true), Assert.Single(fin.Attributions));
        Assert.Equal(0.01m, Dr(e1, Rec) + Dr(fin, Rec));
        // net presentation: same guard
        Assert.Equal(CommercialRevenueRefusals.ResidualNegative, CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Later("1", 4m, 0.06m, 0.05m, 1m, 1m, 0.02m, 0.01m)]).Refusal);
        // a prior state whose net exceeds the line net is malformed input
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 4m, 0.06m, 0.05m, 1m, 2m, 0.04m, 0.02m)]));
    }

    [Fact]
    public void L4_a_document_total_above_the_cap_throws_even_when_every_line_is_inside_the_input_cap()
    {
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 8, [Line("a", 1m, 600_000_000_000_000m, 0m, 1m), Line("b", 1m, 600_000_000_000_000m, 0m, 1m)]));
        Assert.Null(CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 8, [Line("a", 1m, 500_000_000_000_000m, 0m, 1m), Line("b", 1m, 500_000_000_000_000m, 0m, 1m)]).Refusal);
    }

    [Fact]
    public void A_discount_share_above_the_gross_share_is_refused()
    {
        // gross 0.03 discount 0.02 over 2: event 1 gross 0.015 -> 0.02, discount 0.01: fine. Final residuals: gross 0.01, discount 0.01: fine (net 0.00)
        var ok = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 2m, 0.03m, 0.02m, 1m, 1m, 0.02m, 0.01m)]);
        Assert.Null(ok.Refusal);
        // a prior state whose net (0.02) exceeds the line net (0.01) cannot come from this planner: malformed input, not a refusal
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 2m, 0.03m, 0.02m, 1m, 1m, 0.02m, 0.00m)]));
    }

    [Fact]
    public void Lines_of_one_document_complete_independently_and_each_line_has_its_own_residual()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2,
        [
            Later("a", 3m, 10.00m, 0m, 1m, 2m, 6.67m, 0m),     // final: 3.33
            Later("b", 3m, 10.00m, 0m, 1m, 0m, 0m, 0m),        // first event of b, not final: 3.33
        ]);
        Assert.Equal([true, false], p.Attributions.Select(a => a.Final));
        Assert.Equal([3.33m, 3.33m], p.Attributions.Select(a => a.Gross));
        Assert.Equal(6.66m, Cr(p, Rev));
    }

    [Fact]
    public void A_line_with_zero_event_quantity_contributes_nothing_and_is_not_final()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 2, [Line("a", 2m, 20m, 0m, 2m), Line("b", 5m, 99m, 0m, 0m)]);
        Assert.Equal(20m, Cr(p, Rev));
        Assert.Equal(new RevenueAttribution("b", 0m, 0m, 0m, 0m, false), p.Attributions[1]);
    }

    // ---- refusals, in the documented order ----
    [Fact]
    public void Foreign_currency_is_refused()
        => Assert.Equal(CommercialRevenueRefusals.CurrencyNotSupported, CommercialRevenuePlanner.Plan(Inv, Map(), false, 2, [Line("1", 1m, 10m, 0m, 1m)]).Refusal);

    [Fact]
    public void Any_tax_before_S4d7_is_refused_whether_declared_in_the_mapping_or_present_in_the_document()
    {
        Assert.Equal(CommercialRevenueRefusals.TaxNotSupported, CommercialRevenuePlanner.Plan(Inv, Map(tax: 1), true, 2, [Line("1", 1m, 10m, 0m, 1m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.TaxNotSupported, CommercialRevenuePlanner.Plan(Del, Map(Del, tax: 2), true, 2, [Line("1", 1m, 10m, 0m, 1m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.TaxNotSupported, CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 1m, 10m, 0m, 1m, tax: 1.60m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.TaxNotSupported, CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 1m, 10m, 0m, 1m), Line("2", 1m, 10m, 0m, 1m, tax: 0.01m)]).Refusal);
    }

    [Theory]
    [InlineData(Inv, Del)]
    [InlineData(Del, Inv)]
    [InlineData(0, Inv)]
    [InlineData(3, 3)]
    [InlineData(Inv, 0)]
    public void An_event_that_is_not_the_declared_trigger_is_unresolved(int eventTrigger, int mappingTrigger)
    {
        var m = new RevenueMapping(mappingTrigger, 0, Gross, Rev, Rec, mappingTrigger == Del ? Unb : null, Dis);
        Assert.Equal(CommercialRevenueRefusals.TriggerUnresolved, CommercialRevenuePlanner.Plan(eventTrigger, m, true, 2, [Line("1", 1m, 10m, 0m, 1m)]).Refusal);
    }

    [Fact]
    public void Missing_accounts_or_policy_are_refused_with_the_configuration_code()
    {
        var l = new[] { Line("1", 1m, 10m, 0m, 1m) };
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialRevenuePlanner.Plan(Inv, Map() with { RevenueAccountId = null }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialRevenuePlanner.Plan(Inv, Map() with { ReceivableAccountId = null }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialRevenuePlanner.Plan(Inv, Map() with { RevenueAccountId = Guid.Empty }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialRevenuePlanner.Plan(Del, Map(Del) with { UnbilledReceivableAccountId = null }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialRevenuePlanner.Plan(Inv, Map() with { DiscountPresentation = 0 }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialRevenuePlanner.Plan(Inv, Map() with { DiscountPresentation = 3 }, true, 2, l).Refusal);
    }

    [Fact]
    public void Gross_presentation_with_a_discount_and_no_discount_account_is_refused_but_without_a_discount_it_is_not()
    {
        var noDisc = Map() with { DiscountAccountId = null };
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialRevenuePlanner.Plan(Inv, noDisc, true, 2, [Line("1", 1m, 10m, 0.01m, 1m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationMissing, CommercialRevenuePlanner.Plan(Inv, noDisc with { DiscountAccountId = Guid.Empty }, true, 2, [Line("1", 1m, 10m, 1m, 1m)]).Refusal);
        Assert.Null(CommercialRevenuePlanner.Plan(Inv, noDisc, true, 2, [Line("1", 1m, 10m, 0m, 1m)]).Refusal);
        // a discount that rounds to zero in the event needs no account
        Assert.Null(CommercialRevenuePlanner.Plan(Inv, noDisc, true, 2, [Line("1", 3m, 10m, 0.01m, 1m)]).Refusal);
    }

    [Fact]
    public void A_mapping_that_contradicts_the_S4a_shape_or_reuses_an_account_is_refused()
    {
        var l = new[] { Line("1", 1m, 10m, 0m, 1m) };
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialRevenuePlanner.Plan(Inv, Map() with { UnbilledReceivableAccountId = Unb }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialRevenuePlanner.Plan(Inv, Map(pres: Net) with { DiscountAccountId = Dis }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialRevenuePlanner.Plan(Inv, Map() with { ReceivableAccountId = Rev }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialRevenuePlanner.Plan(Inv, Map() with { DiscountAccountId = Rev }, true, 2, l).Refusal);
        Assert.Equal(CommercialRevenueRefusals.ConfigurationInvalid, CommercialRevenuePlanner.Plan(Del, Map(Del) with { UnbilledReceivableAccountId = Rec }, true, 2, l).Refusal);
    }

    // ---- partial DELIVERIES (S4d-5, owner decision D-350 Q9): deterministic proportional allocation, residual on the final delivery, finality derived, no over-allocation ----
    [Fact]
    public void Three_partial_deliveries_of_one_third_post_the_unbilled_receivable_and_take_the_residual_on_the_final_one()
    {
        // HAND (owner Q9): gross 100.00, discount 10.00, net 90.00 over 3 units, minor 2, gross presentation, delivery (Dr unbilled / Dr discount / Cr revenue).
        // D1: 100/3 = 33.333 -> 33.33, 10/3 = 3.333 -> 3.33, net 30.00. D2: the same. D3 (final) = remainder: gross 100.00-66.66 = 33.34, discount 10.00-6.66 = 3.34, net 30.00.
        var d1 = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Line("1", 3m, 100.00m, 10.00m, 1m)]);
        var d2 = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Later("1", 3m, 100.00m, 10.00m, 1m, 1m, 33.33m, 3.33m)]);
        var d3 = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Later("1", 3m, 100.00m, 10.00m, 1m, 2m, 66.66m, 6.66m)]);
        Assert.Equal(new RevenueAttribution("1", 1m, 33.33m, 3.33m, 30.00m, false), Assert.Single(d1.Attributions));
        Assert.Equal(new RevenueAttribution("1", 1m, 33.33m, 3.33m, 30.00m, false), Assert.Single(d2.Attributions));
        Assert.Equal(new RevenueAttribution("1", 1m, 33.34m, 3.34m, 30.00m, true), Assert.Single(d3.Attributions));
        // journal of D3: Dr unbilled 30.00, Dr discount 3.34, Cr revenue 33.34; never the receivable account (the invoice reconciles it, S4d-6)
        Assert.Equal([new RevenuePlanLine(Unb, 30.00m, 0m), new RevenuePlanLine(Dis, 3.34m, 0m), new RevenuePlanLine(Rev, 0m, 33.34m)], d3.Lines);
        foreach (var d in new[] { d1, d2, d3 }) { AssertBalanced(d); Assert.Equal(0m, Dr(d, Rec)); Assert.Equal(0m, Cr(d, Unb)); }
        Assert.Equal(100.00m, new[] { d1, d2, d3 }.Sum(d => Cr(d, Rev)));
        Assert.Equal(90.00m, new[] { d1, d2, d3 }.Sum(d => Dr(d, Unb)));
        Assert.Equal(10.00m, new[] { d1, d2, d3 }.Sum(d => Dr(d, Dis)));
    }

    [Fact]
    public void Net_presentation_deliveries_and_unequal_events_follow_the_same_hand_written_table()
    {
        // 100.00 over 7 units, net presentation. Events 3, 3, 1: 42.857 -> 42.86, 42.86, residual 100.00-85.72 = 14.28 (the exact share 14.2857 would round to 14.29: not used)
        var d1 = CommercialRevenuePlanner.Plan(Del, Map(Del, Net), true, 2, [Line("1", 7m, 100m, 0m, 3m)]);
        var d2 = CommercialRevenuePlanner.Plan(Del, Map(Del, Net), true, 2, [Later("1", 7m, 100m, 0m, 3m, 3m, 42.86m, 0m)]);
        var d3 = CommercialRevenuePlanner.Plan(Del, Map(Del, Net), true, 2, [Later("1", 7m, 100m, 0m, 1m, 6m, 85.72m, 0m)]);
        Assert.Equal([42.86m, 42.86m, 14.28m], new[] { d1, d2, d3 }.Select(d => Assert.Single(d.Attributions).Gross));
        Assert.Equal([false, false, true], new[] { d1, d2, d3 }.Select(d => d.Attributions[0].Final));
        Assert.Equal([new RevenuePlanLine(Unb, 14.28m, 0m), new RevenuePlanLine(Rev, 0m, 14.28m)], d3.Lines);
        // a delivery completing the line in one go after a first one takes the whole remainder
        var rest = CommercialRevenuePlanner.Plan(Del, Map(Del, Net), true, 2, [Later("1", 7m, 100m, 0m, 6m, 1m, 14.29m, 0m)]);
        Assert.Equal(85.71m, Assert.Single(rest.Attributions).Gross);
        Assert.True(rest.Attributions[0].Final);
    }

    [Fact]
    public void Multi_line_deliveries_allocate_each_line_independently_and_a_line_can_complete_while_another_is_still_open()
    {
        // line 1 (qty 2, 10.01) and line 2 (qty 3, 20.00). Delivery A: 1 of line 1 (10.01/2 = 5.005 -> 5.01), 1 of line 2 (6.667 -> 6.67), nothing of line 3 (absent).
        var a = CommercialRevenuePlanner.Plan(Del, Map(Del, Net), true, 2, [Line("1", 2m, 10.01m, 0m, 1m), Line("2", 3m, 20.00m, 0m, 1m)]);
        Assert.Equal([5.01m, 6.67m], a.Attributions.Select(x => x.Gross));
        Assert.Equal(11.68m, Dr(a, Unb));
        // delivery B: the last unit of line 1 (final: 10.01-5.01 = 5.00) and nothing of line 2 (zero quantity: no amount, not final)
        var b = CommercialRevenuePlanner.Plan(Del, Map(Del, Net), true, 2, [Later("1", 2m, 10.01m, 0m, 1m, 1m, 5.01m, 0m), Later("2", 3m, 20.00m, 0m, 0m, 1m, 6.67m, 0m)]);
        Assert.Equal(new RevenueAttribution("1", 1m, 5.00m, 0m, 5.00m, true), b.Attributions[0]);
        Assert.Equal(new RevenueAttribution("2", 0m, 0m, 0m, 0m, false), b.Attributions[1]);
        Assert.Equal(5.00m, Dr(b, Unb));
        // delivery C: the last two units of line 2 (final: 20.00-6.67 = 13.33)
        var c = CommercialRevenuePlanner.Plan(Del, Map(Del, Net), true, 2, [Later("2", 3m, 20.00m, 0m, 2m, 1m, 6.67m, 0m), Later("1", 2m, 10.01m, 0m, 0m, 2m, 10.01m, 0m)]);
        Assert.Equal(13.33m, Assert.Single(c.Lines, l => l.AccountId == Unb).Debit);
        Assert.Equal(30.01m, new[] { a, b, c }.Sum(p => Dr(p, Unb)));
    }

    [Fact]
    public void Delivery_over_allocation_is_refused_whether_it_exceeds_the_remaining_quantity_or_comes_after_completion()
    {
        Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Line("1", 10m, 100m, 0m, 10.0000000001m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Later("1", 10m, 100m, 0m, 7m, 4m, 40m, 0m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Later("1", 10m, 100m, 0m, 1m, 10m, 100m, 0m)]).Refusal);
        // one line over-delivered refuses the whole delivery, even when another line is fine
        Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Line("1", 2m, 10m, 0m, 1m), Line("2", 2m, 10m, 0m, 3m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.EventEmpty, CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Line("1", 2m, 10m, 0m, 0m)]).Refusal);
    }

    [Fact]
    public void Delivery_running_bounds_hold_a_non_final_delivery_that_would_take_the_net_above_the_document_is_refused_and_the_line_can_complete()
    {
        // the H1 table of the invoice planner (PR 394 review 1) applied to deliveries: qty 4, gross 0.06, discount 0.05, net 0.01
        var d1 = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Line("1", 4m, 0.06m, 0.05m, 1m)]);
        Assert.Null(d1.Refusal); Assert.Equal(0.01m, Dr(d1, Unb));
        Assert.Equal(CommercialRevenueRefusals.ResidualNegative, CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Later("1", 4m, 0.06m, 0.05m, 1m, 1m, 0.02m, 0.01m)]).Refusal);
        var fin = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [Later("1", 4m, 0.06m, 0.05m, 3m, 1m, 0.02m, 0.01m)]);
        Assert.Equal(new RevenueAttribution("1", 3m, 0.04m, 0.04m, 0.00m, true), Assert.Single(fin.Attributions));
        Assert.Equal(0.01m, Dr(d1, Unb) + Dr(fin, Unb));
    }

    [Fact]
    public void Finality_is_derived_from_the_quantities_alone_there_is_no_flag_input_and_the_asymmetric_inputs_cannot_declare_it()
    {
        // Q9: "not a user-controlled flag": no member of the event line is a boolean, and the attribution's Final follows only prior + event == quantity
        Assert.DoesNotContain(typeof(RevenueEventLine).GetProperties(), pr => pr.PropertyType == typeof(bool));
        Assert.DoesNotContain(typeof(RevenueEventLine).GetConstructors().Single().GetParameters(), pr => pr.ParameterType == typeof(bool));
        foreach (var (prior, ev, expected) in new[] { (0m, 3m, false), (0m, 10m, true), (7m, 3m, true), (7m, 2m, false), (9m, 1m, true), (0m, 9.9999999999m, false) })
        {
            var p = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, [prior == 0m ? Line("1", 10m, 100m, 0m, ev) : Later("1", 10m, 100m, 0m, ev, prior, Math.Round(100m * prior / 10m, 2), 0m)]);
            Assert.Equal(expected, Assert.Single(p.Attributions).Final);
        }
    }

    [Fact]
    public void Exhaustive_search_of_small_deliveries_no_accepted_sequence_leaves_a_delivery_that_cannot_complete()
    {
        // EVERY accepted delivery sequence of every small line is walked (depth first over every event quantity from every reachable state, refused events are not taken). Invariants, written from the owner text:
        // (1) from every reachable state with quantity left, the whole remainder as ONE delivery is accepted (no dead end: a delivery can always complete);
        // (2) cumulative gross, discount and net never exceed the document's at any state; (3) at completion the sums equal the document exactly and the final delivery is the only final one (the residual lands once);
        // (4) the unbilled receivable total equals the net total (and the revenue total equals gross, or net in net presentation); (5) every event above the remaining quantity is refused (no over-allocation).
        long states = 0, completions = 0, refused = 0;
        foreach (var minor in new[] { 0, 2 })
        {
            var unit = minor == 0 ? 1m : 0.01m;
            for (var qty = 1; qty <= 6; qty++)
                for (var grossUnits = 0; grossUnits <= 9; grossUnits++)
                    for (var discUnits = 0; discUnits <= grossUnits; discUnits++)
                        foreach (var pres in new[] { Gross, Net })
                        {
                            var gross = grossUnits * unit; var disc = discUnits * unit;
                            void Walk(int priorQ, decimal priorG, decimal priorD, decimal sumUnb, decimal sumRev, int finals)
                            {
                                states++;
                                if (priorQ == qty)
                                {
                                    completions++;
                                    Assert.Equal(gross, priorG); Assert.Equal(disc, priorD); Assert.Equal(1, finals);
                                    Assert.Equal(gross - disc, sumUnb); Assert.Equal(pres == Gross ? gross : gross - disc, sumRev);
                                    return;
                                }
                                // (5) over-allocation
                                Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Del, Map(Del, pres), true, minor, [new("1", qty, gross, disc, gross - disc, 0m, qty - priorQ + 1, priorQ, priorG, priorD)]).Refusal);
                                // (1) the whole remainder always completes
                                var whole = CommercialRevenuePlanner.Plan(Del, Map(Del, pres), true, minor, [new("1", qty, gross, disc, gross - disc, 0m, qty - priorQ, priorQ, priorG, priorD)]);
                                Assert.True(whole.Refusal is null, $"dead end: qty {qty} gross {gross} disc {disc} pres {pres} prior {priorQ}/{priorG}/{priorD}: {whole.Refusal}");
                                for (var ev = 1; ev <= qty - priorQ; ev++)
                                {
                                    var plan = CommercialRevenuePlanner.Plan(Del, Map(Del, pres), true, minor, [new("1", qty, gross, disc, gross - disc, 0m, ev, priorQ, priorG, priorD)]);
                                    if (plan.IsRefused) { Assert.Equal(CommercialRevenueRefusals.ResidualNegative, plan.Refusal); Assert.True(priorQ + ev < qty, "a final delivery is never refused"); refused++; continue; }
                                    AssertBalanced(plan);
                                    var a = Assert.Single(plan.Attributions);
                                    Assert.Equal(priorQ + ev == qty, a.Final);
                                    Assert.True(a.Gross >= 0m && a.Discount >= 0m && a.Net >= 0m && a.Discount <= a.Gross);
                                    var g = priorG + a.Gross; var d = priorD + a.Discount;
                                    Assert.True(g <= gross && d <= disc && g - d <= gross - disc);   // (2)
                                    Walk(priorQ + ev, g, d, sumUnb + Dr(plan, Unb), sumRev + Cr(plan, Rev), finals + (a.Final ? 1 : 0));
                                }
                            }
                            Walk(0, 0m, 0m, 0m, 0m, 0);
                        }
        }
        Assert.True(states > 20000 && completions > 5000 && refused > 0, $"states {states}, completions {completions}, refused {refused}");
    }

    [Fact]
    public void Property_random_multi_line_delivery_sequences_never_dead_end_and_each_line_sums_to_the_document()
    {
        var rng = new Random(20261203);
        for (var iter = 0; iter < 1500; iter++)
        {
            var minor = rng.Next(0, 4); var unit = 1m; for (var i = 0; i < minor; i++) unit /= 10m;
            var n = rng.Next(1, 4);
            var docs = Enumerable.Range(0, n).Select(i => { var q = rng.Next(1, 8); var g = rng.Next(0, 400) * unit; var d = Math.Floor(g / unit * (decimal)rng.NextDouble()) * unit; return (q, g, d); }).ToArray();
            var prior = new (int q, decimal g, decimal d)[n];
            var pres = rng.Next(0, 2) == 0 ? Gross : Net; var guard = 0;
            while (prior.Select((p, i) => p.q < docs[i].q).Any(x => x) && guard++ < 50)
            {
                var ev = docs.Select((dc, i) => (decimal)(prior[i].q == dc.q ? 0 : rng.Next(0, 3) == 0 ? 0 : rng.Next(1, dc.q - prior[i].q + 1))).ToArray();
                if (ev.All(e => e == 0m)) { for (var i = 0; i < n; i++) if (prior[i].q < docs[i].q) { ev[i] = docs[i].q - prior[i].q; break; } }
                var lines = docs.Select((dc, i) => new RevenueEventLine((i + 1).ToString(), dc.q, dc.g, dc.d, dc.g - dc.d, 0m, ev[i], prior[i].q, prior[i].g, prior[i].d)).ToList();
                var plan = CommercialRevenuePlanner.Plan(Del, Map(Del, pres), true, minor, lines);
                if (plan.IsRefused)
                {
                    // refused only by a running bound; then every open line completes as one final delivery
                    Assert.Equal(CommercialRevenueRefusals.ResidualNegative, plan.Refusal);
                    var all = lines.Select(l => l with { EventQuantity = l.Quantity - l.PriorQuantity }).ToList();
                    var done = CommercialRevenuePlanner.Plan(Del, Map(Del, pres), true, minor, all);
                    Assert.Null(done.Refusal);
                    for (var i = 0; i < n; i++) { prior[i] = (docs[i].q, docs[i].g, docs[i].d); }
                    for (var i = 0; i < n; i++) Assert.Equal(all[i].EventQuantity > 0m, done.Attributions[i].Final);
                    for (var i = 0; i < n; i++) { Assert.Equal(docs[i].g, lines[i].PriorGross + done.Attributions[i].Gross); Assert.Equal(docs[i].d, lines[i].PriorDiscount + done.Attributions[i].Discount); }
                    break;
                }
                for (var i = 0; i < n; i++) { var a = plan.Attributions[i]; prior[i] = (prior[i].q + (int)ev[i], prior[i].g + a.Gross, prior[i].d + a.Discount); }
            }
            for (var i = 0; i < n; i++) if (prior[i].q == docs[i].q) { Assert.Equal(docs[i].g, prior[i].g); Assert.Equal(docs[i].d, prior[i].d); }
        }
    }

    [Fact]
    public void Delivery_plans_are_deterministic()
    {
        var l = new[] { Later("b", 7m, 100m, 3m, 2m, 3m, 42.86m, 1.29m), Later("a", 3m, 10m, 1m, 3m, 0m, 0m, 0m) };
        var x = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, l); var y = CommercialRevenuePlanner.Plan(Del, Map(Del), true, 2, l.Select(z => z with { }).ToArray());
        Assert.Equal(x.Lines, y.Lines); Assert.Equal(x.Attributions, y.Attributions);
    }

    [Fact]
    public void An_event_quantity_above_the_remaining_quantity_is_refused_and_an_all_zero_event_is_empty()
    {
        Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 10m, 100m, 0m, 7m, 4m, 40m, 0m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 10m, 100m, 0m, 10.0000000001m)]).Refusal);
        Assert.Equal(CommercialRevenueRefusals.EventEmpty, CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 10m, 100m, 0m, 0m)]).Refusal);
        // a fully recognised line cannot be invoiced again
        Assert.Equal(CommercialRevenueRefusals.EventExceedsDocument, CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 10m, 100m, 0m, 1m, 10m, 100m, 0m)]).Refusal);
    }

    [Fact]
    public void A_refusal_yields_no_lines_and_no_attributions()
    {
        var p = CommercialRevenuePlanner.Plan(Inv, Map(), false, 2, [Line("1", 1m, 10m, 0m, 1m)]);
        Assert.True(p.IsRefused);
        Assert.Empty(p.Lines);
        Assert.Empty(p.Attributions);
        Assert.False(p.NoJournalRequired);
    }

    // ---- malformed input throws; overflow ----
    [Fact]
    public void Malformed_input_throws()
    {
        var ok = Line("1", 1m, 10m, 0m, 1m);
        Assert.Throws<ArgumentOutOfRangeException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, -1, [ok]));
        Assert.Throws<ArgumentOutOfRangeException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 9, [ok]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, []));
        Assert.Throws<ArgumentNullException>(() => CommercialRevenuePlanner.Plan(Inv, null!, true, 2, [ok]));
        Assert.Throws<ArgumentNullException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, null!));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok, ok]));                       // duplicate keys
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { LineKey = "" }]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { Quantity = 0m }]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { Quantity = -1m }]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { EventQuantity = -1m }]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { GrossAmount = -10m, NetAmount = -10m }]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { TaxAmount = -0.01m }]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { GrossAmount = 10.001m, NetAmount = 10.001m }]));   // sub-minor amount
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { Quantity = 1.00000000001m }]));                     // 11 quantity decimals
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { DiscountAmount = 11m, NetAmount = -1m }]));      // discount above gross
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { NetAmount = 9m }]));                                // net != gross - discount
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { PriorQuantity = 2m }]));                            // prior above quantity
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [ok with { PriorGross = 1m }]));                               // nothing recognised yet but prior amount
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 2m, 10m, 0m, 1m, 1m, 11m, 0m)]));                 // prior above amount
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Later("1", 2m, 10m, 0m, 0m, 2m, 9m, 0m)]));                  // fully recognised but short of the amount
    }

    [Fact]
    public void Overflow_sized_inputs_are_refused_before_any_arithmetic_and_the_largest_input_is_exact()
    {
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 1m, 1_000_000_000_000_001m, 0m, 1m)]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 1_000_000_000_000_001m, 10m, 0m, 1m)]));
        Assert.Throws<ArgumentException>(() => CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, [Line("1", 1m, 10m, 0m, 1m, tax: 1_000_000_000_000_001m)]));
        // 10^15 gross at 8 minor units, 10^15 quantity, 1 of 3 parts: exact (hand: 10^15 / 3 = 333333333333333.33333333 rounded to 8 places)
        var p = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 8, [Line("1", 3m, 1_000_000_000_000_000m, 0m, 1m)]);
        Assert.Equal(333_333_333_333_333.33333333m, Assert.Single(p.Attributions).Gross);
        var big = CommercialRevenuePlanner.Plan(Inv, Map(pres: Net), true, 8, [Line("1", 1_000_000_000_000_000m, 1_000_000_000_000_000m, 0m, 999_999_999_999_999m)]);
        Assert.Equal(999_999_999_999_999m, Assert.Single(big.Attributions).Gross);
    }

    // ---- determinism and properties ----
    [Fact]
    public void The_plan_is_deterministic_and_does_not_depend_on_the_instance()
    {
        var lines = new[] { Line("b", 3m, 10m, 1m, 2m), Line("a", 7m, 9.99m, 0.49m, 5m) };
        var p1 = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, lines);
        var p2 = CommercialRevenuePlanner.Plan(Inv, Map(), true, 2, lines.Select(l => l with { }).ToArray());
        Assert.Equal(p1.Lines, p2.Lines);
        Assert.Equal(p1.Attributions, p2.Attributions);
        Assert.Equal(["b", "a"], p1.Attributions.Select(a => a.LineKey));   // input order is kept for the attributions
    }

    [Fact]
    public void Property_every_split_of_a_line_into_invoices_sums_to_the_document_balances_and_has_one_final_event()
    {
        var rng = new Random(20261202);
        var planned = 0; var refusedNonFinal = 0;
        for (var iter = 0; iter < 6000; iter++)
        {
            var minor = rng.Next(0, 5);
            var unit = 1m; for (var i = 0; i < minor; i++) unit /= 10m;
            var qty = rng.Next(1, 13);
            var gross = rng.Next(0, 100_000) * unit;
            if (rng.Next(0, 3) == 0) gross = rng.Next(0, 200) * unit;   // small amounts hit the rounding edge cases more often
            var disc = Math.Floor(gross / unit * (decimal)rng.NextDouble() * (rng.Next(0, 2) == 0 ? 0.5m : 1m)) * unit;
            var pres = rng.Next(0, 2) == 0 ? Gross : Net;
            var parts = new List<int>(); var left = qty;
            while (left > 0) { var x = rng.Next(1, left + 1); parts.Add(x); left -= x; }
            decimal priorQ = 0, priorG = 0, priorD = 0, sumG = 0, sumD = 0, sumRec = 0, sumRev = 0; var finals = 0; var aborted = false;
            foreach (var part in parts)
            {
                var line = new RevenueEventLine("1", qty, gross, disc, gross - disc, 0m, part, priorQ, priorG, priorD);
                var plan = CommercialRevenuePlanner.Plan(Inv, Map(pres: pres), true, minor, [line]);
                var isFinal = priorQ + part == qty;
                if (plan.IsRefused)
                {
                    // only a NON-final event may be refused, with the documented code; from the state before it the whole remaining quantity must complete as one final event
                    Assert.False(isFinal, "a final event is never refused");
                    Assert.Equal(CommercialRevenueRefusals.ResidualNegative, plan.Refusal);
                    Assert.Empty(plan.Lines);
                    var rest = CommercialRevenuePlanner.Plan(Inv, Map(pres: pres), true, minor, [line with { EventQuantity = qty - priorQ }]);
                    Assert.Null(rest.Refusal);
                    Assert.True(Assert.Single(rest.Attributions).Final);
                    Assert.Equal(gross, priorG + rest.Attributions[0].Gross);
                    Assert.Equal(disc, priorD + rest.Attributions[0].Discount);
                    refusedNonFinal++; aborted = true; break;
                }
                AssertBalanced(plan);
                var a = Assert.Single(plan.Attributions);
                Assert.Equal(a.Gross - a.Discount, a.Net);
                Assert.True(a.Gross >= 0m && a.Discount >= 0m && a.Net >= 0m);
                if (a.Final) finals++;
                priorQ += part; priorG += a.Gross; priorD += a.Discount;
                sumG += a.Gross; sumD += a.Discount;
                sumRev += Cr(plan, Rev); sumRec += Dr(plan, Rec);
                Assert.True(priorG <= gross && priorD <= disc);
                Assert.True(sumRec <= gross - disc);   // the receivable never exceeds the document net at any point
            }
            if (aborted) continue;
            planned++;
            Assert.Equal(1, finals);
            Assert.Equal(gross, sumG);
            Assert.Equal(disc, sumD);
            Assert.Equal(gross - disc, sumRec);
            Assert.Equal(pres == Gross ? gross : gross - disc, sumRev);
        }
        Assert.True(planned > 4500, $"completed {planned}, refused non-final {refusedNonFinal}");
        Assert.True(refusedNonFinal > 0);   // the guard is exercised
    }

    // ---- inertness ----
    [Fact]
    public void The_planner_is_inert_nothing_in_production_refers_to_it_and_it_has_no_data_access()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var sep = Path.DirectorySeparatorChar;
        var src = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        var own = src.Single(f => f.EndsWith("CommercialRevenuePlanner.cs", StringComparison.Ordinal));
        // S4d-4: the registered seam implementation (CommercialRevenueAccountingEffect) is the referrer; S4d-5b adds the two files of the delivery revenue effect behind the same seam (the pure decision that calls the planner and the effect that names its stable refusal codes), and nothing else
        foreach (var f in src.Where(f => f != own && !f.EndsWith("CommercialRevenueAccountingEffect.cs", StringComparison.Ordinal) && !f.EndsWith("CommercialDeliveryRevenueDecision.cs", StringComparison.Ordinal) && !f.EndsWith("CommercialDeliveryRevenueEffect.cs", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(f);
            Assert.DoesNotContain("CommercialRevenuePlanner", text, StringComparison.Ordinal);
            Assert.DoesNotContain("CommercialRevenueRefusals", text, StringComparison.Ordinal);
        }
        Assert.Contains("CommercialRevenuePlanner.Plan(", File.ReadAllText(src.Single(f => f.EndsWith("CommercialRevenueAccountingEffect.cs", StringComparison.Ordinal))), StringComparison.Ordinal);
        var mine = File.ReadAllText(own);
        foreach (var banned in new[] { "Npgsql", "NpgsqlConnection", "DateTime", "Guid.NewGuid", "Random", "HttpClient", "File.", "Environment." }) Assert.DoesNotContain(banned, mine, StringComparison.Ordinal);
    }
}
