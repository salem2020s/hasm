using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Security;
using Npgsql;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.IdentityAnchor;
using C = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaChallenge;
using CT = Hasm.Infrastructure.SystemDatabase.SystemSchema.ChallengeTag;
using S = Hasm.Infrastructure.SystemDatabase.SystemSchema.Session;
using SI = Hasm.Infrastructure.SystemDatabase.SystemSchema.SessionIntegrity;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UT = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTag;

namespace Hasm.Infrastructure.Identity;

/// <summary>What the identity records of the system database look like per key id (read-only; identity integrity S-4, owner decision OD-6).</summary>
public sealed record IdentityKeyUsage(
    string ActiveKeyId, IReadOnlyList<string> AcceptedKeyIds,
    int Users, int UsersUntagged, int UsersUnderActive, IReadOnlyDictionary<string, int> UsersByOtherKey, int UsersInvalid,
    int LiveSessionsUnderOtherKeys, int LiveChallengesUnderOtherKeys, int LiveSessionsUntagged, IReadOnlyDictionary<string, int>? AnchorBoundByKey = null)
{
    /// <summary>Users whose tag is under a key other than the active one (a key id that is accepted, retired or unknown alike): the work <see cref="IdentityRotation.RetagUsersAsync"/> has to finish.</summary>
    public int UsersUnderOtherKeys => UsersByOtherKey.Values.Sum();

    /// <summary>Users whose NEWEST valid anchor (their rollback bound, OD-4) is under <paramref name="keyId"/>: after that key is retired those anchors are ignored and the bound is lost for them (review H-1 of slice 1).</summary>
    public int AnchorBoundUnder(string keyId) => AnchorBoundByKey is not null && AnchorBoundByKey.TryGetValue(keyId, out var n) ? n : 0;

    /// <summary>True only when NOTHING live still references <paramref name="keyId"/>: no user row, no live session, no unexpired challenge. This is the evidence (never the approval) for retiring a key (OD-6: "retire a key only after zero references are verified and independent approval is obtained").</summary>
    public bool NoLiveReferenceTo(string keyId, IReadOnlyDictionary<string, int> sessionsByKey, IReadOnlyDictionary<string, int> challengesByKey) =>
        keyId != ActiveKeyId && !UsersByOtherKey.ContainsKey(keyId) && !sessionsByKey.ContainsKey(keyId) && !challengesByKey.ContainsKey(keyId);
}

/// <summary>Result of the re-tagging run: observable completion and failure states (OD-6: no indefinite grace).</summary>
public sealed record IdentityRetagResult(string? Refusal, int Retagged, int AlreadyActive, int Untagged, int InvalidNotRetagged, int Failed, int Remaining, int BelowAnchor = 0)
{
    public bool Ok => Refusal is null;
    /// <summary>Completed means no user row is left under a key other than the active one (a valid row below its anchor bound, a failed row and an invalid row that still names another key all count as left) and nothing failed: only then may the old key be considered for retirement. An invalid or untagged row under the ACTIVE key does not block completion (it is not a reference to the old key).</summary>
    public bool Completed => Refusal is null && Failed == 0 && Remaining == 0;
}

