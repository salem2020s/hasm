using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Backup.Cutover;

/// <summary>
/// D-147: the epoch-start checkpoint, the first line of epoch n of a stream. Pure model of the format and the inter-epoch chain; it reads and writes NO file (the file layer comes with the activation
/// slice). Authenticated with an HMAC key supplied by the caller. Version 1 of this format is pinned by a golden test: change it only with a new version number.
/// </summary>
public sealed record EpochStart(int Version, string StreamKey, int Epoch, int ParentEpoch, long RestoredSeq, string RestoredHash, string ParentLastMac, Guid CutoverId, Guid ApprovalRequestId,
    string ParentVerdict, string ParentFailureCodes)
{
    public const int CurrentVersion = 1;

    /// <summary>Canonical bytes: fixed field order, LF separators, invariant numbers; a field never contains LF (rejected by <see cref="Validate"/>).</summary>
    public byte[] Canonical() => Encoding.UTF8.GetBytes(string.Join('\n', "hasm-epoch-start", Version.ToString(System.Globalization.CultureInfo.InvariantCulture), StreamKey,
        Epoch.ToString(System.Globalization.CultureInfo.InvariantCulture), ParentEpoch.ToString(System.Globalization.CultureInfo.InvariantCulture),
        RestoredSeq.ToString(System.Globalization.CultureInfo.InvariantCulture), RestoredHash, ParentLastMac, CutoverId.ToString("D"), ApprovalRequestId.ToString("D"), ParentVerdict, ParentFailureCodes));

    public string Mac(byte[] key) => Convert.ToHexStringLower(HMACSHA256.HashData(key, Canonical()));

    public string? Validate() =>
        Version != CurrentVersion ? "epoch_version_unknown"
        : Epoch < 1 || ParentEpoch != Epoch - 1 ? "epoch_number_invalid"
        : new[] { StreamKey, RestoredHash, ParentLastMac, ParentVerdict, ParentFailureCodes }.Any(f => f.Contains('\n')) ? "epoch_field_invalid"
        : null;
}

/// <summary>An epoch record as stored: the start and its MAC.</summary>
public sealed record StoredEpoch(EpochStart Start, string Mac);

public static class AuditEpochs
{
    /// <summary>
    /// Verifies the inter-epoch chain: epochs are numbered 1..n without gaps, every MAC is valid under <paramref name="key"/>, and each epoch's <c>ParentLastMac</c> equals the last checkpoint MAC of
    /// its parent (<paramref name="lastMacOfEpoch"/>; epoch 0 is the original file), so removing, replacing or reordering an epoch file breaks the chain.
    /// </summary>
    public static string? VerifyChain(IReadOnlyList<StoredEpoch> epochs, byte[] key, IReadOnlyDictionary<int, string> lastMacOfEpoch)
    {
        var expected = 1;
        foreach (var e in epochs.OrderBy(x => x.Start.Epoch))
        {
            if (e.Start.Validate() is { } bad) return bad;
            if (e.Start.Epoch != expected) return "epoch_gap";
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(e.Mac), Encoding.ASCII.GetBytes(e.Start.Mac(key)))) return "epoch_mac_invalid";
            if (!lastMacOfEpoch.TryGetValue(e.Start.Epoch - 1, out var parentMac) || !string.Equals(parentMac, e.Start.ParentLastMac, StringComparison.Ordinal)) return "epoch_chain_broken";
            expected++;
        }
        return null;
    }

    /// <summary>
    /// M4 binding: every epoch from 1 on must be bound to a cutover row in state Completed or RolledBack AND to a system-stream event 2026 with the same cutover id, approval request id and heads;
    /// otherwise <c>epoch_unbound</c> (writing an epoch file by hand never yields a verified stream).
    /// </summary>
    public static string? VerifyBinding(IReadOnlyList<StoredEpoch> epochs, IReadOnlyDictionary<Guid, string> cutoverStatusById, IReadOnlyList<(Guid CutoverId, Guid ApprovalId, long Seq, string Hash)> systemEvents2026)
    {
        foreach (var e in epochs)
        {
            var s = e.Start;
            if (!cutoverStatusById.TryGetValue(s.CutoverId, out var status) || status is not ("Completed" or "RolledBack")) return "epoch_unbound";
            if (!systemEvents2026.Any(x => x.CutoverId == s.CutoverId && x.ApprovalId == s.ApprovalRequestId && x.Seq == s.RestoredSeq && x.Hash == s.RestoredHash)) return "epoch_unbound";
        }
        return null;
    }

    /// <summary>
    /// Prefix rule: the restored stream 1..seq_r must equal the parent epoch's checkpointed history wherever a parent checkpoint exists at or below seq_r. With NO parent checkpoint at or below seq_r
    /// the prefix cannot be proven and the request is refused (<c>restore_prefix_unprovable</c>).
    /// </summary>
    public static string? CheckPrefix(IReadOnlyDictionary<long, string> restoredHashes, long restoredSeq, IReadOnlyDictionary<long, string> parentCheckpoints)
    {
        var comparable = parentCheckpoints.Where(kv => kv.Key <= restoredSeq).ToList();
        if (comparable.Count == 0) return "restore_prefix_unprovable";
        foreach (var (seq, hash) in comparable)
            if (!restoredHashes.TryGetValue(seq, out var r) || !string.Equals(r, hash, StringComparison.Ordinal)) return "restore_set_not_a_prefix";
        return null;
    }

    /// <summary>The overall verdict never lets an epoch record clear an earlier failure ("never conceals earlier audit failures").</summary>
    public static string Overall(IReadOnlyList<string> verdictsPerEpoch) => verdictsPerEpoch.Any(v => v != "Verified") ? "Failed" : "Verified";
}
