using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasm.Infrastructure.Installer;

/// <summary>
/// Phase 4.5 E4 S1b, Q6 solution (owner decision D-544: preserve all customer data, fail closed): what makes an existing <c>data\</c>, <c>secrets\</c> or <c>config\</c> directory a "recognizable preserved HASM data set", and what "the journal matches" means.
/// A first install writes ONE marker file <see cref="FileName"/> directly inside each of the three directories, as the LAST step of the install (the commit point). The marker records the set id, the kind and the install-journal entry that was current at
/// that moment (its sequence number and entry hash). The journal is an append-only hash chain (<see cref="InstallJournalChain"/>): every later entry (an upgrade, a repair) links to the previous one, so the marker stays valid across upgrades.
/// A later install over the directory accepts it only when the marker parses strictly, its self-checksum holds, its kind equals the directory, and the caller's journal evidence (the entry at the marker's sequence and EVERY later entry up to the current head)
/// contains an entry with the marker's sequence and hash and a verified, gap-free hash chain from there. WHAT THE CHAIN CANNOT PROVE: without an externally anchored head (<see cref="JournalAnchor"/>, supplied by the later OS slice from a source outside the
/// preserved directories) the evidence may have been cut back to the marker's own entry or any later entry, or continued on a fork after it; only journals that end before the marker's entry, omit it, are internally broken or belong to another set are refused.
/// With an anchor the LAST entry must equal the anchored sequence and hash, which closes truncation and forks. Adoption never writes into a preserved area (the decision function denies every overwrite and removal there), so accepting a stale journal cannot lose data;
/// it can only let the install continue to the preflight and migration-prefix check of design rule 5, which refuse on their own evidence.
/// The marker is NOT an authenticity proof: it has no secret key (key custody is E5 and decided nowhere here), so it detects accidents, a foreign directory and a mismatched or older journal, not a deliberate forgery by someone who can already write the directory.
/// Pure: bytes in, verdict out. Reading the directory and the journal is done by the caller through <see cref="IExistingAreaProbe"/>.
/// </summary>
public static class PreservedSetMarker
{
    public const string FileName = "hasm-preserved-set.json";
    public const int FormatVersion = 1;
    public const int MaxBytes = 4096;

    public sealed record Marker(int Format, string Kind, string SetId, long JournalSequence, string JournalHeadSha256);

    public sealed record ParseResult(bool Ok, string Code, Marker? Marker);

    private static string Kind(LayoutArea area) => area switch
    {
        LayoutArea.Data => "data",
        LayoutArea.Secrets => "secrets",
        LayoutArea.Config => "config",
        _ => throw new ArgumentOutOfRangeException(nameof(area), "Only data, secrets and config carry a preserved-set marker."),
    };

    private static string Body(Marker m) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"hasm-preserved-set;format={m.Format};kind={m.Kind};set={m.SetId};seq={m.JournalSequence};head={m.JournalHeadSha256}");

    private static string Checksum(Marker m) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Body(m))));

    public static bool IsLowerHex64(string v) => v.Length == 64 && v.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>Canonical marker bytes for a new set. Throws for a non-canonical id or head: the caller never builds a marker from unvalidated text.</summary>
    public static byte[] Create(LayoutArea area, Guid setId, long journalSequence, string journalHeadSha256)
    {
        if (setId == Guid.Empty || journalSequence < 0 || !IsLowerHex64(journalHeadSha256)) throw new ArgumentException("invalid marker input");
        var m = new Marker(FormatVersion, Kind(area), setId.ToString("D"), journalSequence, journalHeadSha256);
        var dto = new Dto { Format = m.Format, Kind = m.Kind, SetId = m.SetId, JournalSequence = m.JournalSequence, JournalHeadSha256 = m.JournalHeadSha256, Checksum = Checksum(m) };
        return JsonSerializer.SerializeToUtf8Bytes(dto, new JsonSerializerOptions { WriteIndented = false });
    }

    private sealed class Dto
    {
        [JsonPropertyName("format")] public int Format { get; set; }
        [JsonPropertyName("kind")] public string? Kind { get; set; }
        [JsonPropertyName("setId")] public string? SetId { get; set; }
        [JsonPropertyName("journalSequence")] public long JournalSequence { get; set; }
        [JsonPropertyName("journalHeadSha256")] public string? JournalHeadSha256 { get; set; }
        [JsonPropertyName("checksum")] public string? Checksum { get; set; }
    }

    public static ParseResult Parse(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return new(false, "marker_unreadable", null);
        if (bytes.Length > MaxBytes) return new(false, "marker_too_large", null);
        Dto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<Dto>(bytes, new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, MaxDepth = 4 });
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { return new(false, "marker_malformed", null); }
        if (dto is null || dto.Kind is null || dto.SetId is null || dto.JournalHeadSha256 is null || dto.Checksum is null) return new(false, "marker_malformed", null);
        if (dto.Format != FormatVersion) return new(false, "marker_format_unsupported", null);
        if (dto.Kind is not ("data" or "secrets" or "config")) return new(false, "marker_kind_invalid", null);
        if (!Guid.TryParseExact(dto.SetId, "D", out var id) || id == Guid.Empty || !string.Equals(id.ToString("D"), dto.SetId, StringComparison.Ordinal)) return new(false, "marker_set_id_invalid", null);
        if (dto.JournalSequence < 0 || !IsLowerHex64(dto.JournalHeadSha256)) return new(false, "marker_journal_invalid", null);
        var m = new Marker(dto.Format, dto.Kind, dto.SetId, dto.JournalSequence, dto.JournalHeadSha256);
        if (!string.Equals(Checksum(m), dto.Checksum, StringComparison.Ordinal)) return new(false, "marker_checksum_mismatch", null);
        return new(true, "", m);
    }
}

