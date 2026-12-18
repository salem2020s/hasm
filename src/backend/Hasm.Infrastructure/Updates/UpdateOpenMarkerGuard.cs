namespace Hasm.Infrastructure.Updates;

/// <summary>
/// LB-1 (d), D-175 step 2: the reusable refusal of the OTHER privileged commands while an update is open. A command calls <see cref="Require"/> with the update state directory BEFORE it changes anything; the
/// <c>update.open</c> marker of an update is never taken over, read for content beyond the id, or deleted here (read-only). COMPONENT ONLY: the call sites are Cloud-wired (see <see cref="PendingCommands"/>).
/// </summary>
public static class UpdateOpenMarkerGuard
{
    public const string RefusalCode = "update_in_progress";

    public const string UnreadableCode = "update_state_unreadable";

    /// <summary>
    /// H-2/D-1 (D-175: the guard belongs in EVERY mutating command): the classification basis is <c>ApprovalRouting.AdminCommands</c> (every <c>Hasm.Admin</c> command, whether dispatched by a <c>case</c> label or by <c>if (command == ...)</c>; a command
    /// that is not there cannot be run). Three classes cover it EXACTLY, so a new command fails the pin test until classified: <see cref="GuardRequired"/> (mutating, the default), <see cref="ReadOnly"/> (explicit allow-list WITH the stated reason) and
    /// <see cref="UpdateOwn"/> (the update commands, which enforce the marker with their own id).
    /// </summary>
    public static IReadOnlyDictionary<string, string> ReadOnly { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["approval-show"] = "prints a stored request; changes nothing",
        ["audit-verify"] = "read-only verification", ["audit-readiness"] = "no database or audit write and no checkpoint appended; creates the checkpoint directory (owner-only) when ABSENT, writes then deletes one probe file per stream, opens each existing checkpoint file for write WITHOUT writing a byte (the same check every audited write runs) and deletes stale probe files older than one hour; no installation or update state", ["audit-export"] = "no database write (least-privilege reader); writes one NEW owner-only export file, never overwrites",
        ["audit-export-verify"] = "offline verification of an export file; no database", ["audit-copy"] = "copies an export to a NEW file; no database, no installation state",
        ["audit-retention-report"] = "read-only report", ["audit-retention-preview"] = "read-only preview", ["identity-verify"] = "read-only key usage report: no database or audit write, nothing printed but counts and key ids", ["identity-audit-report"] = "no database or audit write; an optional --out writes (with --overwrite replaces) one owner-only report file",
        ["encryption-key-retirement-report"] = "no database or audit write, no key material written; an optional --json writes one owner-only report file", ["backup-retention-preview"] = "no database, nothing written or deleted",
        ["backup-hold-list"] = "reads the hold table; no write, no audit", ["backup-status"] = "read-only status", ["tracking-precheck"] = "read-only queries on the company database; no write, no audit", ["postgres-preflight"] = "read-only preflight",
        ["key-rotation-check"] = "read-only dry run", ["layout-check"] = "read-only installer layout validation", ["support-bundle"] = "writes one NEW diagnostics file; no database, no installation state",
        ["update-status"] = "prints the journal state", ["update-verify"] = "read-only package verifier", ["update-health"] = "read-only health probe: validates configuration and opens the system database; no write",
    };

    /// <summary>The update commands themselves: they enforce the marker with their OWN update id (a foreign marker refuses), so the generic guard does not apply.</summary>
    public static IReadOnlyDictionary<string, string> UpdateOwn { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["migrate-database"] = "runs INSIDE the update window (the marker is open by design) as the new tool's trial migration of an owned hupdt copy; it refuses every other database name itself",
        ["update-resume"] = "own-id marker rule: refuses a foreign marker, resumes only its own journal", ["update-commit"] = "own-id marker rule (RequireOwnMarkerOrNone)", ["update-release"] = "own-id marker rule; removes only its own marker",
        ["update-apply"] = "opens the marker and refuses a foreign one", ["update-rollback"] = "refuses a foreign marker, compensates its own",
    };