/// <summary>
/// Key rotation of the identity records (identity integrity S-4, plan section 8, owner decision OD-6): the read-only usage report (<see cref="ReadUsageAsync"/>) and the controlled re-tagging of the USER rows from a
/// previous accepted key to the active key (<see cref="RetagUsersAsync"/>). Sessions need no re-tagging (they live at most their absolute lifetime, 12 hours by default; the usage report counts the live ones), and an
/// anchor written under a previous key needs none either: an old row tagged under a retired key no longer verifies at all, so the revision bound only matters for rows that verify, and every later security change writes
/// its anchor under the active key. The re-tagging never changes a covered field and never the security revision (sessions stay valid), it verifies each row under its CURRENT accepted key before re-signing, never
/// blesses a row that does not verify (an untagged or tampered row stays what it is and is counted), and re-signs by compare-and-swap on the old tag under the row lock, so a concurrent change is never overwritten. It is idempotent.
/// </summary>
public static class IdentityRotation
{
    public static async Task<(IdentityKeyUsage Usage, IReadOnlyDictionary<string, int> SessionsByKey, IReadOnlyDictionary<string, int> ChallengesByKey)> ReadUsageAsync(string connectionString, IdentityKeys keys, TimeProvider clock, CancellationToken ct = default)
    {
        var active = keys.Active();
        var accepted = keys.Accepted().Select(k => k.Id).ToList();
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);
        var now = clock.GetUtcNow();
        int users = 0, untagged = 0, underActive = 0, invalid = 0;
        var userIds = new List<Guid>();
        var other = new Dictionary<string, int>(StringComparer.Ordinal);
        await using (var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {U.Table} u ORDER BY u.{U.Id}", conn, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var row = UserRow.Read(r); users++; userIds.Add(row.Id);
                if (row.Tag is null || row.KeyId is null) { untagged++; continue; }
                if (!row.IsValid(keys)) invalid++;                                                              // counted, and ALSO by its key id below: a row that names a key is a reference to it
                if (row.KeyId == active.Id) underActive++; else other[row.KeyId] = other.GetValueOrDefault(row.KeyId) + 1;
            }
        var anchorBound = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var uid in userIds)
        {
            var key = await NewestValidAnchorKeyAsync(conn, tx, keys, uid, ct);
            if (key is not null) anchorBound[key] = anchorBound.GetValueOrDefault(key) + 1;
        }
        var sessions = await CountByKeyAsync(conn, tx, $"SELECT {SI.KeyId}, count(*) FROM {S.Table} WHERE {S.RevokedAtUtc} IS NULL AND {S.AbsoluteExpiresAtUtc} > @now AND {SI.KeyId} IS NOT NULL AND {SI.KeyId} <> @a GROUP BY {SI.KeyId}", now, active.Id, ct);
        var challenges = await CountByKeyAsync(conn, tx, $"SELECT {CT.KeyId}, count(*) FROM {C.Table} WHERE {C.ExpiresAtUtc} > @now AND {C.ConsumedAtUtc} IS NULL AND {CT.KeyId} IS NOT NULL AND {CT.KeyId} <> @a GROUP BY {CT.KeyId}", now, active.Id, ct);
        int liveUntagged;
        await using (var cmd = new NpgsqlCommand($"SELECT count(*) FROM {S.Table} WHERE {S.RevokedAtUtc} IS NULL AND {S.AbsoluteExpiresAtUtc} > @now AND {SI.KeyId} IS NULL", conn, tx))
        {
            cmd.Parameters.AddWithValue("now", now);
            liveUntagged = (int)(long)(await cmd.ExecuteScalarAsync(ct))!;
        }
        var usage = new IdentityKeyUsage(active.Id, accepted, users, untagged, underActive, other, invalid, sessions.Values.Sum(), challenges.Values.Sum(), liveUntagged, anchorBound);
        return (usage, sessions, challenges);
    }

    /// <summary>The key id of the newest anchor of the user whose tag verifies under an accepted key (the one that holds the rollback bound), or null.</summary>
    private static async Task<string?> NewestValidAnchorKeyAsync(NpgsqlConnection conn, NpgsqlTransaction tx, IdentityKeys keys, Guid userId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {A.Revision},{A.KeyId},{A.Tag} FROM {A.Table} WHERE {A.Kind} = @k AND {A.SubjectId} = @s ORDER BY {A.Revision} DESC LIMIT {IdentityAnchors.ScanLimit}", conn, tx);
        cmd.Parameters.AddWithValue("k", IdentityAnchors.KindUser);
        cmd.Parameters.AddWithValue("s", userId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var keyId = r.GetString(1);
            if (keys.FindAccepted(keyId) is { } key && IdentityKeys.Equal(IdentityAnchors.Tag(keys, key, IdentityAnchors.KindUser, userId, r.GetInt64(0)), (byte[])r.GetValue(2))) return keyId;
        }
        return null;
    }

    private static async Task<Dictionary<string, int>> CountByKeyAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, DateTimeOffset now, string activeId, CancellationToken ct)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("now", now);
        cmd.Parameters.AddWithValue("a", activeId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) result[r.GetString(0)] = (int)r.GetInt64(1);
        return result;
    }

    public static string Render(IdentityKeyUsage u, IReadOnlyDictionary<string, int> sessionsByKey, IReadOnlyDictionary<string, int> challengesByKey)
    {
        var sb = new StringBuilder();
        sb.Append($"Identity key usage. Active key: {u.ActiveKeyId}. Accepted keys: {string.Join(", ", u.AcceptedKeyIds)}.\n");
        sb.Append($"  users: {u.Users} total, {u.UsersUnderActive} under the active key, {u.UsersUnderOtherKeys} under another key, {u.UsersUntagged} untagged, {u.UsersInvalid} whose tag does not verify\n");
        foreach (var k in u.UsersByOtherKey.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append($"    users under key {k.Key}: {k.Value}\n");
        sb.Append($"  live sessions under another key: {u.LiveSessionsUnderOtherKeys} (they end by themselves at their absolute expiry); live sessions without a tag: {u.LiveSessionsUntagged}\n");
        foreach (var k in sessionsByKey.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append($"    live sessions under key {k.Key}: {k.Value}\n");
        sb.Append($"  unexpired second-factor challenges under another key: {u.LiveChallengesUnderOtherKeys}\n");
        foreach (var k in challengesByKey.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append($"    challenges under key {k.Key}: {k.Value}\n");
        var candidates = u.AcceptedKeyIds.Where(id => id != u.ActiveKeyId).ToList();
        if (candidates.Count == 0) sb.Append("  retirement: no previous key is configured.\n");
        foreach (var id in candidates)
        {
            if (!u.NoLiveReferenceTo(id, sessionsByKey, challengesByKey))
                sb.Append($"  key {id}: STILL REFERENCED (run identity-retag until it reports completion, and wait for the live sessions and challenges above to end; a row that identity-retag skipped as below its anchor bound still names the key and must be investigated).\n");
            else
                sb.Append($"  key {id}: no live user row, session or challenge references it. Evidence only: retiring a key still needs the independent approval (encryption.key.retire) and the key-retirement report over every backup root.\n");
            if (u.AnchorBoundUnder(id) > 0)
                sb.Append($"  key {id}: WARNING {u.AnchorBoundUnder(id)} user(s) have their newest valid anchor (the rollback bound of owner decision OD-4) under this key; once it is retired those anchors are ignored and that bound is lost for them, so this is NOT an unreferenced key until the owner decides how the bound is carried over (open question Q-3).\n");
        }
        if (u.UsersUntagged > 0) sb.Append("  WARNING: untagged users exist; they cannot sign in until the reviewed identity-tag has run (owner decision OD-3).\n");
        if (u.UsersInvalid > 0) sb.Append("  WARNING: users whose tag does not verify exist; identity-retag never re-signs them (investigate with identity-audit-report).\n");
        return sb.ToString();
    }

    /// <summary>
    /// Re-signs every user row whose tag verifies under a PREVIOUS accepted key under the ACTIVE key, one row per short transaction (a failing row never blocks the others). Per row, under the lock: the anchor bound is read with
    /// the accepted keys and a row whose revision is BELOW it, or whose bound is Unknown, is NOT re-signed (a stale row written back by a runtime-credential holder must not be turned into one that verifies under the active
    /// key, review H-1 of slice 1; owner decisions OD-4 and OD-6), it is counted and left, so the run is not completed. Audit (review M-2): a start event names the operator before the first write, each re-signed row has its own
    /// event INSIDE its transaction (user, old and new key id, operator), and a summary event closes the run; an unexpected failure ends the run with a refusal code, never silently. The named operator is required (OD-3, D-242).
    /// Refuses (nothing written) without a previous accepted key, because there would be nothing to do and a typo of the key setting must not look like success.
    /// Audit code 1340 (<see cref="MfaAuditEvents.IdentityRecordsTagged"/>) is shared with the tagging events; the detail text starts "identity-retag" so an auditor can tell them apart.
    /// </summary>
    public static async Task<IdentityRetagResult> RetagUsersAsync(string adminConnectionString, IdentityKeys keys, TimeProvider clock, AuditTrail audit, string? operatorName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(operatorName) || OfflineOperator.Sanitize(operatorName) == "unknown") return new IdentityRetagResult("operator_required", 0, 0, 0, 0, 0, 0);
        var op = OfflineOperator.Sanitize(operatorName);
        var active = keys.Active();                                                                             // fails closed without a key
        if (keys.Accepted().Count < 2) return new IdentityRetagResult("no_previous_key_configured", 0, 0, 0, 0, 0, 0);
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(ct);
        var ids = new List<Guid>();
        await using (var sel = new NpgsqlCommand($"SELECT {U.Id} FROM {U.Table} ORDER BY {U.Id}", conn))
        await using (var r = await sel.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetGuid(0));
        AuditEventData Event(Guid? user, string text) => new(MfaAuditEvents.IdentityRecordsTagged, null, user, null, $"identity-retag: {text}; operator: {op}");
        await using (var tx = await conn.BeginTransactionAsync(ct))
        {
            var start = await audit.AppendAsync(conn, tx, AuditStream.System, AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow())), Event(null, $"started under active key {active.Id}; {ids.Count} user row(s) to examine"), ct);
            await audit.CommitAsync(tx, start, ct);
        }
        int retagged = 0, alreadyActive = 0, untagged = 0, invalid = 0, failed = 0, remaining = 0, below = 0;
        string? aborted = null;
        try
        {
            foreach (var id in ids)
            {
                try
                {
                    await using var tx = await conn.BeginTransactionAsync(ct);
                    var row = await UserRow.LoadAsync(conn, tx, id, forUpdate: true, ct);
                    if (row is null) { await tx.RollbackAsync(ct); continue; }
                    if (row.Tag is null || row.KeyId is null) { untagged++; await tx.RollbackAsync(ct); continue; }
                    if (!row.IsValid(keys)) { invalid++; if (row.KeyId != active.Id) remaining++; await tx.RollbackAsync(ct); continue; }   // never blessed, never re-signed
                    if (row.KeyId == active.Id) { alreadyActive++; await tx.RollbackAsync(ct); continue; }
                    var bound = await IdentityAnchors.ReadBoundAsync(conn, tx, keys, IdentityAnchors.KindUser, id, ct);                    // under the row lock: the rollback bound (OD-4)
                    if (bound.Unknown || (bound.MaxValidRevision is { } max && row.Revision < max)) { below++; remaining++; await tx.RollbackAsync(ct); continue; }
                    var next = row with { KeyId = active.Id, Tag = null };
                    await using var set = new NpgsqlCommand($"UPDATE {U.Table} SET {UT.KeyId} = @k, {UT.Tag} = @t WHERE {U.Id} = @id AND {UT.Tag} = @old", conn, tx);
                    set.Parameters.AddWithValue("k", active.Id);
                    set.Parameters.AddWithValue("t", next.ComputeTag(keys, active));
                    set.Parameters.AddWithValue("id", id);
                    set.Parameters.AddWithValue("old", row.Tag);
                    if (await set.ExecuteNonQueryAsync(ct) != 1) { await tx.RollbackAsync(ct); failed++; remaining++; continue; }
                    var receipt = await audit.AppendAsync(conn, tx, AuditStream.System, AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow())), Event(id, $"user re-tagged from key {row.KeyId} to key {active.Id}"), ct);
                    await audit.CommitAsync(tx, receipt, ct);
                    retagged++;
                }
                catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or EncryptionUnavailableException) { failed++; remaining++; }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { aborted = "run_aborted"; }
        try
        {
            await using var tx = await conn.BeginTransactionAsync(ct);
            var receipt = await audit.AppendAsync(conn, tx, AuditStream.System, AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow())),
                Event(null, $"{(aborted is null ? "finished" : "ABORTED")}: {retagged} user(s) re-tagged under key {active.Id}; {alreadyActive} already under it; {untagged} untagged and {invalid} invalid left untouched; {below} left below their anchor bound; {failed} failed; {remaining} still under another key"), ct);
            await audit.CommitAsync(tx, receipt, ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { aborted ??= "summary_not_audited"; }   // the per-row events and the start event are already committed
        return new IdentityRetagResult(aborted, retagged, alreadyActive, untagged, invalid, failed, remaining, below);
    }
}