/// <summary>One install-journal entry. <see cref="HashSha256"/> = SHA-256 of the canonical text of sequence, previous hash and payload digest (see <see cref="InstallJournalChain.ComputeHash"/>); the payload digest is opaque to this helper (the journal content is a later slice).</summary>
public sealed record InstallJournalEntry(long Sequence, string PreviousHashSha256, string PayloadSha256, string HashSha256);

/// <summary>The current journal head as recorded OUTSIDE the preserved directories (later OS slice; for example a signed or ACL-protected record). When present, the evidence must end exactly there.</summary>
public sealed record JournalAnchor(long Sequence, string HashSha256);

/// <summary>The evidence the caller supplies: the set id and the journal entries from the marker's own sequence up to the current head, in order, and optionally the externally anchored head.</summary>
public sealed record InstallJournalEvidence(string SetId, IReadOnlyList<InstallJournalEntry> EntriesFromMarker, JournalAnchor? Anchor = null);

public static class InstallJournalChain
{
    /// <summary>The previous-hash value of the very first entry (sequence 0) of a journal.</summary>
    public static readonly string Genesis = new('0', 64);

    public static string ComputeHash(long sequence, string previousHash, string payloadSha256) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"hasm-install-journal;seq={sequence};prev={previousHash};payload={payloadSha256}"))));

    /// <summary>Builds the next entry; the first entry follows <see cref="Genesis"/>.</summary>
    public static InstallJournalEntry Next(InstallJournalEntry? previous, string payloadSha256)
    {
        var seq = previous is null ? 0 : previous.Sequence + 1;
        var prev = previous?.HashSha256 ?? Genesis;
        return new InstallJournalEntry(seq, prev, payloadSha256, ComputeHash(seq, prev, payloadSha256));
    }

    private static bool Consistent(InstallJournalEntry e) =>
        e.Sequence >= 0 && PreservedSetMarker.IsLowerHex64(e.PreviousHashSha256) && PreservedSetMarker.IsLowerHex64(e.PayloadSha256) && PreservedSetMarker.IsLowerHex64(e.HashSha256)
        && (e.Sequence != 0 || string.Equals(e.PreviousHashSha256, Genesis, StringComparison.Ordinal))
        && string.Equals(ComputeHash(e.Sequence, e.PreviousHashSha256, e.PayloadSha256), e.HashSha256, StringComparison.Ordinal);

    /// <summary>
    /// True only when the evidence is for the marker's set, starts with the marker's entry (same sequence and hash), every following entry links to its predecessor with a recomputed, matching hash and the next sequence number
    /// (an entry with sequence 0 must follow <see cref="Genesis"/>), and, when an anchor is supplied, the last entry is exactly the anchored head. Without an anchor head freshness is NOT proven (see the type comment of <see cref="PreservedSetMarker"/>).
    /// </summary>
    public static bool Verify(PreservedSetMarker.Marker marker, InstallJournalEvidence? evidence)
    {
        if (evidence is null || evidence.EntriesFromMarker is null || evidence.EntriesFromMarker.Count == 0) return false;
        if (!string.Equals(evidence.SetId, marker.SetId, StringComparison.Ordinal)) return false;
        var first = evidence.EntriesFromMarker[0];
        if (first is null || first.Sequence != marker.JournalSequence || !string.Equals(first.HashSha256, marker.JournalHeadSha256, StringComparison.Ordinal) || !Consistent(first)) return false;
        for (var i = 1; i < evidence.EntriesFromMarker.Count; i++)
        {
            var prev = evidence.EntriesFromMarker[i - 1];
            var cur = evidence.EntriesFromMarker[i];
            if (cur is null || cur.Sequence != prev.Sequence + 1 || !string.Equals(cur.PreviousHashSha256, prev.HashSha256, StringComparison.Ordinal) || !Consistent(cur)) return false;
        }
        if (evidence.Anchor is { } a)
        {
            var last = evidence.EntriesFromMarker[^1];
            if (last.Sequence != a.Sequence || !string.Equals(last.HashSha256, a.HashSha256, StringComparison.Ordinal)) return false;
        }
        return true;
    }
}

