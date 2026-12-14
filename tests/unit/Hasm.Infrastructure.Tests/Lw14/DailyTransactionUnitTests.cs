using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.DailyTransactions;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M14 M-B: ordering, status semantics, summary against an independent oracle and the neutral document.</summary>
public class DailyTransactionUnitTests
{
    private static DailyDocument Doc(string type, string cur, DateOnly date, string? number, decimal? net, bool provisional = false, string status = "approved") =>
        new(Guid.NewGuid(), type, DailyTransactionTypes.FamilyOf(type), number, date, Guid.NewGuid(), Guid.NewGuid(), cur, status, provisional, net, net is null ? null : net * 0.16m, net is null ? null : net * 1.16m);

    [Fact]
    public void Documents_are_chronological_by_document_date_then_official_number_with_unnumbered_last()
    {
        var d = new DateOnly(2026, 6, 1);
        var list = new[] { Doc("sales_invoice", "JOD", d.AddDays(2), "B-2", 1m), Doc("sales_invoice", "JOD", d, null, null, true, "draft"), Doc("sales_invoice", "JOD", d, "A-9", 1m), Doc("sales_invoice", "JOD", d, "A-10", 1m), Doc("sales_invoice", "JOD", d.AddDays(1), "A-1", 1m) };
        var ordered = DailyTransactionCalculator.Order(list);
        Assert.Equal(["A-10", "A-9", null, "A-1", "B-2"], ordered.Select(x => x.OfficialNumber));   // ordinal text order within a day; the unnumbered draft after the numbered ones of its date
        Assert.Equal(ordered.Select(x => x.DocumentId), DailyTransactionCalculator.Order(list.Reverse()).Select(x => x.DocumentId));
    }

    [Fact]
    public void The_summary_equals_an_independent_oracle_over_approved_documents_only_and_never_adds_currencies()
    {
        var rnd = new Random(2026); var date = new DateOnly(2026, 6, 1);
        var docs = new List<DailyDocument>();
        for (var i = 0; i < 300; i++)
        {
            var type = new[] { "sales_invoice", "sales_return", "supplier_invoice", "purchase_return" }[rnd.Next(4)]; var cur = rnd.Next(2) == 0 ? "JOD" : "USD";
            var prov = rnd.Next(4) == 0;
            docs.Add(Doc(type, cur, date.AddDays(rnd.Next(20)), prov ? null : $"N{i:0000}", prov ? null : Math.Round((decimal)rnd.Next(100, 99999) / 100m, 2), prov, prov ? "draft" : "approved"));
        }
        var expected = new Dictionary<string, (int N, decimal Net)>();
        foreach (var d in docs) if (!d.Provisional) { var k = d.DocType + "|" + d.Currency; var o = expected.GetValueOrDefault(k); expected[k] = (o.N + 1, o.Net + d.Net!.Value); }
        var summary = DailyTransactionCalculator.Summarize(docs);
        Assert.Equal(expected.Count, summary.Count);
        foreach (var s in summary) Assert.Equal(expected[s.DocType + "|" + s.Currency], (s.Documents, s.Net));
        Assert.Equal(summary.Select(s => (s.Family, s.DocType, s.Currency)).Order(), summary.Select(s => (s.Family, s.DocType, s.Currency)));
        Assert.All(summary, s => Assert.Equal(s.Net + s.Tax, s.Gross));
        Assert.Empty(DailyTransactionCalculator.Summarize(docs.Where(x => x.Provisional)));   // provisional rows never contribute
    }

    [Fact]
    public void Status_labels_and_types_follow_the_spec()
    {
        Assert.Equal(["draft", "submitted", "approved", "rejected", "cancelled"], new[] { CommercialStatus.Draft, CommercialStatus.Submitted, CommercialStatus.Approved, CommercialStatus.Rejected, CommercialStatus.Cancelled }.Select(DailyTransactionCalculator.StatusLabel));
        Assert.Equal(["sales_invoice", "sales_return", "supplier_invoice", "purchase_return"], DailyTransactionTypes.All);
        Assert.Equal(["sales_invoice", "sales_return"], DailyTransactionService.TypesOf(new DailyTransactionQuery(default, default, null, Guid.NewGuid(), [], null, null, DailyStatusFilter.Approved)));   // a representative filter selects sales documents only
        Assert.Equal(DailyTransactionTypes.All, DailyTransactionService.TypesOf(new DailyTransactionQuery(default, default, null, null, [], null, null, DailyStatusFilter.All)));
    }

    [Fact]
    public async Task The_document_lists_provisional_rows_without_totals_and_only_approved_rows_in_the_summary()
    {
        var d = new DateOnly(2026, 6, 1);
        var docs = new[] { Doc("sales_invoice", "JOD", d, "A-1", 10m), Doc("sales_invoice", "JOD", d, null, null, true, "draft") };
        var q = new DailyTransactionQuery(d, d, null, null, [], null, null, DailyStatusFilter.All);
        var view = new DailyTransactionView(q, DailyTransactionCalculator.Order(docs), DailyTransactionCalculator.Summarize(docs), false, [Guid.NewGuid()], 1);
        var doc = DailyTransactionDocuments.Create(view);
        var rows = new List<ReportRow>(); await foreach (var r in doc.Rows(CancellationToken.None)) rows.Add(r);
        Assert.Equal(3, rows.Count); Assert.Equal(doc.RowCount, rows.Count);
        Assert.All(rows, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        var net = doc.Columns.ToList().FindIndex(c => c.Key == "net");
        Assert.Equal(10m, rows[0].Cells[net]); Assert.Null(rows[1].Cells[net]); Assert.Equal(ReportRowKind.Total, rows[2].Kind);
        Assert.Contains(doc.Notices, n => n.Code == "snapshot_unverified"); Assert.Contains(doc.Notices, n => n.Code == "provisional_documents");
        Assert.DoesNotContain(ReportDefinitions.All, x => x.Id == "daily-transactions");
        Assert.Equal("daily-transactions", DailyTransactionReportDefinitions.Daily.Id);
    }
}
