using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hasm.Infrastructure.Audit;

// Phase 4.6 slice S3 (docs/PHASE-4.6.md, D-568): audit EXPORT file format and its offline chain verification. PURE and READ-ONLY: it takes records already read elsewhere and a string, touches no database, file, key store or chain,
// never deletes or repairs anything. INERT: no command, endpoint or service calls it yet (the `Hasm.Admin audit-export`/`audit-verify` wiring and the destination copy are the next step, S3b/S4).
//
// File (UTF-8, '\n' separated, canonical JSON, fixed property order, hex for byte arrays):
//   line 1   manifest: {"format":"hasm-audit-export-v1","stream":..,"firstSeq":..,"lastSeq":..,"count":..,"startPrevHash":hex,"headHash":hex,"recordsSha256":hex,"exportedAt":..}
//   line 2.. one record per line, ascending seq, every stored field including prevHash, hash and mac.
// recordsSha256 = SHA-256 over every record line followed by '\n'. One stream per file (company isolation: the export of one stream never carries another stream's rows).

public sealed record AuditExportReport(AuditVerdict Verdict, string Stream, long Count, long? FirstSeq, long? LastSeq, string HeadHash, IReadOnlyList<AuditFinding> Findings)
{
    public IEnumerable<AuditFinding> Failures => Findings.Where(f => f.Severity == FindingSeverity.Failure);
}

public static class AuditExport
{
    public const string Format = "hasm-audit-export-v1";
    public const long MaxExportChars = 256L * 1024 * 1024;
    private static readonly JsonWriterOptions W = new() { Encoder = JavaScriptEncoder.Default, Indented = false };

    /// <summary>Builds the export of ONE stream from contiguous records (ascending seq). Throws ArgumentException on mixed streams, gaps or broken links: an export is never produced from an inconsistent set.</summary>
    public static string Write(AuditStream stream, IReadOnlyList<AuditRecord> records, DateTimeOffset exportedAt)
    {
        ArgumentNullException.ThrowIfNull(records);
        for (var i = 0; i < records.Count; i++)
        {
            var r = records[i];
            if (r.StreamKey != stream.Key) throw new ArgumentException("A record belongs to another stream.", nameof(records));
            if (i > 0 && (r.Seq != records[i - 1].Seq + 1 || !r.PrevHash.AsSpan().SequenceEqual(records[i - 1].Hash))) throw new ArgumentException("Records are not a contiguous linked chain.", nameof(records));
        }
        var lines = records.Select(RecordLine).ToList();
        var sb = new StringBuilder();
        foreach (var l in lines) sb.Append(l).Append('\n');
        var body = sb.ToString();
        var start = records.Count > 0 ? records[0].PrevHash : AuditCanonical.GenesisHash(stream.Key);
        var head = records.Count > 0 ? records[^1].Hash : start;
        return ManifestLine(stream.Key, records.Count > 0 ? records[0].Seq : 0, records.Count > 0 ? records[^1].Seq : 0, records.Count, start, head, Sha(body), exportedAt) + "\n" + body;
    }

