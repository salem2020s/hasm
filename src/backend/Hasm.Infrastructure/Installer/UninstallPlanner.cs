namespace Hasm.Infrastructure.Installer;

/// <summary>One entry found under the program root by the OS probe (plain data; no defaults on the facts: unknown is null and refuses).</summary>
public sealed record ProgramEntry(string Path, bool? IsDirectory, bool? IsReparsePoint, bool? AncestorReparsePoint);

public enum UninstallActionKind { StopService = 0, UnregisterService, RemoveProgramFile, RemoveProgramDirectory }

public sealed record UninstallAction(UninstallActionKind Kind, string? Path);

/// <summary>The plan, or the first refusal code. A refused plan has NO actions: nothing is removed when anything is uncertain.</summary>
public sealed record UninstallPlan(bool Ok, string Code, IReadOnlyList<UninstallAction> Actions, IReadOnlyList<string> Preserved)
{
    public static UninstallPlan Refused(string code) => new(false, code, [], []);
}

/// <summary>
/// CLOUD-OPS-1 C25 (E11, design sections 5 and 6): the safe-uninstall PLAN and its executor. Uninstall removes the PROGRAM tree and the service registration and nothing else: config, secrets, data, logs, every database, attachments, the key ring,
/// licence/activation material and recovery material are preserved (listed in <see cref="UninstallPlan.Preserved"/> as proof). Every path goes through <see cref="PreservationRules.Decide"/> (Uninstall, Remove) when the plan is BUILT and again immediately before it
/// is EXECUTED; any denial (a path in a preserved area, outside the layout, a reparse point on the leaf or an ancestor, unknown facts) refuses the WHOLE plan at PLAN time, before anything is touched. At EXECUTION the executor re-checks each action with freshly probed facts and STOPS at the first refusal or failure: earlier program files (and the service) are then already removed, never preserved data. Files go first, then directories deepest first, then the program root; the
/// service is stopped and unregistered before the files. There is no input that authorises removing preserved data. Running it on a real Windows host (service control, locked files, the program directory) is NOT VERIFIED.
/// </summary>
public static class UninstallPlanner
{
    public static UninstallPlan Build(InstallLayout layout, IReadOnlyList<ProgramEntry> entries, bool serviceRegistered)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(entries);
        var files = new List<ProgramEntry>(); var dirs = new List<ProgramEntry>();
        foreach (var e in entries)
        {
            var d = DecideRemove(layout, e);
            if (!d.Allowed) return UninstallPlan.Refused("uninstall_refused_" + d.Code);
            (e.IsDirectory == true ? dirs : files).Add(e);
        }
        var actions = new List<UninstallAction>();
        if (serviceRegistered) { actions.Add(new(UninstallActionKind.StopService, null)); actions.Add(new(UninstallActionKind.UnregisterService, null)); }
        actions.AddRange(files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Select(f => new UninstallAction(UninstallActionKind.RemoveProgramFile, f.Path)));
        actions.AddRange(dirs.OrderByDescending(x => x.Path.Count(c => c == '\\')).ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase).Select(x => new UninstallAction(UninstallActionKind.RemoveProgramDirectory, x.Path)));
        var root = new ProgramEntry(layout.ProgramRoot, true, false, false);
        if (!dirs.Any(x => WindowsPathRules.IsSame(x.Path, layout.ProgramRoot)))
        {
            var d = DecideRemove(layout, root);
            if (!d.Allowed) return UninstallPlan.Refused("uninstall_refused_" + d.Code);
            actions.Add(new(UninstallActionKind.RemoveProgramDirectory, layout.ProgramRoot));
        }
        var preserved = new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs }.Select(a => layout.PathOf(a)).ToList();
        return new(true, "uninstall_plan_ready", actions, preserved);
    }

    internal static PreservationDecision DecideRemove(InstallLayout layout, ProgramEntry e) =>
        PreservationRules.Decide(layout, InstallOperation.Uninstall, PathAction.Remove, e.Path, new PathFacts(e.IsDirectory, e.IsReparsePoint, CreatedByThisRun: false, IsEmptyDirectory: false, e.AncestorReparsePoint));
}

/// <summary>The OS operations of an uninstall; implemented by the OS slice, faked in tests. The file operations act on the named path only (no recursion).</summary>
public interface IUninstallOps
{
    void StopService();
    void UnregisterService();
    void DeleteFile(string path);
    void DeleteEmptyDirectory(string path);
    /// <summary>L3: probes the CURRENT reparse facts of the path (leaf, any ancestor) just before it is removed; null means unknown and refuses.</summary>
    (bool? IsReparsePoint, bool? AncestorReparsePoint) ProbeReparse(string path);
}

public sealed record UninstallResult(bool Ok, string Code, int Done);

public static class UninstallExecutor
{
    /// <summary>Executes a prepared plan. Each file or directory action re-checks the preservation rules first; a re-check failure stops at once (what was removed is program files only).</summary>
    public static UninstallResult Run(InstallLayout layout, UninstallPlan plan, IUninstallOps ops)
    {
        ArgumentNullException.ThrowIfNull(layout); ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(ops);
        if (!plan.Ok) return new(false, plan.Code, 0);
        var done = 0;
        foreach (var a in plan.Actions)
        {
            try
            {
                switch (a.Kind)
                {
                    case UninstallActionKind.StopService: ops.StopService(); break;
                    case UninstallActionKind.UnregisterService: ops.UnregisterService(); break;
                    case UninstallActionKind.RemoveProgramFile:
                    case UninstallActionKind.RemoveProgramDirectory:
                    {
                        var isDir = a.Kind == UninstallActionKind.RemoveProgramDirectory;
                        if (a.Path is null) return new(false, "uninstall_recheck_refused", done);
                        var (reparse, ancestor) = ops.ProbeReparse(a.Path);        // re-probed now: a junction introduced after planning is refused
                        if (!UninstallPlanner.DecideRemove(layout, new ProgramEntry(a.Path, isDir, reparse, ancestor)).Allowed) return new(false, "uninstall_recheck_refused", done);
                        if (isDir) ops.DeleteEmptyDirectory(a.Path); else ops.DeleteFile(a.Path);
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return new(false, "uninstall_step_failed", done); }
            done++;
        }
        return new(true, "uninstalled_program_only", done);
    }
}
