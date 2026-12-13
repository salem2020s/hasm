using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.Attachments;

public enum ScannerMode { Off, Clamd }
public enum ScannerUnavailablePolicy { Reject, Quarantine }

/// <summary>Malware scanning (D-223, D-412): <c>Hasm:Attachments:Scanner:*</c>. Off (the default of a fresh installation, which has no scanner) stores files without a scan and says so in the audit record and the usage view; Clamd is a local ClamAV daemon.</summary>
public sealed record AttachmentScannerOptions
{
    public ScannerMode Mode { get; init; } = ScannerMode.Off;
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 3310;
    public int TimeoutSeconds { get; init; } = 30;
    public ScannerUnavailablePolicy OnUnavailable { get; init; } = ScannerUnavailablePolicy.Reject;
    /// <summary>Files travel to the scanner UNENCRYPTED over TCP (sensitive ones in plaintext, so the scanner can read them): only a loopback host is accepted unless this is set explicitly, accepting that risk (D-223: locally deployable).</summary>
    public bool AllowRemoteHost { get; init; }
    public bool Enabled => Mode != ScannerMode.Off;
}

public enum ScanVerdict { Clean, Infected, Unavailable }
public sealed record ScanResult(ScanVerdict Verdict, string? Detail);

/// <summary>A malware scanner. Anything other than a definite clean answer is Infected or Unavailable: a failure is never reported as clean.</summary>
public interface IMalwareScanner
{
    Task<ScanResult> ScanAsync(byte[] content, CancellationToken ct);
    Task<bool> PingAsync(CancellationToken ct);
}

/// <summary>ClamAV daemon client over TCP (<c>zINSTREAM</c>, <c>zPING</c>); no dependency, no network beyond the configured host (loopback by default).</summary>
public sealed class ClamdScanner(AttachmentScannerOptions options) : IMalwareScanner
{
    private const int Chunk = 64 * 1024;

    private async Task<TcpClient> ConnectAsync(CancellationToken ct)
    {
        var client = new TcpClient();
        try { await client.ConnectAsync(options.Host, options.Port, ct); return client; }
        catch { client.Dispose(); throw; }
    }

    private static async Task<string> ReadReplyAsync(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[1024]; var n = 0;
        while (n < buf.Length)
        {
            var r = await s.ReadAsync(buf.AsMemory(n, 1), ct);
            if (r == 0) break;
            if (buf[n] == 0) break;
            n++;
        }
        return Encoding.UTF8.GetString(buf, 0, n).Trim();
    }

