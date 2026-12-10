namespace Hasm.Infrastructure.Installer;

/// <summary>Reads the DACL snapshot of a directory (the OS slice implements it; tests fake it). Null means it could not be read: fail closed. The interface has no write member on purpose.</summary>
public interface IAclReader
{
    DirectoryAcl? Read(string path);
}

public sealed record ExistingFolderVerdict(bool Proceed, string Code);

/// <summary>
/// Phase 4.5 E4 S1b, Q9 and Q6 contract against pre-created ("squatted") folders. Because ancestors may legitimately let any user create a sibling folder (E2 parity), a user can create <c>%ProgramData%\HASM</c> or one of its
/// area folders BEFORE the installer runs. The installer therefore inspects every folder that ALREADY EXISTS exactly as it finds it, before it writes anything into it:
/// the owner and the DACL as found must already satisfy <see cref="AclPolicy"/> for that area, and the content must be empty or a preserved set proven by the marker and journal chain (Q6). Otherwise it REFUSES the install.
/// It never takes ownership of, re-permissions, empties, renames or deletes such a folder (the evidence of the squat stays for the administrator), and it never "repairs" a weaker ACL: <see cref="AclPlan"/> is applied only to folders the installer
/// created itself in the same run. Pure: probes in, verdict out.
/// </summary>
public static class ExistingFolderGate
{
    private static readonly string[] DataRootNames = [InstallLayout.ConfigName, InstallLayout.SecretsName, InstallLayout.DataName, InstallLayout.LogsName];

    public static ExistingFolderVerdict Check(LayoutArea area, InstallLayout layout, IExistingAreaProbe probe, IAclReader acls, InstallJournalEvidence? journal)
    {
        if (area is LayoutArea.Program or LayoutArea.Ancestor) throw new ArgumentOutOfRangeException(nameof(area), "The gate covers the data root and the four preserved areas.");
        var path = layout.PathOf(area);
        var exists = probe.DirectoryExists(path);
        if (exists is null) return Stop("existing_state_unknown");
        if (exists == false) return new(true, "absent_create");

        var acl = acls.Read(path);
        if (acl is null) return Stop("existing_acl_unreadable");
        if (!AclPolicy.Evaluate(area, acl, layout).Compliant) return Stop("existing_untrusted_refused");

        var names = probe.ListEntryNames(path);
        if (names is null) return Stop("existing_foreign_content");

        switch (area)
        {
            case LayoutArea.DataRoot:
                // the data root may hold nothing but the four area directories
                return names.All(n => DataRootNames.Contains(n, StringComparer.OrdinalIgnoreCase)) ? new(true, "existing_ok") : Stop("existing_foreign_content");
            case LayoutArea.Logs:
                // logs carry no marker (retention is not decided here); the ACL gate above is the protection
                return new(true, "existing_ok");
            default:
                return ExistingAreaClassifier.Classify(area, layout, probe, journal) switch
                {
                    ExistingContentOutcome.EmptyReuse => new(true, "existing_empty_reuse"),
                    ExistingContentOutcome.AdoptPreservedSet => new(true, "existing_adopt_preserved_set"),
                    ExistingContentOutcome.RefuseJournalMismatch => Stop("existing_journal_mismatch"),
                    _ => Stop("existing_foreign_content"),
                };
        }
    }

    private static ExistingFolderVerdict Stop(string code) => new(false, code);
}
