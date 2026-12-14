using System.Text;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M6/P4 (Phase 3.19 g): the neutral cheque register document keeps exact decimals, never adds currencies or directions, localizes the fixed labels and neutralises hostile text.</summary>
public class ChequeReportDocumentsTests
{
    private static readonly Guid Branch = Guid.NewGuid();

    private static ChequeView C(string number, decimal amount, string cur = "JOD", ChequeDirection dir = ChequeDirection.Incoming, ChequeState state = ChequeState.Portfolio, string bank = "Bank", string due = "2026-07-01") =>
        new(Guid.NewGuid(), dir, state, Branch, bank, number, null, cur, amount, new DateOnly(2026, 1, 1), DateOnly.Parse(due), 1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private static async Task<List<ReportRow>> Collect(ReportDocument d)
    {
        var all = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) all.Add(r);
        return all;
    }

    private static async Task<string> Csv(ReportDocument d, string lang = "en")
    {
        await using var ms = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(d, [.. Enumerable.Range(0, d.Columns.Count).Where(i => d.Columns[i].Default)], ms, CancellationToken.None, lang);
        return Encoding.UTF8.GetString(ms.ToArray()).TrimStart('﻿');
    }

    [Fact]
    public async Task Rows_are_exact_and_totals_exist_per_direction_and_currency_only()
    {
        var doc = ChequeReportDocuments.From([C("A", 0.000001m), C("B", 123456789012.345678m), C("C", 7m, "USD"), C("D", 3m, dir: ChequeDirection.Outgoing)], new ChequeListQuery());
        var rows = await Collect(doc);
        Assert.Equal(doc.RowCount, rows.Count);
        Assert.All(rows, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Subtotal, ReportRowKind.Subtotal, ReportRowKind.Subtotal], rows.Select(r => r.Kind));
        var amount = doc.Columns.ToList().FindIndex(c => c.Key == "amount");
        Assert.Equal([123456789012.345679m, 7m, 3m], rows.Skip(4).Select(r => (decimal)r.Cells[amount]!));    // 0.000001 + 123456789012.345678, exact (no rounding, no double)
        var csv = await Csv(doc);
        Assert.Contains(",0.000001,", csv);
        Assert.Contains("123456789012.345678", csv);
    }

    [Fact]
    public async Task An_empty_result_is_an_empty_document_that_still_renders_its_header_and_labels_are_localized()
    {
        var empty = ChequeReportDocuments.From([], new ChequeListQuery());
        Assert.Equal(0, empty.RowCount);
        Assert.Empty(await Collect(empty));
        Assert.StartsWith("Cheque number,Direction,State,Bank,Currency,Amount,Issue date,Due date", await Csv(empty));
        var ar = await Csv(ChequeReportDocuments.From([C("A", 1m, state: ChequeState.UnderCollection)], new ChequeListQuery()), "ar");
        Assert.Contains("قيد التحصيل", ar);
        Assert.Contains("وارد", ar);
        Assert.StartsWith("رقم الشيك,الاتجاه,الحالة", ar);
    }

    [Fact]
    public async Task Hostile_bank_text_is_neutralised_in_the_csv_like_every_other_export()
    {
        var csv = await Csv(ChequeReportDocuments.From([C("A", 1m, bank: "=1+1"), C("B", 1m, bank: "@x"), C("C", 1m, bank: "+1"), C("D", 1m, bank: "-1")], new ChequeListQuery()));
        foreach (var h in new[] { "\"'=1+1", "\"'@x", "\"'+1", "\"'-1" }) Assert.Contains(h, csv);
    }

    [Fact]
    public void Every_state_and_direction_has_a_bilingual_label_and_the_filter_summary_holds_no_free_text()
    {
        foreach (var s in Enum.GetValues<ChequeState>()) { var t = ChequeReportDocuments.StateText(s); Assert.False(string.IsNullOrWhiteSpace(t.Ar)); Assert.False(string.IsNullOrWhiteSpace(t.En)); }
        Assert.Equal("Endorsed", ChequeReportDocuments.StateText(ChequeState.Endorsed).En);
        Assert.Throws<InvalidOperationException>(() => ChequeReportDocuments.StateText((ChequeState)99));   // L-11: an unmapped state is never labelled Endorsed
        Assert.NotEqual(ChequeReportDocuments.DirectionText(ChequeDirection.Incoming).En, ChequeReportDocuments.DirectionText(ChequeDirection.Outgoing).En);
        var doc = ChequeReportDocuments.From([], new ChequeListQuery(ChequeState.Deposited, ChequeDirection.Incoming, null, null, new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), true));
        Assert.Equal("state=deposited;direction=incoming;branch=-;party=-;due=2026-01-01..2026-02-01;open=True", doc.FiltersSummary);
    }
}
