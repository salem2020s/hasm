using System.Globalization;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Npgsql;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;

namespace Hasm.Infrastructure.Attachments;

/// <summary>Quota and malware-scan guards of the upload path (D-223, D-412). No migration: usage is derived from the attachment rows, a refused file never creates a row.</summary>
public sealed partial class AttachmentService
{
    private sealed record ScanOutcome(string Tag, ConfigResult<AttachmentView>? Refusal);

    /// <summary>The quota in force: the latest APPROVED stored version (owner decision Q1, approved by an independent person) overrides the configuration default; the levels follow the same version.</summary>
    internal sealed record EffectiveQuota(long Bytes, int Warn, int Critical, bool Stored);

    internal async Task<EffectiveQuota> EffectiveQuotaAsync(Guid companyId, NpgsqlConnection conn, NpgsqlTransaction? tx, CancellationToken ct)
    {
        var q = CompanySchema.AttachmentQuotaLimit.Table; var v = CompanySchema.AttachmentQuotaLimit.Version;
        await using var cmd = new NpgsqlCommand($"SELECT {CompanySchema.AttachmentQuotaLimit.QuotaBytes}, {CompanySchema.AttachmentQuotaLimit.WarnPercent}, {CompanySchema.AttachmentQuotaLimit.CriticalPercent} FROM {q} WHERE {v} = (SELECT max({v}) FROM {q})", conn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new EffectiveQuota(r.GetInt64(0), r.GetInt16(1), r.GetInt16(2), true) : new EffectiveQuota(options.QuotaFor(companyId), options.QuotaWarnPercent, options.QuotaCriticalPercent, false);
    }

    internal async Task<EffectiveQuota> EffectiveQuotaAsync(Guid companyId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await EffectiveQuotaAsync(companyId, conn, null, ct);
    }

    private static QuotaLevel LevelOf(long used, EffectiveQuota quota)
    {
        if (used > quota.Bytes) return QuotaLevel.Exceeded;
        var pct = quota.Bytes == 0 ? 100.0 : used * 100.0 / quota.Bytes;
        return pct >= quota.Critical ? QuotaLevel.Critical : pct >= quota.Warn ? QuotaLevel.Warning : QuotaLevel.Ok;
    }

    private static async Task<long> SumAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, CancellationToken ct, short? state = null)
    {
        await using var cmd = new NpgsqlCommand($"SELECT COALESCE(SUM({AT.SizeBytes}), 0) FROM {AT.Table}" + (state is null ? "" : $" WHERE {AT.State} = @s"), conn, tx);
        if (state is { } st) cmd.Parameters.AddWithValue("s", st);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>The bytes the company's attachments occupy: ALL rows, active and removed (removed files are retained), PLUS the retained quarantined bytes of files refused at upload (owner security direction: quarantined content occupies storage and counts toward the quota).</summary>
    internal async Task<long> UsageBytesAsync(Guid companyId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await SumAsync(conn, null, ct) + store.QuarantineBytes(companyId);
    }

    /// <summary>Administrator view (D-223): usage against the quota, the level and the scanner status. The scanner is pinged only when the caller asks for a probe (`probe=true`), so the page does not open a connection to the scanner on every request; without a probe `ScannerReachable` is null (unknown).</summary>
    public async Task<AttachmentUsage> UsageAsync(Guid companyId, bool probeScanner = false, CancellationToken ct = default)
    {
        long used, active, count; EffectiveQuota quota;
        var quarantined = store.QuarantineBytes(companyId);
        await using (var conn = await resolver.OpenAsync(companyId, ct))
        {
            quota = await EffectiveQuotaAsync(companyId, conn, null, ct);
            used = await SumAsync(conn, null, ct);
            active = await SumAsync(conn, null, ct, 1);
            await using var c = new NpgsqlCommand($"SELECT count(*) FROM {AT.Table}", conn);
            count = Convert.ToInt64(await c.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }
        var removed = used - active;   // attachment rows only; the quarantined bytes are reported separately and counted in the total below
        used += quarantined;
        bool? reachable = null;
        if (options.Scanner.Enabled && probeScanner) reachable = scanner is not null && await scanner.PingAsync(ct);
        return new AttachmentUsage(used, active, removed, count, quota.Bytes, quota.Bytes == 0 ? 100 : Math.Round(used * 100.0 / quota.Bytes, 2), LevelOf(used, quota),
            options.Scanner.Mode.ToString().ToLowerInvariant(), options.Scanner.OnUnavailable.ToString().ToLowerInvariant(), reachable, quarantined,
            options.QuarantineRetentionDays, options.QuarantineRetentionDays is { } days ? store.QuarantineEligibleFiles(companyId, days, Now) : 0, quota.Stored);
    }

    private async Task<ConfigResult<AttachmentView>> QuotaRefusedAsync(Guid actor, Guid companyId, CancellationToken ct)
    {
        await transactions.ExecuteAsync(companyId, async work =>
        {
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.QuotaLevel, ActorUserId: actor, Detail: $"attachment refused at the quota level=exceeded quotaBytes={(await EffectiveQuotaAsync(companyId, ct)).Bytes}"), ct);
            return true;
        }, ct);
        return ConfigResult<AttachmentView>.Fail(ConfigStatus.Conflict, "quota_exceeded");
    }

