using System.Globalization;
using System.Text;

namespace Hasm.Infrastructure.Audit;

// Phase 4.6 S3b/S4: the logic behind the Hasm.Admin commands audit-export, audit-export-verify, audit-copy, audit-retention-report and audit-retention-preview.
// Exit codes follow the existing audit commands: 0 ok/verified, 1 failed, 2 usage, 6 failed verification or inconsistent chain, 7 incomplete. Output carries codes, counts, sequence numbers and file names only: never key material, details or payloads.

public sealed record AuditExportArgs(AuditStream Stream, string OutPath, long? FromSeq, long? ToSeq);
public sealed record AuditVerifyArgs(string File, string? CheckpointDir);
public sealed record AuditCopyArgs(string File, string Destination, bool AllowIncomplete);
public sealed record AuditPreviewArgs(AuditStream Stream, int KeepDays);

/// <summary>Strict option parsing: each option at most once, no unknown option, values required. Returns null on any deviation (the caller prints the usage text).</summary>
public static class AuditCliArgs
{
    public const int MaxKeepDays = 100000;

    private static Dictionary<string, string>? Options(string[] args, int from, string[] valued, string[] flags)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = from; i < args.Length; i++)
        {
            var a = args[i];
            if (d.ContainsKey(a)) return null;
            if (flags.Contains(a, StringComparer.Ordinal)) { d[a] = ""; continue; }
            if (!valued.Contains(a, StringComparer.Ordinal) || i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1])) return null;
            d[a] = args[++i];
        }
        return d;
    }

    private static bool Seq(string? s, out long? value)
    {
        value = null;
        if (s is null) return true;
        if (!long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var v) || v < 1) return false;
        value = v; return true;
    }

    public static AuditExportArgs? ParseExport(string[] args)
    {
        if (args.Length < 4 || !AuditStream.TryParse(args[1], out var stream)) return null;
        var o = Options(args, 2, ["--out", "--from-seq", "--to-seq"], []);
        if (o is null || !o.TryGetValue("--out", out var path)) return null;
        if (!Seq(o.GetValueOrDefault("--from-seq"), out var from) || !Seq(o.GetValueOrDefault("--to-seq"), out var to)) return null;
        if (from is { } f && to is { } t && f > t) return null;
        return new AuditExportArgs(stream, path, from, to);
    }

    public static AuditVerifyArgs? ParseVerify(string[] args)
    {
        if (args.Length < 2 || args[1].StartsWith("--", StringComparison.Ordinal)) return null;
        var o = Options(args, 2, ["--checkpoint-dir"], []);
        return o is null ? null : new AuditVerifyArgs(args[1], o.GetValueOrDefault("--checkpoint-dir"));
    }

    public static AuditCopyArgs? ParseCopy(string[] args)
    {
        if (args.Length < 4 || args[1].StartsWith("--", StringComparison.Ordinal)) return null;
        var o = Options(args, 2, ["--dest"], ["--allow-incomplete"]);
        return o is null || !o.TryGetValue("--dest", out var dest) ? null : new AuditCopyArgs(args[1], dest, o.ContainsKey("--allow-incomplete"));
    }

    public static AuditStream? ParseRetentionReport(string[] args) => args.Length == 2 && AuditStream.TryParse(args[1], out var s) ? s : null;

    public static AuditPreviewArgs? ParsePreview(string[] args)
    {
        if (args.Length != 4 || args[2] != "--keep-days" || !AuditStream.TryParse(args[1], out var s)) return null;
        return int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= MaxKeepDays ? new AuditPreviewArgs(s, days) : null;
    }
}

public static class AuditExportCommands
{
    public const int Ok = 0, Failed = 1, AuditFailed = 6, AuditIncomplete = 7;
    /// <summary>Largest export file accepted for verification or copy (the format caps the text at 256 million characters).</summary>
    public const long MaxFileBytes = 1024L * 1024 * 1024;

    // ---- audit-export ----

