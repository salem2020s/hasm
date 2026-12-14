using System.Text.Json;
using Hasm.Infrastructure.DocumentReports;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M14 M-A: pure grouping and totals against an independent oracle, snapshot verification (fail closed) and the neutral report document.</summary>
public class DocumentMovementUnitTests
{
    private static readonly Guid Branch1 = Guid.NewGuid(), Branch2 = Guid.NewGuid();

    private static List<MovementLine> RandomLines(int seed, int count)
    {
        var rnd = new Random(seed);
        var parties = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray(); var items = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        var groups = Enumerable.Range(0, 2).Select(_ => Guid.NewGuid()).ToArray(); var whs = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray(); var units = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var types = new[] { "sales_invoice", "sales_return" }; var currencies = new[] { "JOD", "USD" };
        var docs = Enumerable.Range(0, Math.Max(1, count / 3)).Select(i => (Id: Guid.NewGuid(), Type: types[rnd.Next(2)], Cur: currencies[rnd.Next(2)], No: $"N-{i:0000}", Branch: rnd.Next(2) == 0 ? Branch1 : Branch2, Party: parties[rnd.Next(parties.Length)])).ToArray();
        var lines = new List<MovementLine>(); var line = new Dictionary<Guid, int>();
        for (var i = 0; i < count; i++)
        {
            var d = docs[rnd.Next(docs.Length)]; line[d.Id] = line.GetValueOrDefault(d.Id) + 1;
            var net = Math.Round((decimal)rnd.Next(1, 100000) / 100m, 2); var tax = Math.Round(net * 0.16m, 2);
            var item = rnd.Next(items.Length);
            lines.Add(new MovementLine(d.Id, d.Type, d.No, new DateOnly(2026, 6, 1 + rnd.Next(28)), d.Branch, d.Party, d.Cur, line[d.Id], items[item], units[item % 2], rnd.Next(4) == 0 ? null : groups[item % 2], rnd.Next(3) == 0 ? null : whs[rnd.Next(whs.Length)],
                (decimal)rnd.Next(1, 5000) / 1000m, net, tax, net + tax));
        }
        return lines;
    }

    [Fact]
    public void Totals_and_groups_equal_an_independent_oracle_for_every_dimension_and_never_mix_currencies_or_net_returns()
    {
        var lines = RandomLines(14, 400);
        // independent oracle: plain loops and dictionaries, no LINQ grouping
        var oracle = new Dictionary<(string, string), (decimal Net, decimal Tax, decimal Gross, decimal Qty, HashSet<Guid> Docs, int Lines)>();
        foreach (var l in lines)
        {
            var k = (l.DocType, l.Currency);
            if (!oracle.TryGetValue(k, out var o)) o = (0m, 0m, 0m, 0m, [], 0);
            o.Docs.Add(l.DocumentId);
            oracle[k] = (o.Net + l.Net, o.Tax + l.Tax, o.Gross + l.Gross, o.Qty + l.Quantity, o.Docs, o.Lines + 1);
        }
        var totals = DocumentMovementCalculator.Totals(lines);
        Assert.Equal(oracle.Count, totals.Count);
        foreach (var t in totals)
        {
            var o = oracle[(t.DocType, t.Currency)];
            Assert.Equal((o.Net, o.Tax, o.Gross, o.Qty, o.Docs.Count, o.Lines), (t.Net, t.Tax, t.Gross, t.Quantity, t.Documents, t.Lines));
        }
        Assert.Equal(4, totals.Count);   // two types x two currencies, each its own block
        foreach (var by in new[] { MovementGroupBy.Party, MovementGroupBy.Item, MovementGroupBy.ItemGroup, MovementGroupBy.Warehouse, MovementGroupBy.Branch })
        {
            var groups = DocumentMovementCalculator.Groups(lines, by);
            foreach (var t in totals)
            {
                var mine = groups.Where(g => g.DocType == t.DocType && g.Currency == t.Currency).ToList();
                Assert.Equal(t.Net, mine.Sum(g => g.Net)); Assert.Equal(t.Tax, mine.Sum(g => g.Tax)); Assert.Equal(t.Gross, mine.Sum(g => g.Gross)); Assert.Equal(t.Quantity, mine.Sum(g => g.Quantity)); Assert.Equal(t.Lines, mine.Sum(g => g.Lines));
            }
            Assert.Equal(groups.Select(g => (g.DocType, g.Currency, g.Key)).OrderBy(x => x.DocType, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal).ThenBy(x => x.Key, StringComparer.Ordinal).ToList(), groups.Select(g => (g.DocType, g.Currency, g.Key)).ToList());   // deterministic
        }
        // no netting: the total of returns equals the sum of return lines only
        Assert.Equal(lines.Where(l => l.DocType == "sales_return" && l.Currency == "JOD").Sum(l => l.Net), totals.Single(t => t.DocType == "sales_return" && t.Currency == "JOD").Net);
    }

