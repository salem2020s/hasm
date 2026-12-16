using System.Globalization;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.BankReconciliation.Reports;

/// <summary>
/// The neutral <see cref="ReportDocument"/> of the reconciliation statement: one section per currency (a group header, the unmatched statement lines, the unmatched ledger lines, the two nets and the engine's difference), then the open reversal flags.
/// Currencies are never added together. Exact decimals; bilingual headings.
/// </summary>
public static class BankReconciliationReportDocuments
{
    public const string ReportId = "bank-reconciliation";

    private static readonly LocalizedText StatementLine = new("سطر كشف غير مطابق", "Unmatched statement line");
    private static readonly LocalizedText LedgerLine = new("سطر دفتر غير مطابق", "Unmatched ledger line");
    private static readonly LocalizedText StatementNet = new("صافي كشف الحساب غير المطابق", "Unmatched statement net");
    private static readonly LocalizedText LedgerNet = new("صافي الدفتر غير المطابق", "Unmatched ledger net");
    private static readonly LocalizedText Difference = new("الفرق (الكشف − الدفتر)", "Difference (statement − ledger)");
    private static readonly LocalizedText Flag = new("تنبيه عكس مفتوح", "Open reversal flag");

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("section", "القسم", "Section", ReportColumnType.Text, 28), new("currency", "العملة", "Currency", ReportColumnType.Code, 9), new("date", "التاريخ", "Date", ReportColumnType.Date, 12),
        new("id", "المعرّف", "Id", ReportColumnType.Code, 38), new("reference", "المرجع", "Reference", ReportColumnType.Text, 24), new("amount", "المبلغ", "Amount", ReportColumnType.Money),
        new("count", "العدد", "Count", ReportColumnType.Integer, 8),
    ];

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static ReportDocument Create(BankReconciliationReportView v)
    {
        var rows = new List<ReportRow>();
        foreach (var d in v.Differences)
        {
            rows.Add(new ReportRow(ReportRowKind.GroupHeader, 0, [d.Currency, d.Currency, null, null, null, null, null]));
            foreach (var l in v.UnmatchedStatementLines.Where(x => x.Currency == d.Currency))
                rows.Add(new ReportRow(ReportRowKind.Detail, 1, [StatementLine, d.Currency, l.Date, l.Id.ToString(), l.Reference, l.Amount, null]));
            foreach (var l in v.UnmatchedLedgerLines.Where(x => x.Currency == d.Currency))
                rows.Add(new ReportRow(ReportRowKind.Detail, 1, [LedgerLine, d.Currency, l.Date, l.Id.ToString(), l.Reference, l.RemainingAmount, null]));
            rows.Add(new ReportRow(ReportRowKind.Subtotal, 1, [StatementNet, d.Currency, null, null, null, d.UnmatchedStatementNet, (long)d.UnmatchedStatementLines]));
            rows.Add(new ReportRow(ReportRowKind.Subtotal, 1, [LedgerNet, d.Currency, null, null, null, d.UnmatchedLedgerNet, (long)d.UnmatchedLedgerLines]));
            rows.Add(new ReportRow(ReportRowKind.Total, 0, [Difference, d.Currency, null, null, null, d.Difference, null]));
        }
        foreach (var f in v.OpenFlags)
            rows.Add(new ReportRow(ReportRowKind.Detail, 0, [Flag, null, DateOnly.FromDateTime(f.RecordedAtUtc.UtcDateTime), f.Id.ToString(), f.JournalLineId.ToString(), null, null]));
        var header = new List<ReportHeaderLine> { new("معرّف الحساب البنكي", "Bank account id", v.BankAccountId.ToString()) };
        if (v.SessionId is { } sid) header.Add(new("الجلسة", "Session", $"{sid} ({v.SessionState})"));
        // Truthful notice: the JSON report lists the matches of a named session; this export carries only the unmatched remainders and flags (no match columns are defined).
        var notices = new List<ReportNotice>
        {
            v.MatchesIncluded
                ? new("matches_not_in_export", "هذه الوثيقة المصدّرة لا تتضمن قائمة المطابقات (تتوفر في تقرير JSON للجلسة)؛ الأرقام هي الباقي غير المطابق فقط.",
                    "This export does not carry the session's matches (they are in the JSON report); the figures are the still-unmatched remainders only.")
                : new("matches_not_listed", "لم تُحدَّد جلسة، لذلك لا تتضمن هذه الوثيقة المطابقات؛ الأرقام هي الباقي غير المطابق فقط.",
                    "No session was named, so matches are not part of this statement; the figures are the still-unmatched remainders only."),
        };
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "بيان التسوية البنكية", TitleEn = "Bank reconciliation statement", Header = header, Columns = Columns, RowCount = rows.Count,
            Rows = ct => DocumentReports.DocumentMovementDocuments.ToAsync(rows, ct), FiltersSummary = $"account={v.BankAccountId};session={v.SessionId?.ToString() ?? "-"};currencies={v.Differences.Count};flags={v.OpenFlags.Count}", Notices = notices,
        };
    }
}

/// <summary>The definition of the report (a separate list; <see cref="ReportDefinitions.All"/> is untouched). Export permission = the view permission (temporary fail-closed default; no export code exists).</summary>
public static class BankReconciliationReportDefinitions
{
    public static readonly ReportDefinition Statement = new(BankReconciliationReportDocuments.ReportId, "بيان التسوية البنكية", "Bank reconciliation statement", ReconciliationPermissions.View, ReconciliationPermissions.View,
        [new("bankAccountId", "bank_account", true, "الحساب البنكي", "Bank account"), new("sessionId", "session", false, "الجلسة", "Session")],
        BankReconciliationReportDocuments.Columns, ["csv", "xlsx", "pdf"], false, true);

    public static readonly IReadOnlyList<ReportDefinition> All = [Statement];
}
