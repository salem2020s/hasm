namespace Hasm.Infrastructure.Updates;

/// <summary>
/// CLOUD-OPS-1 C01 (REQUEST-001, D-175 step 2): the single call site of <see cref="UpdateOpenMarkerGuard"/> for the admin tool. <c>Hasm.Admin</c> calls <see cref="Evaluate"/> with the command name BEFORE the dispatch of any command (the first statement after the
/// configuration is read), so every command of <see cref="UpdateOpenMarkerGuard.GuardRequired"/> is refused while an update is open and nothing is changed. The update state directory comes from the configuration key <see cref="StateDirectoryKey"/> (written by the installer),
/// never from a free argument. An installation that has no update state configured has no update window to protect; only the activation switch changes that: with <c>Hasm:Update:ApplyEnabled=true</c> a missing state directory refuses (fail closed).
/// </summary>
public static class UpdateMarkerCommandGate
{
    public const string StateDirectoryKey = "Hasm:Update:StateDirectory";
    public const string NotConfiguredCode = "update_state_dir_not_configured";

    /// <summary>The refusal code for <paramref name="command"/>, or null when it may run. Read-only and update-own commands never refuse here. Throws nothing: an unreadable state directory is the refusal <c>update_state_unreadable</c>.</summary>
    public static string? Evaluate(string command, string? configuredStateDirectory, bool applyEnabled)
    {
        if (!UpdateOpenMarkerGuard.GuardRequired.Contains(command, StringComparer.Ordinal)) return null;
        if (string.IsNullOrWhiteSpace(configuredStateDirectory)) return applyEnabled ? NotConfiguredCode : null;
        try
        {
            if (!Path.IsPathFullyQualified(configuredStateDirectory)) return UpdateOpenMarkerGuard.UnreadableCode;
            UpdateOpenMarkerGuard.Require(configuredStateDirectory);
            return null;
        }
        catch (UpdateApplyException ex) { return ex.Code; }
    }
}
