using Microsoft.Extensions.Configuration;

namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// Reporting limits (section <c>Hasm:Reports</c>, environment <c>Hasm__Reports__*</c>). Every value is a server-enforced, documented, configurable default; an invalid or non-positive value falls back to
/// the default rather than disabling a limit. No limit ever truncates silently: an export above a limit is refused before any file is produced.
/// </summary>
public sealed class ReportOptions
{
    public const string SectionName = "Hasm:Reports";

    /// <summary>Maximum rows of one CSV or XLSX export (Excel itself allows 1,048,576 rows per sheet).</summary>
    public int MaxExportRows { get; init; } = 500_000;
    /// <summary>Maximum rows of one PDF export (a PDF is a presentation document; a separate, lower limit applies).</summary>
    public int MaxPdfRows { get; init; } = 50_000;
    /// <summary>Longest date range a report may cover, in years. A sanity bound for date arithmetic, not a business limit.</summary>
    public int MaxRangeYears { get; init; } = 100;
    /// <summary>Directory for the short-lived temporary export files (deleted when the response ends). Default: the system temp directory.</summary>
    public string? TempDirectory { get; init; }
    /// <summary>Process-wide ceiling of simultaneous exports (security audit 5.2 SA-06). A further export is refused at once with 429 <c>export_busy</c>, never queued.</summary>
    public int MaxConcurrentExports { get; init; } = 8;
    /// <summary>Simultaneous exports of one user; never above <see cref="MaxConcurrentExports"/>.</summary>
    public int MaxConcurrentExportsPerUser { get; init; } = 3;
    /// <summary>Exports one user may start per minute (429 <c>export_rate_limited</c> with Retry-After above it). Generous for interactive use, bounds a script with a stolen session.</summary>
    public int MaxExportsPerUserPerMinute { get; init; } = 30;

    public static ReportOptions FromConfiguration(IConfiguration configuration)
    {
        var d = new ReportOptions();
        string? Get(string key) => string.IsNullOrWhiteSpace(configuration[$"{SectionName}:{key}"]) ? null : configuration[$"{SectionName}:{key}"]!.Trim();
        int I(string key, int fallback) => int.TryParse(Get(key), out var v) && v > 0 ? v : fallback;
        return new ReportOptions { MaxExportRows = I("MaxExportRows", d.MaxExportRows), MaxPdfRows = I("MaxPdfRows", d.MaxPdfRows), MaxRangeYears = I("MaxRangeYears", d.MaxRangeYears), TempDirectory = Get("TempDirectory"),
            MaxConcurrentExports = Math.Min(I("MaxConcurrentExports", d.MaxConcurrentExports), 64),
            MaxConcurrentExportsPerUser = Math.Min(I("MaxConcurrentExportsPerUser", d.MaxConcurrentExportsPerUser), Math.Min(I("MaxConcurrentExports", d.MaxConcurrentExports), 64)),
            MaxExportsPerUserPerMinute = Math.Min(I("MaxExportsPerUserPerMinute", d.MaxExportsPerUserPerMinute), 10_000) };
    }
}

// <c>Exact</c> is a decimal printed exactly as stored (quantities with up to ten decimals, costing values with six): CSV writes the canonical decimal text, XLSX shows every significant decimal, PDF never rounds. Added for the stock reports (Phase 3.8E); the other types are unchanged.
/// <summary>How a column's values are typed (and formatted by each renderer). <c>Code</c> values are text that must keep leading zeros; <c>Percent</c> holds percentage points (12.5 = 12.5 %); <c>Rate</c> is an exchange rate with ten decimals.</summary>
public enum ReportColumnType { Text = 1, Code = 2, Date = 3, Money = 4, Integer = 5, Percent = 6, Boolean = 7, Rate = 8, Exact = 9 }

/// <summary>One column of a report definition. The key is stable (clients and the future designer refer to it); titles are bilingual.</summary>
public sealed record ReportColumn(string Key, string TitleAr, string TitleEn, ReportColumnType Type, int Width = 14, bool Default = true);

