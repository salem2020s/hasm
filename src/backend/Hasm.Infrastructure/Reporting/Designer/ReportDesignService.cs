using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Reporting.Designer;

public sealed class ReportDesignerOptions
{
    /// <summary>Rows a design may read from its base report; above it the run is refused (<c>report_too_large</c>), never truncated.</summary>
    public int MaxRows { get; init; } = ReportDesignEngine.DefaultMaxRows;
}

public sealed record DesignRunOutput(ReportDesignHeader Header, ReportDesignVersion Version, ReportDesignBody Body, DesignResult Result, ReportDocument Source);

/// <summary>
/// The designer's use cases. Rules: (1) saving needs <c>design</c>, sharing needs <c>share</c>, running needs <c>run</c>; (2) only the owner edits, shares, unshares or disables a design (nobody else, including an administrator, can
/// change it: no widening); (3) a design owned by someone else is visible only when shared with the company; a foreign company's id is simply not found; (4) every run re-validates the stored body against the CURRENT base
/// definition, verifies the content hash, and then calls the SAME audited producer with the RUNNING user: sharing a design never shares data. (5) Versions are immutable; a design is disabled, never deleted.
/// </summary>
public sealed class ReportDesignService(IReportDesignStore store, IDesignerAccess access, ReportProducerRegistry producers, IReportDesignAudit audit, TimeProvider clock, ReportDesignerOptions? options = null)
{
    private readonly int maxRows = (options ?? new ReportDesignerOptions()).MaxRows;

