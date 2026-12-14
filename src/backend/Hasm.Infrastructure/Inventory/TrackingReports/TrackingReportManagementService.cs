using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Inventory.TrackingReports;

public sealed record TrackingBalanceReport(TrackingBalanceReportData Data, bool PartialScope);

public sealed record TrackingTraceReport(TrackingTraceSubject Subject, IReadOnlyList<TrackingMovementRow> Rows, long Total, bool PartialScope);

/// <summary>
/// Authorization in front of the tracking reports. READ (json): the existing company-wide <c>company.stocktracking.view</c>, exactly as the existing balance and trace reads. EXPORT: the view code AND the warehouse-scoped <c>company.stockbalance.export</c> (existing code, mirrors the
/// stock movement export): the warehouses concerned are the requested one, or every warehouse when none is requested, INTERSECTED with the warehouses on which the caller holds the export permission; anything excluded sets <c>PartialScope</c>, and an empty intersection is forbidden
/// (a requested warehouse the caller may not export is not disclosed). Nothing is written. The tracking activation gate (default OFF) has no read-side check in the merged services: with it off there are simply no lots or serials and the reports are empty (nothing is invented).
/// </summary>
public sealed class TrackingReportManagementService(AccessService access, TrackingReportReader reader, TrackingTraceService trace)
{
    public const int PageSize = TrackingTraceService.MaxTake;

    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> CanView(Guid user, Guid company, CancellationToken ct) => access.IsAllowedAsync(user, company, PermissionCatalog.Codes.StockTrackingView, ScopeTarget.Company, ct);

    public Task<bool> CanViewAsync(Guid user, Guid company, CancellationToken ct = default) => CanView(user, company, ct);

    private sealed record Scope(HashSet<Guid> Allowed, int Concerned);

    private async Task<Scope?> ExportScopeAsync(Guid user, Guid company, Guid? requested, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        var all = await reader.WarehousesAsync(company, ct);
        var concerned = requested is { } r ? all.Where(w => w.Id == r).ToList() : all.ToList();
        var allowed = concerned.Where(w => eff.Has(PermissionCatalog.Codes.StockBalanceExport, ScopeTarget.Warehouse(w.Id))).Select(w => w.Id).ToHashSet();
        return allowed.Count == 0 ? null : new Scope(allowed, concerned.Count);
    }

    /// <summary>The balances (or, with <see cref="TrackingReportQuery.ByExpiry"/>, the expiry register). <paramref name="export"/> applies the export scope and ignores paging (the complete, consistent result).</summary>
    public async Task<ConfigResult<TrackingBalanceReport>> BalancesAsync(Guid user, Guid company, TrackingReportQuery query, Guid? requestedWarehouse, bool export, CancellationToken ct = default)
    {
        if (!await CanView(user, company, ct)) return Denied<TrackingBalanceReport>();
        if (!export)
        {
            var r = await reader.ReadAsync(company, query with { Warehouses = requestedWarehouse is { } w ? [w] : null }, ct);
            return r.IsOk ? ConfigResult<TrackingBalanceReport>.Ok(new TrackingBalanceReport(r.Value!, false)) : new ConfigResult<TrackingBalanceReport>(r.Status, r.Code, default, r.Fields, r.CurrentRevision);
        }
        if (await ExportScopeAsync(user, company, requestedWarehouse, ct) is not { } scope) return Denied<TrackingBalanceReport>();
        var x = await reader.ReadAsync(company, query with { Warehouses = scope.Allowed, Skip = null, Take = null }, ct);
        return x.IsOk ? ConfigResult<TrackingBalanceReport>.Ok(new TrackingBalanceReport(x.Value!, scope.Allowed.Count != scope.Concerned)) : new ConfigResult<TrackingBalanceReport>(x.Status, x.Code, default, x.Fields, x.CurrentRevision);
    }

    /// <summary>The trace of a lot or serial. JSON pages through the existing read; an export collects EVERY movement page by page (ordered by the ledger entry id) and refuses with <c>concurrent_change</c> if the total moved between pages.</summary>
    public async Task<ConfigResult<TrackingTraceReport>> TraceAsync(Guid user, Guid company, string kind, Guid? itemId, string? code, int skip, int take, bool export, CancellationToken ct = default)
    {
        if (!await CanView(user, company, ct)) return Denied<TrackingTraceReport>();
        Task<ConfigResult<TrackingTracePage>> Page(int s, int t) => kind == "lot" ? trace.TraceLotAsync(company, itemId, code, s, t, ct) : trace.TraceSerialAsync(company, itemId, code, s, t, ct);
        ConfigResult<TrackingTraceReport> Fail(ConfigResult<TrackingTracePage> r) => new(r.Status, r.Code, default, r.Fields, r.CurrentRevision);
        if (!export)
        {
            var one = await Page(skip, take);
            return one.IsOk ? ConfigResult<TrackingTraceReport>.Ok(new TrackingTraceReport(one.Value!.Subject, one.Value.Items, one.Value.Total, false)) : Fail(one);
        }
        var first = await Page(0, PageSize);
        if (!first.IsOk) return Fail(first);
        if (await ExportScopeAsync(user, company, null, ct) is not { } scope) return Denied<TrackingTraceReport>();
        var total = first.Value!.Total;
        if (total > TrackingReportReader.HardCap) return ConfigResult<TrackingTraceReport>.Fail(ConfigStatus.Conflict, "export_too_large");
        var rows = new List<TrackingMovementRow>(first.Value.Items);
        while (rows.Count < total)
        {
            var next = await Page(rows.Count, PageSize);
            if (!next.IsOk) return Fail(next);
            if (next.Value!.Total != total || next.Value.Items.Count == 0) return ConfigResult<TrackingTraceReport>.Fail(ConfigStatus.Conflict, "concurrent_change");
            rows.AddRange(next.Value.Items);
        }
        var kept = rows.Where(m => scope.Allowed.Contains(m.WarehouseId)).ToList();
        var subject = first.Value.Subject;
        var partial = kept.Count != rows.Count;
        if (subject.WarehouseId is { } sw && !scope.Allowed.Contains(sw)) { subject = subject with { WarehouseId = null, WarehouseCode = null }; partial = true; }
        return ConfigResult<TrackingTraceReport>.Ok(new TrackingTraceReport(subject, kept, kept.Count, partial));
    }
}