public enum ReportRowKind { Detail = 1, GroupHeader = 2, Subtotal = 3, Total = 4, Notice = 5 }

/// <summary>A row; <c>Cells</c> align with the document's FULL column list (renderers pick the selected ones). Values: string, decimal, long/int, DateOnly, bool or null.</summary>
public sealed record ReportRow(ReportRowKind Kind, int Level, IReadOnlyList<object?> Cells);

/// <summary>A label/value pair shown above the table (period, filters, mapping version...). Values are data (dates, ids, numbers), never free user text beyond account names.</summary>
public sealed record ReportHeaderLine(string LabelAr, string LabelEn, string Value, string? ValueAr = null)
{
    public string ValueFor(bool ar) => ar && ValueAr is not null ? ValueAr : Value;
}

/// <summary>A fixed product text in a report cell (for example the TOTAL label) that every renderer prints in the report language. User-entered names are never wrapped in it (they are never translated).</summary>
public sealed record LocalizedText(string Ar, string En)
{
    public string For(bool ar) => ar ? Ar : En;
    public override string ToString() => En;
}

/// <summary>Date-range wording shared by the report headers (ISO dates, the bilingual connecting words, never a reversed or duplicated range).</summary>
public static class ReportRangeText
{
    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public static string En(DateOnly from, DateOnly to) => $"{D(from)} to {D(to)}";
    public static string Ar(DateOnly from, DateOnly to) => $"من {D(from)} إلى {D(to)}";
    public static ReportHeaderLine Line(string labelAr, string labelEn, DateOnly from, DateOnly to) => new(labelAr, labelEn, En(from, to), Ar(from, to));
    /// <summary>A resolved period: its name (fiscal year or period, entered by the user) followed by the range; a custom range has no name of its own, so the range is printed once.</summary>
    public static ReportHeaderLine Resolved(string labelAr, string labelEn, DateOnly from, DateOnly to, string? name)
    {
        var named = !string.IsNullOrWhiteSpace(name) && !name.Contains(" .. ", StringComparison.Ordinal);
        return named ? new(labelAr, labelEn, $"{name} ({En(from, to)})", $"{name} ({Ar(from, to)})") : Line(labelAr, labelEn, from, to);
    }
}

/// <summary>A notice printed with the report (for example an incomplete classification). Both texts are fixed product texts.</summary>
public sealed record ReportNotice(string Code, string TextAr, string TextEn);

/// <summary>
/// The neutral result every report produces and every renderer (CSV, XLSX, PDF) consumes. <see cref="Rows"/> is a stream, so a large report never has to be held in memory; <see cref="RowCount"/> is known
/// BEFORE rendering so a limit can refuse an oversized export instead of producing an incomplete file. The document represents the AUTHORIZED query result, never just the page on screen.
/// </summary>
public sealed class ReportDocument : IAsyncDisposable
{
    public required string ReportId { get; init; }
    public required string TitleAr { get; init; }
    public required string TitleEn { get; init; }
    public string? CompanyName { get; set; }
    /// <summary>Minimum number of decimals PDF/XLSX display for amounts (the base currency's minor units). Display only: stored and calculated precision never change, and a value with more decimals is shown in full, never rounded.</summary>
    public int AmountDecimals { get; set; } = 2;
    public string BaseCurrency { get; init; } = "";
    public IReadOnlyList<ReportHeaderLine> Header { get; init; } = [];
    public required IReadOnlyList<ReportColumn> Columns { get; init; }
    public required Func<CancellationToken, IAsyncEnumerable<ReportRow>> Rows { get; init; }
    public required long RowCount { get; init; }
    public IReadOnlyList<ReportNotice> Notices { get; init; } = [];
    /// <summary>A compact, non-sensitive description of the filters for the audit record (dates, ids, flags).</summary>
    public string FiltersSummary { get; init; } = "";
    /// <summary>Releases the resources (database snapshot) behind <see cref="Rows"/>.</summary>
    public Func<ValueTask>? OnDispose { get; init; }
    public async ValueTask DisposeAsync() { if (OnDispose is not null) await OnDispose(); }
}

