using System.Text.RegularExpressions;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Pricing;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-5b: the PURE decision of the delivery revenue effect (no database; the integration classes run it against the record and the lock). Expectations are written by hand from the design (docs/PHASE-3.13-S4D-5B-DESIGN.md), D-471 P1-3 (the ORIGINAL order-line terms), D-204/D-350 (proportional allocation, the residual on the final delivery)
/// and the zero-value addendum (reason 3 for a rounded share of a valued line, reason 1 for a zero net). Every point the design leaves open is asserted to stay Pending (fail closed).
/// </summary>
public class CommercialDeliveryRevenueDecisionTests
{
    private static readonly Guid Rev = Guid.Parse("00000000-0000-0000-0000-0000000000b1"), Rec = Guid.Parse("00000000-0000-0000-0000-0000000000b2"), Unb = Guid.Parse("00000000-0000-0000-0000-0000000000b3"), Dis = Guid.Parse("00000000-0000-0000-0000-0000000000b4");
    private static readonly Guid DeliveryLine = Guid.Parse("00000000-0000-0000-0000-000000000d01"), DeliveryLine2 = Guid.Parse("00000000-0000-0000-0000-000000000d02"), OrderLine = Guid.Parse("00000000-0000-0000-0000-000000000e01"), OrderLine2 = Guid.Parse("00000000-0000-0000-0000-000000000e02");
    private static readonly Guid OrderDoc = Guid.Parse("00000000-0000-0000-0000-000000000f01"), Item = Guid.Parse("00000000-0000-0000-0000-000000000a01"), EventId = Guid.Parse("00000000-0000-0000-0000-000000000c01");
    private const int Gross = RecognitionTriggers.GrossWithDiscountAccount, Net = RecognitionTriggers.Net;

    private static RevenueMapping Map(int pres = Net) => new(RecognitionTriggers.DeliveryApproval, 0, pres, Rev, Rec, Unb, pres == Gross ? Dis : null);

    private static PricingResult Terms(decimal unit, decimal discountPercent, decimal net, decimal qtyNet) =>
        new(unit, "rule:1", discountPercent, discountPercent > 0m ? "disc:1" : null, net, qtyNet, false, null, null, default, false, []);

    /// <summary>An order line of the given quantity priced at <paramref name="unit"/> with the given discount percent: the sealed net is hand-written by the caller.</summary>
    private static OrderLineFact Order(decimal qty, decimal unit, decimal discountPercent, decimal lineNet, Guid? id = null, string? ineligible = null) =>
        new(id ?? OrderLine, OrderDoc, qty, ineligible is null ? Terms(unit, discountPercent, lineNet / qty, lineNet) : null, ineligible);

    private static DeliveryRevenueFacts Facts(decimal deliveryQty, OrderLineFact order, StoredPriorRecognition? prior = null, bool stock = false, Action<List<DeliveryLineFact>, List<StoredFulfilsLink>, List<DeliveryEventLineFact>>? tweak = null,
        ISet<Guid>? amends = null, ISet<Guid>? direct = null, decimal tax = 0m)
    {
        var lines = new List<DeliveryLineFact> { new(DeliveryLine, 1, Item, deliveryQty, tax) };
        var links = new List<StoredFulfilsLink> { new(Guid.NewGuid(), DeliveryLine, OrderDoc, order.LineId, deliveryQty) };
        var events = new List<DeliveryEventLineFact>();
        if (stock) events.Add(new DeliveryEventLineFact(DeliveryLine, EventId, 1, deliveryQty));
        tweak?.Invoke(lines, links, events);
        var priors = new Dictionary<Guid, StoredPriorRecognition>();
        if (prior is not null) priors[prior.OrderLineId] = prior;
        return new DeliveryRevenueFacts(lines, links, new Dictionary<Guid, OrderLineFact> { [order.LineId] = order }, priors, amends is null ? new HashSet<Guid>() : new HashSet<Guid>(amends), direct is null ? new HashSet<Guid>() : new HashSet<Guid>(direct),
            stock ? new HashSet<Guid> { Item } : new HashSet<Guid>(), events);
    }

    private static DeliveryRevenueDecision Decide(DeliveryRevenueFacts f, int pres = Net, bool isBase = true, int minor = 2) => CommercialDeliveryRevenueDecision.Decide(Map(pres), isBase, minor, f);

