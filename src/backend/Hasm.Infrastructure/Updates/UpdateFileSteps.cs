using System.Text;

namespace Hasm.Infrastructure.Updates;

/// <summary>The active-version pointer: one small file in the installation directory, switched ATOMICALLY (write a temporary file, fsync, rename over the pointer). A reader sees the old or the new version, never a mix or a missing file.</summary>
public static class UpdateActivePointer
{
    public const string FileName = "active-version";

    public static string? Read(string installDirectory)
    {
        var p = Path.Combine(Path.GetFullPath(installDirectory), FileName);
        if (!File.Exists(p)) return null;
        var text = File.ReadAllText(p, Encoding.UTF8).Trim();
        return text.Length is > 0 and <= 32 && text.All(c => c is >= '0' and <= '9' or '.') ? text : throw new UpdateApplyException("pointer_invalid");
    }

    public static void Switch(string installDirectory, string version, string updateId)
    {
        if (version.Length is 0 or > 32 || !version.All(c => c is >= '0' and <= '9' or '.')) throw new UpdateApplyException("pointer_invalid");
        var dir = Path.GetFullPath(installDirectory);
        var target = Path.Combine(dir, FileName);
        var tmp = Path.Combine(dir, $".{FileName}.{updateId}.tmp");
        using (var fs = new FileStream(tmp, UpdateWorkspace.PrivateFile(FileMode.Create, FileAccess.Write, FileShare.None)))
        {
            fs.Write(Encoding.UTF8.GetBytes(version + "\n"));
            fs.Flush(true);
        }
        File.Move(tmp, target, overwrite: true);   // rename(2) / MoveFileEx: atomic replacement
    }

    public static void Clear(string installDirectory)
    {
        var dir = Path.GetFullPath(installDirectory);
        var p = Path.Combine(dir, FileName);
        if (File.Exists(p)) File.Delete(p);
        var tmpGlob = Directory.Exists(dir) ? Directory.GetFiles(dir, $".{FileName}.*.tmp") : [];
        foreach (var t in tmpGlob) File.Delete(t);
    }
}

/// <summary>The concrete file steps of the apply procedure (D-175 steps 1, 6 and the marker of step 2). The database steps are supplied through <see cref="UpdateDelegateStep"/> by the installer phase.</summary>
public static class UpdateFileSteps
{
    public const string MarkerName = "update.open";
    /// <summary>L-7: written into the payload folder BEFORE it is moved to <c>versions/&lt;version&gt;</c>; names the update that created the folder.</summary>
    public const string InstallOwnerMarker = ".hasm-update-id";

    /// <summary><c>update.open</c> marker (D-175 step 2): created new; another update's marker refuses (<c>update_in_progress</c>). Compensation removes it only when it is ours.</summary>
    public static IUpdateStep OpenMarker() => new UpdateDelegateStep("open-marker", c => c.UpdateId,
        (c, _) =>
        {
            var p = Path.Combine(Path.GetFullPath(c.StateDirectory), MarkerName);
            if (File.Exists(p))
            {
                if (File.ReadAllText(p).Trim() == c.UpdateId) return Task.CompletedTask;    // our own marker (resume)
                throw new UpdateApplyException("update_in_progress");
            }
            using var fs = new FileStream(p, UpdateWorkspace.PrivateFile(FileMode.CreateNew, FileAccess.Write, FileShare.None));
            fs.Write(Encoding.UTF8.GetBytes(c.UpdateId + "\n"));
            fs.Flush(true);
            return Task.CompletedTask;
        },
        (c, intent, _) =>
        {
            var p = Path.Combine(Path.GetFullPath(c.StateDirectory), MarkerName);
            if (File.Exists(p) && File.ReadAllText(p).Trim() == intent) File.Delete(p);     // never another update's marker
            return Task.CompletedTask;
        });

    /// <summary>The pre-update backup through the 4.3 abstraction (D-174). No run id, or an exception, refuses the update (nothing has changed yet).</summary>
    public static IUpdateStep PreUpdateBackup(IUpdatePreUpdateBackup backup) => new UpdateDelegateStep("pre-update-backup", _ => "",
        async (c, ct) =>
        {
            var run = await backup.RunAsync(ct);
            if (string.IsNullOrWhiteSpace(run)) throw new UpdateApplyException("backup_failed");
        },
        (_, _, _) => Task.CompletedTask);       // a backup is never deleted by a rollback: it is the recovery point

    /// <summary>Verify, then extract into the private staging folder (path-safe; digests re-checked while writing). Compensation deletes the folder.</summary>
    public static IUpdateStep Stage() => new UpdateDelegateStep("stage", c => c.UpdateId,
        (c, _) =>
        {
            c.Staging = UpdateStaging.Extract(c.PackagePath, c.InstalledTrust, c.Environment, c.StagingRoot, c.UpdateId);
            var (mBytes, sBytes) = UpdatePackageVerifier.ReadSignedManifest(c.PackagePath);
            UpdateCandidateTrustFile.Write(c.StateDirectory, c.UpdateId, mBytes, sBytes);     // C12/M2: the SIGNED manifest is kept; update-commit re-verifies it under the installed trust (the package copy is gone by then)
            return Task.CompletedTask;
        },
        (c, intent, _) => { if (UpdateWorkspace.IsSafeId(intent)) { UpdateWorkspace.DeleteTree(Path.Combine(Path.GetFullPath(c.StagingRoot), intent)); UpdateCandidateTrustFile.Delete(c.StateDirectory, intent); } return Task.CompletedTask; });

