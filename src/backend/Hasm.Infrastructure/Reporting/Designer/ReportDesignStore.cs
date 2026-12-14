using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Reporting.Designer;

public sealed record ReportDesignHeader(Guid Id, Guid CompanyId, Guid OwnerUserId, string NameAr, string NameEn, string BaseDefinitionId, ReportDesignVisibility Visibility, bool Disabled, int CurrentVersion, int Revision);

/// <summary>An immutable version: INSERT only. The hash is SHA-256 of <see cref="BodyJson"/> (the canonical text).</summary>
public sealed record ReportDesignVersion(Guid DesignId, int Number, int SchemaVersion, string BodyJson, string Sha256, Guid AuthorUserId, DateTimeOffset CreatedAt);

/// <summary>
/// Persistence seam of the designer. EVERY method is scoped by company: an id of another company is simply not found. Versions are append-only, a header only changes visibility, disabled flag, current version and revision
/// (optimistic: a stale expected revision is <c>Conflict</c> with the current revision). The production implementation needs the company migration requested in <c>docs/evidence/lw-m6/P5/MIGRATION-REQUEST-1.md</c>;
/// until it is registered the designer endpoints answer 501 <c>report_designer_not_enabled</c>.
/// </summary>
public interface IReportDesignStore
{
    Task<(ReportDesignHeader Header, ReportDesignVersion Version)> CreateAsync(Guid companyId, Guid owner, ReportDesignBody body, string canonicalJson, string sha256, DateTimeOffset now, CancellationToken ct);
    Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> AddVersionAsync(Guid companyId, Guid designId, int expectedRevision, ReportDesignBody body, string canonicalJson, string sha256, Guid author, DateTimeOffset now, CancellationToken ct);
    Task<ConfigResult<ReportDesignHeader>> SetVisibilityAsync(Guid companyId, Guid designId, int expectedRevision, ReportDesignVisibility visibility, CancellationToken ct);
    Task<ConfigResult<ReportDesignHeader>> SetDisabledAsync(Guid companyId, Guid designId, int expectedRevision, bool disabled, CancellationToken ct);
    Task<ReportDesignHeader?> GetAsync(Guid companyId, Guid designId, CancellationToken ct);
    Task<ReportDesignVersion?> GetVersionAsync(Guid companyId, Guid designId, int? number, CancellationToken ct);
    Task<IReadOnlyList<ReportDesignHeader>> ListAsync(Guid companyId, CancellationToken ct);
    Task<IReadOnlyList<ReportDesignVersion>> ListVersionsAsync(Guid companyId, Guid designId, CancellationToken ct);
}

public enum DesignAuditKind { Saved = 1, VersionAdded = 2, Shared = 3, Unshared = 4, Disabled = 5, Enabled = 6 }

/// <summary>Audit seam for design changes (export audit already exists in <see cref="ReportExportService"/>). Event ids are proposed in NEEDS N-11; the real implementation writes in the store's transaction.</summary>
public interface IReportDesignAudit
{
    Task AppendAsync(Guid companyId, Guid userId, DesignAuditKind kind, Guid designId, int version, CancellationToken ct);
}

/// <summary>Rights of the designer itself (company scope). The base report's own permission is enforced by the producer, never here.</summary>
public interface IDesignerAccess
{
    Task<bool> HoldsAsync(Guid userId, Guid companyId, string code, CancellationToken ct);
}

