using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.DataMigration.Analysis;

namespace Hasm.Infrastructure.DataMigration.Apply;

public enum OpeningItemKind : short { Receivable = 1, Payable = 2 }

/// <summary>One prepared opening open item (DATA-11). <c>Identity</c> is the unique source identity <c>(kind, source_ref)</c> so an AR and an AP item with the same source reference never collide (design section 8). Amounts are exactly the file's
/// (FC and base, no conversion); <c>DueDate</c> stays null when the file gave none (never defaulted). It has NO ledger effect of its own.</summary>
public sealed record OpeningOpenItem(OpeningItemKind Kind, string Identity, string SourceRef, string PartyCode, string ControlAccountCode, string? BranchCode, DateOnly DocumentDate, DateOnly? DueDate, string? DocumentRef,
    string Currency, decimal AmountFc, decimal AmountBase);

/// <summary>Facts of an item the stock preparation needs (read-only; filled by a port from existing inventory data). <c>BaseUnitCode</c> is the code of the item's base unit; <c>EffectiveValuation</c> the resolved costing method (null while undecided).</summary>
public sealed record OpeningItemFacts(string BaseUnitCode, bool IsLot, bool IsSerial, bool HasExpiry, int? EffectiveValuation);

/// <summary>One prepared opening stock layer (DATA-12): quantity and base value exactly as given. NO unit cost is derived, no layer order is invented and the valuation method is only carried as the item's own resolved setting.</summary>
public sealed record OpeningStockLayer(string Identity, string SourceRef, string ItemCode, string WarehouseCode, string UnitCode, string InventoryAccountCode, string? BranchCode, DateOnly LayerDate, decimal Quantity, decimal ValueBase, int EffectiveValuation);

/// <summary>The prepared, hash-bound opening plan. <c>ContentHash</c> binds the prepared records to the analysis plan hash and evidence digest, so an apply can prove it executes exactly what was approved. It authorizes nothing (<see cref="ApplyAuthorized"/> constant false).</summary>
public sealed record OpeningPlan(string AnalysisPlanHash, string AnalysisEvidenceDigest, IReadOnlyList<OpeningOpenItem> OpenItems, IReadOnlyList<OpeningStockLayer> StockLayers, string ContentHash)
{
    public bool ApplyAuthorized => false;
}

public sealed record OpeningPlanResult(OpeningPlan? Plan, IReadOnlyList<MigrationIssue> Issues)
{
    public bool IsOk => Plan is not null && Issues.Count == 0;
}

/// <summary>
/// DATA-11 and DATA-12 (T-MIG-003, T-MIG-004): the pure preparation of opening receivable/payable open items and opening stock layers from a PASSED analysis. Fails closed in this order: the analysis must have passed (plan hash and evidence digest
/// present), the supplied lines must be exactly the analysed files (template and SHA-256), the per-party control-account binding is re-asserted (defence in depth, same rules as the analysis) and, for stock, every item's facts must be known. Stock refuses
/// what the v1 template cannot carry or what would need an invented rule: lot, serial or expiry items (<c>stock_tracked_item_not_supported_v1</c>), a unit other than the item's base unit (<c>stock_unit_not_base_unit</c>: no conversion is invented), an
/// undecided valuation method (<c>stock_valuation_undecided</c>, PENDING-EVIDENCE: costing interaction of migrated layers). Preparation writes nothing and posts nothing; the apply stays gated (D-214, <c>MigrationPolicy.ApplyAuthorized</c>).
/// </summary>
public static class OpeningPlanBuilder
{
    public static OpeningPlanResult Build(ControlAnalysisResult analysis, ControlConfigurationSnapshot config, MigrationFileResult<OpenItemLine>? receivables, MigrationFileResult<OpenItemLine>? payables,
        MigrationFileResult<StockLayerLine>? stock, IReadOnlyDictionary<string, OpeningItemFacts>? itemFacts)
    {
        ArgumentNullException.ThrowIfNull(analysis); ArgumentNullException.ThrowIfNull(config);
        if (!analysis.Passed || string.IsNullOrEmpty(analysis.PlanHash) || string.IsNullOrEmpty(analysis.EvidenceDigest)) return Fail("analysis_not_passed");

        var issues = new List<MigrationIssue>();
        var ar = Lines(receivables, MigrationTemplateKind.OpeningReceivables, analysis, issues);
        var ap = Lines(payables, MigrationTemplateKind.OpeningPayables, analysis, issues);
        var st = Lines(stock, MigrationTemplateKind.OpeningStock, analysis, issues);
        if (issues.Count > 0) return new OpeningPlanResult(null, issues);

        issues.AddRange(PartyControlBinding.BindReceivables(ar, config));
        issues.AddRange(PartyControlBinding.BindPayables(ap, config));

        var items = new List<OpeningOpenItem>();
        foreach (var l in ar) items.Add(Item(OpeningItemKind.Receivable, l));
        foreach (var l in ap) items.Add(Item(OpeningItemKind.Payable, l));
        foreach (var g in items.GroupBy(i => i.Identity, StringComparer.Ordinal).Where(g => g.Count() > 1)) issues.Add(new MigrationIssue("duplicate_source_ref", Detail: g.Key));

        var layers = new List<OpeningStockLayer>();
        foreach (var l in st)
        {
            if (itemFacts is null || !itemFacts.TryGetValue(l.ItemCode, out var f)) { issues.Add(new MigrationIssue("stock_item_facts_missing", l.RowNo, "item_code", l.ItemCode)); continue; }
            if (f.IsLot || f.IsSerial || f.HasExpiry) { issues.Add(new MigrationIssue("stock_tracked_item_not_supported_v1", l.RowNo, "item_code", l.ItemCode)); continue; }
            if (!string.Equals(f.BaseUnitCode, l.UnitCode, StringComparison.Ordinal)) { issues.Add(new MigrationIssue("stock_unit_not_base_unit", l.RowNo, "unit_code", l.ItemCode)); continue; }
            if (f.EffectiveValuation is not { } method) { issues.Add(new MigrationIssue("stock_valuation_undecided", l.RowNo, "item_code", l.ItemCode)); continue; }
            layers.Add(new OpeningStockLayer("stock:" + l.SourceRef, l.SourceRef, l.ItemCode, l.WarehouseCode, l.UnitCode, l.InventoryAccountCode, l.BranchCode, l.LayerDate, l.Quantity, l.ValueBase, method));
        }
        foreach (var g in layers.GroupBy(i => i.Identity, StringComparer.Ordinal).Where(g => g.Count() > 1)) issues.Add(new MigrationIssue("duplicate_source_ref", Detail: g.Key));
        if (issues.Count > 0) return new OpeningPlanResult(null, issues);

        var oi = items.OrderBy(i => (short)i.Kind).ThenBy(i => i.SourceRef, StringComparer.Ordinal).ToList();
        var sl = layers.OrderBy(i => i.SourceRef, StringComparer.Ordinal).ToList();
        return new OpeningPlanResult(new OpeningPlan(analysis.PlanHash!, analysis.EvidenceDigest!, oi, sl, ContentHash(analysis.PlanHash!, analysis.EvidenceDigest!, oi, sl)), []);
    }

