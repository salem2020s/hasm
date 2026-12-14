using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Backup.Cutover;

/// <summary>
/// Slice 7 (D-081, D-153; docs/PHASE-4.3.md "Slice 7"): the pure, database-free decisions of the live company restore cutover. INERT: nothing in this file touches a database, a file or the audit
/// stream; the engine that would use it is behind <see cref="CutoverGate"/> (closed, owner item CUTOVER-ACT). A refusal is a stable code; every default is the preserving one (refuse).
/// </summary>
public sealed record CutoverRefusal(string Code, string Detail = "");

/// <summary>Business-audit events of the live stream after the restored head (the lost tail), classified so the approver sees what the restore would lose (F1).</summary>
public sealed record LostTailEvent(long Seq, short EventType);

public sealed record LostTailReport(IReadOnlyDictionary<short, int> CountsByType, bool ContainsAccounting, CutoverRefusal? Refusal)
{
    /// <summary>The canonical per-type inventory that goes into the approval payload hash.</summary>
    public string Inventory => string.Join(',', CountsByType.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{kv.Value}"));
}

public static class LostTail
{
    /// <summary>
    /// Business event types that are KNOWN not to be accounting. The plan classifies an unknown type as accounting (fail closed), so this table starts EMPTY: filling it needs the independent
    /// accounting review of owner question Q7, and until then every event of a lost tail refuses the cutover (<c>accounting_events_after_restore_point</c>). Never fill it to make a test pass.
    /// </summary>
    internal static readonly IReadOnlySet<short> KnownNonAccountingTypes = new HashSet<short>();

    public static LostTailReport Classify(long restoredHeadSeq, long liveHeadSeq, IReadOnlyList<LostTailEvent> eventsAfterRestoredHead, IReadOnlySet<short>? nonAccounting = null)
    {
        var known = nonAccounting ?? KnownNonAccountingTypes;
        if (liveHeadSeq < restoredHeadSeq) return new(new Dictionary<short, int>(), false, new("restore_set_not_a_prefix", "the restored head is beyond the live head"));
        // the tail must be exactly seq_r+1 .. seq_old, contiguous; a gap or a different count is unreadable and refuses
        var expected = liveHeadSeq - restoredHeadSeq;
        var ordered = eventsAfterRestoredHead.OrderBy(e => e.Seq).ToList();
        if (ordered.Count != expected || ordered.Select((e, i) => e.Seq == restoredHeadSeq + 1 + i).Any(ok => !ok))
            return new(new Dictionary<short, int>(), true, new("lost_tail_unreadable", "the live events after the restored head are not exactly the expected contiguous range"));
        var counts = ordered.GroupBy(e => e.EventType).ToDictionary(g => g.Key, g => g.Count());
        var accounting = ordered.Any(e => !known.Contains(e.EventType));
        return new(counts, accounting, accounting ? new("accounting_events_after_restore_point", $"inventory={string.Join(',', counts.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{kv.Value}"))}") : null);
    }

    /// <summary>D-147: the copy's business stream must be an authentic PREFIX of the live stream: every (seq, hash) of the copy equals the live one at that sequence.</summary>
    public static CutoverRefusal? RequirePrefix(IReadOnlyDictionary<long, string> copyHashes, IReadOnlyDictionary<long, string> liveHashes)
    {
        foreach (var (seq, hash) in copyHashes)
            if (!liveHashes.TryGetValue(seq, out var live) || !string.Equals(live, hash, StringComparison.Ordinal)) return new("restore_set_not_a_prefix", $"seq={seq}");
        return null;
    }
}

/// <summary>One numbering series row (document type, branch, fiscal year) with its counter and the issued numbers including voided flags (H2, F3).</summary>
public sealed record NumberSeries(string Key, long Counter, IReadOnlyDictionary<long, bool> IssuedVoided);

public static class NumberingComparison
{
    /// <summary>Default REFUSED on ANY difference (a series only in live counts as advanced; a number voided in the lost tail would come back un-voided).</summary>
    public static CutoverRefusal? Compare(IReadOnlyList<NumberSeries> live, IReadOnlyList<NumberSeries> copy)
    {
        if (live.Select(s => s.Key).Distinct(StringComparer.Ordinal).Count() != live.Count || copy.Select(s => s.Key).Distinct(StringComparer.Ordinal).Count() != copy.Count)
            return new("numbers_issued_after_restore_point", "duplicate series key");                  // an ambiguous input refuses, never throws
        var l = live.ToDictionary(s => s.Key, StringComparer.Ordinal);
        var c = copy.ToDictionary(s => s.Key, StringComparer.Ordinal);
        foreach (var key in l.Keys.Union(c.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal))
        {
            if (!l.TryGetValue(key, out var ls)) return new("numbers_issued_after_restore_point", "series only in the copy");
            if (!c.TryGetValue(key, out var cs)) return new("numbers_issued_after_restore_point", "series only in live");
            if (ls.Counter != cs.Counter) return new("numbers_issued_after_restore_point", "counter differs");
            if (ls.IssuedVoided.Count != cs.IssuedVoided.Count || ls.IssuedVoided.Any(kv => !cs.IssuedVoided.TryGetValue(kv.Key, out var v) || v != kv.Value))
                return new("numbers_issued_after_restore_point", "issued or voided numbers differ");
        }
        return null;
    }
}

