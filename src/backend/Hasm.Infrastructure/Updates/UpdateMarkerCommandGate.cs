namespace Hasm.Infrastructure.Updates;

/// <summary>
/// CLOUD-OPS-1 C01 (REQUEST-001, D-175 step 2): the single call site of <see cref="UpdateOpenMarkerGuard"/> for the admin tool. <c>Hasm.Admin</c> calls <see cref="Evaluate"/> with the command name BEFORE the dispatch of any command (the first statement after the
/// configuration is read), so every command of <see cref="UpdateOpenMarkerGuard.GuardRequired"/> is refused while an update is open and nothing is changed. The update state directory comes from the configuration key <see cref="StateDirectoryKey"/> (written by the installer),
/// never from a free argument. An installation that has no update state configured has no update window to protect; only the activation switch changes that: with <c>Hasm:Update:ApplyEnabled=true</c> a missing state directory refuses (fail closed).
/// </summary>
public static class UpdateMarkerCommandGate
{
    public const string StateDirectoryKey = "Hasm:Update:StateDirectory";
    /// <summary>Set (as <c>Hasm__Update__ChildOf</c>) ONLY by the update's own migrate step on the NEW tool it starts; the value is the update id.</summary>
    public const string ChildOfKey = "Hasm:Update:ChildOf";
    public const string ChildOfEnvironmentName = "Hasm__Update__ChildOf";
    public const string NotConfiguredCode = "update_state_dir_not_configured";
    public const string MismatchCode = "update_state_dir_mismatch";

    /// <summary>
    /// H1 (review of group A): the ONLY two mutating commands the update itself starts as children during its open window (<see cref="UpdateToolMigrator.ArgumentsFor"/>). They are exempt, and only when the child proves it belongs to THIS update: its
    /// <c>ChildOf</c> value equals the id inside the open marker. Any other command, or a different id, is refused as before. This is administrator-level (the same principal could write the marker), not a privilege boundary.
    /// </summary>
    public static IReadOnlyList<string> OwnChildCommands { get; } = ["init-system-db", "migrate-companies"];

    /// <summary>The update commands that take a free <c>--state-dir</c>; M1: it must be the configured directory the gate watches.</summary>
    public static IReadOnlyList<string> StateDirCommands { get; } = ["update-apply", "update-rollback", "update-resume", "update-commit", "update-release"];

    /// <summary>The refusal code for <paramref name="command"/>, or null when it may run. <paramref name="commandStateDirectory"/> is the <c>--state-dir</c> of an update command; <paramref name="childOfUpdateId"/> the <c>ChildOf</c> proof of an update child.</summary>
    public static string? Evaluate(string command, string? configuredStateDirectory, bool applyEnabled, string? childOfUpdateId = null, string? commandStateDirectory = null)
    {
        if (commandStateDirectory is not null && StateDirCommands.Contains(command, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(configuredStateDirectory)) return applyEnabled ? NotConfiguredCode : null;
            if (!SamePath(configuredStateDirectory, commandStateDirectory)) return MismatchCode;                 // M1: the marker must be opened where the gate looks
        }
        if (!UpdateOpenMarkerGuard.GuardRequired.Contains(command, StringComparer.Ordinal)) return null;
        if (string.IsNullOrWhiteSpace(configuredStateDirectory)) return applyEnabled ? NotConfiguredCode : null;
        try
        {
            if (!Path.IsPathFullyQualified(configuredStateDirectory)) return UpdateOpenMarkerGuard.UnreadableCode;
            if (OwnChildCommands.Contains(command, StringComparer.Ordinal) && !string.IsNullOrEmpty(childOfUpdateId) && UpdateOpenMarkerGuard.IsOpen(configuredStateDirectory)
                && string.Equals(ReadMarkerId(configuredStateDirectory), childOfUpdateId, StringComparison.Ordinal)) return null;
            UpdateOpenMarkerGuard.Require(configuredStateDirectory);
            return null;
        }
        catch (UpdateApplyException ex) { return ex.Code; }
    }

    private static string? ReadMarkerId(string stateDirectory)
    {
        try { return File.ReadAllText(Path.Combine(Path.GetFullPath(stateDirectory), UpdateFileSteps.MarkerName)).Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static bool SamePath(string a, string b)
    {
        if (!Path.IsPathFullyQualified(a) || !Path.IsPathFullyQualified(b)) return false;
        static string N(string p) { var f = Path.GetFullPath(p); return f.Length > 1 ? f.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : f; }
        return string.Equals(N(a), N(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
