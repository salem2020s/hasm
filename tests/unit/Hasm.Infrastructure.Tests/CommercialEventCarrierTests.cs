using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-1: the pure event-carrier resolver over BOTH types' lines. The expected table below is derived by hand from the rows of section 4 of the (final) plan and was written into this file by a small one-off script that encoded THESE row rules, not the implementation's decision procedure; it is never produced by production code.
/// Key: role/mode/T_this/T_pair/tax (role I=invoice D=delivery, mode d=direct s=separate, T_pair n=no paired line; the paired line carries the same tax trigger as this one). Value: revenue|tax, each THIS, RECON, NONE or a reason code.
/// Plan rows: (1) Invoice direct 1 -> THIS, paired line n/a (ignored, so also with T_pair 1 or 2); (2) Invoice direct 2 -> Unr; (3) Delivery separate (2,2) -> THIS; (4) Invoice separate (2,2) -> RECON; (5) Delivery separate (2,1) and (6) Invoice separate (1,2) -> Unr, and any asymmetric pair likewise;
/// (7) Invoice separate (1,1) -> Tim; (8) Delivery separate (1,1) -> Unr (only the paired invoice is refused); (9) no line -> Cfg (separate, no paired line); Delivery direct is not in the plan -> RM (fail closed).
/// Tax (plan: tax triggers do not change the revenue carrier; tax handled by the matrix and S4d-7): tax 0 -> NONE, tax 1 or 2 -> TX (unresolved before S4d-7).
/// </summary>
public class CommercialEventCarrierTests
{
    private const string THIS = "THIS", RECON = "RECON", NONE = "NONE", Tim = "cogs_revenue_timing_unproven", Unr = "accounting_trigger_unresolved", Cfg = "accounting_configuration_missing", RM = "accounting_carrier_role_mode_unsupported", TX = "accounting_tax_carrier_unresolved", Inv = "accounting_carrier_input_invalid";

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["I/d/1/n/0"] = THIS + "|" + NONE,
        ["I/d/1/n/1"] = THIS + "|" + TX,
        ["I/d/1/n/2"] = THIS + "|" + TX,
        ["I/d/1/1/0"] = THIS + "|" + NONE,
        ["I/d/1/1/1"] = THIS + "|" + TX,
        ["I/d/1/1/2"] = THIS + "|" + TX,
        ["I/d/1/2/0"] = THIS + "|" + NONE,
        ["I/d/1/2/1"] = THIS + "|" + TX,
        ["I/d/1/2/2"] = THIS + "|" + TX,
        ["I/d/2/n/0"] = Unr + "|" + NONE,
        ["I/d/2/n/1"] = Unr + "|" + TX,
        ["I/d/2/n/2"] = Unr + "|" + TX,
        ["I/d/2/1/0"] = Unr + "|" + NONE,
        ["I/d/2/1/1"] = Unr + "|" + TX,
        ["I/d/2/1/2"] = Unr + "|" + TX,
        ["I/d/2/2/0"] = Unr + "|" + NONE,
        ["I/d/2/2/1"] = Unr + "|" + TX,
        ["I/d/2/2/2"] = Unr + "|" + TX,
        ["I/s/1/n/0"] = Cfg + "|" + NONE,
        ["I/s/1/n/1"] = Cfg + "|" + TX,
        ["I/s/1/n/2"] = Cfg + "|" + TX,
        ["I/s/1/1/0"] = Tim + "|" + NONE,
        ["I/s/1/1/1"] = Tim + "|" + TX,
        ["I/s/1/1/2"] = Tim + "|" + TX,
        ["I/s/1/2/0"] = Unr + "|" + NONE,
        ["I/s/1/2/1"] = Unr + "|" + TX,
        ["I/s/1/2/2"] = Unr + "|" + TX,
        ["I/s/2/n/0"] = Cfg + "|" + NONE,
        ["I/s/2/n/1"] = Cfg + "|" + TX,
        ["I/s/2/n/2"] = Cfg + "|" + TX,
        ["I/s/2/1/0"] = Unr + "|" + NONE,
        ["I/s/2/1/1"] = Unr + "|" + TX,
        ["I/s/2/1/2"] = Unr + "|" + TX,
        ["I/s/2/2/0"] = RECON + "|" + NONE,
        ["I/s/2/2/1"] = RECON + "|" + TX,
        ["I/s/2/2/2"] = RECON + "|" + TX,
        ["D/d/1/n/0"] = RM + "|" + NONE,
        ["D/d/1/n/1"] = RM + "|" + TX,
        ["D/d/1/n/2"] = RM + "|" + TX,
        ["D/d/1/1/0"] = RM + "|" + NONE,
        ["D/d/1/1/1"] = RM + "|" + TX,
        ["D/d/1/1/2"] = RM + "|" + TX,
        ["D/d/1/2/0"] = RM + "|" + NONE,
        ["D/d/1/2/1"] = RM + "|" + TX,
        ["D/d/1/2/2"] = RM + "|" + TX,
        ["D/d/2/n/0"] = RM + "|" + NONE,
        ["D/d/2/n/1"] = RM + "|" + TX,
        ["D/d/2/n/2"] = RM + "|" + TX,
        ["D/d/2/1/0"] = RM + "|" + NONE,
        ["D/d/2/1/1"] = RM + "|" + TX,
        ["D/d/2/1/2"] = RM + "|" + TX,
        ["D/d/2/2/0"] = RM + "|" + NONE,
        ["D/d/2/2/1"] = RM + "|" + TX,
        ["D/d/2/2/2"] = RM + "|" + TX,
        ["D/s/1/n/0"] = Cfg + "|" + NONE,
        ["D/s/1/n/1"] = Cfg + "|" + TX,
        ["D/s/1/n/2"] = Cfg + "|" + TX,
        ["D/s/1/1/0"] = Unr + "|" + NONE,
        ["D/s/1/1/1"] = Unr + "|" + TX,
        ["D/s/1/1/2"] = Unr + "|" + TX,
        ["D/s/1/2/0"] = Unr + "|" + NONE,
        ["D/s/1/2/1"] = Unr + "|" + TX,
        ["D/s/1/2/2"] = Unr + "|" + TX,
        ["D/s/2/n/0"] = Cfg + "|" + NONE,
        ["D/s/2/n/1"] = Cfg + "|" + TX,
        ["D/s/2/n/2"] = Cfg + "|" + TX,
        ["D/s/2/1/0"] = Unr + "|" + NONE,
        ["D/s/2/1/1"] = Unr + "|" + TX,
        ["D/s/2/1/2"] = Unr + "|" + TX,
        ["D/s/2/2/0"] = THIS + "|" + NONE,
        ["D/s/2/2/1"] = THIS + "|" + TX,
        ["D/s/2/2/2"] = THIS + "|" + TX,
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
    public void Paired_tax_trigger_is_judged_in_separate_mode_and_ignored_in_direct_mode()
    {
        foreach (var r in new[] { CarrierDocumentRole.Invoice, CarrierDocumentRole.Delivery })
            foreach (var (tt, tp) in new[] { (0, 1), (0, 2), (1, 0), (1, 2), (2, 0), (2, 1) })
            {
                var res = CommercialEventCarrier.Resolve(new CarrierLine(2, tt), new CarrierLine(2, tp), r, CarrierFlowMode.Separate);
                Assert.Equal(TX, res.Tax.Reason);
                Assert.Equal(r == CarrierDocumentRole.Delivery ? CarrierKind.ThisDocument : CarrierKind.UnbilledReconciliation, res.Revenue.Kind);
            }
        // direct: the paired tax trigger is ignored (tax 0 stays no event whatever the paired line says)
        foreach (var tp in new[] { 0, 1, 2 })
        {
            var res = CommercialEventCarrier.Resolve(new CarrierLine(1, 0), new CarrierLine(2, tp), CarrierDocumentRole.Invoice, CarrierFlowMode.Direct);
            Assert.Equal(CarrierKind.ThisDocument, res.Revenue.Kind); Assert.Equal(CarrierKind.NoEvent, res.Tax.Kind);
        }
    }

