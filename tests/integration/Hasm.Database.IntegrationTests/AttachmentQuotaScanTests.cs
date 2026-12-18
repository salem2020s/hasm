using System.Net;
using System.Net.Sockets;
using System.Text;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using SCN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScan;
using EVN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScanEvent;
using Hasm.Infrastructure.Access;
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
        public volatile int DelayMs;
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
                if (DelayMs > 0) await Task.Delay(DelayMs, stop.Token);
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

    private AttachmentService Make(AttachmentScannerOptions sc, long quota = 10L * 1024 * 1024 * 1024) =>
        new(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Opts(quota: quota, scanner: sc), Clock, sc.Enabled ? new ClamdScanner(sc) : null);

    /// <summary>
    /// A LEGACY attachment: stored the way the code before the scan policy stored it (the same row and file, and an upload audit event WITHOUT a <c>scan=</c> field). Owner decision A-1 Q3=B: never served until a scan succeeded.
    /// </summary>
    private async Task<Guid> Legacy(byte[] bytes, string name, bool withUploadEvent = true)
    {
        var id = Guid.NewGuid(); var storage = AttachmentFileStore.NewName();
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        Store.Create(Company.Id, storage, bytes);
        await new CompanyAuditedTransactions(Resolver, Audit, Clock).ExecuteAsync(Company.Id, async work =>
        {
            await using (var ins = new Npgsql.NpgsqlCommand($"INSERT INTO {AT.Table} ({AT.Id}, {AT.SubjectKind}, {AT.SubjectId}, {AT.FileName}, {AT.ContentType}, {AT.SizeBytes}, {AT.Sha256}, {AT.Sensitivity}, {AT.StorageName}, {AT.KeyId}, {AT.State}, {AT.Revision}, {AT.CreatedBy}, {AT.CreatedAtUtc}, {AT.UpdatedAtUtc}) " +
                "VALUES (@id, 'local_party', @s, @n, 'application/pdf', @z, @h, 1, @sn, NULL, 1, 1, @by, now(), now())", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("s", party); ins.Parameters.AddWithValue("n", name); ins.Parameters.AddWithValue("z", (long)bytes.Length);
                ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("sn", storage); ins.Parameters.AddWithValue("by", Admin.Id);
                await ins.ExecuteNonQueryAsync();
            }
            if (withUploadEvent) await work.AppendAuditAsync(new Hasm.Infrastructure.Audit.AuditEventData(AttachmentAuditEvents.Uploaded, ActorUserId: Admin.Id, SubjectId: id, Detail: $"attachment uploaded kind=local_party record={party:N} size={bytes.Length} sha256={hash[..16]} sensitive=False"));
            else await work.AppendAuditAsync(new Hasm.Infrastructure.Audit.AuditEventData(AttachmentAuditEvents.Verified, ActorUserId: Admin.Id, Detail: "test fixture without an upload event"));
            return true;
        });
        return id;
    }

    private async Task<short?> ScanState(Guid id) => await Sql<long>($"SELECT count(*) FROM {SCN.Table} WHERE {SCN.AttachmentId} = '{id}'") == 0 ? null : await Sql<short>($"SELECT {SCN.State} FROM {SCN.Table} WHERE {SCN.AttachmentId} = '{id}'");

    [PostgresFact]
    public async Task A_legacy_attachment_without_scan_evidence_is_scanned_before_download_when_scanning_is_enabled_and_never_served_unscanned()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare();
        var legacy = await Legacy(Pdf, "legacy.pdf");                                                       // stored before the scan policy existed: no scan evidence
        var infected = Ok(await Up([.. Pdf, 49], name: "inf.pdf")).Id;
        var unscannable = Ok(await Up([.. Pdf, 50], name: "una.pdf")).Id;
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, legacy, false)).Code);   // scanner off (owner decision A-1 Q3=B): no scan evidence, so refused; nothing claimed or recorded
        Assert.Null(await ScanState(legacy));
        Assert.Equal(1L, await Events(AttachmentAuditEvents.DownloadRefused));                                // V-55: the refusal is a business audit event, code only
        Assert.Contains("code=attachment_quarantined", await LastDetail(AttachmentAuditEvents.DownloadRefused));
        Assert.DoesNotContain("legacy.pdf", await LastDetail(AttachmentAuditEvents.DownloadRefused));
        Svc = Make(on);                                                                                       // scanning is now enabled
        Assert.True((await Svc.OpenAsync(Admin.Id, Company.Id, legacy, false)).IsOk);                       // scanned now, clean, served
        Assert.Equal((short)2, await ScanState(legacy));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {EVN.Table} WHERE {EVN.AttachmentId} = '{legacy}'"));   // the result is in the append-only history
        d.Reply = "stream: Eicar-Test-Signature FOUND";
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, infected, false)).Code);   // infected: recorded, final, refused
        Assert.Equal((short)3, await ScanState(infected));
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, infected, false)).Code);
        var down = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5 };
        Svc = Make(down);
        Assert.Equal("scan_unavailable", (await Svc.OpenAsync(Admin.Id, Company.Id, unscannable, false)).Code);     // scanner down: refused, nothing recorded, never served unscanned
        Assert.Contains("code=scan_unavailable", await LastDetail(AttachmentAuditEvents.DownloadRefused));   // V-55
        Assert.Null(await ScanState(unscannable));
        Assert.True((await Svc.OpenAsync(Admin.Id, Company.Id, legacy, false)).IsOk);                       // an already clean file needs no scanner
        // after a restore: every row without evidence becomes pending and is scanned (or stays blocked) the same way
        Svc = Make(on); d.Reply = "stream: OK";
        Assert.Equal(1, await Svc.ReenrolAfterRestoreAsync(Admin.Id, Company.Id, CancellationToken.None));
        Assert.Equal((short)1, await ScanState(unscannable));
        Svc = Make(new AttachmentScannerOptions());                                                          // scanner off: a pending row stays blocked
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, unscannable, false)).Code);
        Svc = Make(on);
        Assert.True((await Svc.OpenAsync(Admin.Id, Company.Id, unscannable, false)).IsOk);                  // pending -> scanned clean -> served
        Assert.Equal((short)2, await ScanState(unscannable));
    }

    [PostgresFact]
    public async Task Rescans_are_recorded_every_time_and_an_unavailable_file_is_released_only_by_a_second_person_after_a_successful_rescan()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare(); Svc = Make(on);
        var id = Ok(await Up()).Id;
        var other = Guid.NewGuid();
        Assert.Equal(2, Ok(await Svc.RescanAsync(Admin.Id, Company.Id, id)).State);                          // enrolled and clean (events 1, 2)
        Assert.Equal(2, Ok(await Svc.RescanAsync(Admin.Id, Company.Id, id)).State);                          // a REPEATED clean result is recorded too (2 -> 2)
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {EVN.Table} WHERE {EVN.AttachmentId} = '{id}'"));
        d.Reply = "stream: Eicar-Test-Signature FOUND";
        Assert.Equal(3, Ok(await Svc.RescanAsync(Admin.Id, Company.Id, id)).State);                          // a later finding moves a clean file to infected
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, id, false)).Code);
        Assert.Equal("already_infected", Ok(await Svc.RescanAsync(Admin.Id, Company.Id, id)).Result);
        Fails(await Svc.ApproveReleaseAsync(other, Company.Id, id, "x"), ConfigStatus.Conflict, "no_release_request");

        // an UNAVAILABLE file: scanner down -> state 4 through the pending row, then a successful re-scan files the release request of the acting user
        d.Reply = "stream: OK";
        // V-54: a clean upload with scanning ON now writes its own clean row, so the pending row this test injects needs a file stored WITHOUT one (scanner-off upload); the re-scan workflow under test is unchanged
        var u = Ok(await Make(new AttachmentScannerOptions()).UploadAsync(Admin.Id, Company.Id, "local_party", party, "u.pdf", "application/pdf", [.. Pdf, 51], false)).Id;
        await Sql($"INSERT INTO {SCN.Table} ({SCN.AttachmentId}, {SCN.State}, {SCN.CreatedBy}, {SCN.CreatedAtUtc}, {SCN.UpdatedBy}, {SCN.UpdatedAtUtc}) VALUES ('{u}', 1, '{Admin.Id}', now(), '{Admin.Id}', now())");
        await Sql($"UPDATE {SCN.Table} SET {SCN.State} = 4, {SCN.QuarantineState} = 4, {SCN.ScannedAtUtc} = now() - interval '1 hour', {SCN.Revision} = 2, {SCN.UpdatedBy} = '{Admin.Id}', {SCN.UpdatedAtUtc} = now() WHERE {SCN.AttachmentId} = '{u}'");
        d.Reply = "stream: OK";
        Assert.Equal(5, Ok(await Svc.RescanAsync(Admin.Id, Company.Id, u)).State);                           // successful re-scan + request by Admin
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, u, false)).Code);    // still blocked
        Fails(await Svc.ApproveReleaseAsync(Admin.Id, Company.Id, u, "I approve my own request"), ConfigStatus.Conflict, "scan_state_refused");   // the requester cannot approve
        Assert.False((await Svc.ApproveReleaseAsync(other, Company.Id, u, " ")).IsOk);                        // the approver gives his own reason
        Ok(await Svc.ApproveReleaseAsync(other, Company.Id, u, "re-scan checked"));
        Assert.True((await Svc.OpenAsync(Admin.Id, Company.Id, u, false)).IsOk);                             // only now served
        Assert.Equal((short)6, await ScanState(u));
    }

    [PostgresFact]
    public async Task An_infection_found_by_a_rescan_while_a_release_is_requested_is_recorded_and_the_release_can_never_be_approved_and_an_unavailable_scanner_does_not_enrol_a_legacy_file_which_stays_unserved()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare(); Svc = Make(on);
        var other = Guid.NewGuid();
        var u = Ok(await Make(new AttachmentScannerOptions()).UploadAsync(Admin.Id, Company.Id, "local_party", party, "u.pdf", "application/pdf", Pdf, false)).Id;                                                  // stored without a scan row (V-54: a scanner-ON upload would already have its own clean row)
        await Sql($"INSERT INTO {SCN.Table} ({SCN.AttachmentId}, {SCN.State}, {SCN.CreatedBy}, {SCN.CreatedAtUtc}, {SCN.UpdatedBy}, {SCN.UpdatedAtUtc}) VALUES ('{u}', 1, '{Admin.Id}', now(), '{Admin.Id}', now())");
        await Sql($"UPDATE {SCN.Table} SET {SCN.State} = 4, {SCN.QuarantineState} = 4, {SCN.ScannedAtUtc} = now() - interval '1 hour', {SCN.Revision} = 2, {SCN.UpdatedBy} = '{Admin.Id}', {SCN.UpdatedAtUtc} = now() WHERE {SCN.AttachmentId} = '{u}'");
        Assert.Equal(5, Ok(await Svc.RescanAsync(Admin.Id, Company.Id, u)).State);                           // a successful re-scan and a release request
        d.Reply = "stream: Eicar-Test-Signature FOUND";                                                       // the next scan finds an infection while the request is pending
        Assert.Equal(3, Ok(await Svc.RescanAsync(Admin.Id, Company.Id, u)).State);                           // recorded: 5 -> 3, final
        Fails(await Svc.ApproveReleaseAsync(other, Company.Id, u, "approve anyway"), ConfigStatus.Conflict, "no_release_request");   // nothing left to approve
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, u, false)).Code);
        Assert.Equal((short)3, await ScanState(u));
        Assert.Equal("3", await Sql<string>($"SELECT {EVN.ToState}::text FROM {EVN.Table} WHERE {EVN.AttachmentId} = '{u}' ORDER BY {EVN.Revision} DESC LIMIT 1"));
        // an unreachable scanner does not enrol a legacy file (no pending row); with scanning off it stays unserved (Q3=B)
        d.Reply = "stream: OK";
        var legacy = await Legacy([.. Pdf, 61], "l.pdf");
        Svc = Make(new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5 });
        var r = Ok(await Svc.RescanAsync(Admin.Id, Company.Id, legacy));
        Assert.Equal((0, "unavailable"), (r.State, r.Result));
        Assert.Null(await ScanState(legacy));
        Svc = Make(new AttachmentScannerOptions());
        Assert.Equal("attachment_quarantined", (await Svc.OpenAsync(Admin.Id, Company.Id, legacy, false)).Code);   // Q3=B: no evidence and scanning off: unavailable (fail-closed), not served
    }

    [PostgresFact]
    public async Task A_stored_quota_needs_a_request_and_an_independent_approval_overrides_the_default_and_the_dedicated_permission_is_required()
    {
        await Prepare();
        Svc = Make(new AttachmentScannerOptions(), quota: 51);                                               // the configured quota holds a 25-byte and a 26-byte file
        var m = new AttachmentManagementService(Rbac, Svc);
        Ok(await Up()); Ok(await Up([.. Pdf, 52]));
        Fails(await Up([.. Pdf, 53]), ConfigStatus.Conflict, "quota_exceeded");
        // the dedicated permission is held by no preset: the Company Administrator is refused, with a refusal code and an audit record
        Fails(await m.RequestQuotaAsync(Admin.Id, Company.Id, 1000, 80, 95, "need more"), ConfigStatus.Forbidden, "forbidden");
        Assert.Contains("refused code=forbidden", await LastDetail(AttachmentAuditEvents.QuotaLimitChanged));
        Assert.DoesNotContain(PermissionCatalog.Default.All, p => p.Code == PermissionCatalog.Codes.AttachmentQuotaConfigure && PresetHolders.Before0050.Any(v => v.Value.Permissions.Contains(p.Code)));
        PresetHolders.AssertHeldOnlyAsTheMatrixSays(PermissionCatalog.Codes.AttachmentQuotaConfigure);   // system 0050: only attachment-quota-administrator
        var requester = Guid.NewGuid(); var approver = Guid.NewGuid();
        var req = Ok(await Svc.RequestQuotaAsync(requester, Company.Id, 1000, 80, 95, "need more"));
        Fails(await Up([.. Pdf, 53]), ConfigStatus.Conflict, "quota_exceeded");                                // a pending request changes nothing
        Fails(await Svc.DecideQuotaAsync(requester, Company.Id, req.Id, true, "my own request"), ConfigStatus.Conflict, "quota_decision_refused");
        Ok(await Svc.DecideQuotaAsync(approver, Company.Id, req.Id, true, "approved"));
        Ok(await Up([.. Pdf, 53]));                                                                           // the stored limit now applies
        var usage = await Svc.UsageAsync(Company.Id);
        Assert.Equal((1000L, true), (usage.QuotaBytes, usage.StoredQuota));
        Fails(await Svc.DecideQuotaAsync(approver, Company.Id, req.Id, true, "again"), ConfigStatus.NotFound, "quota_request_not_found");   // a decided request is final
        Ok(await Svc.LowerQuotaAsync(requester, Company.Id, 60, 80, 95, "cut"));                              // a cut is direct
        Fails(await Svc.LowerQuotaAsync(requester, Company.Id, 5000, 80, 95, "not a cut"), ConfigStatus.Conflict, "quota_lower_refused");
        Assert.Equal(60L, (await Svc.UsageAsync(Company.Id)).QuotaBytes);
    }

    [PostgresFact]
    public async Task Quarantine_retention_is_configurable_defaults_to_indefinite_and_never_deletes_anything()
    {
        static AttachmentOptions Cfg(params (string, string)[] kv) => AttachmentOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(kv.Select(x => new KeyValuePair<string, string?>("Hasm:Attachments:" + x.Item1, x.Item2))).Build());
        Assert.Null(Cfg().QuarantineRetentionDays);                                                           // default: retain until an explicit, authorized disposal
        Assert.Equal(90, Cfg(("Quarantine:RetentionDays", "90")).QuarantineRetentionDays);
        foreach (var bad in new[] { "0", "-1", "abc", "", "99999" }) Assert.Throws<InvalidOperationException>(() => Cfg(("Quarantine:RetentionDays", bad)));
        var d = Daemon(); d.Reply = "stream: Eicar-Test-Signature FOUND";
        var sc = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare();
        var o = Opts(scanner: sc);
        var opts = new AttachmentOptions { StorageDirectory = o.StorageDirectory, MaxFileBytes = o.MaxFileBytes, QuotaDefaultBytes = o.QuotaDefaultBytes, QuotaCompanies = o.QuotaCompanies, Scanner = sc, QuarantineRetentionDays = 30 };
        Svc = new AttachmentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Store, new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), opts, Clock, new ClamdScanner(sc));
        Fails(await Up(), ConfigStatus.Conflict, "malware_detected");
        Assert.Equal((30, 0L), ((await Svc.UsageAsync(Company.Id)).QuarantineRetentionDays, (await Svc.UsageAsync(Company.Id)).QuarantineDisposalEligibleFiles));
        File.SetLastWriteTimeUtc(Quarantined()[0], Clock.GetUtcNow().UtcDateTime.AddDays(-31));
        Assert.Equal(1L, (await Svc.UsageAsync(Company.Id)).QuarantineDisposalEligibleFiles);                 // eligible only: reported, never deleted
        Assert.Single(Quarantined());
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

    // ---------------------------------------------------------------------------------------------------------------- owner decision A-1 Q3=B (legacy files: no scan evidence, no download, scanner on or off) and owner decision
    // option A of 2026-12-13 (files stored under the scan policy while scanning is switched off are served, explicitly as NOT scanned)

    private Task Pending(Guid id) => Sql($"INSERT INTO {SCN.Table} ({SCN.AttachmentId}, {SCN.State}, {SCN.CreatedBy}, {SCN.CreatedAtUtc}, {SCN.UpdatedBy}, {SCN.UpdatedAtUtc}) VALUES ('{id}', 1, '{Admin.Id}', now(), '{Admin.Id}', now())");
    private Task ToInfectedSql(Guid id, int fromRevision) => Sql($"UPDATE {SCN.Table} SET {SCN.State} = 3, {SCN.QuarantineState} = 3, {SCN.ScannerName} = 'clamd', {SCN.ScannedAtUtc} = now(), {SCN.Signature} = 'Eicar-Test', {SCN.Revision} = {fromRevision + 1}, {SCN.UpdatedBy} = '{Admin.Id}', {SCN.UpdatedAtUtc} = now() WHERE {SCN.AttachmentId} = '{id}'");

    /// <summary>An attachment in the wanted scan state (null = no scan row: a LEGACY file when <paramref name="legacy"/>, otherwise a file uploaded with scanning off), built only through real transitions; uses a scanner-ON service with a clean daemon for the states that need a successful re-scan.</summary>
    private async Task<Guid> InState(short? state, int tag, AttachmentService on, bool legacy = false)
    {
        var id = legacy ? await Legacy([.. Pdf, (byte)(100 + tag)], $"s{tag}.pdf") : Ok(await Up([.. Pdf, (byte)(100 + tag)], name: $"s{tag}.pdf")).Id;
        switch (state)
        {
            case 1: await Pending(id); break;
            case 2: await Sql(ScanEvidenceSql.MarkClean(id)); break;
            case 3: await Pending(id); await ToInfectedSql(id, 1); break;
            case 4 or 5 or 6:
                await Pending(id);
                await Sql($"UPDATE {SCN.Table} SET {SCN.State} = 4, {SCN.QuarantineState} = 4, {SCN.ScannedAtUtc} = now() - interval '1 hour', {SCN.Revision} = 2, {SCN.UpdatedBy} = '{Admin.Id}', {SCN.UpdatedAtUtc} = now() WHERE {SCN.AttachmentId} = '{id}'");
                if (state >= 5) Assert.Equal(5, Ok(await on.RescanAsync(Admin.Id, Company.Id, id)).State);
                if (state == 6) Ok(await on.ApproveReleaseAsync(Guid.NewGuid(), Company.Id, id, "re-scan checked"));
                break;
        }
        return id;
    }

    [PostgresFact]
    public async Task Every_scan_state_against_every_scanner_mode_serves_only_clean_or_released_files_and_a_file_without_evidence_needs_a_successful_scan()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        var down = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5 };
        await Prepare();
        var onSvc = Make(on);
        var tag = 0;
        // (state, legacy, expected with scanning OFF, with a clean scanner ON, with the scanner DOWN); "ok" = served with scan evidence, "unscanned" = served WITHOUT a scan (owner decision option A, scanning off only)
        var matrix = new (short? State, bool Legacy, string Off, string Clean, string Down)[]
        {
            (null, true, "attachment_quarantined", "ok", "scan_unavailable"),     // legacy (Q3=B): never served unscanned
            (null, false, "unscanned", "ok", "scan_unavailable"),                // uploaded under the scan policy with scanning off (option A)
            (1, false, "attachment_quarantined", "ok", "scan_unavailable"),
            (2, false, "ok", "ok", "ok"),
            (3, false, "attachment_quarantined", "attachment_quarantined", "attachment_quarantined"),
            (4, false, "attachment_quarantined", "attachment_quarantined", "attachment_quarantined"),
            (5, false, "attachment_quarantined", "attachment_quarantined", "attachment_quarantined"),
            (6, false, "ok", "ok", "ok"),
        };
        foreach (var row in matrix)
        {
            foreach (var (mode, svc, expected) in new[] { ("off", Make(new AttachmentScannerOptions()), row.Off), ("clean", onSvc, row.Clean), ("down", Make(down), row.Down) })
            {
                var id = await InState(row.State, ++tag, onSvc, row.Legacy);
                var before = await ScanState(id);
                var r = await svc.OpenAsync(Admin.Id, Company.Id, id, false);
                var label = $"state={row.State?.ToString() ?? "none"} legacy={row.Legacy} scanner={mode}";
                Assert.True(expected is "ok" or "unscanned" ? r.IsOk && r.Value!.Unscanned == (expected == "unscanned") : r.Code == expected && !r.IsOk, $"{label}: got {(r.IsOk ? (r.Value!.Unscanned ? "unscanned" : "ok") : r.Code)}, expected {expected}");
                // the download marker: an approved release (6) is never reported as an ordinary pass (review L-4); a scan made by this download (none or pending, scanner on) is "scanned"
                if (r.IsOk) Assert.Equal(expected == "unscanned" ? "not-scanned" : row.State == 6 ? "released" : "scanned", r.Value!.ScanMarker);
                var after = await ScanState(id);
                // only a successful scan of a file without evidence or a pending one changes the state (to clean); every refusal leaves it exactly as it was
                Assert.Equal(row.State is null or 1 && mode == "clean" ? (short)2 : before, after);
            }
        }
    }

    [PostgresFact]
    public async Task With_scanning_off_an_upload_is_downloadable_as_not_scanned_never_labelled_clean_and_audited_while_blocked_and_legacy_files_stay_refused()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare();                                                                                                    // scanning is OFF (the default)
        var plain = Ok(await Up(name: "plain.pdf"));
        Assert.EndsWith(" scan=off", await LastDetail(AttachmentAuditEvents.Uploaded));                                    // the upload audit records that the file was NOT scanned
        var r = Ok(await Svc.OpenAsync(Admin.Id, Company.Id, plain.Id, false));
        Assert.True(Pdf.AsSpan().SequenceEqual(r.Bytes)); Assert.True(r.Unscanned);                                                                  // served, the bytes verified, marked as not scanned
        Assert.Null(await ScanState(plain.Id));                                                                             // nothing is written: never labelled clean, no pending row
        Assert.Equal(0L, await Events(AttachmentAuditEvents.ScanRecorded));                                               // no scan result is claimed
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {EVN.Table}"));
        Assert.Equal(1L, await Events(AttachmentAuditEvents.UnscannedDownloaded));                                        // V-55: the not-scanned download is audited (code, kind and record only)
        Assert.Contains("not scanned kind=local_party", await LastDetail(AttachmentAuditEvents.UnscannedDownloaded));
        Assert.DoesNotContain("plain.pdf", await LastDetail(AttachmentAuditEvents.UnscannedDownloaded));
        var secret = Ok(await Up(Encoding.ASCII.GetBytes("%PDF-1.4 SECRET pay"), sensitive: true, name: "pay.pdf"));
        Assert.True(Ok(await Svc.OpenAsync(Admin.Id, Company.Id, secret.Id, true)).Unscanned);
        Assert.Equal(1L, await Events(AttachmentAuditEvents.SensitiveDownloaded));                                         // the existing download audit is kept
        Assert.Equal(1L, await Events(AttachmentAuditEvents.UnscannedDownloaded));                                        // V-55: a sensitive download is audited once (1602), not twice
        Assert.Equal(0L, await Events(AttachmentAuditEvents.DownloadRefused));                                            // nothing refused so far
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, secret.Id, false), ConfigStatus.Forbidden, "forbidden");           // and the sensitive permission still applies
        Assert.Equal(0, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {AttachmentAuditEvents.Uploaded} AND {Audit_.Detail} LIKE '%scan=clean%'"));
        // an upload scanned CLEAN while scanning was on, then scanning switched off: still served (it was stored under the policy), with the clean row its upload scan wrote (V-54)
        var scanned = Ok(await Make(on).UploadAsync(Admin.Id, Company.Id, "local_party", party, "s.pdf", "application/pdf", [.. Pdf, 90], false));
        Assert.EndsWith(" scan=clean", await LastDetail(AttachmentAuditEvents.Uploaded));
        // V-54 (deliberate change of this assertion): the clean upload scan now leaves its own clean row, so the file is served AS SCANNED (not "Unscanned") from the recorded evidence, even with scanning switched off
        Assert.False(Ok(await Svc.OpenAsync(Admin.Id, Company.Id, scanned.Id, false)).Unscanned);
        Assert.Equal((short)2, await ScanState(scanned.Id));
        // a LEGACY file (no scan= field in its upload event) stays refused with scanning off (Q3=B), and an integrity failure is still detected before any scan decision
        var legacy = await Legacy([.. Pdf, 91], "legacy.pdf");
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, legacy, false), ConfigStatus.Conflict, "attachment_quarantined");
        Assert.Null(await ScanState(legacy));
        var path = Directory.GetFiles(Path.Combine(dir, Company.Id.ToString("N")), "*.att").Single(p => Path.GetFileName(p) == Sql<string>($"SELECT {AT.StorageName} FROM {AT.Table} WHERE {AT.Id} = '{plain.Id}'").GetAwaiter().GetResult());
        var original = await File.ReadAllBytesAsync(path); var tampered = (byte[])original.Clone(); tampered[^1] ^= 1;
        await File.WriteAllBytesAsync(path, tampered);
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, plain.Id, false), ConfigStatus.Conflict, "integrity_failure");
        await File.WriteAllBytesAsync(path, original);
        // removal still hides the file
        Ok(await Svc.RemoveAsync(Admin.Id, Company.Id, plain.Id, 1, "wrong file", false));
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, plain.Id, false), ConfigStatus.NotFound, "attachment_not_found");
    }

    [PostgresFact]
    public async Task The_scan_policy_evidence_needs_exactly_one_upload_event_and_both_answers_are_memoised_per_company_and_attachment()
    {
        await Prepare();                                                                                                    // scanning is OFF
        // a row WITHOUT any upload event is not evidence (refused like a legacy file)
        var noEvent = await Legacy([.. Pdf, 70], "none.pdf", withUploadEvent: false);
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, noEvent, false), ConfigStatus.Conflict, "attachment_quarantined");
        // a SECOND upload event for the same subject (here a forged scan=off one appended through the audited transaction) is not evidence either, even though both texts look valid
        var doubled = Ok(await Up([.. Pdf, 71], name: "double.pdf")).Id;
        await new CompanyAuditedTransactions(Resolver, Audit, Clock).ExecuteAsync(Company.Id, async work =>
        {
            await work.AppendAuditAsync(new Hasm.Infrastructure.Audit.AuditEventData(AttachmentAuditEvents.Uploaded, ActorUserId: Admin.Id, SubjectId: doubled,
                Detail: AttachmentService.UploadAuditDetail("local_party", party, Pdf.Length + 1, "0000000000000000", false, "off")));
            return true;
        });
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, doubled, false), ConfigStatus.Conflict, "attachment_quarantined");
        // a legacy event plus a forged scan=off event: still not evidence (fails closed)
        var legacy = await Legacy([.. Pdf, 72], "legacy.pdf");
        await new CompanyAuditedTransactions(Resolver, Audit, Clock).ExecuteAsync(Company.Id, async work =>
        {
            await work.AppendAuditAsync(new Hasm.Infrastructure.Audit.AuditEventData(AttachmentAuditEvents.Uploaded, ActorUserId: Admin.Id, SubjectId: legacy,
                Detail: AttachmentService.UploadAuditDetail("local_party", party, Pdf.Length + 1, "0000000000000000", false, "off")));
            return true;
        });
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, legacy, false), ConfigStatus.Conflict, "attachment_quarantined");
        // the memo holds BOTH answers, keyed by company AND attachment (review M-1): a negative answer is never re-read, a positive one too, and nothing leaks to another company
        var single = Ok(await Up([.. Pdf, 73], name: "single.pdf")).Id;
        Assert.False(AttachmentService.ScanPolicyMemo.TryGet(Company.Id, single, out _));
        Assert.True(Ok(await Svc.OpenAsync(Admin.Id, Company.Id, single, false)).Unscanned);
        Assert.True(AttachmentService.ScanPolicyMemo.TryGet(Company.Id, single, out var positive) && positive);
        Assert.True(AttachmentService.ScanPolicyMemo.TryGet(Company.Id, noEvent, out var negative) && !negative);
        Assert.True(AttachmentService.ScanPolicyMemo.TryGet(Company.Id, doubled, out var doubledAnswer) && !doubledAnswer);
        Assert.False(AttachmentService.ScanPolicyMemo.TryGet(Guid.NewGuid(), single, out _));
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, noEvent, false), ConfigStatus.Conflict, "attachment_quarantined");   // the memoised negative still refuses
        Assert.True(Ok(await Svc.OpenAsync(Admin.Id, Company.Id, single, false)).Unscanned);                                 // the memoised positive still serves, the scan state is still read
        await Pending(single);
        Fails(await Svc.OpenAsync(Admin.Id, Company.Id, single, false), ConfigStatus.Conflict, "attachment_quarantined");    // a memoised positive never overrides a later scan row
    }

    [PostgresFact]
    public async Task Infected_quarantined_or_pending_files_stay_blocked_after_scanning_is_switched_off_and_switching_it_back_on_never_cleans_anything_silently()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        var down = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5 };
        var off = new AttachmentScannerOptions();
        await Prepare();
        // with scanning ON, the existing rejection and quarantine of infected uploads are unchanged
        d.Reply = "stream: Eicar-Test-Signature FOUND";
        var rowsBefore = await Sql<long>($"SELECT count(*) FROM {AT.Table}");
        Fails(await Make(on).UploadAsync(Admin.Id, Company.Id, "local_party", party, "bad.pdf", "application/pdf", [.. Pdf, 80], false), ConfigStatus.Conflict, "malware_detected");
        Assert.Equal(rowsBefore, await Sql<long>($"SELECT count(*) FROM {AT.Table}"));                                     // never an attachment row
        Assert.Single(Quarantined());
        Fails(await Make(down).UploadAsync(Admin.Id, Company.Id, "local_party", party, "u.pdf", "application/pdf", [.. Pdf, 81], false), ConfigStatus.Conflict, "scan_unavailable");   // an unavailable scanner is never clean
        Assert.Equal(rowsBefore, await Sql<long>($"SELECT count(*) FROM {AT.Table}"));
        d.Reply = "stream: OK";

        // files uploaded with scanning OFF, then found infected / unavailable / pending while scanning was on, stay blocked when scanning is switched off again
        var infected = Ok(await Make(off).UploadAsync(Admin.Id, Company.Id, "local_party", party, "i.pdf", "application/pdf", [.. Pdf, 82], false)).Id;
        var copy = Ok(await Make(off).UploadAsync(Admin.Id, Company.Id, "local_party", party, "i2.pdf", "application/pdf", [.. Pdf, 82], false)).Id;   // identical content, never scanned itself
        var unavailable = Ok(await Make(off).UploadAsync(Admin.Id, Company.Id, "local_party", party, "u.pdf", "application/pdf", [.. Pdf, 83], false)).Id;
        var pending = Ok(await Make(off).UploadAsync(Admin.Id, Company.Id, "local_party", party, "p.pdf", "application/pdf", [.. Pdf, 84], false)).Id;
        d.Reply = "stream: Eicar-Test-Signature FOUND";
        Assert.Equal(3, Ok(await Make(on).RescanAsync(Admin.Id, Company.Id, infected)).State);
        d.Reply = "stream: OK";
        await Pending(unavailable);
        await Sql($"UPDATE {SCN.Table} SET {SCN.State} = 4, {SCN.QuarantineState} = 4, {SCN.ScannedAtUtc} = now() - interval '1 hour', {SCN.Revision} = 2, {SCN.UpdatedBy} = '{Admin.Id}', {SCN.UpdatedAtUtc} = now() WHERE {SCN.AttachmentId} = '{unavailable}'");
        await Pending(pending);
        foreach (var (id, name) in new[] { (infected, "infected"), (copy, "identical copy of an infected file"), (unavailable, "scan unavailable"), (pending, "pending") })
        {
            var r = await Make(off).OpenAsync(Admin.Id, Company.Id, id, false);
            Assert.True(!r.IsOk && r.Code == "attachment_quarantined", $"{name}: {(r.IsOk ? "served" : r.Code)}");
        }
        Assert.Equal((short)3, await ScanState(infected));
        var scansBeforeCopy = Volatile.Read(ref d.Scans);
        Fails(await Make(on).OpenAsync(Admin.Id, Company.Id, copy, false), ConfigStatus.Conflict, "attachment_quarantined");   // scanning ON and a clean-answering scanner: the digest refuses it first (review L-3)
        Assert.Equal(scansBeforeCopy, Volatile.Read(ref d.Scans));                                                         // not even sent to the scanner
        Assert.Null(await ScanState(copy));                                                                                  // the copy is refused by its digest, nothing is written for it

        // re-enabling scanning: an unscanned upload is scanned BEFORE it is served; a scanner that is down refuses and records nothing (never clean); only a real clean result writes clean
        var fresh = Ok(await Make(off).UploadAsync(Admin.Id, Company.Id, "local_party", party, "f.pdf", "application/pdf", [.. Pdf, 85], false)).Id;
        Assert.True(Ok(await Make(off).OpenAsync(Admin.Id, Company.Id, fresh, false)).Unscanned);
        Fails(await Make(down).OpenAsync(Admin.Id, Company.Id, fresh, false), ConfigStatus.Conflict, "scan_unavailable");
        Assert.Null(await ScanState(fresh));
        var scans = Volatile.Read(ref d.Scans);
        var served = Ok(await Make(on).OpenAsync(Admin.Id, Company.Id, fresh, false));
        Assert.Equal((false, (short?)2, scans + 1), (served.Unscanned, await ScanState(fresh), Volatile.Read(ref d.Scans)));   // scanned now, recorded clean by that scan
        d.Reply = "stream: Eicar-Test-Signature FOUND";
        var later = Ok(await Make(off).UploadAsync(Admin.Id, Company.Id, "local_party", party, "l.pdf", "application/pdf", [.. Pdf, 86], false)).Id;
        Fails(await Make(on).OpenAsync(Admin.Id, Company.Id, later, false), ConfigStatus.Conflict, "attachment_quarantined");   // found infected at the download: recorded, final
        Fails(await Make(off).OpenAsync(Admin.Id, Company.Id, later, false), ConfigStatus.Conflict, "attachment_quarantined");  // and still blocked after scanning is switched off again
        Assert.Equal((short)3, await ScanState(later));
    }

    [PostgresFact]
    public async Task An_upload_scanned_clean_writes_the_clean_scan_row_in_its_own_transaction_and_a_later_scanner_outage_does_not_refuse_the_download()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare();
        Svc = Make(on);
        var id = Ok(await Up([.. Pdf, 61], name: "clean-up.pdf")).Id;                                                 // V-54: scanner ON, clean at upload
        Assert.Equal((short)2, await ScanState(id));                                                                    // the evidence exists without any download
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {EVN.Table} WHERE {EVN.AttachmentId} = '{id}'"));      // the scan trigger wrote its history event
        var scansAfterUpload = Volatile.Read(ref d.Scans);
        Svc = Make(new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5 }); // the scanner is now down
        Assert.True((await Svc.OpenAsync(Admin.Id, Company.Id, id, false)).IsOk);                                       // served on the recorded evidence, no scanner call
        Assert.Equal(scansAfterUpload, Volatile.Read(ref d.Scans));
        // scanner OFF: no row is invented (option A: nothing is labelled clean)
        Svc = Make(new AttachmentScannerOptions());
        var off = Ok(await Up([.. Pdf, 62], name: "off-up.pdf")).Id;
        Assert.Null(await ScanState(off));
    }

    [PostgresFact]
    public async Task A_failed_or_unavailable_scan_records_nothing_and_a_retry_that_succeeds_serves_the_file_once_while_an_infected_result_replaces_nothing_back()
    {
        var d = Daemon(); d.Reply = "stream: OK";
        var on = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        await Prepare();
        var id = Ok(await Up()).Id;
        Assert.Equal("scan_unavailable", (await Make(new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = ClosedPort(), TimeoutSeconds = 5 }).OpenAsync(Admin.Id, Company.Id, id, false)).Code);
        Assert.Null(await ScanState(id));                                                                                      // a failed scan leaves no evidence
        d.Hang = true;
        var timeout = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = d.Port, TimeoutSeconds = 5 };
        Assert.Equal("scan_unavailable", (await Make(timeout).OpenAsync(Admin.Id, Company.Id, id, false)).Code);               // a hanging scanner is a failure too
        Assert.Null(await ScanState(id));
        d.Hang = false;
        Assert.True((await Make(on).OpenAsync(Admin.Id, Company.Id, id, false)).IsOk);                                         // the retry succeeds
        Assert.Equal((short)2, await ScanState(id));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {EVN.Table} WHERE {EVN.AttachmentId} = '{id}'"));
        // result replacement: a later finding replaces clean by infected, and a later clean result never replaces infected
        d.Reply = "stream: Eicar-Test-Signature FOUND";
        Assert.Equal(3, Ok(await Make(on).RescanAsync(Admin.Id, Company.Id, id)).State);
        d.Reply = "stream: OK";
        Assert.Equal("already_infected", Ok(await Make(on).RescanAsync(Admin.Id, Company.Id, id)).Result);
        Assert.Equal("attachment_quarantined", (await Make(on).OpenAsync(Admin.Id, Company.Id, id, false)).Code);
        Assert.Equal((short)3, await ScanState(id));
    }

    [PostgresFact]
    public async Task A_download_racing_with_an_infected_result_is_never_served_and_two_simultaneous_clean_scans_record_one_clean_result()
    {
        var slowClean = Daemon(); slowClean.Reply = "stream: OK"; slowClean.DelayMs = 1500;
        var infected = Daemon(); infected.Reply = "stream: Eicar-Test-Signature FOUND";
        var cleanOpts = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = slowClean.Port, TimeoutSeconds = 30 };
        var infectedOpts = new AttachmentScannerOptions { Mode = ScannerMode.Clamd, Port = infected.Port, TimeoutSeconds = 30 };
        await Prepare();
        // 1. the download's own scan is slow and clean; while it runs, another scan finds the infection and commits first. The clean result must not be recorded over it, and the bytes must not be served
        var id = Ok(await Up()).Id;
        var download = Task.Run(() => Make(cleanOpts).OpenAsync(Admin.Id, Company.Id, id, false));
        while (Volatile.Read(ref slowClean.Scans) == 0) await Task.Delay(20);                                                   // the download is inside its scan
        Assert.Equal(3, Ok(await Make(infectedOpts).RescanAsync(Admin.Id, Company.Id, id)).State);                             // infected commits while the clean scan is still running
        var raced = await download;
        Assert.False(raced.IsOk);
        Assert.Equal("attachment_quarantined", raced.Code);
        Assert.Equal((short)3, await ScanState(id));                                                                           // clean did not replace infected
        // 2. two simultaneous downloads of a file without evidence: both scan, both are served once clean, and the database holds ONE clean result
        var two = Ok(await Up([.. Pdf, 77], name: "two.pdf")).Id;
        slowClean.DelayMs = 300;
        var both = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => Make(cleanOpts).OpenAsync(Admin.Id, Company.Id, two, false))));
        Assert.All(both, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal((short)2, await ScanState(two));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {EVN.Table} WHERE {EVN.AttachmentId} = '{two}'"));
        // 3. a clean scan that completes AFTER an infected one of a concurrent request on a file with a pending row: refused, state stays infected
        var three = Ok(await Up([.. Pdf, 78], name: "three.pdf")).Id;
        await Pending(three);
        slowClean.DelayMs = 1500; var scansBefore = Volatile.Read(ref slowClean.Scans);
        var dl3 = Task.Run(() => Make(cleanOpts).OpenAsync(Admin.Id, Company.Id, three, false));
        while (Volatile.Read(ref slowClean.Scans) == scansBefore) await Task.Delay(20);
        await ToInfectedSql(three, 1);
        Assert.Equal("attachment_quarantined", (await dl3).Code);
        Assert.Equal((short)3, await ScanState(three));
    }
}
