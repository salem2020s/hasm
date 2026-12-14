using System.Globalization;

namespace Hasm.Infrastructure.Audit;

// Phase 4.6 S4: READ-ONLY retention reporting and preview of one audit stream. Default policy: INDEFINITE retention, deletion DISABLED (owner question 4.6-Q1 is open). There is NO deletion path here or anywhere it is called from.

/// <summary>What the report needs of a stored row: its sequence, time and an approximate size. No content, no hashes.</summary>
public readonly record struct AuditRowInfo(long Seq, long OccurredMicros, int ApproxBytes);

public sealed record AuditRetentionReport(long Count, long? FirstSeq, long? LastSeq, DateTimeOffset? Oldest, DateTimeOffset? Newest, long ApproxBytes, IReadOnlyDictionary<int, long> PerYear);

/// <param name="WouldRemoveCount">Contiguous oldest records older than the cutoff, never including the newest record (the head stays so the chain keeps its anchor).</param>
/// <param name="OlderButKept">Records older than the cutoff that are NOT in the removable prefix (after a newer record, or the head itself).</param>
public sealed record AuditRetentionPreview(int KeepDays, DateTimeOffset Cutoff, long Total, long WouldRemoveCount, long? WouldRemoveFirstSeq, long? WouldRemoveLastSeq, long WouldRemoveApproxBytes, long OlderButKept);

/// <summary>Streaming accumulator: feed rows in ascending sequence order, read the results. Pure; no I/O.</summary>
public sealed class AuditRetentionAccumulator(DateTimeOffset now, int? keepDays = null)
{
    /// <summary>Rough per-row overhead of the stored fixed columns (ids, hashes, MAC, key id, indexes); the report says "approximate".</summary>
    public const int FixedRowBytes = 400;

    private readonly DateTimeOffset cutoff = keepDays is { } d ? now - TimeSpan.FromDays(d) : DateTimeOffset.MinValue;
    private long count, bytes, firstSeq, lastSeq, oldestMicros = long.MaxValue, newestMicros = long.MinValue;
    private readonly SortedDictionary<int, long> perYear = [];
    // removable prefix tracking
    private bool prefixOpen = true;
    private long prefixCount, prefixBytes, prefixFirst, prefixLast, prefixPrevLast, prefixLastBytes, olderOutsidePrefix;

    public void Add(AuditRowInfo row)
    {
        if (count == 0) firstSeq = row.Seq;
        count++; bytes += row.ApproxBytes; lastSeq = row.Seq;
        oldestMicros = Math.Min(oldestMicros, row.OccurredMicros); newestMicros = Math.Max(newestMicros, row.OccurredMicros);
        var year = AuditCanonical.FromMicros(row.OccurredMicros).UtcDateTime.Year;
        perYear[year] = perYear.GetValueOrDefault(year) + 1;
        if (keepDays is null) return;
        var older = AuditCanonical.FromMicros(row.OccurredMicros) < cutoff;
        if (prefixOpen && older)
        {
            if (prefixCount == 0) prefixFirst = row.Seq;
            prefixPrevLast = prefixLast; prefixLast = row.Seq; prefixLastBytes = row.ApproxBytes;
            prefixCount++; prefixBytes += row.ApproxBytes;
        }
        else { prefixOpen = false; if (older) olderOutsidePrefix++; }
    }

    public AuditRetentionReport Report() => new(count, count > 0 ? firstSeq : null, count > 0 ? lastSeq : null,
        count > 0 ? AuditCanonical.FromMicros(oldestMicros) : null, count > 0 ? AuditCanonical.FromMicros(newestMicros) : null, bytes, new SortedDictionary<int, long>(perYear));

    public AuditRetentionPreview Preview()
    {
        if (keepDays is not { } d) throw new InvalidOperationException("No keep-days given.");
        var n = prefixCount; var b = prefixBytes; var last = prefixLast; var kept = olderOutsidePrefix;
        if (n > 0 && n == count)
        {
            // every record is older than the cutoff: the newest (head) is never selected
            n--; b -= prefixLastBytes; last = prefixPrevLast; kept++;
        }
        return new AuditRetentionPreview(d, cutoff, count, n, n > 0 ? prefixFirst : null, n > 0 ? last : null, n > 0 ? b : 0, kept);
    }
}

public static class AuditRetentionText
{
    public const string DefaultPolicy = "Policy: INDEFINITE retention; deletion is DISABLED (owner question 4.6-Q1 is open). Nothing is deleted by this command.";

    public static void WriteReport(TextWriter o, AuditStream stream, AuditRetentionReport r)
    {
        var inv = CultureInfo.InvariantCulture;
        o.WriteLine($"Stream: {stream.Key}");
        o.WriteLine(DefaultPolicy);
        o.WriteLine($"Records: {r.Count}" + (r.FirstSeq is { } f ? $" (sequence {f}..{r.LastSeq})" : ""));
        o.WriteLine($"Oldest: {(r.Oldest is { } a ? a.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", inv) : "none")}");
        o.WriteLine($"Newest: {(r.Newest is { } b ? b.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", inv) : "none")}");
        o.WriteLine($"Approximate size: {r.ApproxBytes} bytes (estimate from stored fields, not the table size on disk)");
        foreach (var (year, n) in r.PerYear) o.WriteLine($"  {year}: {n} record(s)");
    }

    public static void WritePreview(TextWriter o, AuditStream stream, AuditRetentionPreview p)
    {
        var inv = CultureInfo.InvariantCulture;
        o.WriteLine($"Stream: {stream.Key}");
        o.WriteLine($"Retention PREVIEW for --keep-days {p.KeepDays} (cutoff {p.Cutoff.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", inv)}).");
        o.WriteLine($"Records in stream: {p.Total}. A policy like this WOULD remove {p.WouldRemoveCount} record(s)"
            + (p.WouldRemoveFirstSeq is { } f ? $", sequence {f}..{p.WouldRemoveLastSeq}, about {p.WouldRemoveApproxBytes} bytes" : "")
            + $". Older records kept for chain safety: {p.OlderButKept}.");
        o.WriteLine("NOTHING IS DELETED. Audit deletion is NOT IMPLEMENTED (owner question 4.6-Q1 is open); the policy in force is indefinite retention.");
    }
}