    /// <summary>Moves <c>payload/&lt;platform&gt;</c> from staging into <c>versions/&lt;version&gt;</c> (side by side; the previous version stays). An existing target folder refuses (never merged or overwritten).</summary>
    public static IUpdateStep InstallSideBySide() => new UpdateDelegateStep("install", c => ExistsText(c),
        (c, _) =>
        {
            var staging = c.Staging ?? throw new UpdateApplyException("staging_missing");
            var from = Path.Combine(staging.StagingDirectory, "payload", c.Platform);
            var to = TargetOf(c, staging.Manifest.Version);
            if (!Directory.Exists(from)) throw new UpdateApplyException("payload_missing");
            if (Directory.Exists(to) || File.Exists(to)) throw new UpdateApplyException("version_dir_exists");
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.WriteAllText(Path.Combine(from, InstallOwnerMarker), c.UpdateId);      // L-7: the compensation removes the version folder only when it carries THIS update's marker
            Directory.Move(from, to);
            return Task.CompletedTask;
        },
        (c, intent, _) =>
        {
            // delete the version folder only when it did NOT exist before this step (intent "existed=0;version=V", read from the journal so a resumed process needs no memory): a pre-existing folder is never ours to remove
            var m = System.Text.RegularExpressions.Regex.Match(intent, @"^existed=0;version=(\d{1,9}\.\d{1,9}\.\d{1,9})(;build=[0-9a-f]{64})?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (m.Success)
            {
                var target = TargetOf(c, m.Groups[1].Value);
                var marker = Path.Combine(target, InstallOwnerMarker);
                // L-7: a folder created by someone else between the intent and the move (existed=0 was recorded earlier) is never ours: it carries no marker of this update
                if (File.Exists(marker) && File.ReadAllText(marker).Trim() == c.UpdateId) UpdateWorkspace.DeleteTree(target);
            }
            return Task.CompletedTask;
        });

    private static string TargetOf(UpdateRunContext c, string version) => Path.Combine(Path.GetFullPath(c.InstallDirectory), "versions", version);
    private static string ExistsText(UpdateRunContext c)
    {
        var v = (c.Staging ?? throw new UpdateApplyException("staging_missing")).Manifest.Version;
        return $"existed={(Directory.Exists(TargetOf(c, v)) ? "1" : "0")};version={v};{UpdateCommitWiring.BuildKey}={UpdateCommitWiring.BuildDigest(c.Staging!.Manifest.BuildId)}";      // R1 N2: the intent also binds the manifest's build id (as a digest, so no manifest text reaches the journal)
    }

    /// <summary>The atomic switch of the active-version pointer. Intent records the previous value; compensation restores it (or clears the pointer when there was none).</summary>
    public static IUpdateStep SwitchPointer() => new UpdateDelegateStep("switch", c => "prev=" + (UpdateActivePointer.Read(c.InstallDirectory) ?? "-"),
        (c, _) => { UpdateActivePointer.Switch(c.InstallDirectory, (c.Staging ?? throw new UpdateApplyException("staging_missing")).Manifest.Version, c.UpdateId); return Task.CompletedTask; },
        (c, intent, _) =>
        {
            var prev = intent.StartsWith("prev=", StringComparison.Ordinal) ? intent[5..] : "-";
            if (prev == "-") UpdateActivePointer.Clear(c.InstallDirectory); else UpdateActivePointer.Switch(c.InstallDirectory, prev, c.UpdateId);
            return Task.CompletedTask;
        });

    /// <summary>The health check hook (D-175 step 8): a false answer or an exception fails the update. Nothing to undo.</summary>
    public static IUpdateStep HealthCheck(IUpdateHealthCheck check) => new UpdateDelegateStep("health-check", _ => "",
        async (c, ct) => { if (!await check.CheckAsync(c, ct)) throw new UpdateApplyException((check as IUpdateHealthFailureCode)?.FailureCode ?? "health_check_failed"); },
        (_, _, _) => Task.CompletedTask);

    /// <summary>The point of no return (D-176: <c>UpdateApplied</c> is written, then the installation reopens). After this step a failure is forward only.</summary>
    public static IUpdateStep PointOfNoReturn(Func<UpdateRunContext, CancellationToken, Task>? onApplied = null) => new UpdateDelegateStep("applied-marker", _ => "",
        async (c, ct) => { if (onApplied is not null) await onApplied(c, ct); },
        (_, _, _) => Task.CompletedTask, pointOfNoReturn: true);
}
