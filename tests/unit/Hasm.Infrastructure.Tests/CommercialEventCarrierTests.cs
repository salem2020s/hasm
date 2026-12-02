using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-1 (revised after review H1 of plan PR 392): the pure event-carrier resolver over BOTH types' lines. The expected table is WRITTEN BY HAND from the plan's section 4 (cell rules in the comment below), never generated from production code.
/// Key: role/mode/T_this/T_pair/tax (role I=invoice D=delivery, mode d=direct s=separate, T_pair n=no paired line; the paired line carries the same tax trigger as this one). Value: revenue|tax, each THIS, RECON, NONE or a reason code.
/// Revenue cells: direct invoice 1 -> THIS unless the paired line declares 2 (asymmetric, Unr); direct invoice 2 -> Unr; direct delivery -> RM; separate: no paired line -> Cfg, T_this != T_pair -> Unr, (1,1) -> Tim, (2,2) -> delivery THIS / invoice RECON.
/// Tax cells: tax 0 -> NONE; tax equal to T_this -> the revenue outcome; otherwise TP.
/// </summary>
public class CommercialEventCarrierTests
{
    private const string THIS = "THIS", RECON = "RECON", NONE = "NONE", Tim = "cogs_revenue_timing_unproven", Unr = "accounting_trigger_unresolved", Cfg = "accounting_configuration_missing", RM = "carrier_role_mode_unsupported", TP = "carrier_tax_pairing_unsupported", Inv = "carrier_input_invalid";

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["I/d/1/n/0"] = THIS + "|" + NONE,
        ["I/d/1/n/1"] = THIS + "|" + THIS,
        ["I/d/1/n/2"] = THIS + "|" + TP,
        ["I/d/1/1/0"] = THIS + "|" + NONE,
        ["I/d/1/1/1"] = THIS + "|" + THIS,
        ["I/d/1/1/2"] = THIS + "|" + TP,
        ["I/d/1/2/0"] = Unr + "|" + NONE,
        ["I/d/1/2/1"] = Unr + "|" + Unr,
        ["I/d/1/2/2"] = Unr + "|" + TP,
        ["I/d/2/n/0"] = Unr + "|" + NONE,
        ["I/d/2/n/1"] = Unr + "|" + TP,
        ["I/d/2/n/2"] = Unr + "|" + Unr,
        ["I/d/2/1/0"] = Unr + "|" + NONE,
        ["I/d/2/1/1"] = Unr + "|" + TP,
        ["I/d/2/1/2"] = Unr + "|" + Unr,
        ["I/d/2/2/0"] = Unr + "|" + NONE,
        ["I/d/2/2/1"] = Unr + "|" + TP,
        ["I/d/2/2/2"] = Unr + "|" + Unr,
        ["I/s/1/n/0"] = Cfg + "|" + NONE,
        ["I/s/1/n/1"] = Cfg + "|" + Cfg,
        ["I/s/1/n/2"] = Cfg + "|" + TP,
        ["I/s/1/1/0"] = Tim + "|" + NONE,
        ["I/s/1/1/1"] = Tim + "|" + Tim,
        ["I/s/1/1/2"] = Tim + "|" + TP,
        ["I/s/1/2/0"] = Unr + "|" + NONE,
        ["I/s/1/2/1"] = Unr + "|" + Unr,
        ["I/s/1/2/2"] = Unr + "|" + TP,
        ["I/s/2/n/0"] = Cfg + "|" + NONE,
        ["I/s/2/n/1"] = Cfg + "|" + TP,
        ["I/s/2/n/2"] = Cfg + "|" + Cfg,
        ["I/s/2/1/0"] = Unr + "|" + NONE,
        ["I/s/2/1/1"] = Unr + "|" + TP,
        ["I/s/2/1/2"] = Unr + "|" + Unr,
        ["I/s/2/2/0"] = RECON + "|" + NONE,
        ["I/s/2/2/1"] = RECON + "|" + TP,
        ["I/s/2/2/2"] = RECON + "|" + RECON,
        ["D/d/1/n/0"] = RM + "|" + NONE,
        ["D/d/1/n/1"] = RM + "|" + RM,
        ["D/d/1/n/2"] = RM + "|" + TP,
        ["D/d/1/1/0"] = RM + "|" + NONE,
        ["D/d/1/1/1"] = RM + "|" + RM,
        ["D/d/1/1/2"] = RM + "|" + TP,
        ["D/d/1/2/0"] = RM + "|" + NONE,
        ["D/d/1/2/1"] = RM + "|" + RM,
        ["D/d/1/2/2"] = RM + "|" + TP,
        ["D/d/2/n/0"] = RM + "|" + NONE,
        ["D/d/2/n/1"] = RM + "|" + TP,
        ["D/d/2/n/2"] = RM + "|" + RM,
        ["D/d/2/1/0"] = RM + "|" + NONE,
        ["D/d/2/1/1"] = RM + "|" + TP,
        ["D/d/2/1/2"] = RM + "|" + RM,
        ["D/d/2/2/0"] = RM + "|" + NONE,
        ["D/d/2/2/1"] = RM + "|" + TP,
        ["D/d/2/2/2"] = RM + "|" + RM,
        ["D/s/1/n/0"] = Cfg + "|" + NONE,
        ["D/s/1/n/1"] = Cfg + "|" + Cfg,
        ["D/s/1/n/2"] = Cfg + "|" + TP,
        ["D/s/1/1/0"] = Tim + "|" + NONE,
        ["D/s/1/1/1"] = Tim + "|" + Tim,
        ["D/s/1/1/2"] = Tim + "|" + TP,
        ["D/s/1/2/0"] = Unr + "|" + NONE,
        ["D/s/1/2/1"] = Unr + "|" + Unr,
        ["D/s/1/2/2"] = Unr + "|" + TP,
        ["D/s/2/n/0"] = Cfg + "|" + NONE,
        ["D/s/2/n/1"] = Cfg + "|" + TP,
        ["D/s/2/n/2"] = Cfg + "|" + Cfg,
        ["D/s/2/1/0"] = Unr + "|" + NONE,
        ["D/s/2/1/1"] = Unr + "|" + TP,
        ["D/s/2/1/2"] = Unr + "|" + Unr,
        ["D/s/2/2/0"] = THIS + "|" + NONE,
        ["D/s/2/2/1"] = THIS + "|" + TP,
        ["D/s/2/2/2"] = THIS + "|" + THIS,
    };

    private static string Show(CarrierOutcome o) => o.Kind switch { CarrierKind.ThisDocument => THIS, CarrierKind.UnbilledReconciliation => RECON, CarrierKind.NoEvent => NONE, _ => o.Reason! };
    private static CarrierDocumentRole R(char c) => c == 'I' ? CarrierDocumentRole.Invoice : CarrierDocumentRole.Delivery;
    private static CarrierFlowMode M(char c) => c == 'd' ? CarrierFlowMode.Direct : CarrierFlowMode.Separate;
    private static string Key(char r, char m, int t, int? p, int x) => $"{r}/{m}/{t}/{(p is null ? "n" : p.ToString())}/{x}";
    private static CarrierResolution Run(char r, char m, int t, int? p, int x) => CommercialEventCarrier.Resolve(new CarrierLine(t, x), p is null ? null : new CarrierLine(p.Value, x), R(r), M(m));

    [Fact]
    public void Expected_table_is_complete_in_both_directions()
    {
        var product = new HashSet<string>();
        foreach (var r in "ID") foreach (var m in "ds") foreach (var t in new[] { 1, 2 }) foreach (var p in new int?[] { null, 1, 2 }) foreach (var x in new[] { 0, 1, 2 }) product.Add(Key(r, m, t, p, x));
        Assert.Equal(72, product.Count);
        Assert.Equal(72, Expected.Count);
        Assert.True(product.SetEquals(Expected.Keys));
    }

    [Fact]
    public void Every_cell_matches_the_hand_written_table()
    {
        foreach (var (k, v) in Expected)
        {
            var q = k.Split('/');
            var res = Run(q[0][0], q[1][0], int.Parse(q[2]), q[3] == "n" ? null : int.Parse(q[3]), int.Parse(q[4]));
            var got = $"{Show(res.Revenue)}|{Show(res.Tax)}";
            Assert.True(v == got, $"{k}: expected {v} got {got}");
            Assert.Equal(res.Revenue.IsResolved, res.Revenue.Reason is null);
            Assert.Equal(res.Tax.IsResolved, res.Tax.Reason is null);
        }
    }

    [Fact]
    public void Asymmetric_paired_tax_triggers_are_refused_in_separate_mode()
    {
        foreach (var r in new[] { CarrierDocumentRole.Invoice, CarrierDocumentRole.Delivery })
            foreach (var (tt, tp) in new[] { (0, 1), (0, 2), (1, 0), (1, 2), (2, 0), (2, 1) })
            {
                var res = CommercialEventCarrier.Resolve(new CarrierLine(2, tt), new CarrierLine(2, tp), r, CarrierFlowMode.Separate);
                Assert.Equal(TP, res.Tax.Reason);
                Assert.Equal(r == CarrierDocumentRole.Delivery ? CarrierKind.ThisDocument : CarrierKind.UnbilledReconciliation, res.Revenue.Kind);
            }
    }

    [Fact]
    public void Missing_this_line_or_unknown_inputs_fail_closed()
    {
        var cfg = CommercialEventCarrier.Resolve(null, new CarrierLine(2, 0), CarrierDocumentRole.Delivery, CarrierFlowMode.Separate);
        Assert.Equal(Cfg, cfg.Revenue.Reason); Assert.Equal(Cfg, cfg.Tax.Reason);
        var ok = new CarrierLine(1, 0);
        foreach (var bad in new[] { new CarrierLine(0, 0), new CarrierLine(3, 0), new CarrierLine(-1, 0), new CarrierLine(1, 3), new CarrierLine(1, -1) })
        {
            Assert.Equal(Inv, CommercialEventCarrier.Resolve(bad, ok, CarrierDocumentRole.Invoice, CarrierFlowMode.Separate).Revenue.Reason);
            Assert.Equal(Inv, CommercialEventCarrier.Resolve(ok, bad, CarrierDocumentRole.Invoice, CarrierFlowMode.Separate).Tax.Reason);
        }
        Assert.Equal(Inv, CommercialEventCarrier.Resolve(ok, ok, (CarrierDocumentRole)0, CarrierFlowMode.Direct).Revenue.Reason);
        Assert.Equal(Inv, CommercialEventCarrier.Resolve(ok, ok, CarrierDocumentRole.Invoice, (CarrierFlowMode)9).Revenue.Reason);
    }

    [Fact]
    public void A_pair_never_has_revenue_on_both_documents()
    {
        // every combination of the two types' triggers, both modes: at most one of {invoice, delivery} carries revenue on itself
        foreach (var m in new[] { CarrierFlowMode.Direct, CarrierFlowMode.Separate })
            foreach (var ti in new[] { 1, 2 }) foreach (var td in new[] { 1, 2 }) foreach (var tax in new[] { 0, 1, 2 })
            {
                var invLine = new CarrierLine(ti, tax); var delLine = new CarrierLine(td, tax);
                var inv = CommercialEventCarrier.Resolve(invLine, delLine, CarrierDocumentRole.Invoice, m);
                var del = CommercialEventCarrier.Resolve(delLine, invLine, CarrierDocumentRole.Delivery, m);
                var carriers = new[] { inv.Revenue, del.Revenue }.Count(o => o.Kind == CarrierKind.ThisDocument);
                Assert.True(carriers <= 1, $"{m} inv={ti} del={td} tax={tax}");
                // a revenue carrier never coexists with a second revenue-bearing outcome (reconciliation carries none)
                if (ti != td) { Assert.Equal(0, carriers); Assert.False(inv.Revenue.IsResolved || del.Revenue.IsResolved); }
            }
    }

    [Fact]
    public void Resolution_is_deterministic()
    {
        var a = CommercialEventCarrier.Resolve(new CarrierLine(2, 2), new CarrierLine(2, 2), CarrierDocumentRole.Delivery, CarrierFlowMode.Separate);
        var b = CommercialEventCarrier.Resolve(new CarrierLine(2, 2), new CarrierLine(2, 2), CarrierDocumentRole.Delivery, CarrierFlowMode.Separate);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Resolver_is_inert_no_other_production_source_refers_to_it()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var sep = Path.DirectorySeparatorChar;
        var src = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("CommercialEventCarrier.cs", StringComparison.Ordinal) && !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"));
        Assert.DoesNotContain(src, f => File.ReadAllText(f).Contains("CommercialEventCarrier", StringComparison.Ordinal));
        var own = File.ReadAllText(Path.Combine(dir.FullName, "src", "backend", "Hasm.Infrastructure", "CommercialAccounting", "CommercialEventCarrier.cs"));
        Assert.DoesNotContain("System.IO", own); Assert.DoesNotContain("DateTime", own); Assert.DoesNotContain("Npgsql", own);
    }
}
