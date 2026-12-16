using System.Globalization;

namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// DATA-04 (T-RPT-005): the neutral export <see cref="ReportDocument"/> of the same-currency aggregation (3.24 a, D-217: aggregation, not consolidation). Pure over the authorized <see cref="AggregationView"/> the service returned, so a document
/// holds exactly the companies the caller may report on: one detail row per company (its id, base currency, the four totals, whether its scope was partial), then ONE total row that is the view's own total (which equals the sum of the rows).
/// Nothing is translated, eliminated or merged; accounts are not shown; a partial-scope company is announced by a notice. The caller (wiring: shared) must still pass the export gate and an export permission; none exists for aggregation yet.
/// </summary>
public static class AggregationReportDocuments
{
    public const string ReportId = "aggregation-trial-balance";

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("companyId", "معرّف الشركة", "Company id", ReportColumnType.Text, 38), new("baseCurrency", "العملة الأساسية", "Base currency", ReportColumnType.Code, 9),
        new("opening", "الرصيد الافتتاحي", "Opening", ReportColumnType.Money), new("debit", "مدين", "Debit", ReportColumnType.Money), new("credit", "دائن", "Credit", ReportColumnType.Money),
        new("closing", "الرصيد الختامي", "Closing", ReportColumnType.Money), new("partialScope", "نطاق جزئي", "Partial scope", ReportColumnType.Boolean, 10),
    ];

    public static ReportDocument Document(AggregationView v)
    {
        ArgumentNullException.ThrowIfNull(v);
        var rows = new List<ReportRow>(v.Companies.Count + 1);
        foreach (var c in v.Companies.OrderBy(c => c.CompanyId))
            rows.Add(new ReportRow(ReportRowKind.Detail, 0, [c.CompanyId.ToString("D"), c.BaseCurrency, c.TotalOpening, c.TotalDebit, c.TotalCredit, c.TotalClosing, c.IsPartialScope]));
        rows.Add(new ReportRow(ReportRowKind.Total, 0, [new LocalizedText("الإجمالي", "TOTAL"), v.BaseCurrency, v.TotalOpening, v.TotalDebit, v.TotalCredit, v.TotalClosing, v.HasPartialScope]));
        var notices = v.HasPartialScope
            ? new List<ReportNotice> { new("partial_scope", "بعض الشركات تظهر بنطاق جزئي (فروع محددة فقط)، والإجماليات تعكس ما يحق للمستخدم الاطلاع عليه فقط.", "Some companies are shown with a partial scope (selected branches only); the totals reflect only what the caller may see.") }
            : new List<ReportNotice>();
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "تجميع ميزان المراجعة (عملة أساسية واحدة)", TitleEn = "Trial balance aggregation (single base currency)", BaseCurrency = v.BaseCurrency,
            Header = [ReportRangeText.Line("الفترة", "Period", v.From, v.To), new("عدد الشركات", "Companies", v.Companies.Count.ToString(CultureInfo.InvariantCulture))],
            Columns = Columns, RowCount = rows.Count, Rows = ct => ToAsync(rows, ct),
            FiltersSummary = $"from={D(v.From)};to={D(v.To)};companies={v.Companies.Count};partial={v.HasPartialScope}", Notices = notices,
        };
    }

    private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var r in rows) { ct.ThrowIfCancellationRequested(); yield return r; }
        await Task.CompletedTask;
    }
}