    private static ConfigResult<T> Fail<T>(ConfigStatus s, string code) => ConfigResult<T>.Fail(s, code);
    private static ConfigResult<T> Denied<T>() => Fail<T>(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> NotFound<T>() => Fail<T>(ConfigStatus.NotFound, "design_not_found");

    private static ConfigResult<T> Invalid<T>(IEnumerable<DesignIssue> issues) => ConfigResult<T>.Invalid([.. issues.Select(i => new FieldError(i.Field, i.Code))]);

    private Task<bool> Holds(Guid user, Guid company, string code, CancellationToken ct) => access.HoldsAsync(user, company, code, ct);

    // ------------------------------------------------------------------------------------------------------------- discovery

    /// <summary>The base reports a design may be built on: the definitions that have a producer (id, titles, parameters, columns). Column keys and parameter names are the complete allow-list.</summary>
    public async Task<ConfigResult<IReadOnlyList<ReportDefinition>>> DiscoverAsync(Guid user, Guid company, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Design, ct) && !await Holds(user, company, ReportDesignerPermissions.Run, ct)) return Denied<IReadOnlyList<ReportDefinition>>();
        return ConfigResult<IReadOnlyList<ReportDefinition>>.Ok([.. OperationalReportDefinitions.Combined.Where(d => producers.Find(d.Id) is not null)]);
    }

    // ------------------------------------------------------------------------------------------------------------- write

    private ConfigResult<(ReportDesignBody Body, string Json, string Hash, ValidatedDesign Checked)> Check(string? bodyJson)
    {
        var body = ReportDesignCodec.TryParse(bodyJson, out var code);
        if (body is null) return Fail<(ReportDesignBody, string, string, ValidatedDesign)>(ConfigStatus.Invalid, code!);
        var issues = ReportDesignValidator.Validate(body, out var checkedDesign);
        if (issues.Count > 0) return Invalid<(ReportDesignBody, string, string, ValidatedDesign)>(issues);
        if (producers.Find(body.BaseDefinitionId) is null) return Fail<(ReportDesignBody, string, string, ValidatedDesign)>(ConfigStatus.Conflict, "design_base_report_unavailable");
        var json = ReportDesignCodec.Canonical(body);
        return ConfigResult<(ReportDesignBody, string, string, ValidatedDesign)>.Ok((body, json, ReportDesignCodec.Sha256(json), checkedDesign!));
    }

    public Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> SaveAsync(Guid user, Guid company, string? bodyJson, CancellationToken ct) => SaveCoreAsync(user, company, bodyJson, false, ct);

    /// <summary>N-9/F6: the same as <see cref="SaveAsync"/> but the new private design exists ONLY disabled (one atomic store call); used by the package import. The Saved and Disabled audit events are appended in that order, like the former two-call import.</summary>
    public Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> SaveDisabledAsync(Guid user, Guid company, string? bodyJson, CancellationToken ct) => SaveCoreAsync(user, company, bodyJson, true, ct);

    private async Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> SaveCoreAsync(Guid user, Guid company, string? bodyJson, bool disabled, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Design, ct)) return Denied<(ReportDesignHeader, ReportDesignVersion)>();
        var c = Check(bodyJson);
        if (!c.IsOk) return new(c.Status, c.Code, default, c.Fields, c.CurrentRevision);
        var (body, json, hash, _) = c.Value;
        var created = await store.CreateAsync(company, user, body, json, hash, clock.GetUtcNow(), ct, disabled);
        await audit.AppendAsync(company, user, DesignAuditKind.Saved, created.Header.Id, 1, ct);
        if (disabled) await audit.AppendAsync(company, user, DesignAuditKind.Disabled, created.Header.Id, 1, ct);
        return ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Ok(created);
    }

    private async Task<ReportDesignHeader?> Visible(Guid user, Guid company, Guid id, CancellationToken ct)
    {
        var h = await store.GetAsync(company, id, ct);
        return h is not null && (h.OwnerUserId == user || h.Visibility == ReportDesignVisibility.Company) ? h : null;
    }

    public async Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> NewVersionAsync(Guid user, Guid company, Guid id, int expectedRevision, string? bodyJson, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Design, ct)) return Denied<(ReportDesignHeader, ReportDesignVersion)>();
        var h = await Visible(user, company, id, ct);
        if (h is null) return NotFound<(ReportDesignHeader, ReportDesignVersion)>();
        if (h.OwnerUserId != user) return Denied<(ReportDesignHeader, ReportDesignVersion)>();
        var c = Check(bodyJson);
        if (!c.IsOk) return new(c.Status, c.Code, default, c.Fields, c.CurrentRevision);
        var (body, json, hash, _) = c.Value;
        if (!string.Equals(body.BaseDefinitionId, h.BaseDefinitionId, StringComparison.Ordinal)) return Fail<(ReportDesignHeader, ReportDesignVersion)>(ConfigStatus.Conflict, "design_base_report_immutable");
        var r = await store.AddVersionAsync(company, id, expectedRevision, body, json, hash, user, clock.GetUtcNow(), ct);
        if (r.IsOk) await audit.AppendAsync(company, user, DesignAuditKind.VersionAdded, id, r.Value.Version.Number, ct);
        return r;
    }

    public async Task<ConfigResult<ReportDesignHeader>> SetSharedAsync(Guid user, Guid company, Guid id, int expectedRevision, bool shared, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Design, ct) || (shared && !await Holds(user, company, ReportDesignerPermissions.Share, ct))) return Denied<ReportDesignHeader>();
        var h = await Visible(user, company, id, ct);
        if (h is null) return NotFound<ReportDesignHeader>();
        if (h.OwnerUserId != user) return Denied<ReportDesignHeader>();
        var r = await store.SetVisibilityAsync(company, id, expectedRevision, shared ? ReportDesignVisibility.Company : ReportDesignVisibility.Private, ct);
        if (r.IsOk) await audit.AppendAsync(company, user, shared ? DesignAuditKind.Shared : DesignAuditKind.Unshared, id, r.Value!.CurrentVersion, ct);
        return r;
    }

    public async Task<ConfigResult<ReportDesignHeader>> SetDisabledAsync(Guid user, Guid company, Guid id, int expectedRevision, bool disabled, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Design, ct)) return Denied<ReportDesignHeader>();
        var h = await Visible(user, company, id, ct);
        if (h is null) return NotFound<ReportDesignHeader>();
        if (h.OwnerUserId != user) return Denied<ReportDesignHeader>();
        var r = await store.SetDisabledAsync(company, id, expectedRevision, disabled, ct);
        if (r.IsOk) await audit.AppendAsync(company, user, disabled ? DesignAuditKind.Disabled : DesignAuditKind.Enabled, id, r.Value!.CurrentVersion, ct);
        return r;
    }

    // ------------------------------------------------------------------------------------------------------------- read

    public async Task<ConfigResult<IReadOnlyList<ReportDesignHeader>>> ListAsync(Guid user, Guid company, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Design, ct) && !await Holds(user, company, ReportDesignerPermissions.Run, ct)) return Denied<IReadOnlyList<ReportDesignHeader>>();
        var all = await store.ListAsync(company, ct);
        return ConfigResult<IReadOnlyList<ReportDesignHeader>>.Ok([.. all.Where(h => h.OwnerUserId == user || h.Visibility == ReportDesignVisibility.Company)]);
    }

    public async Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> GetAsync(Guid user, Guid company, Guid id, int? version, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Design, ct) && !await Holds(user, company, ReportDesignerPermissions.Run, ct)) return Denied<(ReportDesignHeader, ReportDesignVersion)>();
        var h = await Visible(user, company, id, ct);
        if (h is null) return NotFound<(ReportDesignHeader, ReportDesignVersion)>();
        var v = await store.GetVersionAsync(company, id, version, ct);
        return v is null ? Fail<(ReportDesignHeader, ReportDesignVersion)>(ConfigStatus.NotFound, "design_version_not_found") : ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Ok((h, v));
    }

    // ------------------------------------------------------------------------------------------------------------- run

    /// <summary>
    /// Runs a design for the calling user. The caller must hold <c>run</c>; the stored body is hash-checked and re-validated against the current base definition (a stale or edited design fails closed with a named code);
    /// the producer of the base report authorizes the user and produces the rows; the engine post-processes them in memory. The returned <see cref="DesignRunOutput.Source"/> is disposed by the caller.
    /// </summary>
    public async Task<ConfigResult<DesignRunOutput>> RunAsync(Guid user, Guid company, Guid id, int? version, IReadOnlyDictionary<string, string>? overrides, CancellationToken ct)
    {
        if (!await Holds(user, company, ReportDesignerPermissions.Run, ct)) return Denied<DesignRunOutput>();
        var h = await Visible(user, company, id, ct);
        if (h is null) return NotFound<DesignRunOutput>();
        if (h.Disabled) return Fail<DesignRunOutput>(ConfigStatus.Conflict, "design_disabled");
        var v = await store.GetVersionAsync(company, id, version, ct);
        if (v is null) return Fail<DesignRunOutput>(ConfigStatus.NotFound, "design_version_not_found");
        if (!string.Equals(ReportDesignCodec.Sha256(v.BodyJson), v.Sha256, StringComparison.Ordinal)) return Fail<DesignRunOutput>(ConfigStatus.Conflict, "design_corrupt");
        var body = ReportDesignCodec.TryParse(v.BodyJson, out var perr);
        if (body is null) return Fail<DesignRunOutput>(ConfigStatus.Conflict, "design_stale_definition");
        if (ReportDesignValidator.Validate(body, out var checkedDesign).Count > 0 || !string.Equals(body.BaseDefinitionId, h.BaseDefinitionId, StringComparison.Ordinal)) return Fail<DesignRunOutput>(ConfigStatus.Conflict, "design_stale_definition");
        var producer = producers.Find(body.BaseDefinitionId);
        if (producer is null) return Fail<DesignRunOutput>(ConfigStatus.Conflict, "design_base_report_unavailable");

        var merged = new Dictionary<string, string>(body.Filters ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        foreach (var (k, val) in overrides ?? new Dictionary<string, string>()) merged[k] = val;
        var filterIssues = DesignFilters.Validate(checkedDesign!.Definition, merged, true);
        if (filterIssues.Count > 0) return Invalid<DesignRunOutput>(filterIssues);

        var produced = await producer.ProduceAsync(user, company, new DesignFilterValues(merged), ct);
        if (!produced.IsOk) return new(produced.Status, produced.Code, default, produced.Fields, produced.CurrentRevision);
        var doc = produced.Value!;
        try
        {
            var run = await ReportDesignEngine.RunAsync(checkedDesign, doc, maxRows, ct);
            if (!run.IsOk) { await doc.DisposeAsync(); return new(run.Status, run.Code, default, run.Fields, run.CurrentRevision); }
            return ConfigResult<DesignRunOutput>.Ok(new DesignRunOutput(h, v, body, run.Value!, doc));
        }
        catch { await doc.DisposeAsync(); throw; }
    }
}