    [Fact]
    public void Lines_have_a_total_order_and_sorting_twice_is_stable()
    {
        var lines = RandomLines(7, 120);
        var a = DocumentMovementCalculator.Order(lines); var b = DocumentMovementCalculator.Order(lines.AsEnumerable().Reverse());
        Assert.Equal(a.Select(l => (l.DocumentId, l.LineNo)), b.Select(l => (l.DocumentId, l.LineNo)));
        var expected = lines.OrderBy(l => l.DocumentDate).ThenBy(l => l.OfficialNumber, StringComparer.Ordinal).ThenBy(l => l.DocumentId).ThenBy(l => l.LineNo).Select(l => (l.DocumentId, l.LineNo)).ToList();
        Assert.Equal(expected, a.Select(l => (l.DocumentId, l.LineNo)).ToList());
        Assert.Equal(a.Count, a.Select(l => (l.DocumentId, l.LineNo)).Distinct().Count());   // (document, line) is unique: the order is total
    }

    [Fact]
    public void Mixed_units_are_flagged_when_quantities_of_different_units_are_added()
    {
        var u1 = Guid.NewGuid(); var u2 = Guid.NewGuid(); var d = Guid.NewGuid(); var item = Guid.NewGuid();
        MovementLine L(int n, Guid unit) => new(d, "sales_invoice", "N1", new DateOnly(2026, 1, 1), Branch1, Guid.NewGuid(), "JOD", n, item, unit, null, null, 1m, 1m, 0m, 1m);
        Assert.False(DocumentMovementCalculator.Totals([L(1, u1), L(2, u1)])[0].MixedUnits);
        Assert.True(DocumentMovementCalculator.Totals([L(1, u1), L(2, u2)])[0].MixedUnits);
    }

    // -------------------------------------------------------------------------------------------------------------------- snapshot verification

    private sealed record Built(DocumentSnapshotVerifier.DocumentSeal Seal, List<SealedLineRow> Lines);

    private static Built Sales(params (decimal Qty, decimal Price)[] input)
    {
        var item = Guid.NewGuid(); var unit = Guid.NewGuid(); var taxId = Guid.NewGuid();
        var lines = new List<SealedLineRow>(); var taxLines = new List<TaxLineInput>();
        for (var i = 0; i < input.Length; i++)
        {
            var snap = PricingSnapshots.Create(new PricingPolicy(4, 2), new PricingRequest(new DateOnly(2026, 6, 1), "JOD", item, null, unit, input[i].Qty), new ResolvedPricing(input[i].Price, "rule", 0m, null, []));
            lines.Add(new SealedLineRow(i + 1, item, unit, input[i].Qty, null, snap.Result.LineNet, JsonSerializer.Serialize(snap), snap.ContentHash, null));
            taxLines.Add(new TaxLineInput(i + 1, input[i].Qty, snap.Result.NetUnitPrice, 0m, false, [new TaxComponent(taxId, "VAT", TaxTreatment.Standard, 16m, 1)]));
        }
        var tax = TaxSnapshots.Create(new TaxPolicy(2, TaxRoundingMode.HalfAwayFromZero, TaxRoundingLevel.PerLine), taxLines);
        return new Built(new DocumentSnapshotVerifier.DocumentSeal(JsonSerializer.Serialize(tax), tax.ContentHash, tax.Result.TotalNet, tax.Result.TotalTax, tax.Result.TotalGross), lines);
    }