    internal static string ManifestLine(string stream, long first, long last, long count, byte[] start, byte[] head, string recordsSha, DateTimeOffset at)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, W))
        {
            w.WriteStartObject();
            w.WriteString("format", Format); w.WriteString("stream", stream);
            w.WriteString("firstSeq", first.ToString(CultureInfo.InvariantCulture)); w.WriteString("lastSeq", last.ToString(CultureInfo.InvariantCulture)); w.WriteString("count", count.ToString(CultureInfo.InvariantCulture));
            w.WriteString("startPrevHash", Hex(start)); w.WriteString("headHash", Hex(head)); w.WriteString("recordsSha256", recordsSha);
            w.WriteString("exportedAt", at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    internal static string RecordLine(AuditRecord r)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, W))
        {
            w.WriteStartObject();
            w.WriteString("streamKey", r.StreamKey);
            w.WriteString("seq", r.Seq.ToString(CultureInfo.InvariantCulture));
            w.WriteString("eventId", r.EventId.ToString("D"));
            w.WriteString("occurredMicros", r.OccurredMicros.ToString(CultureInfo.InvariantCulture));
            w.WriteString("eventType", r.EventType.ToString(CultureInfo.InvariantCulture));
            w.WriteString("companyId", r.CompanyId?.ToString("D") ?? "");
            w.WriteString("actorUserId", r.ActorUserId?.ToString("D") ?? "");
            w.WriteString("targetUserId", r.TargetUserId?.ToString("D") ?? "");
            w.WriteString("subjectId", r.SubjectId?.ToString("D") ?? "");
            w.WriteString("legacyRef", r.LegacyRef?.ToString(CultureInfo.InvariantCulture) ?? "");
            if (r.Detail is null) w.WriteNull("detail"); else w.WriteString("detail", r.Detail);
            w.WriteString("formatVersion", r.FormatVersion.ToString(CultureInfo.InvariantCulture));
            w.WriteString("keyId", r.KeyId);
            w.WriteString("prevHash", Hex(r.PrevHash)); w.WriteString("hash", Hex(r.Hash)); w.WriteString("mac", Hex(r.Mac));
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    internal static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();
    internal static string Sha(string s) => Hex(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}

/// <summary>
/// Recomputes the whole chain from an export. Verified only when EVERY record hash, link, sequence and MAC checks AND the head equals an externally supplied anchor (<c>anchoredHeadHash</c>, e.g. from the protected checkpoint store);
/// without keys or without an anchor the result is Incomplete (never Verified); any contradiction is Failed. Findings carry codes and sequence numbers only (never keys, details or payloads).
/// </summary>
public static class AuditExportVerifier
{
    public const int MaxReportedFindings = 100;

    /// <param name="checkpointHashes">Optional: record hashes of AUTHENTIC checkpoints (MAC and chain already checked by the caller) keyed by sequence number. Every exported record whose sequence has an entry must carry exactly that
    /// hash, otherwise <c>checkpoint_mismatch</c> (Failure): a key holder who rewrites the history and re-anchors only the new head is caught by the older checkpoints, as in <see cref="AuditVerifier"/>.</param>
    public static AuditExportReport Verify(string? export, AuditKeyRing? keys, AuditStream? expectedStream = null, string? anchoredHeadHash = null, IReadOnlyDictionary<long, byte[]>? checkpointHashes = null)
    {
        var findings = new List<AuditFinding>();
        var omitted = 0; var failed = false; var incomplete = false;
        void Add(string code, FindingSeverity sev, long? seq = null)
        {
            if (sev == FindingSeverity.Failure) failed = true; else if (sev == FindingSeverity.Incomplete) incomplete = true;
            if (findings.Count >= MaxReportedFindings) { omitted++; return; }
            findings.Add(new AuditFinding(code, sev, seq, code));
        }
        AuditExportReport Done(string stream, long count, long? first, long? last, string head)
        {
            var v = failed ? AuditVerdict.Failed : incomplete ? AuditVerdict.Incomplete : AuditVerdict.Verified;
            return new AuditExportReport(v, stream, count, first, last, head, findings);
        }
        AuditExportReport Fail(string code) { Add(code, FindingSeverity.Failure); return Done("", 0, null, null, ""); }
        try
        {
            if (string.IsNullOrEmpty(export) || export.Length > AuditExport.MaxExportChars) return Fail("export_malformed");
            if (export[^1] != '\n') return Fail("export_malformed");
            var lines = export[..^1].Split('\n');
            if (!TryManifest(lines[0], out var m)) return Fail("export_manifest_invalid");
            var stream = m.Stream;
            if (expectedStream is { } es && es.Key != stream) return Fail("export_wrong_stream");
            if (!AuditStream.TryParse(stream, out _)) return Fail("export_manifest_invalid");

            var body = string.Concat(lines.Skip(1).Select(l => l + "\n"));
            if (AuditExport.Sha(body) != m.RecordsSha) Add("export_records_hash_mismatch", FindingSeverity.Failure);
            if (lines.Length - 1 != m.Count) Add("export_count_mismatch", FindingSeverity.Failure);

            byte[]? prev = null; long? expectSeq = null, firstSeen = null, lastSeen = null; var keyMissing = false;
            byte[] lastHash = Convert.FromHexString(m.StartPrev);
            for (var i = 1; i < lines.Length; i++)
            {
                if (!TryRecord(lines[i], out var r)) { Add("export_record_malformed", FindingSeverity.Failure, null); continue; }
                firstSeen ??= r.Seq; lastSeen = r.Seq;
                if (r.StreamKey != stream) { Add("record_wrong_stream", FindingSeverity.Failure, r.Seq); continue; }
                if (expectSeq is { } e && r.Seq != e) Add("sequence_gap_or_reorder", FindingSeverity.Failure, r.Seq);
                if (i == 1)
                {
                    if (r.Seq != m.First) Add("first_sequence_mismatch", FindingSeverity.Failure, r.Seq);
                    if (!r.PrevHash.AsSpan().SequenceEqual(Convert.FromHexString(m.StartPrev))) Add("start_link_mismatch", FindingSeverity.Failure, r.Seq);
                    if (r.Seq == 1 && !r.PrevHash.AsSpan().SequenceEqual(AuditCanonical.GenesisHash(stream))) Add("genesis_mismatch", FindingSeverity.Failure, r.Seq);
                    if (r.Seq != 1) Add("export_starts_after_genesis", FindingSeverity.Note, r.Seq);
                }
                else if (prev is not null && !r.PrevHash.AsSpan().SequenceEqual(prev)) Add("link_broken", FindingSeverity.Failure, r.Seq);
                expectSeq = r.Seq + 1; prev = r.Hash; lastHash = r.Hash;
                if (checkpointHashes is not null && checkpointHashes.TryGetValue(r.Seq, out var cpHash) && !CryptographicOperations.FixedTimeEquals(cpHash, r.Hash))
                    Add("checkpoint_mismatch", FindingSeverity.Failure, r.Seq);

                if (keys is null)
                {
                    // hash only: recompute without a key
                    if (!AuditCanonical.IsSupported(r.FormatVersion)) Add("unsupported_format", FindingSeverity.Failure, r.Seq); // content cannot be recomputed: never Incomplete (a tamper could hide behind it)
                    else if (!HashOk(r)) Add("hash_mismatch", FindingSeverity.Failure, r.Seq);
                }
                else
                {
                    switch (AuditVerifier.CheckRecord(r, keys))
                    {
                        case RecordCheck.Ok: break;
                        case RecordCheck.HashMismatch: Add("hash_mismatch", FindingSeverity.Failure, r.Seq); break;
                        case RecordCheck.MacInvalid: Add("mac_invalid", FindingSeverity.Failure, r.Seq); break;
                        case RecordCheck.KeyMissing: keyMissing = true; if (!HashOk(r)) Add("hash_mismatch", FindingSeverity.Failure, r.Seq); break;
                        default: Add("unsupported_format", FindingSeverity.Failure, r.Seq); break;
                    }
                }
            }
            if (m.Count > 0 && (firstSeen != m.First || lastSeen != m.Last)) Add("manifest_range_mismatch", FindingSeverity.Failure);
            if (m.Count == 0 && (m.First != 0 || m.Last != 0)) Add("manifest_range_mismatch", FindingSeverity.Failure);
            var head = AuditExport.Hex(lastHash);
            if (head != m.Head) Add("head_mismatch", FindingSeverity.Failure);
            if (keys is null) Add("macs_not_checked_no_keys", FindingSeverity.Incomplete); // also for a zero-record export: Verified needs keys AND an anchor
            if (m.Count == 0 && head != AuditExport.Hex(AuditCanonical.GenesisHash(stream))) Add("empty_export_not_genesis", FindingSeverity.Incomplete);
            if (keyMissing) Add("key_missing", FindingSeverity.Incomplete);
            if (anchoredHeadHash is null) Add("head_not_anchored", FindingSeverity.Incomplete);
            else if (!string.Equals(anchoredHeadHash, head, StringComparison.OrdinalIgnoreCase)) Add("anchor_mismatch_possible_truncation_or_rewrite", FindingSeverity.Failure);
            return Done(stream, m.Count, m.Count > 0 ? m.First : null, m.Count > 0 ? m.Last : null, head);
        }
        catch (Exception) { return Fail("export_verification_error"); }
    }

    private static bool HashOk(AuditRecord r)
    {
        if (r.PrevHash.Length != 32 || r.Hash.Length != 32) return false;
        return CryptographicOperations.FixedTimeEquals(AuditCanonical.ComputeHash(AuditCanonical.Serialize(r with { Hash = [], Mac = [] })), r.Hash);
    }

    private sealed record Manifest(string Stream, long First, long Last, long Count, string StartPrev, string Head, string RecordsSha);

    private static bool IsHex(string s, int bytes) => s.Length == bytes * 2 && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool TryManifest(string line, out Manifest m)
    {
        m = null!;
        try
        {
            using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 2 });
            string[] names = ["format", "stream", "firstSeq", "lastSeq", "count", "startPrevHash", "headHash", "recordsSha256", "exportedAt"];
            var v = ReadStrings(doc.RootElement, names); if (v is null || v[0] != AuditExport.Format) return false;
            if (!long.TryParse(v[2], NumberStyles.None, CultureInfo.InvariantCulture, out var f) || !long.TryParse(v[3], NumberStyles.None, CultureInfo.InvariantCulture, out var l) || !long.TryParse(v[4], NumberStyles.None, CultureInfo.InvariantCulture, out var c)) return false;
            if (!IsHex(v[5], 32) || !IsHex(v[6], 32) || !IsHex(v[7], 32)) return false;
            if (!DateTimeOffset.TryParseExact(v[8], "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)) return false;
            var cand = new Manifest(v[1], f, l, c, v[5], v[6], v[7]);
            // canonical: re-encoding must reproduce the line (no duplicate or reordered properties, no escapes)
            if (AuditExport.ManifestLine(v[1], f, l, c, Convert.FromHexString(v[5]), Convert.FromHexString(v[6]), v[7], at) != line) return false;
            m = cand; return true;
        }
        catch (Exception) { return false; }
    }

    private static string[]? ReadStrings(JsonElement root, string[] names)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        var v = new string[names.Length]; var i = 0;
        foreach (var p in root.EnumerateObject())
        {
            if (i >= names.Length || p.Name != names[i] || p.Value.ValueKind != JsonValueKind.String) return null;
            v[i++] = p.Value.GetString()!;
        }
        return i == names.Length ? v : null;
    }

    private static bool TryRecord(string line, out AuditRecord r)
    {
        r = null!;
        try
        {
            using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 2 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var props = doc.RootElement.EnumerateObject().ToList();
            string[] names = ["streamKey", "seq", "eventId", "occurredMicros", "eventType", "companyId", "actorUserId", "targetUserId", "subjectId", "legacyRef", "detail", "formatVersion", "keyId", "prevHash", "hash", "mac"];
            if (props.Count != names.Length) return false;
            var v = new string?[names.Length];
            for (var i = 0; i < names.Length; i++)
            {
                if (props[i].Name != names[i]) return false;
                var k = props[i].Value.ValueKind;
                if (i == 10 && k == JsonValueKind.Null) { v[i] = null; continue; }
                if (k != JsonValueKind.String) return false;
                v[i] = props[i].Value.GetString();
            }
            Guid? G(string? s) => string.IsNullOrEmpty(s) ? null : Guid.ParseExact(s, "D");
            if (!long.TryParse(v[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seq) || !long.TryParse(v[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var micros)
                || !short.TryParse(v[4], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var et) || !short.TryParse(v[11], NumberStyles.None, CultureInfo.InvariantCulture, out var fv)) return false;
            long? legacy = null;
            if (!string.IsNullOrEmpty(v[9])) { if (!long.TryParse(v[9], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var lr)) return false; legacy = lr; }
            if (!IsHex(v[13]!, 32) || !IsHex(v[14]!, 32) || !IsHex(v[15]!, 32)) return false;
            var cand = new AuditRecord(v[0]!, seq, Guid.ParseExact(v[2]!, "D"), micros, et, G(v[5]), G(v[6]), G(v[7]), G(v[8]), legacy, v[10], fv, v[12]!, Convert.FromHexString(v[13]!), Convert.FromHexString(v[14]!), Convert.FromHexString(v[15]!));
            if (AuditExport.RecordLine(cand) != line) return false;
            r = cand; return true;
        }
        catch (Exception) { return false; }
    }
}
