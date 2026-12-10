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
/// contains an entry with the marker's sequence and hash and a verified, gap-free hash chain from there to the current head; a journal that is older, truncated, rewritten, for another set or silent about the marker's entry does not match.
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

/// <summary>The evidence the caller supplies: the set id and the journal entries from the marker's own sequence up to the CURRENT head, in order.</summary>
public sealed record InstallJournalEvidence(string SetId, IReadOnlyList<InstallJournalEntry> EntriesFromMarker);

public static class InstallJournalChain
{
    /// <summary>The previous-hash value of the very first entry of a journal.</summary>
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
        && string.Equals(ComputeHash(e.Sequence, e.PreviousHashSha256, e.PayloadSha256), e.HashSha256, StringComparison.Ordinal);

    /// <summary>True only when the evidence is for the marker's set, starts with the marker's entry (same sequence and hash) and every following entry links to its predecessor with a recomputed, matching hash and the next sequence number.</summary>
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
        return true;
    }
}

/// <summary>What the classifier may ask of the file system. Every member returns null when the answer could not be obtained (fail closed). Implemented by the OS slice; faked in tests.</summary>
public interface IExistingAreaProbe
{
    /// <summary>True, false, or null when unknown. A reparse point at the path must be reported as null or refused by the implementation.</summary>
    bool? DirectoryExists(string path);
    /// <summary>Entry names (not paths) directly inside the directory, or null when unreadable.</summary>
    IReadOnlyList<string>? ListEntryNames(string path);
    /// <summary>At most <paramref name="maxBytes"/>+1 bytes of the file, or null when unreadable.</summary>
    byte[]? ReadFile(string path, int maxBytes);
}

public static class ExistingAreaClassifier
{
    /// <summary>Classifies the existing <c>data\</c>, <c>secrets\</c> or <c>config\</c> directory with the Q6 marker rule, then applies <see cref="PreservationRules.ClassifyExisting"/>. Other areas are not applicable.</summary>
    public static ExistingContentOutcome Classify(LayoutArea area, InstallLayout layout, IExistingAreaProbe probe, InstallJournalEvidence? journal)
    {
        if (area is not (LayoutArea.Data or LayoutArea.Secrets or LayoutArea.Config)) return ExistingContentOutcome.NotApplicable;
        var dir = layout.PathOf(area);
        var exists = probe.DirectoryExists(dir);
        if (exists is null) return ExistingContentOutcome.RefuseForeignContent; // unknown is never "absent"
        if (exists == false) return PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(false, 0, false, false, null));
        var names = probe.ListEntryNames(dir);
        if (names is null) return PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(true, -1, false, false, null));

        var markerName = names.Contains(PreservedSetMarker.FileName) ? PreservedSetMarker.FileName : names.FirstOrDefault(n => string.Equals(n, PreservedSetMarker.FileName, StringComparison.OrdinalIgnoreCase));
        var hasMarker = markerName is not null;
        var valid = false;
        bool? journalMatches = null;
        if (hasMarker)
        {
            // Only the exact canonical name counts; a case variant is a different (foreign) file on a case-sensitive volume and is refused rather than trusted.
            var parsed = markerName == PreservedSetMarker.FileName
                ? PreservedSetMarker.Parse(probe.ReadFile(dir + "\\" + PreservedSetMarker.FileName, PreservedSetMarker.MaxBytes))
                : new PreservedSetMarker.ParseResult(false, "marker_name_case", null);
            if (parsed.Ok && parsed.Marker!.Kind == area.ToString().ToLowerInvariant())
            {
                valid = true;
                journalMatches = InstallJournalChain.Verify(parsed.Marker, journal);
            }
        }
        return PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(true, names.Count, hasMarker, valid, journalMatches));
    }
}
