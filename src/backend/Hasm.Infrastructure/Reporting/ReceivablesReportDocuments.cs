using System.Globalization;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Receivables;

namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// Phase 3.17 R2 / 3.23 d (LW-M6/P3): neutral <see cref="ReportDocument"/>s for the receivables ageing and the party statement, mirroring <see cref="OperationalReportDocuments"/>. Pure functions over the views the audited engines
/// already return (<see cref="AgeingCalculator"/>, <see cref="StatementBuilder"/>): nothing is recomputed, nothing is posted, currencies are never added (one total row per currency, one statement per currency). The ageing basis is the
/// DUE date and the buckets are a display setting (docs/PHASE-3.17.md Q-R7); an item with no due date is listed in its own column, never aged.
/// </summary>
public static class ReceivablesReportDocuments
{
    public const string ReceivablesAgeingId = "receivables-ageing", PayablesAgeingId = "payables-ageing", ReceivablesStatementId = "receivables-statement", PayablesStatementId = "payables-statement";
    private static readonly LocalizedText Total = new("الإجمالي", "TOTAL");
    private static readonly LocalizedText OpeningText = new("رصيد افتتاحي", "Opening balance");
    private static readonly LocalizedText ClosingText = new("رصيد ختامي", "Closing balance");

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static bool IsReceivable(string kind) => string.Equals(kind, ReceivablesReadService.Receivable, StringComparison.Ordinal);

    private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var r in rows) { ct.ThrowIfCancellationRequested(); yield return r; }
        await Task.CompletedTask;
    }

    /// <summary>The bilingual titles of the ageing buckets for the given bounds, in order: not yet due, one band per bound, beyond the last bound.</summary>
    public static IReadOnlyList<(string Key, string TitleAr, string TitleEn)> BucketTitles(IReadOnlyList<int> bounds)
    {
        var list = new List<(string, string, string)> { ("current", "غير مستحق", "Not yet due") };
        var prev = 0;
        foreach (var b in bounds) { list.Add(($"{prev + 1}-{b}", $"{prev + 1}-{b} يومًا", $"{prev + 1}-{b} days past due")); prev = b; }
        list.Add(($"over_{prev}", $"أكثر من {prev} يومًا", $"Over {prev} days past due"));
        return list;
    }

    public static IReadOnlyList<ReportColumn> AgeingColumns(IReadOnlyList<int> bounds)
    {
        var cols = new List<ReportColumn> { new("partyId", "الطرف", "Party", ReportColumnType.Code, 38), new("currency", "العملة", "Currency", ReportColumnType.Code, 9) };
        foreach (var (key, ar, en) in BucketTitles(bounds)) cols.Add(new ReportColumn(key, ar, en, ReportColumnType.Money));
        cols.Add(new ReportColumn("noDueDate", "بلا تاريخ استحقاق", "No due date", ReportColumnType.Money));
        cols.Add(new ReportColumn("total", "الإجمالي", "Total", ReportColumnType.Money));
        return cols;
    }

    /// <summary>One detail row per party and currency, then one Total row per currency (the engine's own currency totals). Row cells align with <see cref="AgeingColumns"/>.</summary>
    public static ReportDocument Ageing(AgeingResult r, Guid? partyId = null, Guid? branchId = null)
    {
        var rep = r.Report;
        var rows = new List<ReportRow>(rep.Rows.Count + rep.CurrencyTotals.Count);
        static object?[] Cells(object? party, AgeingRow x) => [party, x.Currency, .. x.Buckets.Cast<object?>(), x.NoDueDate, x.Total];
        foreach (var x in rep.Rows) rows.Add(new ReportRow(ReportRowKind.Detail, 0, Cells(x.PartyId.ToString(), x)));
        foreach (var t in rep.CurrencyTotals) rows.Add(new ReportRow(ReportRowKind.Total, 0, Cells(Total, t)));
        var receivable = IsReceivable(r.Kind);
        return new ReportDocument
        {
            ReportId = receivable ? ReceivablesAgeingId : PayablesAgeingId,
            TitleAr = receivable ? "أعمار الذمم المدينة" : "أعمار الذمم الدائنة", TitleEn = receivable ? "Receivables ageing" : "Payables ageing",
            Header = [new("بتاريخ", "As of", D(rep.AsOf)), new("أساس العمر", "Ageing basis", "due date", "تاريخ الاستحقاق")],
            Columns = AgeingColumns(rep.Config.UpperBoundsDays), RowCount = rows.Count, Rows = ct => ToAsync(rows, ct),
            FiltersSummary = $"kind={r.Kind};asOf={D(rep.AsOf)};buckets={string.Join('/', rep.Config.UpperBoundsDays)};party={partyId?.ToString() ?? "-"};branch={branchId?.ToString() ?? "-"}",
        };
    }

    public static readonly IReadOnlyList<ReportColumn> StatementColumns =
    [
        new("date", "التاريخ", "Date", ReportColumnType.Date, 12), new("reference", "المرجع", "Reference", ReportColumnType.Text, 26), new("documentId", "معرّف المستند", "Document id", ReportColumnType.Code, 38, false),
        new("amount", "المبلغ", "Amount", ReportColumnType.Money), new("balance", "الرصيد", "Balance", ReportColumnType.Money),
    ];

    /// <summary>An opening-balance row, one detail row per movement with its running balance, and a closing-balance total row. ONE currency (a mixed-currency statement is refused by the builder).</summary>
    public static ReportDocument Statement(PartyStatement s, string kind)
    {
        var rows = new List<ReportRow>(s.Lines.Count + 2) { new(ReportRowKind.Subtotal, 0, [s.From, OpeningText, null, null, s.Opening]) };
        foreach (var l in s.Lines) rows.Add(new ReportRow(ReportRowKind.Detail, 0, [l.Entry.Date, l.Entry.Reference, l.Entry.DocumentId.ToString(), l.Entry.SignedAmount, l.RunningBalance]));
        rows.Add(new ReportRow(ReportRowKind.Total, 0, [s.To, ClosingText, null, null, s.Closing]));
        var receivable = IsReceivable(kind);
        return new ReportDocument
        {
            ReportId = receivable ? ReceivablesStatementId : PayablesStatementId,
            TitleAr = receivable ? "كشف حساب عميل" : "كشف حساب مورّد", TitleEn = receivable ? "Customer statement" : "Supplier statement",
            Header = [new("الطرف", "Party", s.PartyId.ToString()), new("العملة", "Currency", s.Currency), ReportRangeText.Line("الفترة", "Period", s.From, s.To)],
            Columns = StatementColumns, RowCount = rows.Count, Rows = ct => ToAsync(rows, ct),
            FiltersSummary = $"kind={kind};party={s.PartyId};currency={s.Currency};from={D(s.From)};to={D(s.To)}",
        };
    }
}

