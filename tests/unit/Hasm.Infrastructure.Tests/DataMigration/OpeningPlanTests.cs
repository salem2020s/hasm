using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.DataMigration.Apply;
using static Hasm.Infrastructure.Tests.MigrationTestData;

namespace Hasm.Infrastructure.Tests;

/// <summary>DATA-11 and DATA-12: opening open-item and stock-layer preparation from a PASSED analysis. Pure; never posts, converts or values.</summary>
public sealed class OpeningPlanTests
{
    private static IReadOnlyDictionary<string, OpeningItemFacts> Facts(OpeningItemFacts? f = null) => new Dictionary<string, OpeningItemFacts> { ["IT1"] = f ?? new("PCS", false, false, false, 1) };

    private static (ControlAnalysisResult A, MigrationFileResult<OpenItemLine> Ar, MigrationFileResult<OpenItemLine> Ap, MigrationFileResult<StockLayerLine> St) Passed()
    {
        var ar = Ar(); var ap = Ap(); var st = St();
        var a = Analyze(Tb(), ar, ap, st);
        Assert.True(a.Passed, string.Join(",", a.Issues.Select(i => i.Issue.Code)));
        return (a, ar, ap, st);
    }

    private static OpeningPlanResult Build(ControlAnalysisResult a, MigrationFileResult<OpenItemLine>? ar, MigrationFileResult<OpenItemLine>? ap, MigrationFileResult<StockLayerLine>? st, IReadOnlyDictionary<string, OpeningItemFacts>? facts = null, ControlConfigurationSnapshot? cfg = null) =>
        OpeningPlanBuilder.Build(a, cfg ?? Config(), ar, ap, st, facts ?? Facts());

    [Fact]
    public void A_passed_analysis_gives_a_hash_bound_plan_with_exact_amounts_and_no_authorization()
    {
        var (a, ar, ap, st) = Passed();
        var r = Build(a, ar, ap, st);
        Assert.True(r.IsOk);
        var p = r.Plan!;
        Assert.False(p.ApplyAuthorized);
        Assert.Equal([OpeningItemKind.Receivable, OpeningItemKind.Payable], p.OpenItems.Select(i => i.Kind));
        var rec = p.OpenItems[0];
        Assert.Equal(("receivable:A1", "C1", "1200", 1000.50m, 1000.50m, (DateOnly?)null), (rec.Identity, rec.PartyCode, rec.ControlAccountCode, rec.AmountFc, rec.AmountBase, rec.DueDate));
        var l = p.StockLayers.Single();
        Assert.Equal((4m, 400m, "PCS", 1), (l.Quantity, l.ValueBase, l.UnitCode, l.EffectiveValuation));
        Assert.Equal(a.PlanHash, p.AnalysisPlanHash);
        Assert.Equal(p.ContentHash, OpeningPlanBuilder.Rehash(p));
        Assert.Equal(p.ContentHash, Build(a, ar, ap, st).Plan!.ContentHash);          // deterministic
    }

    [Fact]
    public void The_content_hash_changes_when_any_prepared_value_changes()
    {
        var (a, ar, ap, st) = Passed();
        var p = Build(a, ar, ap, st).Plan!;
        Assert.NotEqual(p.ContentHash, OpeningPlanBuilder.Rehash(p with { OpenItems = [p.OpenItems[0] with { AmountBase = 1000.51m }, p.OpenItems[1]] }));
        Assert.NotEqual(p.ContentHash, OpeningPlanBuilder.Rehash(p with { StockLayers = [p.StockLayers[0] with { ValueBase = 401m }] }));
        Assert.NotEqual(p.ContentHash, OpeningPlanBuilder.Rehash(p with { AnalysisPlanHash = "x" }));
    }

