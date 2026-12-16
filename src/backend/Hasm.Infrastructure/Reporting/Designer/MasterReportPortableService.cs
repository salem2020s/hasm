using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Reporting.Designer;

public sealed record DesignVersionComparison(Guid DesignId, int FromVersion, int ToVersion, ReportDesignDiffResult Diff);

/// <summary>
/// M-RPT-04/05: portable import/export and version comparison at the SERVICE boundary. It owns no authorization and no store access of its own: every read goes through
/// <see cref="ReportDesignService.GetAsync"/> and every write through <see cref="ReportDesignService.SaveAsync"/>/<see cref="ReportDesignService.NewVersionAsync"/>/<see cref="ReportDesignService.SetDisabledAsync"/>, so
/// permission, ownership, company binding, validation, the content hash, versioning and audit are exactly the existing ones. A package is validated by the B2 <see cref="ReportDesignPackage"/> BEFORE any call that could write.
/// An imported design is created PRIVATE and DISABLED: importing never shares it and never makes it runnable; its owner enables it explicitly after review. INERT: nothing registers or routes it.
/// </summary>
public sealed class MasterReportPortableService(ReportDesignService designs)
{
    public const string PackageRefusedPrefix = "package_";
    public const string DesignCorrupt = "design_corrupt";

    private static ConfigResult<T> Refuse<T>(string code) => ConfigResult<T>.Fail(ConfigStatus.Invalid, code);

    /// <summary>Exports a design version the user may see (design or run permission and visibility are the service's). Nothing is written.</summary>
    public async Task<ConfigResult<string>> ExportAsync(Guid user, Guid company, Guid id, int? version, CancellationToken ct)
    {
        var got = await designs.GetAsync(user, company, id, version, ct);
        if (!got.IsOk) return ConfigResult<string>.Fail(got.Status, got.Code ?? "design_not_found");
        var body = ReportDesignCodec.TryParse(got.Value.Version.BodyJson, out _);
        if (body is null || !string.Equals(ReportDesignCodec.Sha256(got.Value.Version.BodyJson), got.Value.Version.Sha256, StringComparison.Ordinal)) return ConfigResult<string>.Fail(ConfigStatus.Conflict, DesignCorrupt);
        var pkg = ReportDesignPackage.Export(body);
        return pkg.Text is null ? Refuse<string>(pkg.Code ?? ReportDesignPackage.TooLarge) : ConfigResult<string>.Ok(pkg.Text);
    }

    /// <summary>Imports a package as a NEW design (private, disabled). The package is refused with its stable code before any write when it is tampered, oversized, unknown or unsupported.</summary>
    public async Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> ImportAsync(Guid user, Guid company, string? package, CancellationToken ct)
    {
        var imp = ReportDesignPackage.Import(package);
        if (imp.Body is null) return Refuse<(ReportDesignHeader, ReportDesignVersion)>(imp.Code ?? ReportDesignPackage.InvalidJson);
        var saved = await designs.SaveAsync(user, company, ReportDesignCodec.Canonical(imp.Body), ct);
        if (!saved.IsOk) return saved;
        // F6 (OPEN, Cloud dependency): creating the design disabled in ONE store call needs a disabled flag on IReportDesignStore.CreateAsync (protected contract) and the Cloud-owned SqlReportDesignStore. Until then import is
        // two service calls and is NOT atomic: this method never claims atomicity. It retries the disable once against the freshly read revision, and when the design still cannot be disabled it reports the failure with the
        // CREATED design in the result value, so the caller can see exactly which private, still-ENABLED design needs recovery (disable it, or it stays owner-private and runnable only by its owner).
        var off = await designs.SetDisabledAsync(user, company, saved.Value.Header.Id, saved.Value.Header.Revision, true, ct);
        if (!off.IsOk)
        {
            var fresh = await designs.GetAsync(user, company, saved.Value.Header.Id, null, ct);
            if (fresh.IsOk) off = await designs.SetDisabledAsync(user, company, saved.Value.Header.Id, fresh.Value.Header.Revision, true, ct);
        }
        if (off.IsOk) return ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Ok((off.Value!, saved.Value.Version));
        return new(off.Status == ConfigStatus.Ok ? ConfigStatus.Conflict : off.Status, ImportCreatedNotDisabled, saved.Value);
    }

    /// <summary>The package was imported as a new PRIVATE design but could not be disabled (not atomic, F6): the failure result carries the created header/version so the orphan can be found and disabled. Never a clean import.</summary>
    public const string ImportCreatedNotDisabled = "import_created_not_disabled";

    /// <summary>Imports a package as the next version of an existing design the user owns (the service enforces owner, revision fence and the immutable base report).</summary>
    public Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> ImportAsNewVersionAsync(Guid user, Guid company, Guid id, int expectedRevision, string? package, CancellationToken ct)
    {
        var imp = ReportDesignPackage.Import(package);
        return imp.Body is null
            ? Task.FromResult(Refuse<(ReportDesignHeader, ReportDesignVersion)>(imp.Code ?? ReportDesignPackage.InvalidJson))
            : designs.NewVersionAsync(user, company, id, expectedRevision, ReportDesignCodec.Canonical(imp.Body), ct);
    }

    /// <summary>Structural diff of two versions of ONE design that the user may see. A hidden or unknown design is the service's single <c>design_not_found</c>; an absent version is <c>design_version_not_found</c>.</summary>
    public async Task<ConfigResult<DesignVersionComparison>> CompareAsync(Guid user, Guid company, Guid id, int fromVersion, int toVersion, CancellationToken ct)
    {
        if (fromVersion < 1 || toVersion < 1) return Refuse<DesignVersionComparison>("design_version_invalid");
        var a = await designs.GetAsync(user, company, id, fromVersion, ct);
        if (!a.IsOk) return ConfigResult<DesignVersionComparison>.Fail(a.Status, a.Code ?? "design_not_found");
        var b = await designs.GetAsync(user, company, id, toVersion, ct);
        if (!b.IsOk) return ConfigResult<DesignVersionComparison>.Fail(b.Status, b.Code ?? "design_not_found");
        var ba = ReportDesignCodec.TryParse(a.Value.Version.BodyJson, out _); var bb = ReportDesignCodec.TryParse(b.Value.Version.BodyJson, out _);
        if (ba is null || bb is null) return ConfigResult<DesignVersionComparison>.Fail(ConfigStatus.Conflict, DesignCorrupt);
        return ConfigResult<DesignVersionComparison>.Ok(new(id, fromVersion, toVersion, ReportDesignDiff.Diff(ba, bb)));
    }
}
