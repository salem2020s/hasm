using System.Text.Json;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// CLOUD-OPS-1 C12 (REQUEST-007): the candidate trust list a committed update installs. The private package copy is deleted at the end of <c>update-apply</c>, so the <c>stage</c> step persists the manifest's trust list (already verified against the installed trust,
/// successor rule included) as <c>update-candidate-trust-&lt;id&gt;.json</c> in the owner-only state directory; <c>update-commit</c> reads it back by the journal's update id. The commit re-checks the successor rule against the installed list, so a tampered file
/// can only be refused (<c>trust_list_regression</c> or <c>trust_list_invalid</c>), never widen trust beyond what a successor of the installed list may be.
/// </summary>
public static class UpdateCandidateTrustFile
{
    public static string NameFor(string updateId) => $"update-candidate-manifest-{updateId}.json";
    public static string SignatureNameFor(string updateId) => $"update-candidate-manifest-{updateId}.json.sig";

    private sealed record Doc(int Version, IReadOnlyList<TrustedUpdateKey> Keys);
    private static JsonSerializerOptions Options => UpdateTrust.StrictOptions;                 // the SAME options the reader uses: the round trip is symmetric by construction

    /// <summary>The trust-file JSON of a trust list (the format <see cref="UpdateTrust.Parse"/> reads); used by the installer.</summary>
    public static byte[] Serialize(UpdateManifestTrust trust) => JsonSerializer.SerializeToUtf8Bytes(new Doc(trust.Version, trust.Keys), Options);

    /// <summary>
    /// M2 (review of group A): the candidate is NOT a free-standing list. The stage step keeps the package's SIGNED manifest bytes and signature (owner-only, atomic); <see cref="Read"/> re-verifies the signature under the INSTALLED trust, so only a list that a
    /// trusted publisher key signed can ever be installed (a tampered file fails <c>signature_invalid</c>/<c>trust_list_invalid</c>; it can neither add a key nor replace one).
    /// </summary>
    public static void Write(string stateDirectory, string updateId, byte[] manifestBytes, byte[] signatureBytes)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        UpdateAtomicFile.Write(Path.Combine(stateDirectory, NameFor(updateId)), manifestBytes, UpdateAtomicFile.Mode.OwnerOnly);
        UpdateAtomicFile.Write(Path.Combine(stateDirectory, SignatureNameFor(updateId)), signatureBytes, UpdateAtomicFile.Mode.OwnerOnly);
    }

    /// <summary>The verified candidate of update <paramref name="updateId"/>; null when no candidate was staged. Any inconsistency (one file missing, bad signature, signer mismatch, signer not valid at creation) refuses.</summary>
    public static UpdateTrust? Read(string stateDirectory, string updateId, UpdateTrust installed, string? boundVersion = null, string? boundBuildDigest = null)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        ArgumentNullException.ThrowIfNull(installed);
        var mp = Path.Combine(stateDirectory, NameFor(updateId)); var sp = Path.Combine(stateDirectory, SignatureNameFor(updateId));
        if (!File.Exists(mp) && !File.Exists(sp)) return null;
        if (!File.Exists(mp) || !File.Exists(sp)) throw new UpdatePackageException("trust_list_invalid");
        var manifestBytes = File.ReadAllBytes(mp);
        var key = installed.Verify(manifestBytes, UpdateSignature.Parse(File.ReadAllBytes(sp)));          // signature BEFORE anything is parsed
        var manifest = UpdatePackageVerifier.ParseManifestBytes(manifestBytes);
        if (manifest.SigningKeyId != key.KeyId) throw new UpdatePackageException("signing_key_mismatch");
        UpdateTrust.EnsureValidAt(key, manifest.CreatedUtc);
        // N2: the candidate must be THIS update's package: its version equals the one the install step recorded in the journal (a different genuinely signed manifest dropped into the state directory is refused)
        if (boundVersion is not null && !string.Equals(manifest.Version, boundVersion, StringComparison.Ordinal)) throw new UpdatePackageException("manifest_not_this_update");
        // R1 N2 (build id): when the install intent carries the build-id digest, a different genuinely signed manifest of the SAME version is refused too
        if (boundBuildDigest is not null && !string.Equals(UpdateCommitWiring.BuildDigest(manifest.BuildId), boundBuildDigest, StringComparison.Ordinal)) throw new UpdatePackageException("manifest_not_this_update");
        return new UpdateTrust(manifest.Trust.Version, manifest.Trust.Keys);
    }

    public static void Delete(string stateDirectory, string updateId)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) return;
        foreach (var n in new[] { NameFor(updateId), SignatureNameFor(updateId) })
            try { File.Delete(Path.Combine(stateDirectory, n)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Atomic, durable file replacement: write a sibling temporary file, flush it to disk, rename over the target (an atomic replace on one volume), flush the directory. A reader sees the old or the new content, never a mixture.</summary>
internal static class UpdateAtomicFile
{
    public enum Mode { OwnerOnly, PreserveExisting }

    /// <summary>L2: a NEW file is owner-only from creation; with <see cref="Mode.PreserveExisting"/> a replacement keeps the mode of the file it replaces (Unix; on Windows the ACL is inherited from the directory, NOT VERIFIED) and is owner-only when none existed.</summary>
    public static void Write(string path, byte[] content, Mode mode = Mode.OwnerOnly)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var fs = new FileStream(temp, UpdateWorkspace.PrivateFile(FileMode.CreateNew, FileAccess.Write, FileShare.None)))
            {
                fs.Write(content);
                fs.Flush(flushToDisk: true);
            }
            if (mode == Mode.PreserveExisting && !OperatingSystem.IsWindows() && File.Exists(full)) File.SetUnixFileMode(temp, File.GetUnixFileMode(full));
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
        UpdateAtomicFile.Write(trustFilePath, bytes, UpdateAtomicFile.Mode.PreserveExisting);
        return Task.CompletedTask;
    }
}

