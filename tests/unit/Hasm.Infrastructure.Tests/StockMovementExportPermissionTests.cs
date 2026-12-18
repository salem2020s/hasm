using System.Text;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.8E export permission (owner decision 2026-12-02 section 4, D-339): a separate, warehouse-scoped, preset-free permission, and the export document equals the screen result.</summary>
public class StockMovementExportPermissionTests
{
    [Fact]
    public void The_export_permission_is_separate_warehouse_scoped_and_follows_the_catalog_naming_convention()
    {
        Assert.Equal("company.stockbalance.export", PermissionCatalog.Codes.StockBalanceExport);
        Assert.True(PermissionCatalog.Default.TryGet(PermissionCatalog.Codes.StockBalanceExport, out var p));
        Assert.Equal((ScopeKind.Warehouse, PermissionAction.Export), (p!.Resource.Scope, p.Action));
        Assert.NotEqual(PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport);
        Assert.False(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.StockBalanceView));   // the view code is unchanged
    }

    [Fact]
    public void No_preset_role_holds_the_export_permission_and_the_view_permission_is_unchanged_in_the_administrator_preset()
    {
        Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(PermissionCatalog.Codes.StockBalanceExport));
        Assert.Contains(PermissionCatalog.Codes.StockBalanceView, PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions);
        // every ".export" code of the stock resource, whatever it is named, is outside every preset
        Assert.All(LegacyPresets.Definitions.Select(x => x.Value), d => Assert.DoesNotContain(d.Permissions, c => c.StartsWith("company.stockbalance.") && c.EndsWith(".export")));
    }

    private static StockMovementAmounts A(decimal oq, decimal ov, decimal iq, decimal iv, decimal xq, decimal xv) => new(oq, ov, iq, iv, xq, xv, oq + iq - xq, ov + iv - xv);

    [Fact]
    public async Task The_export_document_equals_the_screen_result_rows_group_subtotals_with_units_and_the_grand_total()
    {
        Guid g1 = Guid.NewGuid(), g2 = Guid.NewGuid(), i1 = Guid.NewGuid(), i2 = Guid.NewGuid(), i3 = Guid.NewGuid(), w = Guid.NewGuid();
        var rows = new[]
        {
            new StockMovementRow(i1, "I1", "مادة 1", "Item 1", g1, "G1", w, "W1", "مستودع", "Warehouse", "PCS", A(1, 10, 5, 50, 2, 20)),
            new StockMovementRow(i2, "I2", null, "Item 2", g2, "G2", w, "W1", "مستودع", "Warehouse", "PCS", A(0, 0, 4, 40, 0, 0)),
            new StockMovementRow(i3, "I3", null, "Item 3", g2, "G2", w, "W1", "مستودع", "Warehouse", "KG", A(0, 0, 3, 30, 0, 0)),
        };
        var groups = new[]
        {
            new StockMovementGroup(g1, "G1", null, null, A(1, 10, 5, 50, 2, 20), "PCS"),
            new StockMovementGroup(g2, "G2", null, null, A(0, 0, 7, 70, 0, 0), null),      // PCS + KG: no unit, no quantity
        };
        var page = new StockMovementPage("2026-03-01", "2026-03-31", rows, 3, groups, A(1, 10, 12, 120, 2, 20), null);
        var f = new StockMovementFilter(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), null, null, null, null, false, [], 0, 50);
        var doc = StockMovementDocument.From(page, f);
        Assert.Equal(StockMovementDocument.RowCountOf(page), doc.RowCount);
        Assert.Equal(3 + 2 + 1, doc.RowCount);                                                      // rows + one subtotal per group + the grand total
        var all = new List<ReportRow>();
        await foreach (var r in doc.Rows(CancellationToken.None)) all.Add(r);
        Assert.Equal(doc.RowCount, all.Count);
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Subtotal, ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Subtotal, ReportRowKind.Total], all.Select(r => r.Kind));
        Assert.All(all, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        int Col(string key) => doc.Columns.ToList().FindIndex(c => c.Key == key);
        // the figures of the document are the figures of the page: summing the detail rows gives the grand total (opening + incoming - outgoing = closing in every row)
        var details = all.Where(r => r.Kind == ReportRowKind.Detail).ToList();
        foreach (var key in new[] { "openingValue", "inValue", "outValue", "closingValue" })
            Assert.Equal(details.Sum(r => (decimal)r.Cells[Col(key)]!), (decimal)all.Last().Cells[Col(key)]!);
        Assert.Equal(1m + 5m - 2m, (decimal)details[0].Cells[Col("closingQuantity")]!);
        // a subtotal of mixed base units has no quantity and no unit (a dash on screen); its values are still the sums
        var mixed = all[4];
        Assert.Null(mixed.Cells[Col("unit")]); Assert.Null(mixed.Cells[Col("inQuantity")]); Assert.Equal(70m, mixed.Cells[Col("inValue")]);
        Assert.Equal("PCS", all[1].Cells[Col("unit")]); Assert.Equal(5m, all[1].Cells[Col("inQuantity")]);
        Assert.Null(all[5].Cells[Col("inQuantity")]);                                               // the grand total mixes units too
        Assert.Contains("from=2026-03-01", doc.FiltersSummary);
        Assert.DoesNotContain("search=yes", doc.FiltersSummary);
    }

    [Fact]
    public async Task Quantities_and_values_with_more_than_four_decimals_are_exact_in_csv_xlsx_and_pdf()
    {
        // a quantity has up to ten decimals and a costing value six: nothing may be rounded to four
        var row = new StockMovementRow(Guid.NewGuid(), "I1", "ن", "N", Guid.NewGuid(), "G1", Guid.NewGuid(), "W1", null, null, "KG", A(0, 0, 0.1234567891m, 12.345678m, 0, 0));
        var g = new StockMovementGroup(row.GroupId, "G1", null, null, row.Amounts, "KG");
        var page = new StockMovementPage("2026-03-01", "2026-03-31", [row], 1, [g], row.Amounts, "KG");
        var doc = StockMovementDocument.From(page, new StockMovementFilter(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), null, null, null, null, false, [], 0, 50));
        var all = Enumerable.Range(0, doc.Columns.Count).ToList();

        using var csvStream = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(doc, all, csvStream, CancellationToken.None, "en");
        var csv = Encoding.UTF8.GetString(csvStream.ToArray());
        Assert.Contains(",0.1234567891,", csv);
        Assert.Contains(",12.345678,", csv);
        Assert.DoesNotContain("0.1235", csv);
        Assert.Equal(1 + 3, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);       // header, detail, subtotal, total

        using var xlsxStream = new MemoryStream();
        await new XlsxReportRenderer().RenderAsync(doc, all, xlsxStream, CancellationToken.None, "en");
        xlsxStream.Position = 0;
        using var zip = new System.IO.Compression.ZipArchive(xlsxStream, System.IO.Compression.ZipArchiveMode.Read);
        string Entry(Func<string, bool> pick) { using var r = new StreamReader(zip.Entries.Single(e => pick(e.FullName)).Open()); return r.ReadToEnd(); }
        var sheet = Entry(n => n.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal));
        Assert.Contains("<x:v>0.1234567891</x:v>", sheet.Replace("<v>", "<x:v>").Replace("</v>", "</x:v>"));      // the cell VALUE is exact
        Assert.Contains("<x:v>12.345678</x:v>", sheet.Replace("<v>", "<x:v>").Replace("</v>", "</x:v>"));
        var styles = Entry(n => n == "xl/styles.xml");
        Assert.Contains("#,##0.00########", styles);                                                      // the DISPLAY format shows every significant decimal (up to ten)

        using var pdfStream = new MemoryStream();
        var some = new[] { "itemCode", "unit", "inQuantity", "inValue" }.Select(k => doc.Columns.ToList().FindIndex(c => c.Key == k)).ToList();
        await new PdfReportRenderer().RenderAsync(doc, some, pdfStream, CancellationToken.None, "en");
        pdfStream.Position = 0;
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(pdfStream);
        var text = string.Join(" ", pdf.GetPages().SelectMany(pg => pg.GetWords()).Select(w => w.Text));
        Assert.Contains("0.1234567891", text);
        Assert.Contains("12.345678", text);
    }
}