/// <summary>One directory entry as listed by the probe. The kind matters: a marker or an area folder that is a directory or reparse point of the wrong kind is never trusted.</summary>
public sealed record DirEntry(string Name, bool IsDirectory, bool IsReparsePoint);

/// <summary>What the classifier and the gate may ask of the file system. Every member returns null when the answer could not be obtained (fail closed). Implemented by the OS slice; faked in tests. A caller takes ONE <see cref="AreaSnapshot"/> per folder; no decision re-reads.</summary>
public interface IExistingAreaProbe
{
    /// <summary>True, false, or null when unknown. A reparse point at the path must be reported as null or refused by the implementation.</summary>
    bool? DirectoryExists(string path);
    /// <summary>Entries directly inside the directory, or null when unreadable.</summary>
    IReadOnlyList<DirEntry>? ListEntries(string path);
    /// <summary>At most <paramref name="maxBytes"/>+1 bytes of the file, or null when unreadable.</summary>
    byte[]? ReadFile(string path, int maxBytes);
}

/// <summary>Everything one inspection of one folder observed, taken once (existence, listing, marker bytes). Decisions are pure functions of a snapshot, so a folder cannot change between two reads inside one decision.</summary>
public sealed record AreaSnapshot(bool? Exists, IReadOnlyList<DirEntry>? Entries, byte[]? MarkerBytes);

public static class ExistingAreaClassifier
{
    /// <summary>Reads the folder exactly once: existence, listing and (only when the exact marker file name is listed as a plain file) the marker bytes.</summary>
    public static AreaSnapshot Snapshot(string dir, IExistingAreaProbe probe)
    {
        var exists = probe.DirectoryExists(dir);
        if (exists != true) return new AreaSnapshot(exists, null, null);
        var entries = probe.ListEntries(dir);
        byte[]? marker = null;
        if (entries is not null && entries.Any(e => e.Name == PreservedSetMarker.FileName && !e.IsDirectory && !e.IsReparsePoint))
            marker = probe.ReadFile(dir + "\\" + PreservedSetMarker.FileName, PreservedSetMarker.MaxBytes);
        return new AreaSnapshot(true, entries, marker);
    }

    /// <summary>Convenience: one snapshot, then <see cref="Classify(LayoutArea, AreaSnapshot, InstallJournalEvidence?)"/>.</summary>
    public static ExistingContentOutcome Classify(LayoutArea area, InstallLayout layout, IExistingAreaProbe probe, InstallJournalEvidence? journal) =>
        area is LayoutArea.Data or LayoutArea.Secrets or LayoutArea.Config ? Classify(area, Snapshot(layout.PathOf(area), probe), journal) : ExistingContentOutcome.NotApplicable;

    /// <summary>Classifies the existing <c>data\</c>, <c>secrets\</c> or <c>config\</c> directory from ONE snapshot with the Q6 marker rule, then applies <see cref="PreservationRules.ClassifyExisting"/>.</summary>
    public static ExistingContentOutcome Classify(LayoutArea area, AreaSnapshot snapshot, InstallJournalEvidence? journal)
    {
        if (area is not (LayoutArea.Data or LayoutArea.Secrets or LayoutArea.Config)) return ExistingContentOutcome.NotApplicable;
        if (snapshot.Exists is null) return ExistingContentOutcome.RefuseForeignContent; // unknown is never "absent"
        if (snapshot.Exists == false) return PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(false, 0, false, false, null));
        var entries = snapshot.Entries;
        if (entries is null) return PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(true, -1, false, false, null));

        // The exact canonical name wins; any other spelling of it is a different (foreign) entry, and a directory or reparse point under that name is never a marker.
        var exact = entries.FirstOrDefault(e => e.Name == PreservedSetMarker.FileName);
        var variant = entries.Any(e => e.Name != PreservedSetMarker.FileName && string.Equals(e.Name, PreservedSetMarker.FileName, StringComparison.OrdinalIgnoreCase));
        var hasMarker = exact is not null || variant;
        var valid = false;
        bool? journalMatches = null;
        if (exact is { IsDirectory: false, IsReparsePoint: false } && !variant)
        {
            var parsed = PreservedSetMarker.Parse(snapshot.MarkerBytes);
            if (parsed.Ok && parsed.Marker!.Kind == area.ToString().ToLowerInvariant())
            {
                valid = true;
                journalMatches = InstallJournalChain.Verify(parsed.Marker, journal);
            }
        }
        return PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(true, entries.Count, hasMarker, valid, journalMatches));
    }
}
