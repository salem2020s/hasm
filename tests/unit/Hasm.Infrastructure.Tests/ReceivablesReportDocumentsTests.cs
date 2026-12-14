using System.Text;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Reporting;
using ReceivablesStatementBuilder = Hasm.Infrastructure.Receivables.StatementBuilder;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M6/P3 (Phase 3.17 R2 / 3.23 d): the neutral export documents of the receivables ageing and the party statement reproduce the engines' figures exactly, never add currencies and escape hostile text like every other export.</summary>
public class ReceivablesReportDocumentsTests
{
    private static readonly DateOnly Day = new(2026, 6, 30);
    private static readonly Guid P1 = Guid.Parse("00000000-0000-0000-0000-000000000001"), P2 = Guid.Parse("00000000-0000-0000-0000-000000000002"), Branch = Guid.NewGuid();

    private static async Task<List<ReportRow>> Collect(ReportDocument d)
    {
        var all = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) all.Add(r);
        return all;
    }

    private static async Task<string> Csv(ReportDocument d, string lang = "en")
    {
        await using var ms = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(d, [.. Enumerable.Range(0, d.Columns.Count)], ms, CancellationToken.None, lang);
        return Encoding.UTF8.GetString(ms.ToArray()).TrimStart('﻿');
    }

    private static OpenItem Item(Guid party, string cur, DateOnly? due, decimal amount, decimal allocated = 0m) => new(Guid.NewGuid(), "sales_invoice", "INV-1", party, Branch, cur, new DateOnly(2026, 1, 1), due, amount, allocated);

    private static AgeingResult Report(params OpenItem[] items) => new(ReceivablesReadService.Receivable, AgeingCalculator.Build(items, Day));

    [Fact]
    public async Task Ageing_document_has_one_row_per_party_and_currency_one_total_per_currency_and_columns_for_every_bucket()
    {
        var r = Report(Item(P1, "SAR", Day.AddDays(10), 100m), Item(P1, "SAR", Day.AddDays(-5), 40m), Item(P1, "SAR", Day.AddDays(-100), 7.25m), Item(P1, "SAR", null, 3m), Item(P2, "USD", Day.AddDays(-45), 60m, 10m));
        var doc = ReceivablesReportDocuments.Ageing(r);
        var rows = await Collect(doc);
        Assert.Equal(ReceivablesReportDocuments.ReceivablesAgeingId, doc.ReportId);
        Assert.Equal(2 + 5 + 2, doc.Columns.Count);                                                  // party, currency, current + 3 bands + over_90, no due date, total
        Assert.Equal(doc.RowCount, rows.Count);
        Assert.All(rows, x => Assert.Equal(doc.Columns.Count, x.Cells.Count));
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Total, ReportRowKind.Total], rows.Select(x => x.Kind));
        Assert.Equal(["SAR", "USD", "SAR", "USD"], rows.Select(x => (string)x.Cells[1]!));          // currencies are never added
        int Col(string k) => doc.Columns.ToList().FindIndex(c => c.Key == k);
        var sar = rows[0];
        Assert.Equal((100m, 40m, 7.25m, 3m, 150.25m), ((decimal)sar.Cells[Col("current")]!, (decimal)sar.Cells[Col("1-30")]!, (decimal)sar.Cells[Col("over_90")]!, (decimal)sar.Cells[Col("noDueDate")]!, (decimal)sar.Cells[Col("total")]!));
        Assert.Equal(50m, rows[1].Cells[Col("31-60")]);                                              // open amount (60 - 10 allocated), aged by the DUE date
        Assert.Equal(["Party", "Currency", "Not yet due", "1-30 days past due", "31-60 days past due", "61-90 days past due", "Over 90 days past due", "No due date", "Total"], doc.Columns.Select(c => c.TitleEn));
        Assert.Contains("As of", doc.Header.Select(h => h.LabelEn));
        Assert.Contains("asOf=2026-06-30", doc.FiltersSummary);
    }

    [Fact]
    public async Task Ageing_columns_follow_a_custom_bucket_configuration_and_an_empty_report_is_an_empty_document()
    {
        var cfg = new AgeingBuckets([15, 45]);
        var r = new AgeingResult(ReceivablesReadService.Payable, AgeingCalculator.Build([Item(P1, "SAR", Day.AddDays(-20), 10m)], Day, cfg));
        var doc = ReceivablesReportDocuments.Ageing(r);
        Assert.Equal(ReceivablesReportDocuments.PayablesAgeingId, doc.ReportId);
        Assert.Equal(["current", "1-15", "16-45", "over_45"], doc.Columns.Skip(2).Take(4).Select(c => c.Key));
        Assert.Equal(10m, (await Collect(doc))[0].Cells[doc.Columns.ToList().FindIndex(c => c.Key == "16-45")]);
        var empty = ReceivablesReportDocuments.Ageing(new AgeingResult(ReceivablesReadService.Receivable, AgeingCalculator.Build([], Day)));
        Assert.Equal(0, empty.RowCount);
        Assert.Empty(await Collect(empty));
        Assert.StartsWith("Party,Currency,", (await Csv(empty)));                                      // the header line still renders
    }

    [Fact]
    public async Task Ageing_csv_prints_exact_four_decimal_amounts_and_arabic_titles_in_arabic()
    {
        var doc = ReceivablesReportDocuments.Ageing(Report(Item(P1, "SAR", Day.AddDays(-5), 12.5m)));
        var en = (await Csv(doc)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains(",12.5000,", en[1]);
        Assert.Equal("12.5000", en[1].Split(',')[^1]);                                                // total
        Assert.StartsWith("الطرف,العملة,غير مستحق", await Csv(doc, "ar"));
    }

    private static StatementEntry E(string date, string? reference, decimal amount, string cur = "SAR") => new(DateOnly.Parse(date), Guid.NewGuid(), reference, cur, amount);

    [Fact]
    public async Task Statement_document_has_opening_movements_with_running_balance_and_closing_equal_to_the_builder()
    {
        var s = ReceivablesStatementBuilder.Build(P1, "sar", [E("2026-01-05", "A", 100m), E("2026-02-01", "B", 50.5m), E("2026-02-10", "C", -20m), E("2026-04-01", "D", 9m)], new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 31));
        var doc = ReceivablesReportDocuments.Statement(s, ReceivablesReadService.Receivable);
        var rows = await Collect(doc);
        Assert.Equal(ReceivablesReportDocuments.ReceivablesStatementId, doc.ReportId);
        Assert.Equal(s.Lines.Count + 2, doc.RowCount);
        Assert.Equal([ReportRowKind.Subtotal, ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Total], rows.Select(r => r.Kind));
        int Col(string k) => doc.Columns.ToList().FindIndex(c => c.Key == k);
        Assert.Equal((100m, 150.5m, 130.5m, 130.5m), ((decimal)rows[0].Cells[Col("balance")]!, (decimal)rows[1].Cells[Col("balance")]!, (decimal)rows[2].Cells[Col("balance")]!, (decimal)rows[3].Cells[Col("balance")]!));
        Assert.Equal(s.Closing, rows[^1].Cells[Col("balance")]);
        Assert.Contains("currency=SAR", doc.FiltersSummary);                                          // normalized to upper case by the builder
        Assert.Contains("SAR", doc.Header.Select(h => h.Value));
        Assert.Contains("Opening balance", await Csv(doc));
        Assert.Contains("رصيد ختامي", await Csv(doc, "ar"));
    }

    [Fact]
    public async Task Statement_text_that_looks_like_a_formula_is_neutralised_in_the_csv_like_every_other_export()
    {
        var s = ReceivablesStatementBuilder.Build(P1, "SAR", [E("2026-02-05", "=HYPERLINK(\"http://x\")", 10m), E("2026-02-06", "@SUM(A1)", 5m), E("2026-02-07", "-1+1", 1m), E("2026-02-08", "+9", 1m)], new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        var csv = await Csv(ReceivablesReportDocuments.Statement(s, ReceivablesReadService.Payable));
        foreach (var hostile in new[] { "\"'=HYPERLINK", "\"'@SUM", "\"'-1+1", "\"'+9" }) Assert.Contains(hostile, csv);
        Assert.DoesNotContain(",=HYPERLINK", csv);
    }

    [Fact]
    public void A_statement_never_mixes_currencies_and_refuses_an_inverted_period()
    {
        Assert.Equal(ReceivablesStatementBuilder.MixedCurrency, Assert.Throws<ArgumentException>(() => ReceivablesStatementBuilder.Build(P1, "SAR", [E("2026-02-05", "A", 1m, "USD")], Day, Day)).Message);
        Assert.Equal(ReceivablesStatementBuilder.PeriodInvalid, Assert.Throws<ArgumentException>(() => ReceivablesStatementBuilder.Build(P1, "SAR", [], Day, Day.AddDays(-1))).Message);
    }

    [Fact]
    public async Task Production_registers_no_statement_source_so_the_statement_fails_closed()
    {
        Assert.False(NoStatementEntrySource.Instance.Available);
        var r = await NoStatementEntrySource.Instance.EntriesAsync(Guid.NewGuid(), Guid.NewGuid(), "receivable", P1, "SAR", Day);
        Assert.Equal((Hasm.Infrastructure.CompanyConfiguration.ConfigStatus.Conflict, "statement_source_not_registered"), (r.Status, r.Code));
    }

    [Fact]
    public void The_receivables_document_source_uses_decimal_only()
    {
        var src = File.ReadAllText(Path.Combine(FindRoot(), "src/backend/Hasm.Infrastructure/Reporting/ReceivablesReportDocuments.cs"));
        Assert.DoesNotContain("double", src);
        Assert.DoesNotContain("float", src);
    }

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("repository root");
    }
}
