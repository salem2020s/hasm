namespace Hasm.Infrastructure.Installer;

public enum InstallOperation { FreshInstall = 0, Upgrade, Repair, Uninstall, FailedInstallRollback }

public enum PathAction { Create = 0, Overwrite, Remove }

/// <summary>
/// What an OS probe observed about the path (plain data). There are NO defaults: a fact that could not be determined is passed as null and the decision is refused (fail closed).
/// <see cref="AncestorReparsePoint"/>: any directory between the layout root and the path (inclusive of the root's own ancestors) is a junction or symbolic link. The installer must additionally act by handle opened without
/// reparse traversal (a probe followed by a path-based delete is open to a time-of-check/time-of-use swap); this pure function cannot enforce that.
/// </summary>
/// <remarks>
/// <see cref="ExclusiveCreate"/> (default false = refused): for a Create, the caller states that it will create the path with create-NEW semantics (the operation fails if anything already exists there, including a folder another user created between the
/// inspection and the call, which any user can do inside <c>%ProgramData%</c>), and that it will re-inspect the result with <see cref="ExistingFolderGate.VerifyCreated"/> before writing into it.
/// </remarks>
public sealed record PathFacts(bool? IsDirectory, bool? IsReparsePoint, bool CreatedByThisRun, bool IsEmptyDirectory, bool? AncestorReparsePoint, bool ExclusiveCreate = false);

public sealed record PreservationDecision(bool Allowed, string Code);

/// <summary>What an existing <c>data\</c>, <c>secrets\</c> or <c>config\</c> directory contains, as observed by the caller. The marker format and the journal check are defined by <see cref="PreservedSetMarker"/> and <see cref="InstallJournalChain"/> (Q6); this record only carries their verdict.</summary>
public sealed record ExistingAreaFacts(bool Exists, int EntryCount, bool HasPreservedSetMarker, bool MarkerValid, bool? JournalMatches);

public enum ExistingContentOutcome { NotApplicable = 0, Absent, EmptyReuse, AdoptPreservedSet, RefuseForeignContent, RefuseJournalMismatch }

/// <summary>
/// Phase 4.5 E4 slice S1 (design sections 5 and 6, E10/E11): PURE decision function for what an installer step may touch. Default deny: only the program tree may be replaced or removed;
/// config, secrets, data, logs, databases, attachments, keys, licence/activation material and recovery material are never removed, overwritten or written by the installer. There is no "remove everything" input:
/// explicit data removal is a separate, confirmed administrative step that this helper never authorises (OWNER question 6 of the design).
/// </summary>
public static class PreservationRules
{
    public static PreservationDecision Decide(InstallLayout layout, InstallOperation operation, PathAction action, string path, PathFacts facts)
    {
        var check = WindowsPathRules.Validate(path);
        if (!check.Ok) return Deny("path_invalid");
        // Unknown probe facts fail closed. A Create too must state the leaf is not a reparse point (a planted junction at the target is refused).
        if (facts.IsDirectory is null || facts.AncestorReparsePoint is null || facts.IsReparsePoint is null) return Deny("facts_unknown");
        if (facts.AncestorReparsePoint == true) return Deny("ancestor_reparse_point");
        if (action == PathAction.Create && !facts.ExclusiveCreate) return Deny("create_not_exclusive");
        if (facts.IsReparsePoint == true) return Deny("reparse_point");
        var p = check.Normalized;

        // A path that is, or contains, a preserved area root is never removed or overwritten (this covers the data root and every ancestor, drive roots excluded by validation).
        var preservedAreas = new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs };
        var inPreserved = preservedAreas.Any(a => WindowsPathRules.IsSameOrUnderNormalized(layout.PathOf(a), p));
        var containsPreserved = preservedAreas.Any(a => WindowsPathRules.IsSameOrUnderNormalized(p, layout.PathOf(a)));
        var inProgram = WindowsPathRules.IsSameOrUnderNormalized(layout.ProgramRoot, p);
        var containsProgram = WindowsPathRules.IsSameOrUnderNormalized(p, layout.ProgramRoot);

        if (!inPreserved && !containsPreserved && !inProgram && !containsProgram) return Deny("outside_layout");
        if (containsPreserved && !inPreserved)
        {
            // The data root (the directory that holds the preserved areas) may be created by a fresh install and, Q11(b), removed again by the rollback of a failed install ONLY when this run created it and it is completely empty
            // (every area directory created by this run is already gone); it is never overwritten and never removed by any other operation (it may hold a preserved set).
            if (!WindowsPathRules.IsSame(layout.DataRoot, p) || facts.IsDirectory != true) return Deny("contains_preserved_area");
            if (action == PathAction.Create && operation == InstallOperation.FreshInstall) return Allow("create_data_root");
            if (action == PathAction.Remove && operation == InstallOperation.FailedInstallRollback && facts.CreatedByThisRun && facts.IsEmptyDirectory) return Allow("rollback_empty_data_root_created_by_this_run");
            return Deny("contains_preserved_area");
        }
        if (!inProgram && containsProgram && !WindowsPathRules.IsSame(p, layout.ProgramRoot)) return Deny("contains_program_root"); // an ancestor of the program root is shared (for example Program Files)