    [Fact]
    public void Missing_this_line_fails_closed_with_every_pair_role_and_mode()
    {
        foreach (var r in new[] { CarrierDocumentRole.Invoice, CarrierDocumentRole.Delivery }) foreach (var m in new[] { CarrierFlowMode.Direct, CarrierFlowMode.Separate })
            foreach (var pair in new CarrierLine?[] { null, new(1, 0), new(2, 0), new(2, 2) })
            {
                var res = CommercialEventCarrier.Resolve(null, pair, r, m);
                Assert.Equal(Cfg, res.Revenue.Reason); Assert.Equal(Cfg, res.Tax.Reason);
            }
    }

    [Fact]
    public void Unknown_inputs_fail_closed()
    {
        var ok = new CarrierLine(1, 0);
        foreach (var bad in new[] { new CarrierLine(0, 0), new CarrierLine(3, 0), new CarrierLine(-1, 0), new CarrierLine(1, 3), new CarrierLine(1, -1) })
        {
            Assert.Equal(Inv, CommercialEventCarrier.Resolve(bad, ok, CarrierDocumentRole.Invoice, CarrierFlowMode.Separate).Revenue.Reason);
            Assert.Equal(Inv, CommercialEventCarrier.Resolve(ok, bad, CarrierDocumentRole.Invoice, CarrierFlowMode.Separate).Tax.Reason);
            Assert.Equal(Inv, CommercialEventCarrier.Resolve(null, bad, CarrierDocumentRole.Invoice, CarrierFlowMode.Direct).Revenue.Reason);
        }
        Assert.Equal(Inv, CommercialEventCarrier.Resolve(ok, ok, (CarrierDocumentRole)0, CarrierFlowMode.Direct).Revenue.Reason);
        Assert.Equal(Inv, CommercialEventCarrier.Resolve(ok, ok, CarrierDocumentRole.Invoice, (CarrierFlowMode)9).Revenue.Reason);
    }

