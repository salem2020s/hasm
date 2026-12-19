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
    /// <summary>Creates a new PRIVATE design with its version 1. <paramref name="createDisabled"/> (N-9/F6, default false) makes the design exist ONLY in its disabled state: there is no instant, in any transaction, at which a committed design created this way is enabled (an enabled imported design can never remain after a failed import). A design created disabled starts at revision 2 (creation, then the disable of the same atomic step), exactly the revision the former two-call import produced.</summary>
    Task<(ReportDesignHeader Header, ReportDesignVersion Version)> CreateAsync(Guid companyId, Guid owner, ReportDesignBody body, string canonicalJson, string sha256, DateTimeOffset now, CancellationToken ct, bool createDisabled = false);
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

/// <summary>A write the 0077 candidate's CHECK constraint or trigger would refuse (the database raises an exception; the in-memory store throws this one). <see cref="Rule"/> is a stable rule name, never data.</summary>
public sealed class ReportDesignStoreRuleViolationException(string rule) : InvalidOperationException(rule)
{
    public string Rule { get; } = rule;
}

/// <summary>Rule names of the 0077 report-designer guard (docs/strategy/mig/final/company/0077_company_report_designer.sql.candidate).</summary>
public static class ReportDesignStoreRules
{
    public const string NamesBounds = "names_trimmed_1_120_base_1_200";
    public const string BodyObject = "body_json_object";
    public const string BodySize = "body_2_to_65536_octets";
    public const string SchemaVersionOne = "schema_version_1";
    public const string HashDerived = "body_hash_is_sha256_of_body";
    public const string NeverDeleted = "never_deleted";
    public const string StartsAtOne = "starts_at_revision_1_version_1";
}

/// <summary>
/// In-memory store for tests and local composition; mirrors the 0077 candidate (N2-T2 parity): versions are immutable and numbered contiguously from 1, the current version is always the highest, a version is added to an ENABLED design only (A1),
/// names change only together with a new version (A2), the body is a JSON object of 2..65536 octets with schema version 1 and a database-derivable SHA-256 (A3), names are trimmed 1..120 and the base definition 1..200, the owner, base definition
/// and creation never change, headers are never deleted. NEVER registered in production (the registration code asserts a real store).
/// </summary>
public sealed class InMemoryReportDesignStore : IReportDesignStore
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, ReportDesignHeader> headers = [];
    private readonly Dictionary<Guid, List<ReportDesignVersion>> versions = [];

    private static bool Trimmed(string? s, int max) => s is not null && s == s.Trim() && s.Length >= 1 && s.Length <= max;

    /// <summary>The CHECK/trigger set of the two 0077 tables that concerns one version row and its header names.</summary>
    private static void GuardVersion(ReportDesignBody body, string canonicalJson, string sha256)
    {
        if (!Trimmed(body.NameAr, 120) || !Trimmed(body.NameEn, 120) || !Trimmed(body.BaseDefinitionId, 200)) throw new ReportDesignStoreRuleViolationException(ReportDesignStoreRules.NamesBounds);
        if (body.SchemaVersion != 1) throw new ReportDesignStoreRuleViolationException(ReportDesignStoreRules.SchemaVersionOne);
        var octets = System.Text.Encoding.UTF8.GetByteCount(canonicalJson ?? "");
        if (octets < 2 || octets > 65536) throw new ReportDesignStoreRuleViolationException(ReportDesignStoreRules.BodySize);
        try { using var doc = System.Text.Json.JsonDocument.Parse(canonicalJson!); if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) throw new ReportDesignStoreRuleViolationException(ReportDesignStoreRules.BodyObject); }
        catch (System.Text.Json.JsonException) { throw new ReportDesignStoreRuleViolationException(ReportDesignStoreRules.BodyObject); }
        if (sha256 != ReportDesignCodec.Sha256(canonicalJson!)) throw new ReportDesignStoreRuleViolationException(ReportDesignStoreRules.HashDerived);
    }

    /// <summary>Mirrors the 0077 delete trigger: report designs are never deleted (disable instead).</summary>
    public void Delete(Guid designId) => throw new ReportDesignStoreRuleViolationException(ReportDesignStoreRules.NeverDeleted);

    public Task<(ReportDesignHeader, ReportDesignVersion)> CreateAsync(Guid companyId, Guid owner, ReportDesignBody body, string canonicalJson, string sha256, DateTimeOffset now, CancellationToken ct, bool createDisabled = false)
    {
        lock (gate)
        {
            GuardVersion(body, canonicalJson, sha256);
            var id = Guid.NewGuid();
            var h = new ReportDesignHeader(id, companyId, owner, body.NameAr, body.NameEn, body.BaseDefinitionId, ReportDesignVisibility.Private, createDisabled, 1, createDisabled ? 2 : 1);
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
            // A1: a version is added to an ENABLED design only (the database refuses it; the port answers a stable code like the run path)
            if (h.Disabled) return Task.FromResult(ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Fail(ConfigStatus.Conflict, "design_disabled"));
            GuardVersion(body, canonicalJson, sha256);
            if (!string.Equals(body.BaseDefinitionId, h.BaseDefinitionId, StringComparison.Ordinal)) throw new ReportDesignStoreRuleViolationException("owner_base_definition_never_change");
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