        if (inPreserved)
        {
            // Only one write is ever allowed in a preserved area: creating the area directory itself on a fresh install, and removing it again on a rollback when this run created it and it is still empty.
            var isAreaRoot = preservedAreas.Any(a => WindowsPathRules.IsSame(layout.PathOf(a), p));
            if (action == PathAction.Create)
            {
                if (operation != InstallOperation.FreshInstall) return Deny("preserved_area_write");
                if (isAreaRoot) return facts.IsDirectory == true ? Allow("create_area_directory") : Deny("preserved_area_write");
                // Q6 and Q11(c): the only other creations are the closed list of installer-written paths; everything else (keys, credentials, operator files, data) is never written by the installer.
                var listed = InstallerWritablePaths.Find(layout, p);
                return listed is not null && facts.IsDirectory == listed.IsDirectory ? Allow(listed.Code) : Deny("preserved_area_write");
            }
            // Write order of a fresh install (contract, tested by simulation): data root, area directories, ACL plan applied and verified, then the listed paths (placement directory, settings file) and the preserved-set markers LAST (commit point).
            // Rollback runs in the reverse order and may remove a LISTED path only when this run created it (a file, or an empty directory); otherwise a failed install would leave its own marker and block the next install.
            if (action == PathAction.Remove && operation == InstallOperation.FailedInstallRollback && !isAreaRoot && facts.CreatedByThisRun && facts.IsDirectory is not null
                && InstallerWritablePaths.Find(layout, p) is { } listedForRollback && facts.IsDirectory == listedForRollback.IsDirectory && (listedForRollback.IsDirectory ? facts.IsEmptyDirectory : true))
                return Allow("rollback_listed_path_created_by_this_run");
            if (action == PathAction.Remove && operation == InstallOperation.FailedInstallRollback && isAreaRoot && facts.IsDirectory == true && facts.CreatedByThisRun && facts.IsEmptyDirectory)
                return Allow("rollback_empty_directory_created_by_this_run");
            return Deny(operation == InstallOperation.Uninstall ? "uninstall_preserves_data" : "preserved_area");
        }

        // Program tree (or the program root itself).
        return (operation, action) switch
        {
            (InstallOperation.FreshInstall, PathAction.Create) => Allow("program_create"),
            (InstallOperation.Upgrade or InstallOperation.Repair, PathAction.Create or PathAction.Overwrite or PathAction.Remove) => Allow("program_replace"),
            (InstallOperation.Uninstall, PathAction.Remove) => Allow("program_remove"),
            (InstallOperation.FailedInstallRollback, PathAction.Remove) => facts.CreatedByThisRun ? Allow("rollback_created_by_this_run") : Deny("rollback_not_created_by_this_run"),
            _ => Deny("operation_not_allowed"),
        };
    }

    /// <summary>
    /// Classifies existing content of <c>data\</c> or <c>secrets\</c> before a fresh install (design section 5, "foreign content", and rule 5 of section 6). Other areas are not subject to this check by the design.
    /// A recognisable preserved set is adopted only when its journal is positively known to match; unknown fails closed.
    /// </summary>
    public static ExistingContentOutcome ClassifyExisting(LayoutArea area, ExistingAreaFacts facts)
    {
        if (area is not (LayoutArea.Data or LayoutArea.Secrets or LayoutArea.Config)) return ExistingContentOutcome.NotApplicable;
        if (!facts.Exists) return ExistingContentOutcome.Absent;
        if (facts.EntryCount < 0) return ExistingContentOutcome.RefuseForeignContent;
        if (facts.EntryCount == 0) return ExistingContentOutcome.EmptyReuse;
        if (!facts.HasPreservedSetMarker || !facts.MarkerValid) return ExistingContentOutcome.RefuseForeignContent;
        return facts.JournalMatches == true ? ExistingContentOutcome.AdoptPreservedSet : ExistingContentOutcome.RefuseJournalMismatch;
    }

    private static PreservationDecision Allow(string code) => new(true, code);
    private static PreservationDecision Deny(string code) => new(false, code);
}

/// <summary>One path the installer itself may create on a FRESH install (never overwrite, never remove): <see cref="Relative"/> is below the area directory.</summary>
public sealed record InstallerWritablePath(LayoutArea Area, string Relative, bool IsDirectory, string Code);

/// <summary>
/// Phase 4.5 E4 S1b, Q6 and Q11(c): the CLOSED list of paths inside the preserved areas that the installer may create. Config content beyond this list is operator-owned.
/// <c>config\license</c> is the placement-only directory of design section 8 (the installer creates it empty; it never writes entitlement files). <c>config\hasm.settings.json</c> is the one initial non-secret settings file
/// (name is a proposal, PENDING with the owner; content must pass <see cref="SettingsContentGuard"/>). The two markers are the preserved-set markers of <see cref="PreservedSetMarker"/>.
/// </summary>
public static class InstallerWritablePaths
{
    public const string SettingsFileName = "hasm.settings.json";
    public const string LicenseDirectoryName = "license";

    public static IReadOnlyList<InstallerWritablePath> All { get; } =
    [
        new(LayoutArea.Config, LicenseDirectoryName, true, "create_license_placement_directory"),
        new(LayoutArea.Config, SettingsFileName, false, "create_initial_settings_file"),
        new(LayoutArea.Data, PreservedSetMarker.FileName, false, "create_preserved_set_marker"),
        new(LayoutArea.Secrets, PreservedSetMarker.FileName, false, "create_preserved_set_marker"),
        new(LayoutArea.Config, PreservedSetMarker.FileName, false, "create_preserved_set_marker"),
    ];

    public static InstallerWritablePath? Find(InstallLayout layout, string normalizedPath) =>
        All.FirstOrDefault(w => WindowsPathRules.IsSame(layout.PathOf(w.Area) + "\\" + w.Relative, normalizedPath));
}
