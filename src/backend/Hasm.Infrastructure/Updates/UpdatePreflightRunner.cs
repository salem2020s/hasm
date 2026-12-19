using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;

namespace Hasm.Infrastructure.Updates;

/// <summary>Everything the live preflight reads, as a port (the production adapter wraps the existing read-only readers; tests use fakes). A reader that cannot read returns null (a refusal), never a guess.</summary>
public interface IUpdatePreflightFacts
{
    Task<IReadOnlyList<LiveDatabaseFacts>> ReadLiveFactsAsync(CancellationToken ct);
    Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(CancellationToken ct);
    /// <summary>The runtime roles' attributes (check 6 snapshot); null when unreadable.</summary>
    Task<IReadOnlyList<RoleFacts>?> ReadRuntimeRolesAsync(CancellationToken ct);
    Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(CancellationToken ct);
    long? PayloadBytes(UpdateManifest manifest);
    long? FreeBytes(string directory);
}

/// <summary>Production adapter over the existing read-only readers (<see cref="UpdateLiveFactsReader"/>, <see cref="UpdateLivePreflightReader"/>).</summary>
public sealed class LiveUpdatePreflightFacts(HasmDatabaseOptions options, CompanyRegistry registry) : IUpdatePreflightFacts
{
    public Task<IReadOnlyList<LiveDatabaseFacts>> ReadLiveFactsAsync(CancellationToken ct) => UpdateLiveFactsReader.ReadAsync(options, registry, ct);
    public Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(CancellationToken ct) => UpdateLivePreflightReader.ReadAdminPrivilegesAsync(options.BuildSystemConnectionString(admin: true), options.BuildRoleAdminConnectionString(), ct);
    public async Task<IReadOnlyList<RoleFacts>?> ReadRuntimeRolesAsync(CancellationToken ct)
    {
        var names = await UpdateLivePreflightReader.RuntimeRoleNamesAsync(options, registry, ct);
        return await UpdateLivePreflightReader.ReadRolesAsync(options.BuildRoleAdminConnectionString(), names, ct);
    }
    public Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(CancellationToken ct) => UpdateLivePreflightReader.ReadDatabaseSizesAsync(options, registry, ct);
    public long? PayloadBytes(UpdateManifest manifest) => UpdateLivePreflightReader.PayloadBytes(manifest);
    public long? FreeBytes(string directory) => UpdateLivePreflightReader.FreeBytes(directory);
}

/// <param name="Findings">Every refusal, in check order; empty when the preflight passed.</param>
/// <param name="SpaceChecked">False when no install directory was stated (check 7 not run; the apply step refuses that case).</param>
/// <param name="RolesBefore">The role snapshot read for check 6 (input of the trial-migration comparison, slice a).</param>
public sealed record UpdatePreflightRunResult(IReadOnlyList<UpdatePreflightFinding> Findings, bool SpaceChecked, IReadOnlyList<RoleFacts>? RolesBefore, int LiveDatabases = 0)
{
    public bool Ok => Findings.Count == 0;
}

/// <summary>
/// LB-1 (b): the composition of preflight checks 3, 5, 6 (snapshot) and 7 (D-173), extracted from the inline <c>update-preflight</c> command so that the SAME code runs standalone and again inside the apply (D-175 step 1).
/// Read-only, changes nothing. An unreadable fact is a finding, never a pass. The standalone command and <see cref="UpdatePreflightSteps"/> must call this; Cloud rewires the command (REQUEST-003).
/// </summary>
public static class UpdatePreflightRunner
{
    public static async Task<UpdatePreflightRunResult> RunAsync(IUpdatePreflightFacts facts, UpdateManifest manifest, string? installDirectory, string? databaseSpaceAcknowledgement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(facts); ArgumentNullException.ThrowIfNull(manifest);
        var findings = new List<UpdatePreflightFinding>();
        var live = await facts.ReadLiveFactsAsync(ct);
        findings.AddRange(UpdateJournalPreflight.Evaluate(manifest, live).Findings);                                   // check 3
        findings.AddRange(UpdateAdminPrivilegeCheck.Evaluate(await facts.ReadAdminPrivilegesAsync(ct)).Findings);       // check 5 (database part)
        var roles = await facts.ReadRuntimeRolesAsync(ct);                                                              // check 6 (snapshot)
        if (roles is null) findings.Add(new("role_snapshot_unreadable", "roles"));
        var spaceRun = installDirectory is not null;
        if (spaceRun)                                                                                                   // check 7
        {
            var sizes = await facts.ReadDatabaseSizesAsync(ct);
            var payload = facts.PayloadBytes(manifest);
            var free = facts.FreeBytes(installDirectory!);
            var space = sizes is null || payload is null || free is null ? null : new SpaceFacts(sizes, payload.Value, free.Value, null, databaseSpaceAcknowledgement);
            findings.AddRange(UpdateSpaceCheck.Evaluate(space).Findings);
        }
        return new UpdatePreflightRunResult(findings, spaceRun, roles, live.Count);
    }
}

/// <summary>The apply-time re-run (D-175 step 1): a step after <c>stage</c> that repeats the preflight against the staged manifest and refuses with the FIRST finding's code. It changes nothing, so its compensation is a no-op.</summary>
public static class UpdatePreflightSteps
{
    public const string Name = "preflight-rerun";
    public const string FailedCode = "preflight_failed";

    public static IUpdateStep Rerun(IUpdatePreflightFacts facts, string? databaseSpaceAcknowledgement) => new UpdateDelegateStep(Name, _ => "",
        async (c, ct) =>
        {
            var manifest = c.Staging?.Manifest ?? throw new UpdateApplyException("preflight_requires_staged_package");
            var r = await UpdatePreflightRunner.RunAsync(facts, manifest, c.InstallDirectory, databaseSpaceAcknowledgement, ct);
            if (!r.Ok) throw new UpdateApplyException(r.Findings[0].Code);
        },
        (_, _, _) => Task.CompletedTask);
}