    [Fact]
    public void A_correctly_sealed_sales_document_verifies_and_returns_the_sealed_values()
    {
        var b = Sales((2m, 10m), (3m, 10m));
        var v = DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal, b.Lines);
        Assert.NotNull(v);
        Assert.Equal([20m, 30m], v!.Select(x => x.Net));
        Assert.Equal([3.2m, 4.8m], v.Select(x => x.Tax));
        Assert.Equal([23.2m, 34.8m], v.Select(x => x.Gross));
    }

    [Fact]
    public void Any_tampering_makes_the_document_unverifiable_fail_closed()
    {
        var b = Sales((2m, 10m), (3m, 10m));
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal with { TaxHash = new string('a', 64) }, b.Lines));            // stored tax hash differs
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal with { TotalNet = b.Seal.TotalNet + 1 }, b.Lines));          // header total differs from the snapshot
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal with { TaxSnapshotJson = null }, b.Lines));
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal with { TaxSnapshotJson = "{not json" }, b.Lines));
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal, [b.Lines[0]]));                                          // a missing line
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal, [b.Lines[0] with { LineNet = 21m }, b.Lines[1]]));         // stored line net differs from the snapshots
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal, [b.Lines[0] with { PricingHash = new string('b', 64) }, b.Lines[1]]));
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal, [b.Lines[0] with { PricingSnapshot = null }, b.Lines[1]]));
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("sales_invoice", b.Seal, [b.Lines[0] with { PricingSnapshot = b.Lines[0].PricingSnapshot!.Replace("\"LineNet\":20", "\"LineNet\":21") }, b.Lines[1]]));
        // a purchase document is verified with the purchase snapshot rules: a sales pricing snapshot is not a purchase snapshot
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("supplier_invoice", b.Seal, b.Lines));
    }

    [Fact]
    public void A_sealed_purchase_line_verifies_by_its_entered_price_snapshot_and_hash()
    {
        var doc = Guid.NewGuid(); var item = Guid.NewGuid(); var unit = Guid.NewGuid(); var taxId = Guid.NewGuid();
        var sealedLine = PurchasePricingSnapshots.Seal(new PurchasePricingSnapshots.Entry(doc, 1, Guid.NewGuid(), item, unit, 4m, "JOD", new DateOnly(2026, 6, 1), 5.5m, 0m, null, "EV", Guid.NewGuid()), 4, 2);
        var tax = TaxSnapshots.Create(new TaxPolicy(2, TaxRoundingMode.HalfAwayFromZero, TaxRoundingLevel.PerLine), [new TaxLineInput(1, 4m, sealedLine.NetUnitPrice, 0m, false, [new TaxComponent(taxId, "NA", TaxTreatment.NotApplicable, 0m, 1)])]);
        var seal = new DocumentSnapshotVerifier.DocumentSeal(JsonSerializer.Serialize(tax), tax.ContentHash, tax.Result.TotalNet, tax.Result.TotalTax, tax.Result.TotalGross);
        var line = new SealedLineRow(1, item, unit, 4m, null, sealedLine.LineNet, sealedLine.Json, sealedLine.Hash, null);
        var ok = DocumentSnapshotVerifier.VerifyLines("supplier_invoice", seal, [line]);
        Assert.NotNull(ok); Assert.Equal(22m, ok![0].Net); Assert.Equal(0m, ok[0].Tax);
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("supplier_invoice", seal, [line with { PricingHash = new string('c', 64) }]));
        Assert.Null(DocumentSnapshotVerifier.VerifyLines("supplier_invoice", seal, [line with { LineNet = 23m }]));
    }

    // -------------------------------------------------------------------------------------------------------------------- document

    [Fact]
    public async Task The_document_carries_the_complete_result_marks_incomplete_reports_and_labels_the_live_group()
    {
        var lines = RandomLines(3, 30);
        var q = new DocumentMovementQuery("sales", null, null, null, null, [], null, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30));
        var view = new DocumentMovementView(q, DocumentMovementCalculator.Order(lines), DocumentMovementCalculator.Totals(lines), false, [Guid.NewGuid(), Guid.NewGuid()], 9);
        var doc = DocumentMovementDocuments.Create(view, MovementGroupBy.ItemGroup, detail: true);
        var rows = new List<ReportRow>(); await foreach (var r in doc.Rows(CancellationToken.None)) rows.Add(r);
        Assert.Equal(rows.Count, doc.RowCount);
        Assert.All(rows, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        Assert.Equal(lines.Count, rows.Count(r => r.Kind == ReportRowKind.Detail));
        Assert.Equal(view.Totals.Count, rows.Count(r => r.Kind == ReportRowKind.Total));
        Assert.Contains(doc.Notices, n => n.Code == "snapshot_unverified" && n.TextEn.Contains("INCOMPLETE") && n.TextEn.Contains("2 document"));
        Assert.Contains(doc.Notices, n => n.Code == "item_group_live");
        Assert.Contains(doc.Columns, c => c.TitleEn.Contains("live"));
        Assert.All(doc.Columns, c => { Assert.False(string.IsNullOrWhiteSpace(c.TitleAr)); Assert.False(string.IsNullOrWhiteSpace(c.TitleEn)); });
        var summary = DocumentMovementDocuments.Create(view with { Complete = true, UnverifiedDocumentIds = [] }, MovementGroupBy.Party, detail: false);
        Assert.DoesNotContain(summary.Notices, n => n.Code == "snapshot_unverified");
        Assert.Equal(DocumentMovementCalculator.Groups(lines, MovementGroupBy.Party).Count + view.Totals.Count, summary.RowCount);
        Assert.Equal("document-movement", DocumentMovementReportDefinitions.Movement.Id);
        Assert.DoesNotContain(ReportDefinitions.All, d => d.Id == "document-movement");   // a separate list: ReportDefinitions.All is untouched
    }

    [Fact]
    public void The_query_types_follow_the_family_and_never_mix_sales_and_purchase()
    {
        Assert.All(DocumentMovementService.TypesOf(new DocumentMovementQuery("sales", null, null, null, null, [], null, default, default)), t => Assert.Contains(t, Hasm.Infrastructure.Sales.SalesDocumentTypes.All));
        Assert.DoesNotContain("supplier_invoice", DocumentMovementService.TypesOf(new DocumentMovementQuery("sales", null, null, null, null, [], null, default, default)));
        Assert.Equal(["purchase_return"], DocumentMovementService.TypesOf(new DocumentMovementQuery("purchase", "purchase_return", null, null, null, [], null, default, default)));
        Assert.Equal("sales", DocumentSnapshotVerifier.FamilyOf("sales_return")); Assert.Equal("purchase", DocumentSnapshotVerifier.FamilyOf("purchase_order")); Assert.Equal("other", DocumentSnapshotVerifier.FamilyOf("commercial_test"));
    }
}
