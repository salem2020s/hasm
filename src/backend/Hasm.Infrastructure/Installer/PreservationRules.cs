namespace Hasm.Infrastructure.Installer;

public enum InstallOperation { FreshInstall = 0, Upgrade, Repair, Uninstall, FailedInstallRollback }

public enum PathAction { Create = 0, Overwrite, Remove }

/// <summary>
/// What an OS probe observed about the path (plain data). There are NO defaults: a fact that could not be determined is passed as null and the decision is refused (fail closed).
/// <see cref="AncestorReparsePoint"/>: any directory between the layout root and the path (inclusive of the root's own ancestors) is a junction or symbolic link. The installer must additionally act by handle opened without
/// reparse traversal (a probe followed by a path-based delete is open to a time-of-check/time-of-use swap); this pure function cannot enforce that.
/// </summary>
public sealed record PathFacts(bool? IsDirectory, bool? IsReparsePoint, bool CreatedByThisRun, bool IsEmptyDirectory, bool? AncestorReparsePoint);

public sealed record PreservationDecision(bool Allowed, string Code);

/// <summary>What an existing <c>data\</c> or <c>secrets\</c> directory contains, as observed by the caller. The marker format is not defined by the design (PENDING owner question): the helper only consumes the verdict.</summary>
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
        // Unknown probe facts fail closed. The leaf's own reparse flag is only meaningful for something that exists, so a Create may leave it unknown but never true.
        if (facts.IsDirectory is null || facts.AncestorReparsePoint is null || (action != PathAction.Create && facts.IsReparsePoint is null)) return Deny("facts_unknown");
        if (facts.AncestorReparsePoint == true) return Deny("ancestor_reparse_point");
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
            // The data root (the directory that holds the preserved areas) may only be created, by a fresh install; it is never removed, overwritten or rolled back (it may hold a preserved set).
            return action == PathAction.Create && operation == InstallOperation.FreshInstall && facts.IsDirectory == true && WindowsPathRules.IsSame(layout.DataRoot, p)
                ? Allow("create_data_root")
                : Deny("contains_preserved_area");
        }
        if (!inProgram && containsProgram && !WindowsPathRules.IsSame(p, layout.ProgramRoot)) return Deny("contains_program_root"); // an ancestor of the program root is shared (for example Program Files)

        if (inPreserved)
        {
            // Only one write is ever allowed in a preserved area: creating the area directory itself on a fresh install, and removing it again on a rollback when this run created it and it is still empty.
            var isAreaRoot = preservedAreas.Any(a => WindowsPathRules.IsSame(layout.PathOf(a), p));
            if (action == PathAction.Create)
                return operation == InstallOperation.FreshInstall && isAreaRoot && facts.IsDirectory == true ? Allow("create_area_directory") : Deny("preserved_area_write");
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
        if (area is not (LayoutArea.Data or LayoutArea.Secrets)) return ExistingContentOutcome.NotApplicable;
        if (!facts.Exists) return ExistingContentOutcome.Absent;
        if (facts.EntryCount < 0) return ExistingContentOutcome.RefuseForeignContent;
        if (facts.EntryCount == 0) return ExistingContentOutcome.EmptyReuse;
        if (!facts.HasPreservedSetMarker || !facts.MarkerValid) return ExistingContentOutcome.RefuseForeignContent;
        return facts.JournalMatches == true ? ExistingContentOutcome.AdoptPreservedSet : ExistingContentOutcome.RefuseJournalMismatch;
    }

    private static PreservationDecision Allow(string code) => new(true, code);
    private static PreservationDecision Deny(string code) => new(false, code);
}