/// <summary>Fiscal periods and years: status and revision; the year-close and carry-forward state and pending reopen requests are folded into <see cref="State"/> by the caller (F2).</summary>
public sealed record FiscalFact(string Kind, string Id, string State, long Revision);

public static class FiscalComparison
{
    public static CutoverRefusal? Compare(IReadOnlyList<FiscalFact> live, IReadOnlyList<FiscalFact> copy)
    {
        if (live.Select(f => (f.Kind, f.Id)).Distinct().Count() != live.Count || copy.Select(f => (f.Kind, f.Id)).Distinct().Count() != copy.Count)
            return new("fiscal_state_differs", "duplicate fact");
        var l = live.ToDictionary(f => (f.Kind, f.Id));
        var c = copy.ToDictionary(f => (f.Kind, f.Id));
        if (l.Count != c.Count) return new("fiscal_state_differs", "different number of facts");
        foreach (var (k, lf) in l)
            if (!c.TryGetValue(k, out var cf) || cf.State != lf.State || cf.Revision != lf.Revision) return new("fiscal_state_differs", $"{k.Kind}");
        return null;
    }
}

/// <summary>The typed acknowledgement and the canonical approval payload (D-081, D-144): both are hashed; a changed fact changes the hash, so an approval never covers other facts.</summary>
public static class CutoverPayload
{
    public const string AcknowledgementPhrase = "replace live company data";

    /// <summary>The requester types the company id, the source run (or set) id and the phrase; each must match exactly (no trimming, no case folding).</summary>
    public static CutoverRefusal? CheckAcknowledgement(Guid companyId, string runId, string typedCompanyId, string typedRunId, string typedPhrase) =>
        typedCompanyId == companyId.ToString("D") && typedRunId == runId && typedPhrase == AcknowledgementPhrase ? null : new("acknowledgement_mismatch");

    public static string AcknowledgementHash(string typedCompanyId, string typedRunId, string typedPhrase) =>
        HasBreak(typedCompanyId, typedRunId, typedPhrase) ? throw new ArgumentException("payload_field_invalid") : Sha(Encoding.UTF8.GetBytes($"ack\n{typedCompanyId}\n{typedRunId}\n{typedPhrase}"));

    public sealed record Facts(Guid CompanyId, string ManifestSha256, string RunId, string CopyDatabaseTag, int CopyMigrationLevel, long RestoredHeadSeq, string RestoredHeadHash,
        string LiveVerdict, long LiveHeadSeq, string LiveHeadHash, string LostTailInventory, string AcknowledgementSha256);

    /// <summary>Canonical text (fixed field order, LF separators, invariant formatting) and its SHA-256 (<c>restore.execute</c> payload hash).</summary>
    public static string Canonical(Facts f) => HasBreak(f.ManifestSha256, f.RunId, f.CopyDatabaseTag, f.RestoredHeadHash, f.LiveVerdict, f.LiveHeadHash, f.LostTailInventory, f.AcknowledgementSha256)
        ? throw new ArgumentException("payload_field_invalid") : string.Join('\n',
        "restore.execute/v1", f.CompanyId.ToString("D"), f.ManifestSha256, f.RunId, f.CopyDatabaseTag, f.CopyMigrationLevel.ToString(System.Globalization.CultureInfo.InvariantCulture),
        f.RestoredHeadSeq.ToString(System.Globalization.CultureInfo.InvariantCulture), f.RestoredHeadHash, f.LiveVerdict, f.LiveHeadSeq.ToString(System.Globalization.CultureInfo.InvariantCulture),
        f.LiveHeadHash, f.LostTailInventory, f.AcknowledgementSha256);

    /// <summary>A field with a line break would make the canonical text ambiguous: refused (<c>payload_field_invalid</c>) before any hash is computed.</summary>
    public static CutoverRefusal? CheckFacts(Facts f) =>
        HasBreak(f.ManifestSha256, f.RunId, f.CopyDatabaseTag, f.RestoredHeadHash, f.LiveVerdict, f.LiveHeadHash, f.LostTailInventory, f.AcknowledgementSha256) ? new("payload_field_invalid") : null;

    private static bool HasBreak(params string[] fields) => fields.Any(x => x.Contains('\n') || x.Contains('\r'));

    public static string Hash(Facts f) => Sha(Encoding.UTF8.GetBytes(Canonical(f)));

    private static string Sha(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));

    /// <summary>Unencrypted (DEV/TEST) sets are never cut over whatever the acknowledgement.</summary>
    public static CutoverRefusal? RequireEncrypted(bool setIsEncrypted) => setIsEncrypted ? null : new("unencrypted_set_refused");
}

/// <summary>The code gate of every cutover entry point (D-144). Today closed: <see cref="RestoreSafeguards.CutoverAvailable"/> is a compile-time <c>false</c>, flipped only by a separate owner-authorised activation PR (CUTOVER-ACT).</summary>
public sealed class CutoverTestSeam
{
    private CutoverTestSeam() { }
    internal static CutoverTestSeam ForTests() => new();
}

public static class CutoverGate
{
    public const string RefusalCode = "restore_cutover_unavailable";

    /// <summary>Throws <c>restore_cutover_unavailable</c> unless the gate is open or the internal test seam is passed (no production code creates a seam; pinned by a unit test).</summary>
    internal static void Require(CutoverTestSeam? seam)
    {
        if (!RestoreSafeguards.CutoverAvailable && seam is null) throw new BackupException(RefusalCode);
    }
}
