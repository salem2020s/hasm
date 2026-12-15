using System.Text.Json;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// CLOUD-OPS-1 C12 (REQUEST-007): the candidate trust list a committed update installs. The private package copy is deleted at the end of <c>update-apply</c>, so the <c>stage</c> step persists the manifest's trust list (already verified against the installed trust,
/// successor rule included) as <c>update-candidate-trust-&lt;id&gt;.json</c> in the owner-only state directory; <c>update-commit</c> reads it back by the journal's update id. The commit re-checks the successor rule against the installed list, so a tampered file
/// can only be refused (<c>trust_list_regression</c> or <c>trust_list_invalid</c>), never widen trust beyond what a successor of the installed list may be.
/// </summary>
public static class UpdateCandidateTrustFile
{
    public static string NameFor(string updateId) => $"update-candidate-trust-{updateId}.json";

    private sealed record Doc(int Version, IReadOnlyList<TrustedUpdateKey> Keys);
    private static JsonSerializerOptions Options => UpdateTrust.StrictOptions;                 // the SAME options the reader uses: the round trip is symmetric by construction

    /// <summary>The trust-file JSON of a trust list (the format <see cref="UpdateTrust.Parse"/> reads).</summary>
    public static byte[] Serialize(UpdateManifestTrust trust) => JsonSerializer.SerializeToUtf8Bytes(new Doc(trust.Version, trust.Keys), Options);

    public static void Write(string stateDirectory, string updateId, UpdateManifestTrust trust)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        UpdateAtomicFile.Write(Path.Combine(stateDirectory, NameFor(updateId)), Serialize(trust));
    }

    /// <summary>The candidate of update <paramref name="updateId"/>; null when the file does not exist (a package that carried none was never staged by this version).</summary>
    public static UpdateTrust? Read(string stateDirectory, string updateId)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        var path = Path.Combine(stateDirectory, NameFor(updateId));
        return File.Exists(path) ? UpdateTrust.Parse(File.ReadAllBytes(path)) : null;
    }

    public static void Delete(string stateDirectory, string updateId)
    {
        if (UpdateWorkspace.IsSafeId(updateId)) { try { File.Delete(Path.Combine(stateDirectory, NameFor(updateId))); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }
}

/// <summary>Atomic, durable file replacement: write a sibling temporary file, flush it to disk, rename over the target (an atomic replace on one volume), flush the directory. A reader sees the old or the new content, never a mixture.</summary>
internal static class UpdateAtomicFile
{
    public static void Write(string path, byte[] content)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(content);
                fs.Flush(flushToDisk: true);
            }
            File.Move(temp, full, overwrite: true);
            UpdateRoleSnapshotFile.FlushDirectory(dir);
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }
}

/// <summary>The production <see cref="IUpdateTrustInstaller"/>: atomic and idempotent replacement of the installed trust file by the candidate (an identical file is left untouched). The caller already enforced the successor rule.</summary>
public sealed class UpdateFileTrustInstaller(string trustFilePath) : IUpdateTrustInstaller
{
    public Task InstallAsync(UpdateTrust candidate, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var bytes = UpdateCandidateTrustFile.Serialize(new UpdateManifestTrust(candidate.Version, [.. candidate.Entries]));
        UpdateTrust.Parse(bytes);                                                                                  // never write a list the reader would refuse
        if (File.Exists(trustFilePath) && File.ReadAllBytes(trustFilePath).AsSpan().SequenceEqual(bytes)) return Task.CompletedTask;      // idempotent re-run
        UpdateAtomicFile.Write(trustFilePath, bytes);
        return Task.CompletedTask;
    }
}

/// <summary>Composition of the commit ports from the installed trust file and the staged candidate; every missing piece is a stable refusal, never a guess.</summary>
public static class UpdateCommitWiring
{
    public const string TrustFileKey = "Hasm:Update:TrustFile";
    public const string TrustFileMissing = "trust_file_not_configured";

    public static UpdateCommitPorts Build(string stateDirectory, string? installedTrustFile, IUpdateAuditWriter? audit)
    {
        if (string.IsNullOrWhiteSpace(installedTrustFile) || !Path.IsPathFullyQualified(installedTrustFile)) throw new UpdateApplyException(TrustFileMissing);
        var journal = new UpdateApplyJournal(Path.GetFullPath(stateDirectory), createDirectory: false);
        var first = journal.Read().Records.FirstOrDefault() ?? throw new UpdateApplyException("update_journal_empty");
        var id = first.Detail.Split(';')[0].Replace("id=", "", StringComparison.Ordinal);
        if (!UpdateWorkspace.IsSafeId(id)) throw new UpdateJournalException("journal_corrupt");
        var installed = UpdateTrust.Parse(File.ReadAllBytes(installedTrustFile));
        return new UpdateCommitPorts(installed, UpdateCandidateTrustFile.Read(Path.GetFullPath(stateDirectory), id), new UpdateFileTrustInstaller(installedTrustFile), audit);
    }
}
