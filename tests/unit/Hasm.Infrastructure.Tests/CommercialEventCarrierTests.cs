using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-1: the pure event-carrier resolver. The expected table is WRITTEN BY HAND from the proposed table (PHASE-3.13-S4D-IMPLEMENTATION-PLAN section 4), never generated from production code.
/// Key: role/mode/revenueTrigger/taxTrigger (role I=invoice D=delivery, mode d=direct s=separate). Value: revenue|tax, each one of THIS, RECON, NONE, or the reason code.
/// </summary>
public class CommercialEventCarrierTests
{
    private const string This = "THIS", Recon = "RECON", None = "NONE", Tim = "cogs_revenue_timing_unproven", Unr = "accounting_trigger_unresolved", RM = "carrier_role_mode_unsupported", TP = "carrier_tax_pairing_unsupported";

    private static readonly Dictionary<string, string> Expected = new()
    {
        // invoice, direct: revenue trigger 1 carried by the invoice; trigger 2 has no delivery (unresolved)
        ["I/d/1/0"] = $"{This}|{None}", ["I/d/1/1"] = $"{This}|{This}", ["I/d/1/2"] = $"{This}|{TP}",
        ["I/d/2/0"] = $"{Unr}|{None}", ["I/d/2/1"] = $"{Unr}|{TP}", ["I/d/2/2"] = $"{Unr}|{Unr}",
        // invoice, separate: trigger 1 refused (timing), trigger 2 only reconciliation
        ["I/s/1/0"] = $"{Tim}|{None}", ["I/s/1/1"] = $"{Tim}|{Tim}", ["I/s/1/2"] = $"{Tim}|{TP}",
        ["I/s/2/0"] = $"{Recon}|{None}", ["I/s/2/1"] = $"{Recon}|{TP}", ["I/s/2/2"] = $"{Recon}|{Recon}",
        // delivery, direct: undefined by the design
        ["D/d/1/0"] = $"{RM}|{None}", ["D/d/1/1"] = $"{RM}|{RM}", ["D/d/1/2"] = $"{RM}|{TP}",
        ["D/d/2/0"] = $"{RM}|{None}", ["D/d/2/1"] = $"{RM}|{TP}", ["D/d/2/2"] = $"{RM}|{RM}",
        // delivery, separate: trigger 2 carried by the delivery; trigger 1 waits for the paired invoice (unresolved)
        ["D/s/1/0"] = $"{Unr}|{None}", ["D/s/1/1"] = $"{Unr}|{Unr}", ["D/s/1/2"] = $"{Unr}|{TP}",
        ["D/s/2/0"] = $"{This}|{None}", ["D/s/2/1"] = $"{This}|{TP}", ["D/s/2/2"] = $"{This}|{This}",
    };

    private static string Show(CarrierOutcome o) => o.Kind switch { CarrierKind.ThisDocument => This, CarrierKind.UnbilledReconciliation => Recon, CarrierKind.NoEvent => None, _ => o.Reason! };
    private static CarrierDocumentRole R(char c) => c == 'I' ? CarrierDocumentRole.Invoice : CarrierDocumentRole.Delivery;
    private static CarrierFlowMode M(char c) => c == 'd' ? CarrierFlowMode.Direct : CarrierFlowMode.Separate;

    private static string Key(char r, char m, int rev, int tax) => $"{r}/{m}/{rev}/{tax}";

    [Fact]
    public void Expected_table_is_complete_in_both_directions()
    {
        var product = new HashSet<string>();
        foreach (var r in "ID") foreach (var m in "ds") foreach (var rev in new[] { 1, 2 }) foreach (var tax in new[] { 0, 1, 2 }) product.Add(Key(r, m, rev, tax));
        Assert.Equal(24, product.Count);
        Assert.True(product.SetEquals(Expected.Keys));
    }

    [Fact]
    public void Every_cell_matches_the_hand_written_table()
    {
        foreach (var (k, v) in Expected)
        {
            var p = k.Split('/');
            var res = CommercialEventCarrier.Resolve(R(p[0][0]), M(p[1][0]), int.Parse(p[2]), int.Parse(p[3]));
            Assert.True(v == $"{Show(res.Revenue)}|{Show(res.Tax)}", $"{k}: expected {v} got {Show(res.Revenue)}|{Show(res.Tax)}");
            Assert.Equal(res.Revenue.IsResolved, res.Revenue.Reason is null);
        }
    }

    [Fact]
    public void Unknown_inputs_fail_closed_with_input_invalid()
    {
        foreach (var rev in new[] { -1, 0, 3, 7 })
        {
            var r = CommercialEventCarrier.Resolve(CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, rev, 0);
            Assert.Equal("carrier_input_invalid", r.Revenue.Reason); Assert.Equal("carrier_input_invalid", r.Tax.Reason);
        }
        foreach (var tax in new[] { -1, 3, 9 })
            Assert.Equal("carrier_input_invalid", CommercialEventCarrier.Resolve(CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, 1, tax).Revenue.Reason);
        Assert.Equal("carrier_input_invalid", CommercialEventCarrier.Resolve((CarrierDocumentRole)0, CarrierFlowMode.Direct, 1, 0).Revenue.Reason);
        Assert.Equal("carrier_input_invalid", CommercialEventCarrier.Resolve(CarrierDocumentRole.Invoice, (CarrierFlowMode)9, 1, 0).Revenue.Reason);
    }

    [Fact]
    public void Only_two_cells_carry_revenue_on_this_document_and_resolution_is_deterministic()
    {
        var carrying = Expected.Where(e => e.Value.StartsWith(This + "|", StringComparison.Ordinal)).Select(e => e.Key.Substring(0, 5)).Distinct().OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "D/s/2", "I/d/1" }, carrying);
        var a = CommercialEventCarrier.Resolve(CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, 2, 2);
        var b = CommercialEventCarrier.Resolve(CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, 2, 2);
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
