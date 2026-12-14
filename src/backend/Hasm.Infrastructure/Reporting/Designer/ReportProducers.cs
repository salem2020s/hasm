using System.Globalization;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Reporting.Designer;

/// <summary>The validated filters of one run (already checked against the base definition's parameters by <see cref="DesignFilters"/>); typed accessors only.</summary>
public sealed class DesignFilterValues(IReadOnlyDictionary<string, string> values)
{
    public IReadOnlyDictionary<string, string> Values { get; } = values;
    public string? Text(string name) => Values.TryGetValue(name, out var v) ? v : null;
    public DateOnly? Date(string name) => Text(name) is { } t && DateOnly.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    public Guid? Guid(string name) => Text(name) is { } t && System.Guid.TryParseExact(t, "D", out var g) ? g : null;
    public bool Bool(string name) => Text(name) is { } t && bool.TryParse(t, out var b) && b;
    public int? Int(string name) => Text(name) is { } t && int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;

    public ReportPeriodRequest Period() => new(Guid("fiscalYearId"), Guid("fiscalPeriodId"), Date("from"), Date("to"),
        Text("comparison") switch { "previous_period" => ComparisonMode.PreviousPeriod, "previous_year" => ComparisonMode.PreviousYear, _ => ComparisonMode.None });
    public bool HasPeriod => Guid("fiscalYearId") is not null || Guid("fiscalPeriodId") is not null || Date("from") is not null || Date("to") is not null;
}

/// <summary>
/// Adapter from a base report definition to the EXISTING audited producer. The producer receives the running user and company explicitly and authorizes them itself (branch, cost centre, permission, scope); the designer adds
/// nothing and removes nothing. A producer returns a <see cref="ReportDocument"/> whose rows are read by the designer engine; it never reads the database for the designer.
/// </summary>
public interface IReportProducer
{
    string DefinitionId { get; }
    Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues filters, CancellationToken ct);
}

/// <summary>The adapters that exist (nine). A definition without an adapter cannot be designed (<c>design_base_report_unavailable</c>).</summary>
public sealed class ReportProducerRegistry(IEnumerable<IReportProducer> producers)
{
    private readonly Dictionary<string, IReportProducer> byId = producers.ToDictionary(p => p.DefinitionId, StringComparer.Ordinal);
    public IReportProducer? Find(string id) => byId.GetValueOrDefault(id);
    public IReadOnlyCollection<string> Ids => byId.Keys;
}

internal static class ProducerSupport
{
    public static ConfigResult<ReportDocument> NeedRange() => ConfigResult<ReportDocument>.Invalid([new("filters", "invalid_range")]);

    public static ConfigResult<ReportDocument> Pass<T>(ConfigResult<T> r) => new(r.Status, r.Code, null, r.Fields, r.CurrentRevision);
}

public sealed class TrialBalanceProducer(LedgerReportManagementService svc) : IReportProducer
{
    public string DefinitionId => ReportDefinitions.TrialBalance;
    public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct) =>
        !f.HasPeriod ? Task.FromResult(ProducerSupport.NeedRange())
            : svc.TrialBalanceDocumentAsync(userId, companyId, f.Period(), f.Guid("branchId"), f.Guid("costCenterId"), f.Bool("includeZero"), f.Bool("excludeClosing"), null, null, ct);
}

public sealed class GeneralLedgerProducer(LedgerReportManagementService svc) : IReportProducer
{
    public string DefinitionId => ReportDefinitions.GeneralLedger;
    public async Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
    {
        if (f.Guid("accountId") is not { } account) return ConfigResult<ReportDocument>.Invalid([new("filters.accountId", "design_filter_required")]);
        var range = await GeneralLedgerRange.ResolveAsync(svc, userId, companyId, f, ct);
        return range is null ? ProducerSupport.NeedRange()
            : await svc.GeneralLedgerDocumentAsync(userId, companyId, account, range.Value.From, range.Value.To, f.Guid("branchId"), f.Guid("costCenterId"), f.Bool("excludeClosing"), ct);
    }
}