/// <summary>A report parameter, as the report-definition metadata describes it (the future designer and the shared UI build their controls from it).</summary>
public sealed record ReportParameter(string Name, string Kind, bool Required, string? TitleAr = null, string? TitleEn = null);

/// <summary>
/// Stable report-definition metadata (identifier, titles, permissions, parameters, columns, supported formats). The visual Report Designer (a mandatory future Release 1 deliverable, NOT part of this phase)
/// will build on these definitions; the fixed reports are produced from the same definitions, so nothing is duplicated.
/// </summary>
public sealed record ReportDefinition(
    string Id, string TitleAr, string TitleEn, string ViewPermission, string ExportPermission, IReadOnlyList<ReportParameter> Parameters, IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<string> Formats, bool SupportsComparison, bool SupportsGrouping,
    /// <summary>A second permission (or, with '|' between codes, any one of several alternatives) the caller must also hold (anywhere) for the report to be listed: the cash movement report needs the cash-account view as well as the ledger-report view. Discovery only; the endpoint authorizes both again on every call.</summary>
    string? AlsoRequiresView = null)
{
    /// <summary>The permission codes of <see cref="AlsoRequiresView"/>: a single code, or several separated by '|' meaning ANY ONE of them suffices (the family-bound commercial reports need the purchasing OR the sales view; each call is still authorized per family by the endpoint). Empty when the definition has no second permission. Never a widening: the first, mandatory view permission is checked separately.</summary>
    public IReadOnlyList<string> AlsoRequiresAny => AlsoRequiresView is null ? [] : AlsoRequiresView.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>True when there is no second permission (<see cref="AlsoRequiresView"/> null), or the caller holds at least one alternative. A second permission that is set but names no code (empty, "|", " | ") is DENY, never "no second permission" (L-B1 of the batch-2 review: fail closed).</summary>
    public async Task<bool> AlsoAllowedAsync(Func<string, Task<bool>> holds)
    {
        if (AlsoRequiresView is null) return true;
        foreach (var code in AlsoRequiresAny) if (await holds(code)) return true;
        return false;
    }
}