    /// <summary>
    /// The mutating commands (the default class): each calls <see cref="Require"/> first. Cloud wires them (REQUEST-001). Includes <c>backup-retention-plan</c> (E-1: it writes system audit event 2014 RetentionEvaluated through the admin connection and anchors the checkpoint, and takes no retention lock; inside an update window that row would be lost by a rename rollback while the checkpoint stays ahead), <c>provision-company</c> (creates and migrates a company database), the key generators (write key files), <c>identity-tag</c> (tags rows) and
    /// <c>update-preflight</c> (D-4: once check 4 is wired it creates and drops <c>hupdt</c> databases; the authoritative trial runs inside the apply, so a preflight during an open update has no purpose).
    /// </summary>
    public static IReadOnlyList<string> GuardRequired { get; } =
    [
        "init-system-db", "migrate-companies", "register-company", "provision-company", "grant-system-runtime", "grant-company-runtime", "grant-company-admin", "grant-first-approver",
        "bootstrap-admin", "bootstrap-second-admin", "mfa-dr-reset", "acknowledge-tracking-quantity-only", "activate-tracking", "identity-tag", "identity-retag", "update-preflight",
        "audit-keygen", "encryption-keygen", "backup-recovery-keygen", "backup-signing-keygen",
        "approval-request", "approval-approve", "approval-request-access", "update-approval-request",
        "emergency-approval-request", "emergency-create", "emergency-activate", "emergency-deactivate", "emergency-rotate",
        "grant-fiscal-approver", "revoke-fiscal-approver", "grant-journal-approver", "revoke-journal-approver", "grant-import-approver", "revoke-import-approver",
        "grant-cash-account-manager", "revoke-cash-account-manager", "grant-cash-account-sensitive-viewer", "revoke-cash-account-sensitive-viewer",
        "grant-commercial-document-closer", "revoke-commercial-document-closer",
        "grant-preset", "revoke-preset", "approval-request-preset",
        "audit-anchor", "backup-company", "trial-restore-company", "drop-trial-restore", "backup-run", "backup-replicate", "backup-replica-verify", "backup-recovery-test",
        "backup-keys", "restore-cutover-request", "restore-cutover-execute", "restore-cutover-resume",
        "backup-destination-retire-request", "backup-destination-retire-approve", "backup-destination-attest", "backup-destination-attest-revoke", "backup-destination-confirm-independence",
        "backup-retention-plan", "backup-retention-apply", "backup-hold-place",
    ];

    /// <summary>The guarded commands that already call <see cref="Require"/> (wired centrally by UpdateMarkerCommandGate).</summary>
    public static IReadOnlyList<string> WiredCommands => GuardRequired;      // C01: the single gate (UpdateMarkerCommandGate) runs before every dispatch in Hasm.Admin

    /// <summary>The guarded commands whose call is still MISSING.</summary>
    public static IReadOnlyList<string> PendingCommands => GuardRequired.Where(c => !WiredCommands.Contains(c)).ToList();

    /// <summary>The file-system reads the guard needs, behind a seam so the inaccessible-path cases are testable without root-dependent permissions.</summary>
    internal interface IStateFileSystem
    {
        bool DirectoryExists(string path);
        bool FileExists(string path);
        /// <summary>The entry NAMES of an existing directory; throws when it cannot be listed.</summary>
        IReadOnlyList<string> EntryNames(string directory);
    }

    private sealed class RealFileSystem : IStateFileSystem
    {
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public IReadOnlyList<string> EntryNames(string directory) => Directory.EnumerateFileSystemEntries(directory).Select(e => Path.GetFileName(e)).ToList();
    }

    /// <summary>
    /// True when an <c>update.open</c> marker exists in <paramref name="stateDirectory"/>. Only a state directory that PROVABLY does not exist means no update is open. FAIL CLOSED (<c>update_state_unreadable</c>, M-4/D-3) when the path is a file, when the directory exists but
    /// cannot be listed, or when it (or an ancestor) is inaccessible: <c>Directory.Exists</c> answers false for a path the caller may not traverse, so absence is proven only by listing the nearest existing ancestor and not finding the next path component in it.
    /// </summary>
    public static bool IsOpen(string stateDirectory) => IsOpen(stateDirectory, new RealFileSystem());

    internal static bool IsOpen(string stateDirectory, IStateFileSystem fs)
    {
        UpdateWorkspace.RequireAbsolute(stateDirectory);
        var full = Path.GetFullPath(stateDirectory);
        try
        {
            if (fs.FileExists(full)) throw new UpdateApplyException(UnreadableCode);          // the state path is not a directory
            if (!fs.DirectoryExists(full))
            {
                // prove absence: find the nearest existing ancestor and the next component below it
                var child = full; var parent = Path.GetDirectoryName(child);
                while (parent is not null && !fs.DirectoryExists(parent)) { child = parent; parent = Path.GetDirectoryName(child); }
                if (parent is null) throw new UpdateApplyException(UnreadableCode);                  // E-4: no existing ancestor (an absent or inaccessible drive or share root) proves nothing: fail closed
                if (fs.EntryNames(parent).Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase)) throw new UpdateApplyException(UnreadableCode);   // it exists but is inaccessible
                return false;
            }
            _ = fs.EntryNames(full);                                                               // surfaces an unreadable directory
            return fs.FileExists(Path.Combine(full, UpdateFileSteps.MarkerName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdateApplyException(UnreadableCode); }
    }

    /// <summary>The refusal code (<c>update_in_progress</c>) while a marker exists, otherwise null.</summary>
    public static string? Check(string stateDirectory) => IsOpen(stateDirectory) ? RefusalCode : null;

    /// <summary>Throws <see cref="UpdateApplyException"/> <c>update_in_progress</c> while a marker exists; changes nothing.</summary>
    public static void Require(string stateDirectory)
    {
        if (IsOpen(stateDirectory)) throw new UpdateApplyException(RefusalCode);
    }
}
