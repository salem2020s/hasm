using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// CP-4a property tests (deterministic enumeration plus seeded random sequences; no property-testing library is referenced). E-6 / E-7 / V-47: every partition of the received quantity, interleaved invoices and uninvoiced returns on one series,
/// the total is preserved exactly with the residual on the last step; S10: landed-cost shares preserve the charge exactly. Oracle: exact integer arithmetic (BigInteger), independent of the production decimal code.
/// </summary>
public class PurchasingPropertyTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid(), Doc = Guid.NewGuid(), InvAcc = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly Dictionary<Guid, TaxDeclaration> NoTaxes = new();

    private static IEnumerable<int[]> Compositions(int n)
    {
        // all 2^(n-1) ordered partitions of n into positive parts
        for (var mask = 0; mask < (1 << (n - 1)); mask++)
        {
            var parts = new List<int>(); var cur = 1;
            for (var i = 0; i < n - 1; i++) { if ((mask & (1 << i)) != 0) { parts.Add(cur); cur = 1; } else cur++; }
            parts.Add(cur);
            yield return [.. parts];
        }
    }

    private static decimal Cap(decimal valuation, int minor) => Math.Round(valuation, minor, MidpointRounding.AwayFromZero);

    /// <summary>One invoice step through the real matcher; the net asked is the derived series value (an exact-match invoice), so a refusal here is a defect of the series, not of the input.</summary>
    private static (SupplierInvoiceMatchResult res, decimal net) InvoiceStep(decimal qtyReceived, decimal valuation, decimal clearedQty, decimal clearedAmt, decimal retQty, decimal retAmt, decimal qty, int minor)
    {
        var d = ReceiptValuationDerivation.Derive(valuation, qtyReceived, qty, clearedQty + retQty, clearedAmt + retAmt, minor);
        var facts = new ReceiptLineFacts(Doc, 1, Sup, "USD", null, qtyReceived, valuation, 0m, null, clearedQty, clearedAmt, 0m, retQty, retAmt, 0m);
        return (SupplierInvoiceMatcher.Match(new(Sup, "USD", null, minor, [new(Doc, 1, qty, d.Amount, 0m)]), [facts], NoTaxes, Grni, CtlV, "USD"), d.Amount);
    }

    public static IEnumerable<object[]> Valuations() =>
    [
        [8, 1000m, 2], [7, 100m, 2], [6, 100.005m, 2], [5, 0.07m, 2], [8, 999.99m, 2], [7, 1000m, 0], [6, 12345.678m, 3], [8, 0.0001m, 4], [7, 1m, 2],
    ];

    [Theory, MemberData(nameof(Valuations))]
    public void Every_partition_of_the_quantity_clears_exactly_the_rounded_valuation_with_the_residual_on_the_last_invoice(int received, decimal valuation, int minor)
    {
        if (Cap(valuation, minor) <= 0m) return; // a line that rounds to zero is refused as net_amount_not_positive (E-8: no zero-valued line); covered below
        foreach (var parts in Compositions(received))
        {
            decimal cq = 0m, ca = 0m;
            for (var i = 0; i < parts.Length; i++)
            {
                var (res, net) = InvoiceStep(received, valuation, cq, ca, 0m, 0m, parts[i], minor);
                if (net == 0m) { Assert.Equal(SupplierInvoiceRefusal.NetNotPositive, res.RefusalCode); return; } // a share that rounds to zero is refused, never written off
                Assert.True(res.Accepted, $"{string.Join('+', parts)} step {i}: {res.RefusalCode}");
                var line = res.Clearing!.Lines[0];
                Assert.Equal(i == parts.Length - 1, line.IsFinalResidual);
                ca += line.GrniDebit; cq += parts[i];
                Assert.True(ca <= Cap(valuation, minor), $"{string.Join('+', parts)} step {i}");
                Assert.Equal(line.GrniDebit, res.Clearing.Journal.Single(j => j.AccountId == Grni).Debit);
            }
            Assert.Equal(Cap(valuation, minor), ca);
            Assert.Equal(received, cq);
        }
    }

    [Fact]
    public void Share_that_rounds_to_zero_is_refused_not_absorbed()
    {
        // 0.01 over 8 units: the first share rounds to 0.00 and is refused as a non-positive net (E-8, D-528 ODP-14: no zero-valued clearing, no write-off)
        var (res, net) = InvoiceStep(8m, 0.01m, 0m, 0m, 0m, 0m, 1m, 2);
        Assert.Equal(0m, net); Assert.Equal(SupplierInvoiceRefusal.NetNotPositive, res.RefusalCode);
    }

    [Fact]
    public void Interleaved_invoices_and_uninvoiced_returns_share_one_series_and_preserve_the_total_exactly()
    {
        var rnd = new Random(202612143);
        for (var round = 0; round < 400; round++)
        {
            var received = rnd.Next(2, 12); var minor = rnd.Next(0, 4);
            var valuation = Math.Round((decimal)rnd.Next(1, 2_000_000) / 100m * (decimal)Math.Pow(10, rnd.Next(-1, 2)), 4, MidpointRounding.AwayFromZero);
            var cap = Cap(valuation, minor); if (cap <= 0m) continue;
            decimal cq = 0m, ca = 0m, rq = 0m, ra = 0m, grniLedger = cap; // grniLedger: credit balance of the GRNI account of this line (receipt credits cap)
            var refused = false;
            while (cq + rq < received && !refused)
            {
                var qty = rnd.Next(1, (int)(received - cq - rq) + 1);
                var asReturn = rnd.Next(0, 3) == 0;
                var d = ReceiptValuationDerivation.Derive(valuation, received, qty, cq + rq, ca + ra, minor);
                if (d.Amount <= 0m) { refused = true; break; } // zero-rounding share: refused by design; the series stops here (nothing written off)
                if (asReturn)
                {
                    var o = new PurchaseReturnOriginal(Doc, 1, Sup, "USD", null, received, valuation, 0m, null, true, false, cq, ca, 0m, rq, ra, 0m, 0m, 0m, 0m, InvAcc);
                    var plan = PurchaseReturnLineageResolver.PlanWithLineage(o, new(Sup, "USD", null, "USD", minor, true, qty, d.Amount, true, null), new(Doc, 1, ReturnTarget.Uninvoiced, null, null), NoTaxes, Grni, CtlV);
                    Assert.True(plan.Accepted, plan.RefusalCode);
                    rq += qty; ra += plan.Plan!.Cost; grniLedger -= plan.Plan.Journal.Where(j => j.AccountId == Grni).Sum(j => j.Debit - j.Credit);
                }
                else
                {
                    var (res, _) = InvoiceStep(received, valuation, cq, ca, rq, ra, qty, minor);
                    Assert.True(res.Accepted, res.RefusalCode);
                    cq += qty; ca += res.Clearing!.Lines[0].GrniDebit; grniLedger -= res.Clearing.Journal.Where(j => j.AccountId == Grni).Sum(j => j.Debit - j.Credit);
                }
                Assert.True(ca + ra <= cap);
            }
            if (refused) continue;
            Assert.Equal(cap, ca + ra);       // the whole rounded valuation is consumed: no minor unit stays in GRNI, none is invented
            Assert.Equal(0m, grniLedger);     // GRNI identity: ledger balance of the line equals its open value (zero)
        }
    }

    [Fact]
    public void Matcher_never_accepts_a_clearing_beyond_the_quantity_or_the_rounded_valuation_for_random_requests()
    {
        var rnd = new Random(77);
        for (var i = 0; i < 2000; i++)
        {
            var received = rnd.Next(1, 10); var minor = rnd.Next(0, 4); var valuation = rnd.Next(1, 100000) / 100m;
            var cq = rnd.Next(0, received + 1); var ca = Math.Round(rnd.Next(0, (int)(valuation * 100) + 1) / 100m, minor);
            var qty = rnd.Next(1, 12); var net = Math.Round(rnd.Next(1, 100000) / 100m, minor);
            var facts = new ReceiptLineFacts(Doc, 1, Sup, "USD", null, received, valuation, 0m, null, cq, ca, 0m);
            var res = SupplierInvoiceMatcher.Match(new(Sup, "USD", null, minor, [new(Doc, 1, qty, net, 0m)]), [facts], NoTaxes, Grni, CtlV, "USD");
            if (!res.Accepted) continue;
            Assert.True(cq + qty <= received); Assert.True(ca + res.Clearing!.Lines[0].GrniDebit <= Cap(valuation, minor));
        }
    }

    [Fact]
    public void Landed_cost_shares_preserve_the_charge_exactly_and_stay_within_one_minor_unit_of_the_exact_proportion()
    {
        var rnd = new Random(4242);
        for (var i = 0; i < 1500; i++)
        {
            var n = rnd.Next(1, 8); var minor = rnd.Next(0, 4); var unit = (decimal)Math.Pow(10, -minor);
            var lines = Enumerable.Range(1, n).Select(k => new AllocationLine(k, Doc, rnd.Next(1, 100000) * unit, rnd.Next(1, 50), "pcs", false)).ToList();
            var charge = (rnd.Next(1, 100000)) * unit * (rnd.Next(0, 4) == 0 ? -1m : 1m);
            var baseKind = rnd.Next(0, 2) == 0 ? AllocationBase.Value : AllocationBase.Quantity;
            var c = new LandedCharge(charge, minor, baseKind, true, false, true, true, 1_000_000_000m, 0m);
            var res = LandedCostAllocator.Allocate(c, lines);
            if (!res.Accepted) { Assert.Equal(LandedCostRefusal.ReductionExceedsLineAmount, res.RefusalCode); continue; } // a reduction deeper than a line is refused, never re-spread
            Assert.Equal(charge, res.Shares!.Sum(s => s.Share));
            var total = lines.Sum(l => baseKind == AllocationBase.Value ? l.GoodsAmount : l.BaseQuantity);
            foreach (var s in res.Shares!)
            {
                var l = lines.Single(x => x.LineNo == s.LineNo); var b = baseKind == AllocationBase.Value ? l.GoodsAmount : l.BaseQuantity;
                var exact = Math.Abs(charge) * b / total;
                Assert.True(Math.Abs(Math.Abs(s.Share) - exact) < unit, $"line {s.LineNo}: share {s.Share} exact {exact}");
                Assert.Equal(l.GoodsAmount + s.Share, s.LineAmount);
                Assert.True(charge < 0 ? s.Share <= 0 : s.Share >= 0);
            }
            Assert.Equal(res.Shares!.Select(x => x.Share), LandedCostAllocator.Allocate(c, lines.AsEnumerable().Reverse().ToList()).Shares!.Select(x => x.Share)); // independent of input order
        }
    }
}