/// <summary>
/// Where the statement entries of one party come from (the signed movements of the approved documents and their allocations). Production registers NONE: the sign convention per document type and the receivable/payable classification belong
/// to the 3.15/3.16 type registrations (docs/PHASE-3.17.md Q-PT-4) and the movements must not be guessed, so <see cref="NoStatementEntrySource"/> is the registration and the statement endpoint answers 501 until a source exists.
/// A source authorizes the caller itself (branch-scoped receivables view) and returns every entry of that party and currency dated on or before <c>to</c> (the opening balance needs the earlier ones).
/// </summary>
public interface IStatementEntrySource
{
    bool Available { get; }
    Task<ConfigResult<IReadOnlyList<StatementEntry>>> EntriesAsync(Guid userId, Guid companyId, string kind, Guid partyId, string currency, DateOnly to, CancellationToken ct = default);
}

public sealed class NoStatementEntrySource : IStatementEntrySource
{
    public static readonly NoStatementEntrySource Instance = new();
    private NoStatementEntrySource() { }
    public bool Available => false;
    public Task<ConfigResult<IReadOnlyList<StatementEntry>>> EntriesAsync(Guid userId, Guid companyId, string kind, Guid partyId, string currency, DateOnly to, CancellationToken ct = default) =>
        Task.FromResult(ConfigResult<IReadOnlyList<StatementEntry>>.Fail(ConfigStatus.Conflict, "statement_source_not_registered"));
}
