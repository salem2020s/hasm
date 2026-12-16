namespace Hasm.Infrastructure.Updates;

/// <summary>
/// CLOUD-OPS-1 C02 (REQUEST-001 delta-3 F-2): the call site of <see cref="UpdateOutputPathGuard"/> for the admin tool. <c>Hasm.Admin</c> evaluates the output path of the five commands that write an operator-chosen file
/// (<see cref="Commands"/>) BEFORE the dispatch, so a path inside the update state directory or the installation tree is refused and nothing is written. The protected roots come from configuration
/// (<see cref="UpdateMarkerCommandGate.StateDirectoryKey"/>, <see cref="InstallDirectoryKey"/>), never from an argument. Unconfigured installations have no update state to protect, except that with the activation switch on a missing root refuses. Administrator-level
/// safety net, not a privilege boundary; a check-then-use race remains.
/// </summary>
public static class UpdateOutputPathCommandGate
{
    public const string InstallDirectoryKey = "Hasm:Update:InstallDirectory";

    public static IReadOnlyList<string> Commands { get; } = ["support-bundle", "identity-audit-report", "encryption-key-retirement-report", "backup-retention-plan", "audit-export", "audit-copy"];

    /// <summary>L3: commands whose operator path is a DIRECTORY the writer creates a file inside (the final link must be resolved, unlike a file output whose final entry is never followed).</summary>
    public static IReadOnlyList<string> DirectoryOutputs { get; } = ["support-bundle", "audit-copy"];

    /// <summary>Null when the command writes nothing at an operator-chosen path or the path is acceptable; otherwise the stable refusal code.</summary>
    public static string? Evaluate(string command, string? outputPath, string? stateDirectory, string? installDirectory, bool applyEnabled, IOutputPathFileSystem? fs = null)
    {
        if (!Commands.Contains(command, StringComparer.Ordinal) || outputPath is null) return null;
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(stateDirectory)) roots.AddRange(UpdateOutputPathGuard.ProtectedRoots(stateDirectory, installDirectory is { Length: > 0 } ? installDirectory : stateDirectory));
        else if (!string.IsNullOrWhiteSpace(installDirectory)) roots.Add(installDirectory);
        if (roots.Count == 0) return applyEnabled ? UpdateMarkerCommandGate.NotConfiguredCode : null;
        if (string.IsNullOrWhiteSpace(stateDirectory) || string.IsNullOrWhiteSpace(installDirectory)) { if (applyEnabled) return UpdateMarkerCommandGate.NotConfiguredCode; }
        return UpdateOutputPathGuard.Check(outputPath, roots, fs, DirectoryOutputs.Contains(command, StringComparer.Ordinal));
    }
}
