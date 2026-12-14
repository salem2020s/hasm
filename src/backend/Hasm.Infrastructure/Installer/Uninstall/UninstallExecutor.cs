using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Installer.Execution;

namespace Hasm.Infrastructure.Installer.Uninstall;

/// <summary>
/// The ONLY input of an uninstall is the layout: there is no flag, option or field that authorises removing configuration, secrets, data, logs or a database (owner question 6 of the design: explicit data removal is a separate, confirmed administrative step this class never offers).
/// </summary>
public sealed record UninstallRequest(InstallLayout Layout);

public sealed record UninstallResult(bool Success, string Code, string Step, IReadOnlyList<string> Warnings, InstallJournalEntry? JournalHead);

/// <summary>
/// Phase 4.5 E4 execution slice (LW-M12 M-D P2, E11): the preservation-first uninstall, over the same injectable ports as <see cref="InstallExecutor"/>. INERT and Windows-NOT VERIFIED.
/// It removes only the program tree and the service registration. Every path of the program tree is decided by <see cref="PreservationRules.Decide"/> (operation Uninstall) BEFORE anything changes; one refusal (a reparse point, an unknown fact) leaves the system untouched.
/// The program side is then removed atomically: the program root is MOVED ASIDE with one directory rename (the program is gone from its path at that instant or not at all), the service is unregistered (if that fails the tree is moved back), and only then the moved
/// tree is deleted (a leftover is a warning, not a failure: the program path is already gone). Configuration, secrets, data, logs and databases are not enumerated, not probed for removal and never targets; there is no input that could make them so.
/// </summary>
public sealed class UninstallExecutor(InstallPorts ports)
{
    public const string TombstoneSuffix = ".removed";
    public const int MaxEntries = 200000;

    private static string Sha(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    public UninstallResult Run(UninstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var l = request.Layout; var step = "plan"; var warnings = new List<string>();
        InstallJournalEntry? head = null; var begun = false;
        try
        {
            // ---- plan: decide every program path first (read-only) ----
            var root = ports.Files.Probe(l.ProgramRoot) ?? throw new Refuse("facts_unknown");
            var service = ports.Services.Exists(l.ServiceName);
            if (service is null) throw new Refuse("service_state_unknown");
            var tree = new List<(string Path, bool IsDirectory)>();
            if (root.Exists)
            {
                if (!root.IsDirectory) throw new Refuse("program_root_not_directory");
                Enumerate(l, l.ProgramRoot, tree);
                Decide(l, l.ProgramRoot, true);
            }
            else if (service == false) return new UninstallResult(true, "already_uninstalled", step, warnings, null);

            var tomb = l.ProgramRoot + TombstoneSuffix;
            if (root.Exists)
            {
                if (!WindowsPathRules.Validate(tomb).Ok) throw new Refuse("tombstone_path_invalid");
                var t = ports.Files.Probe(tomb) ?? throw new Refuse("facts_unknown");
                if (t.Exists) throw new Refuse("tombstone_exists");
            }

            // ---- journal: begin, then the atomic program side ----
            step = "journal_begin";
            head = Append(l, "uninstall_begin"); begun = true;
            step = "service_stop";
            if (service == true && !ports.Services.Stop(l.ServiceName)) throw new Abort("service_stop_failed");
            var moved = false;
            if (root.Exists)
            {
                step = "move_aside";
                if (!ports.Files.MoveDirectory(l.ProgramRoot, tomb)) throw new Abort("move_aside_failed");
                moved = true;
            }
            step = "service_unregister";
            if (service == true)
            {
                var ok = false;
                try { ok = ports.Services.Unregister(l.ServiceName); } catch (Exception) { /* treated as not unregistered */ }
                if (!ok)
                {
                    if (moved && !ports.Files.MoveDirectory(tomb, l.ProgramRoot)) warnings.Add("restore_failed");
                    throw new Abort("service_unregister_failed");
                }
            }
            step = "journal_done";
            try { head = Append(l, "uninstall_done"); } catch (Exception) { warnings.Add("journal_append_failed"); }

            // ---- cleanup of the moved tree (best effort; decisions were made on the original paths) ----
            step = "cleanup";
            if (moved)
                foreach (var (path, isDir) in tree)
                {
                    var target = tomb + path[l.ProgramRoot.Length..];
                    try { if (!(isDir ? ports.Files.RemoveEmptyDirectory(target) : ports.Files.RemoveFile(target))) warnings.Add("cleanup_incomplete"); }
                    catch (Exception) { warnings.Add("cleanup_incomplete"); }
                }
            return new UninstallResult(true, "uninstalled", step, [.. warnings.Distinct()], head);
        }
        catch (Refuse f) { return new UninstallResult(false, f.Code, step, warnings, null); }
        catch (Abort a)
        {
            if (begun) try { head = Append(l, "uninstall_aborted:" + a.Code); } catch (Exception) { warnings.Add("journal_append_failed"); }
            return new UninstallResult(false, a.Code, step, warnings, head);
        }
        catch (Exception)
        {
            if (begun) try { head = Append(l, "uninstall_aborted:port_exception"); } catch (Exception) { warnings.Add("journal_append_failed"); }
            return new UninstallResult(false, "port_exception", step, warnings, head);
        }
    }

    private sealed class Refuse(string code) : Exception(code) { public string Code { get; } = code; }
    private sealed class Abort(string code) : Exception(code) { public string Code { get; } = code; }

    private void Decide(InstallLayout l, string path, bool isDirectory)
    {
        var f = ports.Files.Probe(path) ?? throw new Refuse("facts_unknown");
        var facts = new PathFacts(f.Exists ? f.IsDirectory : isDirectory, f.IsReparsePoint, false, f.IsEmptyDirectory, ports.Files.AncestorReparsePoint(path));
        var d = PreservationRules.Decide(l, InstallOperation.Uninstall, PathAction.Remove, path, facts);
        if (!d.Allowed) throw new Refuse("refused_" + d.Code);
    }

    /// <summary>Lists the program tree below <paramref name="dir"/> (depth first) and decides every path; children come before their parent so the list is a valid removal order.</summary>
    private void Enumerate(InstallLayout l, string dir, List<(string, bool)> tree)
    {
        var entries = ports.Files.ListEntries(dir) ?? throw new Refuse("listing_unreadable");
        foreach (var e in entries)
        {
            if (tree.Count >= MaxEntries) throw new Refuse("too_many_entries");
            var path = dir + "\\" + e.Name;
            if (e.IsReparsePoint) throw new Refuse("refused_reparse_point");
            if (e.IsDirectory) Enumerate(l, path, tree);
            Decide(l, path, e.IsDirectory);
            tree.Add((path, e.IsDirectory));
        }
        if (WindowsPathRules.IsSame(dir, l.ProgramRoot)) tree.Add((dir, true));
    }

    private InstallJournalEntry Append(InstallLayout l, string kind)
    {
        var entries = ports.Journal.Entries() ?? throw new Abort("journal_unreadable");
        var entry = InstallJournalChain.Next(entries.Count == 0 ? null : entries[^1], Sha($"kind={kind};service={l.ServiceName}"));
        if (!ports.Journal.Append(entry)) throw new Abort("journal_append_failed");
        return entry;
    }
}
