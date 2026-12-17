using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Reports;
using Hasm.Infrastructure.Reporting;
using Xunit;

namespace Hasm.Infrastructure.Tests.ReportData;

/// <summary>DATA-03 (T-RPT-001/002): the reporting side consumes the finance report documents ONLY through their public ids and builders: the ids are stable, never collide with a catalogued definition id, and the document keeps exact currency semantics (one total row per currency, never summed across currencies).</summary>
public sealed class FinanceReportConsumerTests
{
    private static readonly DateOnly Day = new(2026, 12, 16);
    private static readonly Guid P1 = Guid.Parse("00000000-0000-0000-0000-0000000000a1"), B = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    private static OpenItem Item(string number, string currency, decimal amount, decimal allocated, DateOnly? due = null) =>
        new(Guid.NewGuid(), "sales_invoice", number, P1, B, currency, Day, due, amount, allocated);

    [Fact]
    public void The_finance_report_ids_are_pinned_and_do_not_collide_with_any_catalogued_definition()
    {
        string[] ids = [OpenItemsReportDocuments.ReceivablesOpenItemsId, OpenItemsReportDocuments.PayablesOpenItemsId, ReceivablesReportDocuments.ReceivablesAgeingId, ReceivablesReportDocuments.PayablesAgeingId, ReceivablesReportDocuments.ReceivablesStatementId, ReceivablesReportDocuments.PayablesStatementId];
        Assert.Equal(["receivables-open-items", "payables-open-items", "receivables-ageing", "payables-ageing", "receivables-statement", "payables-statement"], ids);
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
        var catalogued = ReportDefinitionCatalog.Combined.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(ids, catalogued.Contains);
        Assert.DoesNotContain(AggregationReportDocuments.ReportId, ids);
    }

    [Fact]
    public async Task The_open_items_document_totals_each_currency_separately_never_across_currencies_and_lists_only_open_items()
    {
        var items = new[] { Item("S-1", "JOD", 100m, 40m), Item("S-2", "JOD", 50m, 0m), Item("S-3", "USD", 70m, 0m), Item("S-4", "JOD", 30m, 30m) };   // S-4 is fully allocated: not open
        await using var doc = OpenItemsReportDocuments.Build("receivable", Day, items);
        Assert.Equal("receivables-open-items", doc.ReportId);
        var rows = new List<ReportRow>();
        await foreach (var r in doc.Rows(CancellationToken.None)) rows.Add(r);
        Assert.Equal(3 + 2, rows.Count);                                             // 3 open items + one total per currency
        var totals = rows.Where(r => r.Kind == ReportRowKind.Total).ToList();
        Assert.Equal(2, totals.Count);
        var cols = OpenItemsReportDocuments.Columns.Select(c => c.Key).ToList();
        decimal Open(ReportRow r) => (decimal)r.Cells[cols.IndexOf("openAmount")]!;
        string Cur(ReportRow r) => (string)r.Cells[cols.IndexOf("currency")]!;
        Assert.Equal(110m, Open(totals.Single(t => Cur(t) == "JOD")));               // 60 + 50
        Assert.Equal(70m, Open(totals.Single(t => Cur(t) == "USD")));
    }

    [Fact]
    public void A_broken_item_makes_the_document_fail_closed_and_an_unknown_kind_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => OpenItemsReportDocuments.Build("receivable", Day, [Item("S-1", "JOD", 10m, 20m)]));   // allocated above the amount
        Assert.Throws<ArgumentException>(() => OpenItemsReportDocuments.Build("other", Day, []));
    }
}