    [Fact]
    public void A_pair_never_has_revenue_on_both_documents_exhaustive()
    {
        // every pair of lines (each type: revenue 1..2 x tax 0..2), both modes, absent paired lines included: at most one of {invoice, delivery} carries revenue on itself
        var lines = new List<CarrierLine?> { null };
        foreach (var rv in new[] { 1, 2 }) foreach (var tx in new[] { 0, 1, 2 }) lines.Add(new CarrierLine(rv, tx));
        foreach (var m in new[] { CarrierFlowMode.Direct, CarrierFlowMode.Separate })
            foreach (var li in lines) foreach (var ld in lines)
            {
                var inv = CommercialEventCarrier.Resolve(li, ld, CarrierDocumentRole.Invoice, m);
                var del = CommercialEventCarrier.Resolve(ld, li, CarrierDocumentRole.Delivery, m);
                var carriers = new[] { inv.Revenue, del.Revenue }.Count(o => o.Kind == CarrierKind.ThisDocument);
                Assert.True(carriers <= 1, $"{m} inv={li} del={ld}");
                // separate mode: a different revenue trigger on the two types, or a missing line, resolves nothing
                if (m == CarrierFlowMode.Separate && (li is null || ld is null || li.RevenueTrigger != ld.RevenueTrigger)) Assert.Equal(0, carriers);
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
    public void Resolver_is_inert_no_other_production_source_refers_to_it_except_the_unwired_effect_judge()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var sep = Path.DirectorySeparatorChar;
        var src = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("CommercialEventCarrier.cs", StringComparison.Ordinal) && Path.GetRelativePath(Path.Combine(dir.FullName, "src", "backend"), f).Replace('\\', '/') != "Hasm.Infrastructure/CommercialAccounting/CommercialEffectJudge.cs" && !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"));
        Assert.DoesNotContain(src, f => File.ReadAllText(f).Contains("CommercialEventCarrier", StringComparison.Ordinal));
        var own = File.ReadAllText(Path.Combine(dir.FullName, "src", "backend", "Hasm.Infrastructure", "CommercialAccounting", "CommercialEventCarrier.cs"));
        Assert.DoesNotContain("System.IO", own); Assert.DoesNotContain("DateTime", own); Assert.DoesNotContain("Npgsql", own);
    }
}
