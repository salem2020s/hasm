using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Hasm.Infrastructure.Updates;

public enum UpdateTargetKind { System, Company }

/// <summary>One database the update touches. <see cref="Tag"/> is <c>system</c> or the company id (format N): it is the ONLY name that appears in logs, journal step names and audit events. The physical name is never printed.</summary>
public sealed record UpdateDbTarget(string Tag, UpdateTargetKind Kind, string LiveName, Guid? CompanyId, string? RuntimeRole)
{
    public const string SystemTag = "system";
}

/// <summary>Deterministic opaque names of the pre-update copy and of the retained failed database, derived from the update id and the live name, so a resumed process finds them again without any memory (a rollback resumes from the observed state).</summary>
public static class UpdateDbNaming
{
    public static string CopyName(string updateId, string liveName) => Make('c', updateId, liveName);
    public static string RetainedName(string updateId, string liveName) => Make('x', updateId, liveName);
    /// <summary>LB-1 (a): the disposable trial-migration copy of a live database (preflight check 4); a distinct kind letter, so it can never collide with a copy or a retained name.</summary>
    public static string TrialName(string updateId, string liveName) => Make('t', updateId, liveName);

    private static string Make(char kind, string updateId, string liveName)
    {
        if (!UpdateWorkspace.IsSafeId(updateId) || string.IsNullOrWhiteSpace(liveName)) throw new UpdateApplyException("update_id_invalid");
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("hasm-update-db/" + kind + "/" + updateId + "/" + liveName)))[..20];
        return $"hupd{kind}{updateId[..10]}{digest}";           // 4 + 1 + 10 + 20 = 35 characters, ^[a-z][a-z0-9_]*$
    }
}

/// <summary>The role attributes the update changes (LOGIN and the connection limit) plus the full facts used for the L3 comparison.</summary>
public sealed record UpdateRoleSnapshot(IReadOnlyList<RoleFacts> Roles);

/// <summary>
/// The role snapshot of D-175 step 2 (review L-b of #152): written to an owner-only file in the state directory and fsync'd (file and directory) BEFORE the first <c>ALTER ROLE</c>. The step's journal intent names the file and its SHA-256,
/// so a resume or a rollback restores from exactly that record and a changed file is refused (<c>role_snapshot_invalid</c>). A file (not the journal line) because the journal detail is bounded and the number of companies is not.
/// </summary>
public static class UpdateRoleSnapshotFile
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static string NameFor(string updateId) => $"update-roles-{updateId}.json";

    public static string Write(string stateDirectory, string updateId, IReadOnlyList<RoleFacts> roles)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        var dir = Path.GetFullPath(stateDirectory);
        UpdateWorkspace.CreatePrivateDirectory(dir);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(roles, Json);
        var path = Path.Combine(dir, NameFor(updateId));
        using (var fs = new FileStream(path, UpdateWorkspace.PrivateFile(FileMode.CreateNew, FileAccess.Write, FileShare.None)))
        {
            fs.Write(bytes);
            fs.Flush(true);
        }
        FlushDirectory(dir);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    public static IReadOnlyList<RoleFacts> Read(string stateDirectory, string updateId, string expectedSha256)
    {
        var path = Path.Combine(Path.GetFullPath(stateDirectory), NameFor(updateId));
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdateApplyException("role_snapshot_invalid"); }
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), expectedSha256, StringComparison.Ordinal)) throw new UpdateApplyException("role_snapshot_invalid");
        try { return JsonSerializer.Deserialize<List<RoleFacts>>(bytes, Json) ?? throw new UpdateApplyException("role_snapshot_invalid"); }
        catch (JsonException) { throw new UpdateApplyException("role_snapshot_invalid"); }
    }

    internal static void FlushDirectory(string dir)
    {
        if (OperatingSystem.IsWindows()) return;     // a directory cannot be opened for flushing on Windows; NOT VERIFIED there (docs/PHASE-4.4.md)
        try
        {
            using var h = File.OpenHandle(dir, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            RandomAccess.FlushToDisk(h);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { /* best effort: the file itself is already flushed */ }
    }
}

/// <summary>
/// The target list (system database and every company: tag, kind, live name, company id, runtime role) recorded at quiesce, in an owner-only fsync'd file named and hashed by the quiesce intent, like the role snapshot (review H-2 of CT-1).
/// Rollback and resume build their steps from THIS record and never from the live registry: during a rename switch the system database can be missing under its own name, and then the registry cannot be read.
/// </summary>
public static class UpdateTargetsFile
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static string NameFor(string updateId) => $"update-targets-{updateId}.json";

    public static string Write(string stateDirectory, string updateId, IReadOnlyList<UpdateDbTarget> targets)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        var dir = Path.GetFullPath(stateDirectory);
        UpdateWorkspace.CreatePrivateDirectory(dir);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(targets, Json);
        using (var fs = new FileStream(Path.Combine(dir, NameFor(updateId)), UpdateWorkspace.PrivateFile(FileMode.CreateNew, FileAccess.Write, FileShare.None)))
        {
            fs.Write(bytes);
            fs.Flush(true);
        }
        UpdateRoleSnapshotFile.FlushDirectory(dir);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    public static IReadOnlyList<UpdateDbTarget> Read(string stateDirectory, string updateId, string expectedSha256)
    {
        byte[] bytes;
        try { bytes = File.ReadAllBytes(Path.Combine(Path.GetFullPath(stateDirectory), NameFor(updateId))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable); }
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), expectedSha256, StringComparison.Ordinal)) throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable);
        try
        {
            var list = JsonSerializer.Deserialize<List<UpdateDbTarget>>(bytes, Json) ?? throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable);
            if (list.Any(t => string.IsNullOrWhiteSpace(t.Tag) || string.IsNullOrWhiteSpace(t.LiveName))) throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable);
            return list;
        }
        catch (JsonException) { throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable); }
    }
}

/// <summary>Stable error codes of the database steps (printed by the administrative tool; never a client code).</summary>
public static class UpdateDbCodes
{
    public const string RoleSnapshotUnreadable = "role_snapshot_unreadable", RoleSnapshotInvalid = "role_snapshot_invalid", QuiesceSessionsRemain = "quiesce_sessions_remain", UpdateLockBusy = "update_lock_busy",
        CopyFailed = "copy_failed", CopyExists = "copy_exists", CopyGrantsDiffer = "copy_grants_differ", MigrationFailed = "migration_failed", RoleChangedByUpdate = "role_changed_by_update",
        RollbackGrantsFailed = "rollback_grants_failed", RenameFailed = "rename_failed", ReopenFailed = "update_reopen_check_failed", TargetsUnreadable = "update_targets_unreadable", IntentInvalid = "update_intent_invalid",
        ApprovalRequired = "approval_required", OperatorProofRequired = "operator_proof_required", InvalidPayload = "invalid_payload";
}