/// <summary>FOR TESTS ONLY. Never registered in production (the registration code asserts a real store).</summary>
public sealed class InMemoryReportDesignStore : IReportDesignStore
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, ReportDesignHeader> headers = [];
    private readonly Dictionary<Guid, List<ReportDesignVersion>> versions = [];

    public Task<(ReportDesignHeader, ReportDesignVersion)> CreateAsync(Guid companyId, Guid owner, ReportDesignBody body, string canonicalJson, string sha256, DateTimeOffset now, CancellationToken ct)
    {
        lock (gate)
        {
            var id = Guid.NewGuid();
            var h = new ReportDesignHeader(id, companyId, owner, body.NameAr, body.NameEn, body.BaseDefinitionId, ReportDesignVisibility.Private, false, 1, 1);
            var v = new ReportDesignVersion(id, 1, body.SchemaVersion, canonicalJson, sha256, owner, now);
            headers[id] = h; versions[id] = [v];
            return Task.FromResult((h, v));
        }
    }

    public Task<ConfigResult<(ReportDesignHeader, ReportDesignVersion)>> AddVersionAsync(Guid companyId, Guid designId, int expectedRevision, ReportDesignBody body, string canonicalJson, string sha256, Guid author, DateTimeOffset now, CancellationToken ct)
    {
        lock (gate)
        {
            if (!headers.TryGetValue(designId, out var h) || h.CompanyId != companyId) return Task.FromResult(ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Fail(ConfigStatus.NotFound, "design_not_found"));
            if (h.Revision != expectedRevision) return Task.FromResult(ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Fail(ConfigStatus.PreconditionFailed, "stale_revision", h.Revision));
            var n = h.CurrentVersion + 1;
            var v = new ReportDesignVersion(designId, n, body.SchemaVersion, canonicalJson, sha256, author, now);
            versions[designId].Add(v);
            var nh = h with { NameAr = body.NameAr, NameEn = body.NameEn, CurrentVersion = n, Revision = h.Revision + 1 };
            headers[designId] = nh;
            return Task.FromResult(ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Ok((nh, v)));
        }
    }

    private Task<ConfigResult<ReportDesignHeader>> Update(Guid companyId, Guid designId, int expectedRevision, Func<ReportDesignHeader, ReportDesignHeader> change)
    {
        lock (gate)
        {
            if (!headers.TryGetValue(designId, out var h) || h.CompanyId != companyId) return Task.FromResult(ConfigResult<ReportDesignHeader>.Fail(ConfigStatus.NotFound, "design_not_found"));
            if (h.Revision != expectedRevision) return Task.FromResult(ConfigResult<ReportDesignHeader>.Fail(ConfigStatus.PreconditionFailed, "stale_revision", h.Revision));
            var nh = change(h) with { Revision = h.Revision + 1 };
            headers[designId] = nh;
            return Task.FromResult(ConfigResult<ReportDesignHeader>.Ok(nh));
        }
    }

    public Task<ConfigResult<ReportDesignHeader>> SetVisibilityAsync(Guid companyId, Guid designId, int expectedRevision, ReportDesignVisibility visibility, CancellationToken ct) => Update(companyId, designId, expectedRevision, h => h with { Visibility = visibility });
    public Task<ConfigResult<ReportDesignHeader>> SetDisabledAsync(Guid companyId, Guid designId, int expectedRevision, bool disabled, CancellationToken ct) => Update(companyId, designId, expectedRevision, h => h with { Disabled = disabled });

    public Task<ReportDesignHeader?> GetAsync(Guid companyId, Guid designId, CancellationToken ct)
    {
        lock (gate) return Task.FromResult(headers.TryGetValue(designId, out var h) && h.CompanyId == companyId ? h : null);
    }

    public Task<ReportDesignVersion?> GetVersionAsync(Guid companyId, Guid designId, int? number, CancellationToken ct)
    {
        lock (gate)
        {
            if (!headers.TryGetValue(designId, out var h) || h.CompanyId != companyId) return Task.FromResult<ReportDesignVersion?>(null);
            return Task.FromResult(versions[designId].FirstOrDefault(v => v.Number == (number ?? h.CurrentVersion)));
        }
    }

    public Task<IReadOnlyList<ReportDesignHeader>> ListAsync(Guid companyId, CancellationToken ct)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<ReportDesignHeader>>([.. headers.Values.Where(h => h.CompanyId == companyId).OrderBy(h => h.NameEn, StringComparer.Ordinal).ThenBy(h => h.Id)]);
    }

    public Task<IReadOnlyList<ReportDesignVersion>> ListVersionsAsync(Guid companyId, Guid designId, CancellationToken ct)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<ReportDesignVersion>>(headers.TryGetValue(designId, out var h) && h.CompanyId == companyId ? [.. versions[designId]] : []);
    }

    /// <summary>Test hook: replaces a stored body WITHOUT a new hash (simulates a tampered or hand-edited row).</summary>
    public void TamperBody(Guid designId, int number, string json, bool keepHash)
    {
        lock (gate)
        {
            var list = versions[designId]; var i = list.FindIndex(v => v.Number == number);
            list[i] = list[i] with { BodyJson = json, Sha256 = keepHash ? list[i].Sha256 : ReportDesignCodec.Sha256(json) };
        }
    }
}
