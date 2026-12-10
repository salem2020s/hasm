namespace Hasm.Infrastructure.Installer;

/// <summary>Reads the DACL snapshot of a directory (the OS slice implements it; tests fake it). Null means it could not be read: fail closed. The interface has no write member on purpose.</summary>
public interface IAclReader
{
    DirectoryAcl? Read(string path);
}

public sealed record ExistingFolderVerdict(bool Proceed, string Code);

/// <summary>
/// Phase 4.5 E4 S1b, Q9 and Q6 contract against pre-created ("squatted") folders. Because ancestors may legitimately let any user create a sibling folder (E2 parity), a user can create <c>%ProgramData%\HASM</c> or one of its
/// area folders BEFORE the installer runs, or in the gap between the inspection and the creation. The contract therefore has three parts:
/// (1) <see cref="Check"/> inspects every folder that ALREADY EXISTS exactly as found, from ONE snapshot (existence, listing and marker bytes are read once, never re-read inside a decision): its owner and DACL must already satisfy
/// <see cref="AclPolicy"/> for that area and its content must be empty or a proven preserved set (the data root may hold only the four area folders, as directories, spelled exactly in lower case; logs rely on the ACL gate; config, secrets and data use the Q6 marker rule);
/// otherwise the install is REFUSED and the folder is never re-owned, re-permissioned, emptied, renamed or deleted.
/// (2) A folder found absent is created with EXCLUSIVE (create-new) semantics: <see cref="PreservationRules.Decide"/> allows a Create only when the caller states <see cref="PathFacts.ExclusiveCreate"/>, so a folder that appeared meanwhile makes the creation fail instead of being adopted.
/// (3) Right after creating a folder the installer calls <see cref="VerifyCreated"/>: the folder must exist, be empty, and already carry exactly the planned owner and ACL (the plan is applied atomically with the creation by the OS slice, or the folder is refused); only then may anything be written into it.
/// Pure: probes in, verdict out. The exclusive-create call itself and the atomic ACL application are done by the OS slice and are NOT VERIFIED here.
/// </summary>
public static class ExistingFolderGate
{
    private static readonly string[] DataRootNames = [InstallLayout.ConfigName, InstallLayout.SecretsName, InstallLayout.DataName, InstallLayout.LogsName];

    public static ExistingFolderVerdict Check(LayoutArea area, InstallLayout layout, IExistingAreaProbe probe, IAclReader acls, InstallJournalEvidence? journal)
    {
        RequireGatedArea(area);
        var path = layout.PathOf(area);
        var snapshot = ExistingAreaClassifier.Snapshot(path, probe); // the one and only read of the folder content
        if (snapshot.Exists is null) return Stop("existing_state_unknown");
        if (snapshot.Exists == false) return new(true, "absent_create");

        var acl = acls.Read(path);
        if (acl is null) return Stop("existing_acl_unreadable");
        if (!AclPolicy.Evaluate(area, acl, layout).Compliant) return Stop("existing_untrusted_refused");

        var entries = snapshot.Entries;
        if (entries is null) return Stop("existing_foreign_content");

        switch (area)
        {
            case LayoutArea.DataRoot:
                // only the four area directories, spelled exactly (a case variant is refused: it may be a different folder on a case-sensitive directory), no files, no reparse points
                return entries.All(e => e.IsDirectory && !e.IsReparsePoint && DataRootNames.Contains(e.Name, StringComparer.Ordinal)) ? new(true, "existing_ok") : Stop("existing_foreign_content");
            case LayoutArea.Logs:
                // logs carry no marker (retention is not decided here); the ACL gate above is the protection
                return new(true, "existing_ok");
            default:
                return ExistingAreaClassifier.Classify(area, snapshot, journal) switch
                {
                    ExistingContentOutcome.EmptyReuse => new(true, "existing_empty_reuse"),
                    ExistingContentOutcome.AdoptPreservedSet => new(true, "existing_adopt_preserved_set"),
                    ExistingContentOutcome.RefuseJournalMismatch => Stop("existing_journal_mismatch"),
                    _ => Stop("existing_foreign_content"),
                };
        }
    }

    /// <summary>
    /// The re-run after a creation by this install: the folder must now exist, be empty, and carry an ACL that satisfies the policy for the area (the planned ACL). Anything else (someone else's folder, a weaker ACL, content) refuses and the installer
    /// removes nothing it did not create (rollback rules apply). Call it before the first write into the folder.
    /// </summary>
    public static ExistingFolderVerdict VerifyCreated(LayoutArea area, InstallLayout layout, IExistingAreaProbe probe, IAclReader acls)
    {
        RequireGatedArea(area);
        var path = layout.PathOf(area);
        var snapshot = ExistingAreaClassifier.Snapshot(path, probe);
        if (snapshot.Exists != true) return Stop("created_folder_missing");
        if (snapshot.Entries is not { Count: 0 }) return Stop("created_folder_not_empty");
        var acl = acls.Read(path);
        if (acl is null) return Stop("created_acl_unreadable");
        return AclPolicy.Evaluate(area, acl, layout).Compliant ? new(true, "created_verified") : Stop("created_folder_untrusted");
    }

    private static void RequireGatedArea(LayoutArea area)
    {
        if (area is LayoutArea.Program or LayoutArea.Ancestor) throw new ArgumentOutOfRangeException(nameof(area), "The gate covers the data root and the four preserved areas.");
    }

    private static ExistingFolderVerdict Stop(string code) => new(false, code);
}