/// <summary>Composition of the commit ports from the installed trust file and the staged candidate; every missing piece is a stable refusal, never a guess.</summary>
public static class UpdateCommitWiring
{
    public const string TrustFileKey = "Hasm:Update:TrustFile";
    public const string TrustFileMissing = "trust_file_not_configured", TrustFileUnreadable = "trust_file_unreadable";

    public static UpdateCommitPorts Build(string stateDirectory, string? installedTrustFile, IUpdateAuditWriter? audit)
    {
        if (string.IsNullOrWhiteSpace(installedTrustFile) || !Path.IsPathFullyQualified(installedTrustFile)) throw new UpdateApplyException(TrustFileMissing);
        var journal = new UpdateApplyJournal(Path.GetFullPath(stateDirectory), createDirectory: false);
        var first = journal.Read().Records.FirstOrDefault() ?? throw new UpdateApplyException("update_journal_empty");
        var id = first.Detail.Split(';')[0].Replace("id=", "", StringComparison.Ordinal);
        if (!UpdateWorkspace.IsSafeId(id)) throw new UpdateJournalException("journal_corrupt");
        byte[] trustBytes;
        try { trustBytes = File.ReadAllBytes(installedTrustFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdateApplyException(TrustFileUnreadable); }        // L-c: ONLY this read maps to the code
        var installed = UpdateTrust.Parse(trustBytes);
        var boundVersion = BoundVersion(journal, id);
        return new UpdateCommitPorts(installed, UpdateCandidateTrustFile.Read(Path.GetFullPath(stateDirectory), id, installed, boundVersion ?? "", BoundBuildDigest(journal)), new UpdateFileTrustInstaller(installedTrustFile), audit);
    }

    /// <summary>The package version the <c>install</c> step recorded in the journal (intent <c>existed=N;version=V</c>); null when no install intent exists.</summary>
    private static string? BoundVersion(UpdateApplyJournal journal, string id)
    {
        var details = journal.Observe().IntentDetails;
        if (!details.TryGetValue("install", out var d)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(d, @"version=(\d{1,9}\.\d{1,9}\.\d{1,9})(;build=[0-9a-f]{64})?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return m.Success ? m.Groups[1].Value : null;
    }

    public const string BuildKey = "build";
    /// <summary>SHA-256 (lower-case hex) of the manifest's build id; the journal never carries the text itself.</summary>
    public static string BuildDigest(string buildId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(buildId ?? ""))).ToLowerInvariant();

    /// <summary>The build-id digest the install intent recorded; null for an intent written before it existed (bound by version only, documented: the engine ships inert, no such journal is in production).</summary>
    private static string? BoundBuildDigest(UpdateApplyJournal journal)
    {
        if (!journal.Observe().IntentDetails.TryGetValue("install", out var d)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(d, @";build=([0-9a-f]{64})$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>N3: as <see cref="Build"/>, but a tampered or inconsistent candidate becomes its specific refusal code, audited as a refused update (best effort), instead of an unhandled exception. Returns the ports or the code.</summary>
    public static async Task<(UpdateCommitPorts? Ports, string? RefusalCode)> TryBuildAsync(string stateDirectory, string? installedTrustFile, IUpdateAuditWriter? audit, string operatorLogin)
    {
        try { return (Build(stateDirectory, installedTrustFile, audit), null); }
        catch (Exception ex) when (ex is UpdatePackageException or UpdateApplyException or UpdateJournalException)
        {
            // R2: the same audited refusal for a missing trust configuration, an empty or unreadable journal and a corrupt journal; the code is the exception's fixed code, never a message or a path
            var code = ex switch { UpdatePackageException p => p.Code, UpdateApplyException a => a.Code, UpdateJournalException j => j.Code, _ => "update_commit_refused" };
            if (audit is not null)
            {
                try { await audit.WriteAsync(UpdateAuditEvents.UpdateRefused, $"command=update-commit;by={operatorLogin};code={code}", CancellationToken.None); }
                catch (Exception) { /* the refusal still stands; the operator sees the code */ }
            }
            return (null, code);
        }
    }
}
