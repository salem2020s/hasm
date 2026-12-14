using System.Globalization;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// Phase 3.19 g, cheque half (LW-M6/P4): the cheque register as a neutral <see cref="ReportDocument"/> for the shared exporters. The rows are exactly what <see cref="ChequeReadService.ListAsync"/> returns for the caller (company-wide or
/// branch-scoped, authorized inside the service on every page); nothing is recomputed and nothing is posted (the cheque policy is disabled, D-214/R-01 stay open). Amounts are the exact stored decimals in the cheque's own currency
/// (type <c>Exact</c>, never rounded); currencies are never added: a total row exists per direction AND currency. The bank-reconciliation reports (3.20) are not part of this document.
/// </summary>
public static class ChequeReportDocuments
{
    public const string ReportId = "cheque-register";
    private static readonly LocalizedText Total = new("الإجمالي", "TOTAL");

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("chequeNumber", "رقم الشيك", "Cheque number", ReportColumnType.Code, 16), new("direction", "الاتجاه", "Direction", ReportColumnType.Text, 10), new("state", "الحالة", "State", ReportColumnType.Text, 14),
        new("bankName", "المصرف", "Bank", ReportColumnType.Text, 24), new("currency", "العملة", "Currency", ReportColumnType.Code, 9), new("amount", "المبلغ", "Amount", ReportColumnType.Exact),
        new("issueDate", "تاريخ الإصدار", "Issue date", ReportColumnType.Date, 12), new("dueDate", "تاريخ الاستحقاق", "Due date", ReportColumnType.Date, 12),
        new("partyId", "الطرف", "Party", ReportColumnType.Code, 38, false), new("branchId", "الفرع", "Branch", ReportColumnType.Code, 38, false), new("id", "المعرّف", "Id", ReportColumnType.Code, 38, false),
    ];

    public static LocalizedText DirectionText(ChequeDirection d) => d == ChequeDirection.Incoming ? new("وارد", "Incoming") : new("صادر", "Outgoing");

    public static LocalizedText StateText(ChequeState s) => s switch
    {
        ChequeState.Portfolio => new("في المحفظة", "In portfolio"), ChequeState.Deposited => new("مودَع", "Deposited"), ChequeState.UnderCollection => new("قيد التحصيل", "Under collection"),
        ChequeState.Collected => new("محصّل", "Collected"), ChequeState.Returned => new("مرتجع", "Returned"), ChequeState.Cancelled => new("ملغى", "Cancelled"), ChequeState.Endorsed => new("مُظهَّر", "Endorsed"),
        _ => throw new InvalidOperationException($"unmapped cheque state {s} (L-11: never labelled as another state)"),
    };

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var r in rows) { ct.ThrowIfCancellationRequested(); yield return r; }
        await Task.CompletedTask;
    }

    /// <summary>The detail rows in the register's order (due date, number, id) followed by one Subtotal row per direction and currency (exact sums of the listed cheques).</summary>
    public static ReportDocument From(IReadOnlyList<ChequeView> cheques, ChequeListQuery filter)
    {
        var rows = new List<ReportRow>(cheques.Count + 4);
        foreach (var c in cheques)
            rows.Add(new ReportRow(ReportRowKind.Detail, 0, [c.ChequeNumber, DirectionText(c.Direction), StateText(c.State), c.BankName, c.CurrencyCode, c.Amount, c.IssueDate, c.DueDate, c.PartyId?.ToString(), c.BranchId.ToString(), c.Id.ToString()]));
        foreach (var g in cheques.GroupBy(c => (c.Direction, Currency: c.CurrencyCode.Trim().ToUpperInvariant())).OrderBy(g => g.Key.Direction).ThenBy(g => g.Key.Currency, StringComparer.Ordinal))
            rows.Add(new ReportRow(ReportRowKind.Subtotal, 0, [Total, DirectionText(g.Key.Direction), null, null, g.Key.Currency, g.Sum(c => c.Amount), null, null, null, null, null]));
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "سجل الشيكات", TitleEn = "Cheque register", Columns = Columns, RowCount = rows.Count, Rows = ct => ToAsync(rows, ct),
            Header = [new("عدد الشيكات", "Cheques", cheques.Count.ToString(CultureInfo.InvariantCulture))],
            FiltersSummary = $"state={(filter.State is { } s ? s.ToString().ToLowerInvariant() : "-")};direction={(filter.Direction is { } d ? d.ToString().ToLowerInvariant() : "-")};branch={filter.BranchId?.ToString() ?? "-"};party={filter.PartyId?.ToString() ?? "-"};due={(filter.DueFrom is { } f ? D(f) : "-")}..{(filter.DueTo is { } t ? D(t) : "-")};open={filter.OpenOnly}",
        };
    }
}

/// <summary>
/// Authorized loader of the cheque register report: pages through <see cref="ChequeReadService.ListAsync"/> (which authorizes the caller, branch-scoped, on every page) until the total is reached and returns the COMPLETE result as one document
/// (materialized, so the row count always equals the rows delivered). Above <see cref="MaxRows"/> (the read service's own offset ceiling) the report is refused with <c>409 export_too_large</c> rather than cut.
/// </summary>
public sealed class ChequeReportService(ChequeReadService reader)
{
    public const int MaxRows = ChequeReadService.MaxOffset;

    public async Task<ConfigResult<ReportDocument>> DocumentAsync(Guid userId, Guid companyId, ChequeListQuery filter, CancellationToken ct = default)
    {
        var all = new List<ChequeView>();
        var query = filter with { Offset = 0, Limit = ChequeReadService.MaxLimit };
        while (true)
        {
            var page = await reader.ListAsync(userId, companyId, query, ct);
            if (!page.IsOk) return new ConfigResult<ReportDocument>(page.Status, page.Code, null, page.Fields, page.CurrentRevision);
            if (page.Value!.Total > MaxRows) return ConfigResult<ReportDocument>.Fail(ConfigStatus.Conflict, "export_too_large");
            all.AddRange(page.Value.Items);
            if (page.Value.Items.Count == 0 || all.Count >= page.Value.Total) break;
            query = query with { Offset = all.Count };
        }
        return ConfigResult<ReportDocument>.Ok(ChequeReportDocuments.From(all, filter));
    }
}
