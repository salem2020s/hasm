using System.Diagnostics;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// D-175 step 7: the NEW administrative tool (the one inside <c>versions/&lt;version&gt;</c>) runs the schema migration of ONE target: <c>init-system-db</c> for the system database, <c>migrate-companies --company &lt;id&gt;</c> for a company. The tool gets only the
/// <c>Hasm__*</c> configuration variables of this process plus PATH and SystemRoot (never the whole environment) and a fixed working directory; its output is discarded (never echoed: it could carry a name). Exit code 0 is success, anything else is
/// <c>migration_failed</c>. OPEN (docs/PHASE-4.4.md): the privilege part of <c>grant-company-runtime</c> is NOT run here because that command switches the runtime role to LOGIN, which would end the quiesce window; it needs a no-LOGIN mode first.
/// </summary>
public sealed class UpdateToolMigrator(Func<UpdateRunContext, string>? toolPath = null, TimeSpan? timeout = null) : IUpdateMigrator
{
    private readonly Func<UpdateRunContext, string> path = toolPath ?? DefaultToolPath;
    private readonly TimeSpan limit = timeout ?? TimeSpan.FromHours(2);

    internal static string DefaultToolPath(UpdateRunContext c)
    {
        var version = (c.Staging ?? throw new UpdateApplyException("staging_missing")).Manifest.Version;
        return Path.Combine(Path.GetFullPath(c.InstallDirectory), "versions", version, OperatingSystem.IsWindows() ? "Hasm.Admin.exe" : "Hasm.Admin");
    }

    internal static IReadOnlyList<string> ArgumentsFor(UpdateDbTarget target) => target.Kind == UpdateTargetKind.System
        ? ["init-system-db"]
        : ["migrate-companies", "--company", (target.CompanyId ?? throw new UpdateApplyException(UpdateDbCodes.MigrationFailed)).ToString("D")];

    public async Task MigrateAsync(UpdateRunContext context, UpdateDbTarget target, CancellationToken ct)
    {
        var exe = path(context);
        if (!File.Exists(exe)) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
        // H1: the child proves it belongs to THIS update (its id equals the open marker) so the marker gate lets exactly init-system-db / migrate-companies through
        if (await RunToolForExitCodeAsync(exe, ArgumentsFor(target), limit, ct, new Dictionary<string, string> { [UpdateMarkerCommandGate.ChildOfEnvironmentName] = context.UpdateId }) != 0) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
    }

    /// <summary>Runs the NEW tool with the stated arguments under the minimal environment (<c>Hasm__*</c>, PATH, SystemRoot), output discarded; exit 0 is success, anything else is <c>migration_failed</c>. Shared with <see cref="UpdateTrialToolMigrator"/>.</summary>
    internal static async Task RunToolAsync(string exe, IReadOnlyList<string> arguments, TimeSpan limit, CancellationToken ct)
    {
        if (await RunToolForExitCodeAsync(exe, arguments, limit, ct) != 0) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
    }

    /// <summary>The same minimal-environment run, returning the exit code (a missing executable, a timeout or a start failure is <c>migration_failed</c>); output is discarded, never echoed.</summary>
    internal static async Task<int> RunToolForExitCodeAsync(string exe, IReadOnlyList<string> arguments, TimeSpan limit, CancellationToken ct, IReadOnlyDictionary<string, string>? extraEnvironment = null)
    {
        if (!File.Exists(exe)) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = OperatingSystem.IsWindows() ? Environment.SystemDirectory : "/" };
        foreach (var a in arguments) psi.ArgumentList.Add(a);
        psi.Environment.Clear();
        foreach (var keep in new[] { "PATH", "SystemRoot" }) if (Environment.GetEnvironmentVariable(keep) is { } v) psi.Environment[keep] = v;
        foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            if (e.Key is string k && k.StartsWith("Hasm__", StringComparison.Ordinal) && e.Value is string val) psi.Environment[k] = val;
        psi.Environment.Remove(UpdateMarkerCommandGate.ChildOfEnvironmentName);                      // a proof is never inherited from our own environment; only the explicit extra below
        foreach (var (k, v) in extraEnvironment ?? new Dictionary<string, string>()) psi.Environment[k] = v;
        try
        {
            using var p = Process.Start(psi) ?? throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
            var drain = Task.WhenAll(p.StandardOutput.ReadToEndAsync(ct), p.StandardError.ReadToEndAsync(ct));       // discarded: never echoed
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(limit);
            try { await p.WaitForExitAsync(cts.Token); await drain; }
            catch (OperationCanceledException) { try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } throw new UpdateApplyException(UpdateDbCodes.MigrationFailed); }
            return p.ExitCode;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { throw new UpdateApplyException(UpdateDbCodes.MigrationFailed); }
    }

    internal static string ToolPathOf(UpdateRunContext c) => DefaultToolPath(c);
}
