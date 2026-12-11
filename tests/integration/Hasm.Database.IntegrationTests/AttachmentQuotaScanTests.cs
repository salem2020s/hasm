using System.Net;
using System.Net.Sockets;
using System.Text;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.12 slice D-223 / D-412 (NO migration): per-company attachment quota with administrator-visible levels and a local malware scanner (ClamAV protocol) with a fail-closed policy for an unavailable scanner and a quarantine
/// directory, against real PostgreSQL, a real temporary directory and an in-process fake clamd. Disposable cluster only.
/// </summary>
public class AttachmentQuotaScanTests : InventoryTestBase
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 hello attachment");   // 25 bytes
    private string dir = null!;
    private AttachmentFileStore Store = null!;
    private AttachmentService Svc = null!;
    private AttachmentManagementService Mgmt = null!;
    private Guid party;
    private readonly List<FakeClamd> daemons = [];

    /// <summary>An in-process clamd: INSTREAM (collects the bytes, answers with the configured reply) and PING.</summary>
    internal sealed class FakeClamd : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public volatile string Reply = "stream: OK";
        public volatile bool Hang;
        public byte[]? Received;
        public int Scans;
        public FakeClamd() { listener.Start(); _ = Task.Run(Loop); }
        private async Task Loop()
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await listener.AcceptTcpClientAsync(stop.Token); } catch { return; }
                _ = Task.Run(() => Serve(c));
            }
        }
        private async Task Serve(TcpClient c)
        {
            using var _ = c;
            try
            {
                var s = c.GetStream();
                var cmd = new List<byte>();
                while (true) { var b = s.ReadByte(); if (b < 0) return; if (b == 0) break; cmd.Add((byte)b); }
                var text = Encoding.ASCII.GetString([.. cmd]);
                if (text == "zPING") { await s.WriteAsync("PONG\0"u8.ToArray()); return; }
                if (text != "zINSTREAM") return;
                var data = new MemoryStream();
                var len = new byte[4];
                while (true)
                {
                    await s.ReadExactlyAsync(len);
                    var n = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(len);
                    if (n == 0) break;
                    var buf = new byte[n]; await s.ReadExactlyAsync(buf); data.Write(buf);
                }
                Received = data.ToArray(); Interlocked.Increment(ref Scans);
                if (Hang) { await Task.Delay(TimeSpan.FromSeconds(30), stop.Token); return; }
                await s.WriteAsync(Encoding.ASCII.GetBytes(Reply + "\0"));
            }
            catch { /* the client went away */ }
        }
        public void Dispose() { stop.Cancel(); listener.Stop(); }
    }

    private FakeClamd Daemon() { var d = new FakeClamd(); daemons.Add(d); return d; }
    private static int ClosedPort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    private async Task Prepare(AttachmentOptions? opts = null, IMalwareScanner? scanner = null)
    {
        await PrepareInventory();
        dir = Path.Combine(Path.GetTempPath(), "hasm-attq-" + Guid.NewGuid().ToString("N"));
        var options = opts ?? new AttachmentOptions { StorageDirectory = dir, MaxFileBytes = 1024 * 1024 };
        Store = new AttachmentFileStore(options, new EncryptionOptions { AllowInsecureFilePermissions = true });
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), options, Clock, scanner);
        Mgmt = new AttachmentManagementService(Rbac, Svc);
        party = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{party}', 'AQ', 'p', true, 1, 1, '{Admin.Id}', now(), now())");
    }

    private AttachmentOptions Opts(long quota = 10L * 1024 * 1024 * 1024, AttachmentScannerOptions? scanner = null, IReadOnlyDictionary<Guid, long>? overrides = null) =>
        new() { StorageDirectory = dir, MaxFileBytes = 1024 * 1024, QuotaDefaultBytes = quota, QuotaCompanies = overrides ?? new Dictionary<Guid, long>(), Scanner = scanner ?? new AttachmentScannerOptions() };

    public override async Task DisposeAsync()
    {
        foreach (var d in daemons) d.Dispose();
        if (dir is not null && Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch (IOException) { }
        await base.DisposeAsync();
    }

    private Task<ConfigResult<AttachmentView>> Up(byte[]? bytes = null, bool sensitive = false, string name = "a.pdf") => Svc.UploadAsync(Admin.Id, Company.Id, "local_party", party, name, "application/pdf", bytes ?? Pdf, sensitive);
    private Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");
    private Task<string> LastDetail(short type) => Sql<string>($"SELECT {Audit_.Detail} FROM {Audit_.Table} WHERE {Audit_.EventType} = {type} ORDER BY {Audit_.Seq} DESC LIMIT 1");
    private int StoredFiles() => Directory.Exists(Path.Combine(dir, Company.Id.ToString("N"))) ? Directory.GetFiles(Path.Combine(dir, Company.Id.ToString("N")), "*.att").Length : 0;
    private string[] Quarantined() { var q = Path.Combine(dir, "_quarantine", Company.Id.ToString("N")); return Directory.Exists(q) ? Directory.GetFiles(q, "*.quarantine") : []; }

    [PostgresFact]
    public async Task The_quota_is_exact_removed_files_still_count_and_a_refusal_stores_nothing()
    {
        await Prepare();
        var opts = Opts(quota: Pdf.Length * 3L);
        Store = new AttachmentFileStore(opts, new EncryptionOptions { AllowInsecureFilePermissions = true });
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), opts, Clock);
        var a = Ok(await Up()); Ok(await Up()); Ok(await Up());                                              // exactly the quota is allowed
        Assert.Equal(Pdf.Length * 3L, await Svc.UsageBytesAsync(Company.Id, CancellationToken.None));
        Fails(await Up(), ConfigStatus.Conflict, "quota_exceeded");
        Assert.Equal((3, 3L), (StoredFiles(), await Count(Company, AT.Table)));                              // nothing was stored or inserted
        Ok(await Svc.RemoveAsync(Admin.Id, Company.Id, a.Id, a.Revision, "no longer needed", allowSensitive: true));
        Fails(await Up(), ConfigStatus.Conflict, "quota_exceeded");                                          // the removed file's bytes are retained, so they still count
        var usage = await Svc.UsageAsync(Company.Id);
        Assert.Equal((Pdf.Length * 3L, Pdf.Length * 2L, (long)Pdf.Length, 3L, QuotaLevel.Critical), (usage.UsedBytes, usage.ActiveBytes, usage.RemovedBytes, usage.FileCount, usage.Level));
        Assert.Equal(100.0, usage.Percent);
        Assert.True(await Events(AttachmentAuditEvents.QuotaLevel) >= 2);                                    // refusals are visible to the administrator
        // a company override replaces the default for that company only
        var big = Opts(quota: 1, overrides: new Dictionary<Guid, long> { [Company.Id] = Pdf.Length * 10L });
        Assert.Equal(Pdf.Length * 10L, big.QuotaFor(Company.Id));
        Assert.Equal(1L, big.QuotaFor(Guid.NewGuid()));
    }

    [PostgresFact]
    public async Task Levels_warning_and_critical_are_recorded_once_per_crossing_and_the_usage_view_is_permission_checked()
    {
        await Prepare();
        var opts = Opts(quota: Pdf.Length * 10L);
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), opts, Clock);
        Mgmt = new AttachmentManagementService(Rbac, Svc);
        for (var i = 0; i < 7; i++) Ok(await Up());
        Assert.Equal(0L, await Events(AttachmentAuditEvents.QuotaLevel));                                    // 70 percent: ok
        Ok(await Up());                                                                                      // 80 percent: warning
        Assert.Equal(1L, await Events(AttachmentAuditEvents.QuotaLevel));
        Assert.Contains("ok -> warning", await LastDetail(AttachmentAuditEvents.QuotaLevel));
        Ok(await Up());                                                                                      // 90 percent: still warning, no new event
        Assert.Equal(1L, await Events(AttachmentAuditEvents.QuotaLevel));
        Ok(await Up());                                                                                      // 100 percent: critical
        Assert.Equal(2L, await Events(AttachmentAuditEvents.QuotaLevel));
        Assert.Contains("warning -> critical", await LastDetail(AttachmentAuditEvents.QuotaLevel));
        var view = Ok(await Mgmt.UsageAsync(Admin.Id, Company.Id));
        Assert.Equal((QuotaLevel.Critical, 10L, "off"), (view.Level, view.FileCount, view.ScannerMode));
        var outsider = await NewUser("quotaoutsider");
        Fails(await Mgmt.UsageAsync(outsider.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
    }

    [PostgresFact]
    public async Task Concurrent_uploads_can_never_overshoot_the_quota()
    {
        await Prepare();
        var opts = Opts(quota: Pdf.Length * 3L);
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), opts, Clock);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Up())));
        Assert.Equal(3, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal("quota_exceeded", r.Code));
        Assert.Equal((3L, Pdf.Length * 3L), (await Count(Company, AT.Table), await Svc.UsageBytesAsync(Company.Id, CancellationToken.None)));
        Assert.Equal(3, StoredFiles());                                                                      // the refused uploads left no file
        Assert.Equal(5L, await Events(AttachmentAuditEvents.QuotaLevel) - await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {AttachmentAuditEvents.QuotaLevel} AND {Audit_.Detail} LIKE '%->%'"));   // EVERY refusal is audited, also a race lost inside the transaction
    }

    [PostgresFact]
    public async Task A_clean_file_is_stored_a_sensitive_file_is_scanned_in_plaintext_and_the_audit_says_scan_clean()
    {
        var d = Daemon();
        var sc = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare(); var opts = Opts(scanner: sc);
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), opts, Clock, new ClamdScanner(sc));
        var secret = Encoding.ASCII.GetBytes("%PDF-1.4 SECRET payroll");
        Ok(await Up()); Ok(await Up(secret, sensitive: true, name: "pay.pdf"));
        Assert.Equal(secret, d.Received);                                                                     // the scanner saw the PLAINTEXT, not the envelope
        Assert.Equal(2, d.Scans);
        Assert.Equal(2L, await Count(Company, AT.Table));
        Assert.Contains("scan=clean", await LastDetail(AttachmentAuditEvents.Uploaded));
        Assert.Empty(Quarantined());
        // a payload larger than one protocol chunk is framed correctly
        var large = Encoding.ASCII.GetBytes("%PDF-1.4 ").Concat(Enumerable.Repeat((byte)'x', 200_000)).ToArray();
        Ok(await Up(large, name: "big.pdf"));
        Assert.Equal(large, d.Received);
        var usage = await Svc.UsageAsync(Company.Id, probeScanner: true);
        Assert.Null((await Svc.UsageAsync(Company.Id)).ScannerReachable);                                      // no probe unless asked: the page does not ping the scanner on every request
        Assert.Equal(("clamd", "reject", (bool?)true), (usage.ScannerMode, usage.ScannerPolicy, usage.ScannerReachable));
    }

    [PostgresFact]
    public async Task An_infected_file_is_never_attached_is_held_in_quarantine_and_audited_without_the_digest_of_a_sensitive_file()
    {
        var d = Daemon(); d.Reply = "stream: Eicar-Test-Signature FOUND";
        var sc = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare(); var opts = Opts(scanner: sc);
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), opts, Clock, new ClamdScanner(sc));
        Fails(await Up(), ConfigStatus.Conflict, "malware_detected");
        Fails(await Up(sensitive: true), ConfigStatus.Conflict, "malware_detected");
        Assert.Equal((0L, 0), (await Count(Company, AT.Table), StoredFiles()));                              // nothing attached, nothing in the attachment store
        var held = Quarantined();
        Assert.Equal(2, held.Length);
        Assert.Single(held, f => File.ReadAllBytes(f).AsSpan().SequenceEqual(Pdf));                           // the normal file as is; the sensitive one is held ENCRYPTED (see the dedicated test)
        Assert.Equal(2L, await Events(AttachmentAuditEvents.Quarantined));
        var detail = await LastDetail(AttachmentAuditEvents.Quarantined);
        Assert.Contains("infected signature=Eicar-Test-Signature", detail);
        Assert.Contains("sha256=withheld", detail);                                                           // the last upload was sensitive
        Assert.Equal(0L, await Events(AttachmentAuditEvents.Uploaded));
    }

    [PostgresFact]
    public async Task Retained_quarantined_bytes_count_toward_the_quota_and_a_hold_that_would_exceed_it_is_not_retained()
    {
        var d = Daemon(); d.Reply = "stream: Eicar-Test-Signature FOUND";
        var sc = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare(); var opts = Opts(quota: 100, scanner: sc);
        Store = new AttachmentFileStore(opts, new EncryptionOptions { AllowInsecureFilePermissions = true });
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), opts, Clock, new ClamdScanner(sc));
        Fails(await Up(), ConfigStatus.Conflict, "malware_detected");
        Fails(await Up(), ConfigStatus.Conflict, "malware_detected");
        var usage = await Svc.UsageAsync(Company.Id);
        Assert.Equal((Pdf.Length * 2L, Pdf.Length * 2L, 0L, 0L, 0L), (usage.UsedBytes, usage.QuarantinedBytes, usage.ActiveBytes, usage.RemovedBytes, usage.FileCount));   // held bytes occupy storage, with no attachment row
        // a sensitive 45-byte file passes the plaintext pre-check (50 + 45 <= 100) but its encrypted hold (envelope overhead) would exceed the quota: refused as infected, NOT retained
        var big = Encoding.ASCII.GetBytes("%PDF-1.4 " + new string('x', 36));
        Fails(await Up(big, sensitive: true, name: "big.pdf"), ConfigStatus.Conflict, "malware_detected");
        Assert.Equal(2, Quarantined().Length);
        Assert.Contains("held=no_quota", await LastDetail(AttachmentAuditEvents.Quarantined));
        Fails(await Up(), ConfigStatus.Conflict, "malware_detected");                                        // a hold that still fits (75 <= 100) is retained
        Assert.Equal(3, Quarantined().Length);
        Assert.Contains("held=yes", await LastDetail(AttachmentAuditEvents.Quarantined));
        d.Reply = "stream: OK";
        Fails(await Up(Encoding.ASCII.GetBytes("%PDF-1.4 " + new string('y', 21))), ConfigStatus.Conflict, "quota_exceeded");   // a clean 30-byte upload is refused: 75 quarantined + 30 > 100
        Assert.Equal((0L, 0), (await Count(Company, AT.Table), StoredFiles()));
    }

    [PostgresFact]
    public async Task An_unavailable_scanner_never_yields_a_stored_file_Reject_stores_nothing_and_Quarantine_holds_it_unattached()
    {
        var down = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5 };
        await Prepare(); var reject = Opts(scanner: down);
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), reject, Clock, new ClamdScanner(down));
        Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");
        Assert.Equal((0L, 0, 0), (await Count(Company, AT.Table), StoredFiles(), Quarantined().Length));
        Assert.Contains("scan_unavailable reason=scanner_unreachable policy=reject", await LastDetail(AttachmentAuditEvents.Quarantined));
        Assert.Equal((bool?)false, (await Svc.UsageAsync(Company.Id, probeScanner: true)).ScannerReachable);                      // the administrator sees that the scanner is down

        var q = down with { OnUnavailable = ScannerUnavailablePolicy.Quarantine };
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Opts(scanner: q), Clock, new ClamdScanner(q));
        Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable_quarantined");
        Assert.Equal((0L, 0, 1), (await Count(Company, AT.Table), StoredFiles(), Quarantined().Length));      // held, never attached, never "scanned"
        // a missing scanner object under an enabled mode is also unavailable (fail closed), not a skipped scan
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Opts(scanner: down), Clock, scanner: null);
        Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");
    }

    [PostgresFact]
    public async Task A_scanner_error_reply_or_a_timeout_is_unavailable_never_clean()
    {
        var d = Daemon(); d.Reply = "INSTREAM size limit exceeded. ERROR";
        var sc = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 1 };
        await Prepare();
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Opts(scanner: sc), Clock, new ClamdScanner(sc));
        Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");
        Assert.Contains("reason=scanner_error", await LastDetail(AttachmentAuditEvents.Quarantined));
        d.Reply = "stream: OK extra"; Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");           // only the exact OK reply is clean
        d.Reply = "stream: whatever OK"; Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");
        d.Reply = "stream: FOUND"; Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");              // no signature: an invalid reply, a typed refusal, never an exception or a 500
        Assert.Equal(ScanVerdict.Unavailable, ClamdScanner.Interpret("stream: FOUND").Verdict);
        Assert.Equal(ScanVerdict.Infected, ClamdScanner.Interpret("stream: X FOUND").Verdict);
        Assert.Equal(ScanVerdict.Clean, ClamdScanner.Interpret("stream: OK").Verdict);
        d.Reply = "OK"; Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");
        d.Hang = true;
        var t = DateTime.UtcNow;
        Fails(await Up(), ConfigStatus.Conflict, "scan_unavailable");
        Assert.Contains("reason=scanner_timeout", await LastDetail(AttachmentAuditEvents.Quarantined));
        Assert.True(DateTime.UtcNow - t < TimeSpan.FromSeconds(10));
        Assert.Equal(0L, await Count(Company, AT.Table));
    }

    [PostgresFact]
    public async Task With_the_scanner_off_files_are_stored_and_the_audit_and_the_usage_view_say_so()
    {
        await Prepare();
        Ok(await Up());
        Assert.Contains("scan=off", await LastDetail(AttachmentAuditEvents.Uploaded));
        var u = await Svc.UsageAsync(Company.Id);
        Assert.Equal(("off", (bool?)null), (u.ScannerMode, u.ScannerReachable));
    }

    [PostgresFact]
    public async Task Configuration_is_parsed_fail_closed_and_a_scanner_signature_is_sanitized()
    {
        static AttachmentOptions Cfg(params (string, string)[] kv) => AttachmentOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(kv.Select(x => new KeyValuePair<string, string?>("Hasm:Attachments:" + x.Item1, x.Item2))).Build());
        var d = Cfg();
        Assert.Equal((10L * 1024 * 1024 * 1024, 80, 95, ScannerMode.Off, ScannerUnavailablePolicy.Reject), (d.QuotaDefaultBytes, d.QuotaWarnPercent, d.QuotaCriticalPercent, d.Scanner.Mode, d.Scanner.OnUnavailable));
        var id = Guid.NewGuid();
        var c = Cfg(("Quota:DefaultBytes", "5000"), ($"Quota:Companies:{id}", "99"), ("Quota:WarnPercent", "50"), ("Quota:CriticalPercent", "60"), ("Scanner:Mode", "clamd"), ("Scanner:OnUnavailable", "quarantine"), ("Scanner:Port", "4000"), ("Scanner:TimeoutSeconds", "7"));
        Assert.Equal((5000L, 99L, 5000L, 50, 60), (c.QuotaFor(Guid.NewGuid()) == 5000 ? 5000L : 0, c.QuotaFor(id), c.QuotaDefaultBytes, c.QuotaWarnPercent, c.QuotaCriticalPercent));
        Assert.Equal((ScannerMode.Clamd, ScannerUnavailablePolicy.Quarantine, 4000, 7), (c.Scanner.Mode, c.Scanner.OnUnavailable, c.Scanner.Port, c.Scanner.TimeoutSeconds));
        // a setting that cannot be understood must never switch scanning off or enlarge a quota silently
        Assert.Throws<InvalidOperationException>(() => Cfg(("Scanner:Mode", "clamav")));
        Assert.Throws<InvalidOperationException>(() => Cfg(("Scanner:OnUnavailable", "allow")));
        Assert.Throws<InvalidOperationException>(() => Cfg(($"Quota:Companies:{id}", "lots")));
        Assert.Throws<InvalidOperationException>(() => Cfg(("Quota:Companies:not-a-guid", "5")));
        // EVERY present but unreadable quota or scanner value stops startup (never a silently larger quota or a disabled scan); only an absent value takes its default
        foreach (var bad in new (string, string)[] { ("Quota:DefaultBytes", "5GB"), ("Quota:DefaultBytes", "0"), ("Quota:DefaultBytes", "-5"), ("Quota:WarnPercent", "abc"), ("Quota:WarnPercent", "100"), ("Quota:CriticalPercent", "101"), ("Scanner:Port", "http"), ("Scanner:Port", "70000"), ("Scanner:TimeoutSeconds", "1"), ("Scanner:TimeoutSeconds", "soon"), ("Scanner:AllowRemoteHost", "maybe") })
            Assert.Throws<InvalidOperationException>(() => Cfg(bad));
        Assert.Throws<InvalidOperationException>(() => Cfg(("Quota:WarnPercent", "90"), ("Quota:CriticalPercent", "10")));   // critical must be above warn
        // a remote scanner would receive files unencrypted: refused unless explicitly accepted
        Assert.Throws<InvalidOperationException>(() => Cfg(("Scanner:Host", "scanner.example.org")));
        Assert.Equal("scanner.example.org", Cfg(("Scanner:Host", "scanner.example.org"), ("Scanner:AllowRemoteHost", "true")).Scanner.Host);
        Assert.Equal("localhost", Cfg(("Scanner:Host", "localhost")).Scanner.Host);
        Assert.Equal("::1", Cfg(("Scanner:Host", "::1")).Scanner.Host);
        Assert.Equal("Eicar-Test_Sig.131m", ClamdScanner.Signature("Eicar-Test Sig.1\n\u001b[31m"));
        Assert.Equal(80, ClamdScanner.Signature(new string('a', 500)).Length);
        Assert.Equal("unnamed", ClamdScanner.Signature("\n\r"));
        await Task.CompletedTask;
    }

    [PostgresFact]
    public async Task A_sensitive_file_never_reaches_the_quarantine_directory_in_plaintext_and_is_not_held_without_a_key()
    {
        var d = Daemon(); d.Reply = "stream: Eicar-Test-Signature FOUND";
        var sc = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare();
        var ring = new InMemoryKekRing("k1", TestIdentityKeys.Master);
        var enc = new EnvelopeEncryptor(ring);
        AttachmentService Make(AttachmentScannerOptions o) => new(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, enc, Opts(scanner: o), Clock, new ClamdScanner(o));
        var secret = Encoding.ASCII.GetBytes("%PDF-1.4 TOPSECRET-PAYROLL-9931");
        // infected AND sensitive: held encrypted, the plaintext appears nowhere in the quarantine directory
        Svc = Make(sc);
        Fails(await Up(secret, sensitive: true, name: "pay.pdf"), ConfigStatus.Conflict, "malware_detected");
        var held = Quarantined();
        Assert.Single(held);
        Assert.DoesNotContain("TOPSECRET", Encoding.ASCII.GetString(File.ReadAllBytes(held[0])));
        Assert.Equal(secret, enc.Decrypt(File.ReadAllBytes(held[0]), $"hasm-quarantine:{Company.Id:N}:{Path.GetFileNameWithoutExtension(held[0])[15..]}"));   // the administrator can recover it with the key
        // scanner down under the Quarantine policy: a sensitive file is again held encrypted, a normal one as is
        var downQ = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5, OnUnavailable = ScannerUnavailablePolicy.Quarantine };
        Svc = Make(downQ);
        Fails(await Up(secret, sensitive: true, name: "pay2.pdf"), ConfigStatus.Conflict, "scan_unavailable_quarantined");
        Fails(await Up(name: "plain.pdf"), ConfigStatus.Conflict, "scan_unavailable_quarantined");
        Assert.Equal(3, Quarantined().Length);
        Assert.Single(Quarantined(), f => File.ReadAllBytes(f).AsSpan().SequenceEqual(Pdf));                  // only the NORMAL file is stored as is
        foreach (var f in Quarantined()) Assert.DoesNotContain("TOPSECRET", Encoding.ASCII.GetString(File.ReadAllBytes(f)));
        // no key: the sensitive file is refused and NOT held (never in plaintext), nothing attached
        ring.Unavailable = true;
        var before = Quarantined().Length;
        var r = await Up(secret, sensitive: true, name: "pay3.pdf");
        Assert.False(r.IsOk);
        Assert.Equal(before, Quarantined().Length);
        Assert.Equal(0L, await Count(Company, AT.Table));
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) Assert.DoesNotContain("TOPSECRET", Encoding.ASCII.GetString(File.ReadAllBytes(f)));
    }

    private static AttachmentOptions Cfg(params (string, string)[] kv) => AttachmentOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(kv.Select(x => new KeyValuePair<string, string?>("Hasm:Attachments:" + x.Item1, x.Item2))).Build());

    [PostgresFact]
    public async Task An_empty_or_whitespace_only_quota_or_scanner_value_is_present_and_invalid_and_only_an_absent_setting_takes_its_default()
    {
        foreach (var key in new[] { "Quota:DefaultBytes", "Quota:WarnPercent", "Quota:CriticalPercent", "Scanner:Mode", "Scanner:OnUnavailable", "Scanner:Host", "Scanner:Port", "Scanner:TimeoutSeconds", "Scanner:AllowRemoteHost" })
            foreach (var blank in new[] { "", " ", "\t" })
                Assert.True(Assert.Throws<InvalidOperationException>(() => Cfg((key, blank))).Message.Contains(key.Split(':')[^1]), $"{key} = '{blank}' must stop the start");
        Assert.Throws<InvalidOperationException>(() => Cfg(($"Quota:Companies:{Guid.NewGuid()}", "")));
        // absent: the defaults; a trimmed real value is still accepted
        Assert.Equal((10L * 1024 * 1024 * 1024, ScannerMode.Off), (Cfg().QuotaDefaultBytes, Cfg().Scanner.Mode));
        Assert.Equal(ScannerMode.Clamd, Cfg(("Scanner:Mode", " clamd ")).Scanner.Mode);
        await Task.CompletedTask;
    }

    [PostgresFact]
    public async Task The_scanner_mode_and_policy_accept_only_their_names_never_a_number_or_a_comma_combination()
    {
        foreach (var bad in new[] { "0", "1", "2", "-1", "Off,Clamd", "Off, Clamd", "Clamd,", "1,0", "99", "Clamd Off" })
            Assert.Throws<InvalidOperationException>(() => Cfg(("Scanner:Mode", bad)));
        foreach (var bad in new[] { "0", "1", "2", "Reject,Quarantine", "Reject, Quarantine", "99" })
            Assert.Throws<InvalidOperationException>(() => Cfg(("Scanner:OnUnavailable", bad)));
        Assert.Equal((ScannerMode.Clamd, ScannerUnavailablePolicy.Quarantine), (Cfg(("Scanner:Mode", "CLAMD")).Scanner.Mode, Cfg(("Scanner:OnUnavailable", "quarantine")).Scanner.OnUnavailable));
        Assert.Equal((ScannerMode.Off, ScannerUnavailablePolicy.Reject), (Cfg(("Scanner:Mode", "Off")).Scanner.Mode, Cfg(("Scanner:OnUnavailable", "Reject")).Scanner.OnUnavailable));
        await Task.CompletedTask;
    }
}
