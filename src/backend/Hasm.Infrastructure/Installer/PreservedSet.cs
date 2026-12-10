using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasm.Infrastructure.Installer;

/// <summary>
/// Phase 4.5 E4 S1b, Q6 solution (owner decision D-544: preserve all customer data, fail closed): what makes an existing <c>data\</c> or <c>secrets\</c> directory a "recognizable preserved HASM data set", and what "the journal matches" means.
/// A first install writes ONE marker file <see cref="FileName"/> directly inside each of the two directories. The marker records the set id, the kind (data or secrets) and the head of the install journal (sequence number and SHA-256 of its last entry)
/// at that time. A later install over the directory accepts it only when the marker parses strictly, its self-checksum holds, its kind equals the directory, and its set id, sequence and head equal the journal the caller supplies.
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
        _ => throw new ArgumentOutOfRangeException(nameof(area), "Only data and secrets carry a preserved-set marker."),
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
        if (dto.Kind is not ("data" or "secrets")) return new(false, "marker_kind_invalid", null);
        if (!Guid.TryParseExact(dto.SetId, "D", out var id) || id == Guid.Empty || !string.Equals(id.ToString("D"), dto.SetId, StringComparison.Ordinal)) return new(false, "marker_set_id_invalid", null);
        if (dto.JournalSequence < 0 || !IsLowerHex64(dto.JournalHeadSha256)) return new(false, "marker_journal_invalid", null);
        var m = new Marker(dto.Format, dto.Kind, dto.SetId, dto.JournalSequence, dto.JournalHeadSha256);
        if (!string.Equals(Checksum(m), dto.Checksum, StringComparison.Ordinal)) return new(false, "marker_checksum_mismatch", null);
        return new(true, "", m);
    }
}

/// <summary>The head of the install journal the caller holds for this installation (plain data; the journal itself is a later slice).</summary>
public sealed record InstallJournalHead(string SetId, long Sequence, string HeadSha256);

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
    /// <summary>Classifies the existing <c>data\</c> or <c>secrets\</c> directory with the Q6 marker rule, then applies <see cref="PreservationRules.ClassifyExisting"/>. Other areas are not applicable.</summary>
    public static ExistingContentOutcome Classify(LayoutArea area, InstallLayout layout, IExistingAreaProbe probe, InstallJournalHead? journal)
    {
        if (area is not (LayoutArea.Data or LayoutArea.Secrets)) return ExistingContentOutcome.NotApplicable;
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
            if (parsed.Ok && parsed.Marker!.Kind == (area == LayoutArea.Data ? "data" : "secrets"))
            {
                valid = true;
                var m = parsed.Marker;
                journalMatches = journal is not null
                    && string.Equals(journal.SetId, m.SetId, StringComparison.Ordinal)
                    && journal.Sequence == m.JournalSequence
                    && string.Equals(journal.HeadSha256, m.JournalHeadSha256, StringComparison.Ordinal);
            }
        }
        return PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(true, names.Count, hasMarker, valid, journalMatches));
    }
}