    private static void AssertPending(string code, DeliveryRevenueDecision d)
    {
        Assert.Equal(code, d.Pending); Assert.Null(d.Refused); Assert.Null(d.Plan); Assert.Empty(d.Record);
    }

    // ---- amounts on the ORIGINAL order-line terms ----
    [Fact]
    public void A_partial_delivery_recognises_the_prorated_share_of_the_order_line_dr_unbilled_cr_revenue_and_is_not_final()
    {
        var d = Decide(Facts(4m, Order(10m, 10m, 0m, 100m)));
        Assert.Null(d.Pending); Assert.Null(d.Refused);
        Assert.Equal([new RevenuePlanLine(Unb, 40m, 0m), new RevenuePlanLine(Rev, 0m, 40m)], d.Plan!.Lines);
        var r = Assert.Single(d.Record);
        Assert.Equal(new DeliveryRecordLine(1, DeliveryLine, null, null, 4m, 40m, 0m, 40m, false), r);
        Assert.Null(d.ZeroReason);
    }

    [Fact]
    public void A_later_delivery_uses_the_prior_recognition_of_the_order_line_and_the_final_one_takes_the_residual_exactly_once()
    {
        var order = Order(3m, 3.34m, 0m, 10m);   // net 10.00 over 3 units
        var first = Decide(Facts(1m, order));
        Assert.Equal(3.33m, first.Record.Single().Net);
        var second = Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 1m, 3.33m, 0m, 0)));
        Assert.Equal((3.33m, false), (second.Record.Single().Net, second.Record.Single().Final));
        var final = Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 2m, 6.66m, 0m, 0)));
        Assert.Equal((3.34m, true), (final.Record.Single().Net, final.Record.Single().Final));   // 3.33 + 3.33 + 3.34 = 10.00
        Assert.Equal([new RevenuePlanLine(Unb, 3.34m, 0m), new RevenuePlanLine(Rev, 0m, 3.34m)], final.Plan!.Lines);
    }

    [Fact]
    public void Gross_presentation_posts_the_discount_of_the_ORDER_line_share_to_the_discount_account()
    {
        var order = Order(10m, 10m, 10m, 90m);   // list 10 x 10 = 100 gross, 10 discount, 90 net
        var d = Decide(Facts(5m, order), Gross);
        Assert.Equal([new RevenuePlanLine(Unb, 45m, 0m), new RevenuePlanLine(Dis, 5m, 0m), new RevenuePlanLine(Rev, 0m, 50m)], d.Plan!.Lines);
        Assert.Equal(new DeliveryRecordLine(1, DeliveryLine, null, null, 5m, 50m, 5m, 45m, false), d.Record.Single());
    }

    [Fact]
    public void The_delivery_never_uses_its_own_quote_a_different_delivery_price_cannot_change_the_amount()
    {
        // the facts carry no delivery price at all: the same delivery quantity gives the same amount whatever the delivery document was priced at
        var order = Order(10m, 10m, 0m, 100m);
        Assert.Equal(Decide(Facts(4m, order)).Plan!.Lines, Decide(Facts(4m, order)).Plan!.Lines);
        Assert.Equal(40m, Decide(Facts(4m, order)).Record.Single().Net);
    }

    // ---- the prior counts what the record says; over-allocation is a planner refusal that stays Pending ----
    [Fact]
    public void An_event_above_what_is_left_after_the_prior_is_Pending_with_the_planner_code_never_an_abort()
    {
        AssertPending(CommercialRevenueRefusals.EventExceedsDocument, Decide(Facts(4m, Order(10m, 10m, 0m, 100m), new StoredPriorRecognition(OrderLine, 8m, 80m, 0m, 0))));
    }

    [Fact]
    public void A_prior_that_cannot_be_attributed_or_disagrees_with_the_order_terms_is_Pending_never_guessed()
    {
        var order = Order(10m, 10m, 0m, 100m);
        var snr = CommercialAccountingEffectCodes.SnapshotNotRepresentable;
        AssertPending(snr, Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 4m, 40m, 0m, 1))));    // a recognition line whose delivery line has no single Fulfils link
        AssertPending(snr, Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 4m, 101m, 0m, 0))));   // more than the order gross
        AssertPending(snr, Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 0m, 5m, 0m, 0))));     // amounts without a quantity
        AssertPending(snr, Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 11m, 100m, 0m, 0))));  // more quantity than the order
        AssertPending(snr, Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 10m, 99m, 0m, 0))));   // fully recognised quantity with a short amount
    }

    // ---- every open point stays Pending (fail closed) ----
    [Fact]
    public void No_link_several_links_or_a_link_quantity_that_is_not_the_delivery_line_quantity_stay_Pending()
    {
        var order = Order(10m, 10m, 0m, 100m);
        var snr = CommercialAccountingEffectCodes.SnapshotNotRepresentable;
        AssertPending(snr, Decide(Facts(4m, order, tweak: (_, links, _) => links.Clear())));
        AssertPending(snr, Decide(Facts(4m, order, tweak: (_, links, _) => links.Add(new StoredFulfilsLink(Guid.NewGuid(), DeliveryLine, OrderDoc, OrderLine2, 4m)))));
        AssertPending(snr, Decide(Facts(4m, order, tweak: (_, links, _) => { links[0] = links[0] with { Quantity = 3m }; })));
    }

    [Fact]
    public void Two_lines_of_one_delivery_on_one_order_line_stay_Pending_because_each_prior_would_ignore_the_other()
    {
        var order = Order(10m, 10m, 0m, 100m);
        AssertPending(CommercialAccountingEffectCodes.SnapshotNotRepresentable, Decide(Facts(5m, order, tweak: (lines, links, _) =>
        {
            lines.Add(new DeliveryLineFact(DeliveryLine2, 2, Item, 5m, 0m)); links.Add(new StoredFulfilsLink(Guid.NewGuid(), DeliveryLine2, OrderDoc, OrderLine, 5m));
        })));
    }

    [Fact]
    public void A_source_order_line_with_an_Amends_link_either_direction_or_an_order_that_is_an_Amends_end_stays_Pending()
    {
        // the effect reads the Amends links of the order LINE (from or to) and of its ORDER document (either end) into this set; the decision refuses any member (design Q-5b-1, M-6)
        AssertPending(CommercialAccountingEffectCodes.SnapshotNotRepresentable, Decide(Facts(4m, Order(10m, 10m, 0m, 100m), amends: new HashSet<Guid> { OrderLine })));
        Assert.Null(Decide(Facts(4m, Order(10m, 10m, 0m, 100m), amends: new HashSet<Guid> { OrderLine2 })).Pending);   // another line's link does not matter
    }

    [Fact]
    public void An_order_line_also_executed_through_a_direct_mode_invoice_stays_Pending()
    {
        AssertPending(CommercialAccountingEffectCodes.SnapshotNotRepresentable, Decide(Facts(4m, Order(10m, 10m, 0m, 100m), direct: new HashSet<Guid> { OrderLine })));
    }

    [Fact]
    public void An_ineligible_order_or_untrusted_terms_tax_a_foreign_currency_and_fractional_minor_units_stay_Pending()
    {
        var snr = CommercialAccountingEffectCodes.SnapshotNotRepresentable;
        AssertPending(snr, Decide(Facts(4m, Order(10m, 10m, 0m, 100m, ineligible: snr))));                                  // not approved, executing, other currency, unverifiable snapshot (the effect names it)
        AssertPending(CommercialRevenueRefusals.TaxNotSupported, Decide(Facts(4m, Order(10m, 10m, 0m, 100m, ineligible: CommercialRevenueRefusals.TaxNotSupported))));   // a taxed order
        AssertPending(CommercialRevenueRefusals.TaxNotSupported, Decide(Facts(4m, Order(10m, 10m, 0m, 100m), tax: 1m)));    // a taxed delivery (the planner refuses)
        AssertPending(CommercialRevenueRefusals.CurrencyNotSupported, Decide(Facts(4m, Order(10m, 10m, 0m, 100m)), isBase: false));
        AssertPending(snr, Decide(Facts(4m, Order(10m, 10m, 0m, 100.005m))));                                              // a sealed net that is not whole minor units: never rounded
        AssertPending(snr, Decide(Facts(4m, new OrderLineFact(OrderLine, OrderDoc, 10m, null, null))));                      // no terms at all
        AssertPending(snr, Decide(Facts(0m, Order(10m, 10m, 0m, 100m))));                                                   // a zero quantity line
    }

    [Fact]
    public void A_quantity_or_amount_above_ten_to_the_fifteen_is_the_only_refusal_that_aborts_the_approval()
    {
        var d = Decide(Facts(1m, Order(1m, 1m, 0m, 1_000_000_000_000_001m)));
        Assert.Equal(CommercialAccountingEffectCodes.AmountOutOfRange, d.Refused); Assert.Null(d.Pending);
    }

    // ---- stock lines name their outbound event line; service lines none ----
    [Fact]
    public void A_goods_line_names_its_single_outbound_event_line_and_a_goods_line_without_one_or_a_service_line_with_one_is_Pending()
    {
        var order = Order(10m, 10m, 0m, 100m);
        var ok = Decide(Facts(4m, order, stock: true));
        Assert.Equal((EventId, 1), (ok.Record.Single().EventId, ok.Record.Single().EventLineNo));
        var snr = CommercialAccountingEffectCodes.SnapshotNotRepresentable;
        AssertPending(snr, Decide(Facts(4m, order, stock: true, tweak: (_, _, ev) => ev.Clear())));                                                               // a goods line that issued nothing
        AssertPending(snr, Decide(Facts(4m, order, stock: true, tweak: (_, _, ev) => ev.Add(new DeliveryEventLineFact(DeliveryLine, EventId, 2, 4m)))));          // two event lines
        AssertPending(snr, Decide(Facts(4m, order, stock: true, tweak: (_, _, ev) => { ev[0] = ev[0] with { Quantity = 3m }; })));                                // a different quantity
        AssertPending(snr, Decide(Facts(4m, order, tweak: (_, _, ev) => ev.Add(new DeliveryEventLineFact(DeliveryLine, EventId, 1, 4m)))));                       // a service line with an event line
    }

    // ---- the zero reasons of the addendum ----
    [Fact]
    public void A_share_that_rounds_to_zero_of_a_valued_line_is_reason_3_and_a_zero_net_order_line_is_reason_1()
    {
        var valued = Decide(Facts(1m, Order(5m, 0.2m, 0m, 1m)), minor: 2);     // 1 of 5 units of net 1.00 = 0.20: a valued share, journaled
        Assert.NotEmpty(valued.Plan!.Lines);
        var tiny = Decide(Facts(1m, Order(5m, 0.002m, 0m, 0.01m)), minor: 2);   // net 0.01 over 5 units: the first share is 0.002 -> 0.00
        Assert.True(tiny.Plan!.NoJournalRequired); Assert.Equal((short)3, tiny.ZeroReason);
        Assert.Equal(new DeliveryRecordLine(1, DeliveryLine, null, null, 1m, 0m, 0m, 0m, false), tiny.Record.Single());
        var zero = Decide(Facts(1m, Order(5m, 0m, 0m, 0m)));
        Assert.True(zero.Plan!.NoJournalRequired); Assert.Equal((short)1, zero.ZeroReason);
        Assert.Null(valued.ZeroReason);
    }

    // ---- variant A only ----
    [Fact]
    public void The_decision_uses_the_planner_default_per_event_rounding_and_never_selects_variant_B()
    {
        // 3 units of net 10.00 delivered 1 + 1 + 1: variant A (prorate each event from the line total) gives 3.33, 3.33, then the residual 3.34
        var order = Order(3m, 3.34m, 0m, 10m);
        Assert.Equal(3.33m, Decide(Facts(1m, order, new StoredPriorRecognition(OrderLine, 1m, 3.33m, 0m, 0))).Record.Single().Net);
        var text = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "CommercialAccounting", "CommercialDeliveryRevenueDecision.cs"));
        Assert.DoesNotContain("CumulativeGrossAndDiscount", Regex.Replace(text, @"//.*|/\*[\s\S]*?\*/", ""));
        Assert.DoesNotContain("RevenueRounding.", Regex.Replace(text, @"//.*|/\*[\s\S]*?\*/", ""));
    }

    // ---- derivation parity with the direct-mode effect ----
    [Fact]
    public void The_gross_of_an_order_line_is_the_same_derivation_as_the_direct_mode_effect()
    {
        Assert.Equal(100m, CommercialDeliveryRevenueDecision.GrossOf(Terms(10m, 10m, 9m, 90m), 10m));
        Assert.Equal(90m, CommercialDeliveryRevenueDecision.GrossOf(Terms(10m, 0m, 9m, 90m), 10m));   // no discount: gross = net
    }

    // ---- inert: no production switch ----
    [Fact]
    public void Delivery_recognition_is_off_by_default_and_no_production_source_switches_it_on()
    {
        var flag = typeof(CommercialRevenueAccountingEffect).GetConstructors().Single().GetParameters().Single(p => p.Name == "recognizeSeparateDeliveries");
        Assert.True(flag.HasDefaultValue); Assert.Equal(false, flag.DefaultValue);
        foreach (var f in Directory.GetFiles(Path.Combine(Root(), "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(f);
            Assert.DoesNotMatch(@"recognizeSeparateDeliveries\s*:\s*true", Regex.Replace(text, @"//.*|/\*[\s\S]*?\*/", ""));   // comments (documentation) are not code
            var name = Path.GetFileName(f);
            Assert.False(SwitchesDeliveriesOn(Regex.Replace(text, @"//.*|/\*[\s\S]*?\*/", "")), name);   // named OR positional
            if (name is not ("CommercialDeliveryRevenueEffect.cs" or "CommercialDeliveryRevenueDecision.cs" or "CommercialRevenueAccountingEffect.cs"))
            {
                Assert.DoesNotContain("CommercialDeliveryRevenueEffect", text, StringComparison.Ordinal);
                Assert.DoesNotContain("CommercialDeliveryRevenueDecision", text, StringComparison.Ordinal);
            }
            if (name is not ("CommercialDeliveryRevenueEffect.cs" or "RevenueRecognitionRecordStore.cs")) Assert.DoesNotContain("InsertRecognitionLineAsync", text, StringComparison.Ordinal);   // the one writer of kind 1 lines
        }
        Assert.Contains("new CommercialAccountingEffectRegistry([])", File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Api", "Company", "CommercialEndpoints.cs")));
        Assert.Empty(new CommercialAccountingEffectRegistry([]).AccountingTypes);
    }

    /// <summary>True when a constructor call of the revenue effect passes the delivery switch (5th argument, or the name) as anything but the literal false. Parses the call arguments at top level, so positional and named forms are both caught.</summary>
    internal static bool SwitchesDeliveriesOn(string code)
    {
        const string call = "new CommercialRevenueAccountingEffect(";
        for (var at = code.IndexOf(call, StringComparison.Ordinal); at >= 0; at = code.IndexOf(call, at + 1, StringComparison.Ordinal))
        {
            var args = new List<string>(); var depth = 1; var start = at + call.Length;
            for (var i = start; i < code.Length && depth > 0; i++)
            {
                if (code[i] is '(' or '[' or '{') depth++;
                else if (code[i] is ')' or ']' or '}') { depth--; if (depth == 0) args.Add(code[start..i]); }
                else if (code[i] == ',' && depth == 1) { args.Add(code[start..i]); start = i + 1; }
            }
            for (var n = 0; n < args.Count; n++)
            {
                var a = args[n].Trim();
                if (a.StartsWith("recognizeSeparateDeliveries", StringComparison.Ordinal)) { if (!Regex.IsMatch(a, @":\s*false$")) return true; }
                else if (n == 4 && !Regex.IsMatch(a, @"^[A-Za-z]+\s*:") && a != "false") return true;
            }
        }
        return false;
    }

    [Fact]
    public void The_scan_catches_positional_and_named_ways_of_passing_true_and_accepts_absent_or_false()
    {
        Assert.True(SwitchesDeliveriesOn("new CommercialRevenueAccountingEffect(t, Reg2(), Journal, false, true)"));          // positional (the negative control)
        Assert.True(SwitchesDeliveriesOn("new CommercialRevenueAccountingEffect(t, r, j, recognizeSeparateDeliveries: true)"));
        Assert.True(SwitchesDeliveriesOn("new CommercialRevenueAccountingEffect(t, r, j, false, flag)"));                     // anything but the literal false
        Assert.False(SwitchesDeliveriesOn("new CommercialRevenueAccountingEffect(t, Reg2(), Journal)"));
        Assert.False(SwitchesDeliveriesOn("new CommercialRevenueAccountingEffect(t, Reg2(), Journal, true)"));                // only the 6d switch
        Assert.False(SwitchesDeliveriesOn("new CommercialRevenueAccountingEffect(t, r, j, false, false)"));
        Assert.False(SwitchesDeliveriesOn("new CommercialRevenueAccountingEffect(t, r, j, recognizeSeparateDeliveries: false)"));
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