    [Fact]
    public void A_failed_analysis_prepares_nothing()
    {
        var bad = Analyze(Tb(TbOk.Replace("1100.50,1100.50", "1100.49,1100.49")), Ar(), Ap(), St());
        Assert.False(bad.Passed);
        var r = Build(bad, Ar(), Ap(), St());
        Assert.Null(r.Plan);
        Assert.Equal("analysis_not_passed", r.Issues.Single().Code);
    }

    [Fact]
    public void Lines_that_are_not_exactly_the_analysed_files_are_refused()
    {
        var (a, ar, ap, st) = Passed();
        var otherAr = Ar(ArOk.Replace("C1", "C2"));      // different bytes than the analysed receivables file
        var r = Build(a, otherAr, ap, st);
        Assert.Null(r.Plan);
        Assert.Equal("analysis_files_mismatch", r.Issues.Single().Code);
        var swapped = Build(a, ap, ar, st);               // payables passed in the receivables slot
        Assert.Null(swapped.Plan);
        Assert.Contains(swapped.Issues, i => i.Code == "analysis_files_mismatch");
    }

    [Fact]
    public void The_party_account_binding_is_re_asserted_at_preparation()
    {
        var (a, ar, ap, st) = Passed();
        var changed = new ControlConfigurationSnapshot([new PartyRoleConfig("C1", ControlPartyRole.Customer, true, "1250"), new PartyRoleConfig("S1", ControlPartyRole.Supplier, true, "2100")], Config().MappingVersions, Config().InventoryVersions, null);
        var r = Build(a, ar, ap, st, cfg: changed);
        Assert.Null(r.Plan);
        Assert.Contains(r.Issues, i => i.Code == "party_control_account_mismatch");
    }

    [Fact]
    public void A_receivable_and_a_payable_with_the_same_source_ref_are_distinct_identities()
    {
        var ar = Ar(ArOk.Replace("A1", "X1")); var ap = Ap(ApOk.Replace("P1", "X1"));
        var a = Analyze(Tb(), ar, ap, St());
        Assert.True(a.Passed);
        var p = Build(a, ar, ap, St()).Plan!;
        Assert.Equal(["receivable:X1", "payable:X1"], p.OpenItems.Select(i => i.Identity));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void Tracked_items_are_refused_in_v1(bool lot, bool serial, bool expiry)
    {
        var (a, ar, ap, st) = Passed();
        var r = Build(a, ar, ap, st, Facts(new("PCS", lot, serial, expiry, 1)));
        Assert.Null(r.Plan);
        Assert.Equal("stock_tracked_item_not_supported_v1", r.Issues.Single().Code);
    }

    [Fact]
    public void No_unit_conversion_and_no_undecided_valuation_and_no_unknown_item_is_ever_invented()
    {
        var (a, ar, ap, st) = Passed();
        Assert.Equal("stock_unit_not_base_unit", Build(a, ar, ap, st, Facts(new("BOX", false, false, false, 1))).Issues.Single().Code);
        Assert.Equal("stock_valuation_undecided", Build(a, ar, ap, st, Facts(new("PCS", false, false, false, null))).Issues.Single().Code);
        Assert.Equal("stock_item_facts_missing", Build(a, ar, ap, st, new Dictionary<string, OpeningItemFacts>()).Issues.Single().Code);
        Assert.Equal("stock_item_facts_missing", OpeningPlanBuilder.Build(a, Config(), ar, ap, st, null).Issues.Single().Code);
    }

    [Fact]
    public void A_subset_of_files_prepares_only_that_subset()
    {
        var ar = Ar(); var tb = Tb(TbOk.Replace("T2,1300,,SYP,debit,400,400\n", "").Replace("T3,2100,,SYP,credit,300,300\n", "").Replace("1100.50,1100.50", "1000.50,1000.50"));
        var a = Analyze(tb, ar, null, null);
        Assert.True(a.Passed, string.Join(",", a.Issues.Select(i => i.Issue.Code)));
        var p = Build(a, ar, null, null).Plan!;
        Assert.Single(p.OpenItems);
        Assert.Empty(p.StockLayers);
    }
}