    /// <summary>Inside the insert transaction: serializes the company's uploads and re-checks the quota against the committed rows, so concurrent uploads cannot overshoot.</summary>
    private async Task EnforceQuotaAsync(CompanyAuditedWork work, Guid companyId, long incoming, CancellationToken ct)
    {
        await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", work.Connection, work.Transaction))
        {
            lk.Parameters.AddWithValue("k", "hasm-attachment-quota:" + companyId.ToString("N"));
            await lk.ExecuteNonQueryAsync(ct);
        }
        var used = await SumAsync(work.Connection, work.Transaction, ct) + store.QuarantineBytes(companyId);
        if (used + incoming > (await EffectiveQuotaAsync(companyId, work.Connection, work.Transaction, ct)).Bytes) throw new Abort(ConfigStatus.Conflict, "quota_exceeded");
    }

    /// <summary>After the insert (same transaction): an upload that raised the level to warning or critical is recorded for the administrator.</summary>
    private async Task AppendQuotaLevelAsync(CompanyAuditedWork work, Guid companyId, long size, CancellationToken ct)
    {
        var used = await SumAsync(work.Connection, work.Transaction, ct) + store.QuarantineBytes(companyId);
        var quota = await EffectiveQuotaAsync(companyId, work.Connection, work.Transaction, ct);
        var before = LevelOf(used - size, quota); var after = LevelOf(used, quota);
        if (after > before)
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.QuotaLevel, Detail: $"attachment storage level {before.ToString().ToLowerInvariant()} -> {after.ToString().ToLowerInvariant()} usedBytes={used} quotaBytes={quota.Bytes}"), ct);
    }

    private async Task<ScanOutcome> ScanAsync(Guid actor, Guid companyId, Guid id, string kind, byte[] content, string hash, bool sensitive, CancellationToken ct)
    {
        if (!options.Scanner.Enabled) return new ScanOutcome("off", null);
        var result = scanner is null ? new ScanResult(ScanVerdict.Unavailable, "scanner_not_configured") : await scanner.ScanAsync(content, ct);
        if (result.Verdict == ScanVerdict.Clean) return new ScanOutcome("clean", null);
        var infected = result.Verdict == ScanVerdict.Infected;
        var hold = infected || options.Scanner.OnUnavailable == ScannerUnavailablePolicy.Quarantine;
        string? file = null, heldNote = "no";
        byte[]? held = null;
        if (hold)
        {
            // D-031/D-032: a SENSITIVE file never reaches the disk in plaintext, not even in quarantine: it is held envelope-encrypted with the attachment key management (context bound to the company and the file);
            // when no key is available it is refused and not held at all
            try { held = sensitive ? encryptor.Encrypt(content, $"hasm-quarantine:{companyId:N}:{id:N}") : content; }
            catch (EncryptionUnavailableException ex) { return new ScanOutcome("refused", ConfigResult<AttachmentView>.Fail(ConfigStatus.Conflict, ex.Code)); }
        }
        var why = infected ? $"infected signature={result.Detail}" : $"scan_unavailable reason={result.Detail} policy={options.Scanner.OnUnavailable.ToString().ToLowerInvariant()}";
        try
        {
        await transactions.ExecuteAsync(companyId, async work =>
        {
            if (held is not null)
            {
                // owner security direction: retained quarantined bytes COUNT toward the quota. Under the same per-company lock as the upload quota check the hold is written only while it still fits, so quarantined files
                // can never exhaust the storage; when it does not fit (or storage is not configured) nothing is retained (the refusal is audited and the bytes are discarded)
                await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", work.Connection, work.Transaction))
                {
                    lk.Parameters.AddWithValue("k", "hasm-attachment-quota:" + companyId.ToString("N"));
                    await lk.ExecuteNonQueryAsync(ct);
                }
                var used = await SumAsync(work.Connection, work.Transaction, ct) + store.QuarantineBytes(companyId);
                if (used + held.LongLength > (await EffectiveQuotaAsync(companyId, work.Connection, work.Transaction, ct)).Bytes) heldNote = "no_quota";
                else
                {
                    try { file = store.Quarantine(companyId, id, Now, held); heldNote = "yes"; }
                    catch (EncryptionUnavailableException) { heldNote = "no_storage"; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { heldNote = "no_storage"; }   // disk full or not writable: the refusal is still audited, nothing is retained
                }
            }
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.Quarantined, ActorUserId: actor, SubjectId: id,
                Detail: $"attachment refused by the malware policy {why} kind={kind} size={content.Length} sha256={(sensitive ? "withheld" : hash[..16])} held={heldNote}"), ct);
            return true;
        }, ct);
        }
        catch
        {
            // the audit transaction did not commit: the retained file would be counted but unaudited, so it is discarded (compensation); the upload is refused either way
            // an AMBIGUOUS commit (connection lost after the server committed) may have recorded `held=yes`: the file is removed only when no audit event exists for this refusal, so the audit never claims a hold that was deleted
            if (file is not null && !await AuditExistsAsync(companyId, id)) store.DiscardQuarantine(companyId, file);
            throw;
        }
        var code = infected ? "malware_detected" : file is not null ? "scan_unavailable_quarantined" : "scan_unavailable";
        return new ScanOutcome("refused", ConfigResult<AttachmentView>.Fail(ConfigStatus.Conflict, code));
    }

    private async Task<bool> AuditExistsAsync(Guid companyId, Guid id)
    {
        try
        {
            await using var conn = await resolver.OpenAsync(companyId, CancellationToken.None);
            await using var cmd = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.EventType} = {AttachmentAuditEvents.Quarantined} AND {CompanySchema.BusinessAudit.SubjectId} = @id)", conn);
            cmd.Parameters.AddWithValue("id", id);
            return (bool)(await cmd.ExecuteScalarAsync(CancellationToken.None))!;
        }
        catch (NpgsqlException) { return true; }   // cannot tell: keep the file (it stays counted and visible to the administrator) rather than delete evidence
    }

    /// <summary>Owner security direction: content CONFIRMED infected by a re-scan is remembered by its digest and refused again even when the scanner is off or down. This is defence in depth, NOT detection: the match is on the EXACT bytes (one appended byte is a different digest; the scanner stays the primary control), the digests are read only from the scan rows of this company database (not from the audit text), and they do not survive a restore of an older set (see ReenrolAfterRestoreAsync).</summary>
    private async Task<bool> IsKnownInfectedAsync(Guid companyId, string hash, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var cmd = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {AT.Table} a JOIN {CompanySchema.AttachmentScan.Table} s ON s.{CompanySchema.AttachmentScan.AttachmentId} = a.{AT.Id} WHERE a.{AT.Sha256} = @h AND s.{CompanySchema.AttachmentScan.State} = 3)", conn);
        cmd.Parameters.AddWithValue("h", hash);
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private async Task<ConfigResult<AttachmentView>> KnownInfectedRefusedAsync(Guid actor, Guid companyId, Guid id, string kind, int size, string hash, bool sensitive, CancellationToken ct)
    {
        await transactions.ExecuteAsync(companyId, async work =>
        {
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.Quarantined, ActorUserId: actor, SubjectId: id,
                Detail: $"attachment refused: its content digest is already confirmed infected kind={kind} size={size} sha256={(sensitive ? "withheld" : hash[..16])} held=no"), ct);
            return true;
        }, ct);
        return ConfigResult<AttachmentView>.Fail(ConfigStatus.Conflict, "malware_detected");
    }

    /// <summary>Restore control (owner security direction; M1 of the revision 4 review). A restored database may predate the scan evidence (a scan row, or an infected result, that was recorded after the set was taken). The restore cutover (BLOCKED, not built) MUST call this once on the restored company BEFORE it serves anything: every attachment row without a scan row is enrolled as PENDING, i.e. blocked until it is re-scanned; rows that already carry a scan row keep their state. Returns the number enrolled. Residual: it does not recover the content digests of infected files that were unknown to the restored set.</summary>
    internal async Task<int> ReenrolAfterRestoreAsync(Guid actor, Guid companyId, CancellationToken ct)
    {
        var sc = CompanySchema.AttachmentScan.Table;
        return await transactions.ExecuteAsync(companyId, async work =>
        {
            await using var cmd = new NpgsqlCommand($"INSERT INTO {sc} ({CompanySchema.AttachmentScan.AttachmentId}, {CompanySchema.AttachmentScan.State}, {CompanySchema.AttachmentScan.CreatedBy}, {CompanySchema.AttachmentScan.CreatedAtUtc}, {CompanySchema.AttachmentScan.UpdatedBy}, {CompanySchema.AttachmentScan.UpdatedAtUtc}) " +
                $"SELECT a.{AT.Id}, 1, @u, @t, @u, @t FROM {AT.Table} a WHERE NOT EXISTS (SELECT 1 FROM {sc} s WHERE s.{CompanySchema.AttachmentScan.AttachmentId} = a.{AT.Id})", work.Connection, work.Transaction);
            cmd.Parameters.AddWithValue("u", actor);
            cmd.Parameters.AddWithValue("t", Now);
            var n = await cmd.ExecuteNonQueryAsync(ct);
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.Quarantined, ActorUserId: actor, Detail: $"restore re-enrolment: {n} attachment(s) without scan evidence are blocked until re-scanned"), ct);
            return n;
        }, ct);
    }
}