    /// <summary>Recomputes the content hash of a plan (an apply compares it with the approved one).</summary>
    public static string Rehash(OpeningPlan p) => ContentHash(p.AnalysisPlanHash, p.AnalysisEvidenceDigest, p.OpenItems, p.StockLayers);

    private static OpeningPlanResult Fail(string code) => new(null, [new MigrationIssue(code)]);

    private static IReadOnlyList<T> Lines<T>(MigrationFileResult<T>? f, MigrationTemplateKind kind, ControlAnalysisResult analysis, List<MigrationIssue> issues)
    {
        if (f is null) return [];
        var code = f.Template?.Code;
        // the lines must be exactly the analysed file of that template: a different file or a refused one is never prepared
        if (!f.IsOk || f.Template is null || f.Template.Kind != kind || f.FileSha256 is null || !analysis.Files.Any(a => a.Template == code && string.Equals(a.FileSha256, f.FileSha256, StringComparison.Ordinal)))
        { issues.Add(new MigrationIssue("analysis_files_mismatch", Detail: code)); return []; }
        return f.Lines;
    }

    private static OpeningOpenItem Item(OpeningItemKind kind, OpenItemLine l) =>
        new(kind, (kind == OpeningItemKind.Receivable ? "receivable:" : "payable:") + l.SourceRef, l.SourceRef, l.PartyCode, l.ControlAccountCode, l.BranchCode, l.DocumentDate, l.DueDate, l.DocumentRef, l.Currency, l.AmountFc, l.AmountBase);

    private static string N(decimal v) => (v / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);
    private static void F(StringBuilder sb, string? v) { v ??= "\u0000"; sb.Append(v.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(v).Append(';'); }
    private static string D(DateOnly? d) => d is null ? "\u0000" : d.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string ContentHash(string plan, string digest, IReadOnlyList<OpeningOpenItem> items, IReadOnlyList<OpeningStockLayer> layers)
    {
        var sb = new StringBuilder();
        F(sb, "hasm.migration.opening-plan.v1"); F(sb, plan); F(sb, digest);
        F(sb, "open_items");
        foreach (var i in items) { F(sb, ((short)i.Kind).ToString(CultureInfo.InvariantCulture)); F(sb, i.SourceRef); F(sb, i.PartyCode); F(sb, i.ControlAccountCode); F(sb, i.BranchCode); F(sb, D(i.DocumentDate)); F(sb, D(i.DueDate)); F(sb, i.DocumentRef); F(sb, i.Currency); F(sb, N(i.AmountFc)); F(sb, N(i.AmountBase)); }
        F(sb, "stock_layers");
        foreach (var l in layers) { F(sb, l.SourceRef); F(sb, l.ItemCode); F(sb, l.WarehouseCode); F(sb, l.UnitCode); F(sb, l.InventoryAccountCode); F(sb, l.BranchCode); F(sb, D(l.LayerDate)); F(sb, N(l.Quantity)); F(sb, N(l.ValueBase)); F(sb, l.EffectiveValuation.ToString(CultureInfo.InvariantCulture)); }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }
}