/// <summary>The registry of report definitions. Statements are added by the statements slice.</summary>
public static class ReportDefinitions
{
    public const string TrialBalance = "trial-balance";
    public const string GeneralLedger = "general-ledger";
    public const string ProfitAndLoss = "profit-and-loss";
    public const string BalanceSheet = "balance-sheet";
    public const string TradingAccount = "trading-account";
    /// <summary>Phase 3.14 S5 (RR-4): the movement of one cash or bank account, read from the ledger (<see cref="Hasm.Infrastructure.Cash.CashMovementDocuments"/>).</summary>
    public const string CashMovement = "cash-movement";

    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];

    public static readonly IReadOnlyList<ReportColumn> TrialBalanceColumns =
    [
        new("code", "رمز الحساب", "Code", ReportColumnType.Code, 14), new("nameAr", "الاسم بالعربية", "Name (ar)", ReportColumnType.Text, 30), new("nameEn", "الاسم بالإنجليزية", "Name (en)", ReportColumnType.Text, 30),
        new("level", "المستوى", "Level", ReportColumnType.Integer, 8, false), new("isGroup", "حساب رئيسي", "Group", ReportColumnType.Boolean, 8, false),
        new("opening", "الرصيد الافتتاحي", "Opening", ReportColumnType.Money), new("debit", "مدين", "Debit", ReportColumnType.Money), new("credit", "دائن", "Credit", ReportColumnType.Money),
        new("closing", "الرصيد الختامي", "Closing", ReportColumnType.Money),
    ];

    public static readonly IReadOnlyList<ReportColumn> GeneralLedgerColumns =
    [
        new("date", "التاريخ", "Date", ReportColumnType.Date, 12), new("number", "رقم القيد", "Number", ReportColumnType.Code, 14), new("type", "النوع", "Type", ReportColumnType.Text, 12),
        new("description", "البيان", "Description", ReportColumnType.Text, 34), new("lineDescription", "بيان السطر", "Line description", ReportColumnType.Text, 30), new("currency", "العملة", "Currency", ReportColumnType.Text, 9),
        new("debit", "مدين", "Debit", ReportColumnType.Money), new("credit", "دائن", "Credit", ReportColumnType.Money), new("rate", "السعر", "Rate", ReportColumnType.Rate, 14, false),
        new("baseDebit", "مدين بالأساس", "Base debit", ReportColumnType.Money), new("baseCredit", "دائن بالأساس", "Base credit", ReportColumnType.Money), new("runningBalance", "الرصيد الجاري", "Running balance", ReportColumnType.Money),
        new("postingAccount", "حساب القيد", "Posting account", ReportColumnType.Text, 30, false),   // QA-040: the actual posting account (code and name) of each line; on by default only for a parent (group) selection, see LedgerReportDocuments
    ];

    private static readonly IReadOnlyList<ReportParameter> PeriodParameters =
    [
        new("fiscalYearId", "fiscal_year", false, "السنة المالية", "Fiscal year"), new("fiscalPeriodId", "fiscal_period", false, "الفترة المالية", "Fiscal period"),
        new("from", "date", false, "من تاريخ", "From"), new("to", "date", false, "إلى تاريخ", "To"), new("comparison", "comparison", false, "المقارنة", "Comparison"),
        new("branchId", "branch", false, "الفرع", "Branch"), new("costCenterId", "cost_center", false, "مركز التكلفة", "Cost center"),
    ];

    private static readonly IReadOnlyList<ReportParameter> StatementParameters = [.. PeriodParameters, new("mappingVersion", "mapping_version", false, "إصدار التصنيف", "Classification version")];

    public static readonly IReadOnlyList<ReportDefinition> All =
    [
        new(TrialBalance, "ميزان المراجعة", "Trial balance", "company.ledgerreports.view", "company.ledgerreports.export",
            [.. PeriodParameters, new("includeZero", "bool", false, "إظهار الأرصدة الصفرية", "Include zero rows"), new("excludeClosing", "bool", false, "استبعاد قيود الإقفال", "Exclude closing entries")], TrialBalanceColumns, Formats, true, true),
        new(ProfitAndLoss, "قائمة الأرباح والخسائر", "Profit and loss statement", "company.financialstatements.view", "company.financialstatements.export", StatementParameters, StatementDocuments.Columns, Formats, true, false),
        new(BalanceSheet, "الميزانية العمومية", "Balance sheet", "company.financialstatements.view", "company.financialstatements.export", StatementParameters, StatementDocuments.Columns, Formats, true, false),
        new(TradingAccount, "حساب المتاجرة وتكلفة المبيعات", "Trading account / cost of sales", "company.financialstatements.view", "company.financialstatements.export", StatementParameters, StatementDocuments.Columns, Formats, true, false),
        new(GeneralLedger, "كشف حساب", "Account statement", "company.ledgerreports.view", "company.ledgerreports.export",
            [new("accountId", "account", true, "الحساب", "Account"), .. PeriodParameters.Where(p => p.Name != "comparison"), new("excludeClosing", "bool", false, "استبعاد قيود الإقفال", "Exclude closing entries")], GeneralLedgerColumns, Formats, false, false),
        new(CashMovement, "حركة حساب نقدي", "Cash account movement", "company.ledgerreports.view", "company.ledgerreports.export",
            [new("cashAccountId", "cash_account", true, "الحساب النقدي", "Cash account"), .. PeriodParameters.Where(p => p.Name != "comparison"), new("excludeClosing", "bool", false, "استبعاد قيود الإقفال", "Exclude closing entries")], GeneralLedgerColumns, Formats, false, false,
            AlsoRequiresView: "company.cashaccounts.view"),
    ];

    public static ReportDefinition? Find(string? id) => All.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
}