/// <summary>Turns a design result into the neutral <see cref="ReportDocument"/> the existing CSV, XLSX and PDF renderers and the export gate consume (formula-injection neutralisation is the renderers' own).</summary>
public static class ReportDesignExport
{
    public static ReportDocument ToDocument(DesignRunOutput run)
    {
        var rows = run.Result.Rows;
        var baseDoc = run.Source;
        return new ReportDocument
        {
            ReportId = "design:" + run.Body.BaseDefinitionId,
            TitleAr = run.Body.NameAr,
            TitleEn = run.Body.NameEn,
            BaseCurrency = baseDoc.BaseCurrency,
            Header = [new ReportHeaderLine("التقرير الأساسي", "Base report", baseDoc.TitleEn, baseDoc.TitleAr), new ReportHeaderLine("إصدار التصميم", "Design version", run.Version.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)), .. baseDoc.Header],
            Columns = run.Result.Columns,
            Rows = ct => ToAsync(rows, ct),
            RowCount = rows.Count,
            Notices = baseDoc.Notices,
            OnDispose = () => baseDoc.DisposeAsync(),
            FiltersSummary = $"design={run.Header.Id:N} v={run.Version.Number} base={run.Body.BaseDefinitionId} {baseDoc.FiltersSummary}",
        };
    }

    private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var r in rows) { ct.ThrowIfCancellationRequested(); yield return r; }
        await Task.CompletedTask;
    }
}