    public static async Task<int> RunExportAsync(AuditExportArgs a, IAuditRecordSource source, TimeProvider time, TextWriter o, TextWriter e, CancellationToken ct = default)
    {
        // the destination is checked BEFORE anything is read, and again at the write
        if (AuditFileSafety.CheckNewFile(a.OutPath) is { } early) { e.WriteLine($"audit-export refused ({early}); nothing was written."); return Failed; }
        IReadOnlyList<AuditRecord> records;
        try { records = await source.ReadRangeAsync(a.Stream, a.FromSeq, a.ToSeq, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { e.WriteLine("audit-export failed (stream_unreadable); nothing was written and the stream was not changed."); return Failed; }
        if (records.Count == 0) { e.WriteLine("audit-export refused (no_records_in_range); nothing was written."); return Failed; }
        // company isolation, belt and braces on top of the stream-key filter: every row must belong to exactly the requested stream and company
        if (records.Any(r => r.StreamKey != a.Stream.Key || r.CompanyId != a.Stream.CompanyId)) { e.WriteLine("audit-export refused (stream_isolation_violation); nothing was written."); return Failed; }
        string text;
        try { text = AuditExport.Write(a.Stream, records, time.GetUtcNow()); }
        catch (ArgumentException) { e.WriteLine("audit-export refused (chain_inconsistent): the stored rows have a gap or a broken link; run audit-verify. Nothing was written."); return AuditFailed; }
        if (text.Length > AuditExport.MaxExportChars) { e.WriteLine("audit-export refused (export_too_large): narrow the range with --from-seq/--to-seq. Nothing was written."); return Failed; }
        var bytes = new UTF8Encoding(false).GetBytes(text);
        if (AuditFileSafety.WriteNewAtomic(a.OutPath, bytes) is { } code) { e.WriteLine($"audit-export refused ({code}); nothing was written."); return Failed; }
        o.WriteLine($"Export written: {Path.GetFileName(a.OutPath)} (stream {a.Stream.Key}, {records.Count} record(s), sequence {records[0].Seq}..{records[^1].Seq}, sha256 {AuditFileSafety.Sha256Hex(bytes)}).");
        o.WriteLine("The stream was read in a read-only snapshot and was not changed. Verify offline with audit-export-verify; keep the file and the checkpoint copies apart.");
        return Ok;
    }

    // ---- verification (shared by audit-export-verify and audit-copy) ----

    /// <summary>Builds key ring and checkpoint store for OFFLINE verification. Keys may be unavailable (then the verdict is at best Incomplete); a checkpoint directory may be absent (no anchor, Incomplete).</summary>
    public static (AuditKeyRing? Keys, ICheckpointStore? Store) LoadEvidence(AuditOptions options, string? checkpointDirOverride)
    {
        AuditKeyRing? keys = options.KeyDirectory is null ? null : new FileAuditKeyRing(options);
        var dir = checkpointDirOverride ?? options.CheckpointDirectory;
        ICheckpointStore? store = dir is null ? null : new FileCheckpointStore(dir, enforcePermissions: false);
        return (keys, store);
    }

    /// <summary>
    /// Verifies the exact bytes of an export. The anchor is the head hash of a checkpoint with a valid MAC (key required) whose sequence equals the export's last sequence. A valid checkpoint NEWER than the export's end
    /// makes the result Incomplete (a truncated or partial export); one that contradicts the export's head makes it Failed.
    /// </summary>
    public static async Task<AuditExportReport> VerifyBytesAsync(byte[] bytes, AuditKeyRing? keys, ICheckpointStore? store, CancellationToken ct = default)
    {
        string text;
        try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); }
        catch (ArgumentException) { return AuditExportVerifier.Verify(null, keys); }   // not UTF-8: the verifier reports export_malformed
        var first = AuditExportVerifier.Verify(text, keys);
        if (first.Failures.Any() || keys is null || store is null || first.LastSeq is not { } last) return first;
        IReadOnlyList<AuditCheckpoint> valid;
        try
        {
            var read = await store.ReadAllAsync(first.Stream, ct);
            valid = [.. read.Checkpoints.Where(c => keys.Find(c.KeyId) is { } k && k.VerifyCheckpointMac(c.Canonical(), c.Mac))];
        }
        catch (AuditUnavailableException) { return With(first, new AuditFinding("checkpoint_store_unavailable", FindingSeverity.Incomplete, null, "checkpoint_store_unavailable")); }
        var match = valid.FirstOrDefault(c => c.Seq == last);
        var anchored = AuditExportVerifier.Verify(text, keys, null, match is null ? null : Convert.ToHexString(match.Hash).ToLowerInvariant());
        if (anchored.Verdict != AuditVerdict.Failed && valid.Any(c => c.Seq > last))
            anchored = With(anchored, new AuditFinding("export_ends_before_newest_checkpoint", FindingSeverity.Incomplete, null, "export_ends_before_newest_checkpoint"));
        return anchored;
    }

    private static AuditExportReport With(AuditExportReport r, AuditFinding extra)
    {
        var all = r.Findings.Append(extra).ToList();
        var verdict = all.Any(f => f.Severity == FindingSeverity.Failure) ? AuditVerdict.Failed : all.Any(f => f.Severity == FindingSeverity.Incomplete) ? AuditVerdict.Incomplete : AuditVerdict.Verified;
        return r with { Verdict = verdict, Findings = all };
    }

    public static int ExitCodeFor(AuditVerdict v) => v switch { AuditVerdict.Verified => Ok, AuditVerdict.Failed => AuditFailed, _ => AuditIncomplete };

