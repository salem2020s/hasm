using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring.History;
using Hasm.Infrastructure.Recurring.Preview;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Recurring;

/// <summary>
/// M-REC-04: company-authorized READ service composing the B2 history and forecast projections with the real template store and run ledger. No run engine, no write.
/// The template is resolved first (the store is company-scoped, so another company's or an unknown id is the same NotFound) and only then are runs listed for that company and
/// that template; paging is validated after the binding. The forecast excludes every recorded cycle (a run in any status AND a skipped cycle) and uses the engine's company-local date.
/// Authorization (permission code) is the caller's/Cloud's wiring; the gate is the template service's gate (default OFF).
/// </summary>
public sealed class MasterRecurringReadService(IRecurringTemplateStore templates, IRecurringRunStore runs, RecurringTemplateGate gate, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<ConfigResult<RecurringRunHistory>> HistoryAsync(Guid companyId, Guid templateId, int offset, int limit, CancellationToken ct = default)
    {
        if (!gate.Enabled) return ConfigResult<RecurringRunHistory>.Fail(ConfigStatus.Conflict, RecurringTemplateCodes.NotEnabled);
        if (companyId == Guid.Empty || templateId == Guid.Empty) return ConfigResult<RecurringRunHistory>.Fail(ConfigStatus.NotFound, RecurringTemplateCodes.NotFound);
        if (await templates.GetAsync(templateId, ct) is null) return ConfigResult<RecurringRunHistory>.Fail(ConfigStatus.NotFound, RecurringTemplateCodes.NotFound);
        if (offset < 0 || limit < 1 || limit > RecurringRunHistoryProjection.MaxLimit) return ConfigResult<RecurringRunHistory>.Fail(ConfigStatus.Invalid, RecurringRunHistoryProjection.InvalidPaging);
        var all = await runs.ListAsync(companyId, templateId, ct);
        return ConfigResult<RecurringRunHistory>.Ok(RecurringRunHistoryProjection.Project(templateId, all, offset, limit));
    }

    public async Task<ConfigResult<RecurringForecastResult>> ForecastAsync(Guid companyId, Guid templateId, int count, CancellationToken ct = default)
    {
        if (!gate.Enabled) return ConfigResult<RecurringForecastResult>.Fail(ConfigStatus.Conflict, RecurringTemplateCodes.NotEnabled);
        if (companyId == Guid.Empty || templateId == Guid.Empty) return ConfigResult<RecurringForecastResult>.Fail(ConfigStatus.NotFound, RecurringTemplateCodes.NotFound);
        var t = await templates.GetAsync(templateId, ct);
        if (t is null) return ConfigResult<RecurringForecastResult>.Fail(ConfigStatus.NotFound, RecurringTemplateCodes.NotFound);
        var recorded = (await runs.ListAsync(companyId, templateId, ct)).Where(r => r.TemplateId == templateId).Select(r => r.CycleIndex).ToHashSet();
        foreach (var s in await templates.ListSkipsAsync(templateId, ct)) recorded.Add(s.CycleIndex);
        var f = RecurringForecast.Forecast(t.Rule, t.TimeZoneId, _clock.GetUtcNow(), count, recorded);
        return f.Status == RecurringForecast.Ok ? ConfigResult<RecurringForecastResult>.Ok(f) : ConfigResult<RecurringForecastResult>.Fail(ConfigStatus.Invalid, "recurring_forecast_" + f.Status);
    }
}