    public async Task<bool> PingAsync(CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromSeconds(Math.Min(options.TimeoutSeconds, 3)));
        try
        {
            using var c = await ConnectAsync(linked.Token);
            var s = c.GetStream();
            await s.WriteAsync("zPING\0"u8.ToArray(), linked.Token);
            return await ReadReplyAsync(s, linked.Token) == "PONG";
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or ObjectDisposedException) { ct.ThrowIfCancellationRequested(); return false; }
    }

    public async Task<ScanResult> ScanAsync(byte[] content, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        try
        {
            using var c = await ConnectAsync(linked.Token);
            var s = c.GetStream();
            await s.WriteAsync("zINSTREAM\0"u8.ToArray(), linked.Token);
            var len = new byte[4];
            for (var off = 0; off < content.Length; off += Chunk)
            {
                var n = Math.Min(Chunk, content.Length - off);
                BinaryPrimitives.WriteUInt32BigEndian(len, (uint)n);
                await s.WriteAsync(len, linked.Token);
                await s.WriteAsync(content.AsMemory(off, n), linked.Token);
            }
            await s.WriteAsync(new byte[4], linked.Token);
            await s.FlushAsync(linked.Token);
            var reply = await ReadReplyAsync(s, linked.Token);
            return Interpret(reply);
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException) { return new ScanResult(ScanVerdict.Unavailable, "scanner_unreachable"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new ScanResult(ScanVerdict.Unavailable, "scanner_timeout"); }
    }

    /// <summary>Only the EXACT reply <c>stream: OK</c> is clean; <c>stream: &lt;signature&gt; FOUND</c> with a non-empty signature is infected; anything else (errors, empty or malformed replies, <c>stream: FOUND</c>) is unavailable, never clean.</summary>
    public static ScanResult Interpret(string reply)
    {
        if (reply == "stream: OK") return new ScanResult(ScanVerdict.Clean, null);
        const string prefix = "stream: ", suffix = " FOUND";
        if (reply.Length > prefix.Length + suffix.Length && reply.StartsWith(prefix, StringComparison.Ordinal) && reply.EndsWith(suffix, StringComparison.Ordinal))
            return new ScanResult(ScanVerdict.Infected, Signature(reply[prefix.Length..^suffix.Length]));
        return new ScanResult(ScanVerdict.Unavailable, "scanner_error");
    }

    /// <summary>The signature name comes from the scanner (untrusted text for the audit trail): only a short safe subset is kept.</summary>
    public static string Signature(string raw)
    {
        var sb = new StringBuilder();
        foreach (var ch in raw) { if (sb.Length >= 80) break; if (char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-' or '/' or ':') sb.Append(ch); else if (ch == ' ') sb.Append('_'); }
        return sb.Length == 0 ? "unnamed" : sb.ToString();
    }
}

public enum QuotaLevel { Ok, Warning, Critical, Exceeded }

public sealed record AttachmentUsage(long UsedBytes, long ActiveBytes, long RemovedBytes, long FileCount, long QuotaBytes, double Percent, QuotaLevel Level, string ScannerMode, string ScannerPolicy, bool? ScannerReachable, long QuarantinedBytes = 0, int? QuarantineRetentionDays = null, long QuarantineDisposalEligibleFiles = 0, bool StoredQuota = false);

public sealed partial class AttachmentFileStore
{
    /// <summary>The bytes retained in the company's quarantine directory (files refused at upload); 0 when storage is not configured or nothing is held. They count toward the attachment quota (owner security direction).</summary>
    public long QuarantineBytes(Guid companyId)
    {
        if (options.StorageDirectory is not { } root || !Path.IsPathFullyQualified(root)) return 0;
        var dir = Path.Combine(root, "_quarantine", companyId.ToString("N"));
        if (!System.IO.Directory.Exists(dir)) return 0;
        long total = 0;
        foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.quarantine")) total += f.Length;
        return total;
    }

    /// <summary>Number of retained quarantine files older than the configured retention (owner decision Q4). Informational ONLY: nothing is deleted automatically; a disposal needs an explicit, authorized, maker-checker action that is not built.</summary>
    public long QuarantineEligibleFiles(Guid companyId, int days, DateTime utcNow)
    {
        if (options.StorageDirectory is not { } root || !Path.IsPathFullyQualified(root)) return 0;
        var dir = Path.Combine(root, "_quarantine", companyId.ToString("N"));
        if (!System.IO.Directory.Exists(dir)) return 0;
        var cutoff = utcNow.AddDays(-days);
        return new DirectoryInfo(dir).EnumerateFiles("*.quarantine").LongCount(f => f.LastWriteTimeUtc < cutoff);
    }

    /// <summary>Removes a retained quarantine file again (compensation when the audit transaction that recorded it did not commit). Only the file name this store produced is accepted.</summary>
    public void DiscardQuarantine(Guid companyId, string name)
    {
        if (options.StorageDirectory is not { } root || !Path.IsPathFullyQualified(root) || name != Path.GetFileName(name) || !name.EndsWith(".quarantine", StringComparison.Ordinal)) return;
        try { File.Delete(Path.Combine(root, "_quarantine", companyId.ToString("N"), name)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort; the file is still counted and visible to the administrator */ }
    }

    /// <summary>Holds the bytes of a refused file for the administrator (never attached, never read by the application): <c>_quarantine/&lt;company&gt;/&lt;utc&gt;-&lt;id&gt;.quarantine</c>, owner-only.</summary>
    public string Quarantine(Guid companyId, Guid id, DateTime utcNow, byte[] bytes)
    {
        if (options.StorageDirectory is not { } root || !Path.IsPathFullyQualified(root))
            throw new EncryptionUnavailableException("attachment_storage_not_configured", $"{AttachmentOptions.SectionName}:StorageDirectory (an absolute path) is required.");
        var qroot = Path.Combine(root, "_quarantine");
        var dir = Path.Combine(qroot, companyId.ToString("N"));
        AuditFilePermissions.CreateOwnerOnlyDirectory(root);
        RefuseLink(root);   // SA-12: check after each folder, before anything is created below it
        AuditFilePermissions.CreateOwnerOnlyDirectory(qroot);
        RefuseLink(qroot);
        AuditFilePermissions.CreateOwnerOnlyDirectory(dir);
        RefuseLink(dir);
        var name = utcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + id.ToString("N") + ".quarantine";
        var path = Path.Combine(dir, name);
        AuditFilePermissions.CreateOwnerOnlyFile(path, bytes);
        return name;
    }
}