internal static class GeneralLedgerRange
{
    /// <summary>The range exactly as the report endpoints resolve it: a fiscal year or period through the ledger service, else the custom from/to (both required).</summary>
    public static async Task<(DateOnly From, DateOnly To)?> ResolveAsync(LedgerReportManagementService svc, Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
    {
        if (f.Guid("fiscalYearId") is null && f.Guid("fiscalPeriodId") is null) return f.Date("from") is { } a && f.Date("to") is { } b ? (a, b) : null;
        var r = await svc.ResolvePeriodAsync(userId, companyId, new ReportPeriodRequest(f.Guid("fiscalYearId"), f.Guid("fiscalPeriodId"), f.Date("from"), f.Date("to")), ct);
        return r.IsOk ? (r.Value!.Current.From, r.Value.Current.To) : null;
    }
}

public sealed class CashMovementProducer(LedgerReportManagementService svc, CashMovementReportService cash) : IReportProducer
{
    public string DefinitionId => ReportDefinitions.CashMovement;
    public async Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
    {
        if (f.Guid("cashAccountId") is not { } account) return ConfigResult<ReportDocument>.Invalid([new("filters.cashAccountId", "design_filter_required")]);
        var range = await GeneralLedgerRange.ResolveAsync(svc, userId, companyId, f, ct);
        return range is null ? ProducerSupport.NeedRange()
            : await cash.DocumentAsync(userId, companyId, account, range.Value.From, range.Value.To, f.Guid("branchId"), f.Guid("costCenterId"), f.Bool("excludeClosing"), ct);
    }
}

public sealed class StatementProducer(string definitionId, StatementKind kind, FinancialStatementManagementService svc) : IReportProducer
{
    public string DefinitionId => definitionId;
    public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct) =>
        !f.HasPeriod ? Task.FromResult(ProducerSupport.NeedRange())
            : svc.StatementDocumentAsync(userId, companyId, kind, f.Period(), f.Guid("branchId"), f.Guid("costCenterId"), f.Int("mappingVersion"), ct);
}

public sealed class BranchSummaryProducer(LedgerReportManagementService svc) : IReportProducer
{
    public string DefinitionId => OperationalReportDefinitions.BranchSummary;
    public async Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
    {
        if (f.Date("from") is not { } from || f.Date("to") is not { } to) return ProducerSupport.NeedRange();
        var r = await svc.BranchSummaryAsync(userId, companyId, from, to, f.Guid("branchId"), true, ct, f.Bool("excludeClosing"));
        return r.IsOk ? ConfigResult<ReportDocument>.Ok(OperationalReportDocuments.Dimension(r.Value!, f.Guid("branchId"))) : ProducerSupport.Pass(r);
    }
}

public sealed class CostCenterSummaryProducer(LedgerReportManagementService svc) : IReportProducer
{
    public string DefinitionId => OperationalReportDefinitions.CostCenterSummary;
    public async Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
    {
        if (f.Date("from") is not { } from || f.Date("to") is not { } to) return ProducerSupport.NeedRange();
        var r = await svc.CostCenterSummaryAsync(userId, companyId, from, to, f.Guid("branchId"), f.Guid("costCenterId"), true, ct, f.Bool("excludeClosing"));
        return r.IsOk ? ConfigResult<ReportDocument>.Ok(OperationalReportDocuments.Dimension(r.Value!, f.Guid("branchId"), f.Guid("costCenterId"))) : ProducerSupport.Pass(r);
    }
}

public sealed class TaxReportProducer(TaxReportManagementService svc) : IReportProducer
{
    public string DefinitionId => OperationalReportDefinitions.TaxReport;
    public async Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
    {
        if (f.Date("from") is not { } from || f.Date("to") is not { } to) return ProducerSupport.NeedRange();
        var r = await svc.ReportAsync(userId, companyId, from, to, f.Guid("branchId"), f.Text("docType"), ct);
        return r.IsOk ? ConfigResult<ReportDocument>.Ok(OperationalReportDocuments.Tax(r.Value!, f.Text("docType"), f.Guid("branchId"))) : ProducerSupport.Pass(r);
    }
}
