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
    /// H-2 (D-175: the guard belongs in EVERY mutating command): the commands that are READ-ONLY and may run while an update is open. Everything else in <c>Hasm.Admin/Program.cs</c> is guarded by default; a pin test parses every
    /// <c>case "&lt;command&gt;"</c> label of Program.cs and requires <see cref="GuardRequired"/> plus this list to cover EXACTLY that set, so a new command fails until it is classified.
    /// </summary>
    public static IReadOnlyList<string> ReadOnly { get; } =
    [
        "approval-show", "audit-verify", "audit-readiness", "audit-export", "audit-retention-report", "audit-retention-preview", "identity-audit-report",
        "encryption-key-retirement-report", "backup-retention-plan", "backup-hold-list", "update-preflight", "tracking-precheck",
    ];

    /// <summary>The mutating commands (the default class): each calls <see cref="Require"/> first. Cloud wires them (REQUEST-001).</summary>
    public static IReadOnlyList<string> GuardRequired { get; } =
    [
        "init-system-db", "migrate-companies", "register-company", "grant-system-runtime", "grant-company-runtime", "grant-company-admin", "grant-first-approver",
        "bootstrap-admin", "bootstrap-second-admin", "mfa-dr-reset", "acknowledge-tracking-quantity-only", "activate-tracking",
        "approval-request", "approval-approve", "approval-request-access", "update-approval-request",
        "emergency-approval-request", "emergency-create", "emergency-activate", "emergency-deactivate", "emergency-rotate",
        "grant-fiscal-approver", "revoke-fiscal-approver", "grant-journal-approver", "revoke-journal-approver", "grant-import-approver", "revoke-import-approver",
        "grant-cash-account-manager", "revoke-cash-account-manager", "grant-cash-account-sensitive-viewer", "revoke-cash-account-sensitive-viewer",
        "grant-commercial-document-closer", "revoke-commercial-document-closer",
        "audit-anchor", "backup-company", "trial-restore-company", "drop-trial-restore", "backup-run", "backup-replicate", "backup-replica-verify", "backup-recovery-test",
        "backup-signing-keygen", "backup-keys", "restore-cutover-request", "restore-cutover-execute", "restore-cutover-resume",
        "backup-destination-retire-request", "backup-destination-retire-approve", "backup-destination-attest", "backup-destination-attest-revoke", "backup-destination-confirm-independence",
        "backup-retention-apply", "backup-hold-place",
    ];

    /// <summary>The guarded commands that already call <see cref="Require"/> (Cloud adds each in the change that wires it and its refusal test).</summary>
    public static IReadOnlyList<string> WiredCommands { get; } = [];

    /// <summary>The guarded commands whose call is still MISSING.</summary>
    public static IReadOnlyList<string> PendingCommands => GuardRequired.Where(c => !WiredCommands.Contains(c)).ToList();

    /// <summary>
    /// True when an <c>update.open</c> marker exists in <paramref name="stateDirectory"/>. A MISSING directory means no update is open; a directory that exists but cannot be read (or is not a directory) FAILS CLOSED
    /// with <c>update_state_unreadable</c> (M-4): an unreadable state is never treated as "no update".
    /// </summary>
    public static bool IsOpen(string stateDirectory)
    {
        UpdateWorkspace.RequireAbsolute(stateDirectory);
        var full = Path.GetFullPath(stateDirectory);
        try
        {
            if (File.Exists(full)) throw new UpdateApplyException(UnreadableCode);          // the state path is not a directory
            if (!Directory.Exists(full)) return false;
            _ = Directory.EnumerateFileSystemEntries(full).FirstOrDefault();                  // surfaces an unreadable directory
            return File.Exists(Path.Combine(full, UpdateFileSteps.MarkerName));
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
