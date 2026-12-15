namespace Hasm.Infrastructure.Updates;

/// <summary>
/// LB-1 (d), D-175 step 2: the reusable refusal of the OTHER privileged commands while an update is open. A command calls <see cref="Require"/> with the update state directory BEFORE it changes anything; the
/// <c>update.open</c> marker of an update is never taken over, read for content beyond the id, or deleted here (read-only). COMPONENT ONLY: the call sites are Cloud-wired (see <see cref="PendingCommands"/>).
/// </summary>
public static class UpdateOpenMarkerGuard
{
    public const string RefusalCode = "update_in_progress";

    /// <summary>The commands whose guard call is still MISSING (Cloud wires them; each leaves this list in the change that adds its call and its refusal test). A pin test asserts this exact set against Program.cs.</summary>
    public static IReadOnlyList<string> PendingCommands { get; } =
    [
        "grant-company-runtime", "provision-company", "register-company", "backup-company", "backup-run", "backup-replicate", "backup-retention-apply",
        "approval-approve", "backup-destination-retire-approve",
    ];

    /// <summary>True when an <c>update.open</c> marker exists in <paramref name="stateDirectory"/>. A missing directory means no update is open.</summary>
    public static bool IsOpen(string stateDirectory)
    {
        UpdateWorkspace.RequireAbsolute(stateDirectory);
        return File.Exists(Path.Combine(Path.GetFullPath(stateDirectory), UpdateFileSteps.MarkerName));
    }

    /// <summary>The refusal code (<c>update_in_progress</c>) while a marker exists, otherwise null.</summary>
    public static string? Check(string stateDirectory) => IsOpen(stateDirectory) ? RefusalCode : null;

    /// <summary>Throws <see cref="UpdateApplyException"/> <c>update_in_progress</c> while a marker exists; changes nothing.</summary>
    public static void Require(string stateDirectory)
    {
        if (IsOpen(stateDirectory)) throw new UpdateApplyException(RefusalCode);
    }
}