    public static void PrintVerification(AuditExportReport r, TextWriter o)
    {
        o.WriteLine($"Stream: {(r.Stream.Length == 0 ? "(unreadable)" : r.Stream)}");
        o.WriteLine($"Verdict: {r.Verdict.ToString().ToUpperInvariant()}");
        o.WriteLine($"Records: {r.Count}" + (r.FirstSeq is { } f ? $" (sequence {f}..{r.LastSeq})" : ""));
        foreach (var f2 in r.Findings.Take(AuditExportVerifier.MaxReportedFindings))
            o.WriteLine($"  [{f2.Severity.ToString().ToUpperInvariant()}] {f2.Code}{(f2.Seq is { } q ? $" seq={q}" : "")}");
    }

    // ---- audit-export-verify ----

    public static async Task<int> RunVerifyAsync(AuditVerifyArgs a, AuditKeyRing? keys, ICheckpointStore? store, TextWriter o, TextWriter e, CancellationToken ct = default)
    {
        var (bytes, code) = AuditFileSafety.ReadRegularFile(a.File, MaxFileBytes);
        if (bytes is null) { e.WriteLine($"audit-export-verify refused ({code}); nothing was changed."); return Failed; }
        if (keys is null) o.WriteLine("Note: no audit key ring is available; MACs cannot be checked, so the best possible verdict is INCOMPLETE.");
        if (store is null) o.WriteLine("Note: no checkpoint directory is given; the head cannot be anchored, so the best possible verdict is INCOMPLETE.");
        var report = await VerifyBytesAsync(bytes, keys, store, ct);
        PrintVerification(report, o);
        return ExitCodeFor(report.Verdict);
    }

    // ---- audit-copy ----

    public static async Task<int> RunCopyAsync(AuditCopyArgs a, AuditKeyRing? keys, ICheckpointStore? store, TextWriter o, TextWriter e, CancellationToken ct = default)
    {
        var (bytes, code) = AuditFileSafety.ReadRegularFile(a.File, MaxFileBytes);
        if (bytes is null) { e.WriteLine($"audit-copy refused ({code}); nothing was copied."); return Failed; }
        var report = await VerifyBytesAsync(bytes, keys, store, ct);   // the SAME bytes that are copied below: no check-then-read gap
        PrintVerification(report, o);
        if (report.Verdict == AuditVerdict.Failed) { e.WriteLine("audit-copy refused (export_failed_verification); nothing was copied."); return AuditFailed; }
        if (report.Verdict == AuditVerdict.Incomplete && !a.AllowIncomplete) { e.WriteLine("audit-copy refused (export_incomplete): pass --allow-incomplete to copy an export that could not be fully verified. Nothing was copied."); return AuditIncomplete; }
        var result = AuditCopier.CopyVerified(bytes, Path.GetFileName(a.File), a.Destination);
        if (!result.Ok) { e.WriteLine($"audit-copy refused ({result.Code}); no unverified copy was left behind. The source was not changed."); return Failed; }
        o.WriteLine($"Copied {Path.GetFileName(a.File)} to the destination with sidecar {Path.GetFileName(a.File)}{AuditCopier.SidecarExtension}; read back and sha256 {result.Sha256} confirmed{(report.Verdict == AuditVerdict.Incomplete ? " (source export INCOMPLETE, copied under --allow-incomplete)" : "")}. The source was not changed or deleted.");
        return Ok;
    }

    // ---- retention ----

    public static async Task<int> RunRetentionReportAsync(AuditStream stream, IAuditRecordSource source, TimeProvider time, TextWriter o, TextWriter e, CancellationToken ct = default)
    {
        var acc = new AuditRetentionAccumulator(time.GetUtcNow());
        try { await foreach (var row in source.ReadRowInfoAsync(stream, ct)) acc.Add(row); }
        catch (Exception ex) when (ex is not OperationCanceledException) { e.WriteLine("audit-retention-report failed (stream_unreadable); nothing was changed."); return Failed; }
        AuditRetentionText.WriteReport(o, stream, acc.Report());
        return Ok;
    }

    public static async Task<int> RunRetentionPreviewAsync(AuditPreviewArgs a, IAuditRecordSource source, TimeProvider time, TextWriter o, TextWriter e, CancellationToken ct = default)
    {
        var acc = new AuditRetentionAccumulator(time.GetUtcNow(), a.KeepDays);
        try { await foreach (var row in source.ReadRowInfoAsync(a.Stream, ct)) acc.Add(row); }
        catch (Exception ex) when (ex is not OperationCanceledException) { e.WriteLine("audit-retention-preview failed (stream_unreadable); nothing was changed."); return Failed; }
        AuditRetentionText.WritePreview(o, a.Stream, acc.Preview());
        return Ok;
    }
}
