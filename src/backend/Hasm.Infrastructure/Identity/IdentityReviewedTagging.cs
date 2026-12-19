using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Security;
using Npgsql;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UT = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTag;

namespace Hasm.Infrastructure.Identity;

/// <summary>The reviewed one-time tagging of existing users (see <see cref="TagReviewedAsync"/>). The unreviewed bulk <c>IdentityTagging</c> stays internal to the assembly and is not reachable from any command.</summary>
public static class IdentityReviewedTagging
{

    /// <summary>Outcome of the reviewed tagging. <see cref="Refusal"/> is a stable code and means NOTHING was written; otherwise the counts say what happened to each untagged user.</summary>
    public sealed record ReviewedResult(string? Refusal, int Tagged, int NoDisposition, int RefusedAdministrator, int RefusedEmergency, int RefusedFlagged, int AlreadyTagged, int InvalidTag, string ReportHash, IReadOnlyList<Guid> TaggedIds)
    {
        public bool Ok => Refusal is null;
        public static ReviewedResult Refused(string code, string reportHash = "") => new(code, 0, 0, 0, 0, 0, 0, 0, reportHash, []);
    }

    /// <summary>
    /// THE reviewed tagging of identity integrity S-2c part 2 (owner decision OD-3 and its 2026-11-23 disposition): it rebuilds the identity audit report NOW and refuses unless its hash equals the hash the operator reviewed
    /// (any change of any covered field, any new audit event or user changes the hash), then tags ONLY an untagged user that (1) the report calls MATCHED (or matched after a restore), (2) carries an explicit recorded
    /// <c>accept</c> disposition with a reason, (3) is not an identity administrator (the owner default for an administrator is a mandatory password reset and second-factor re-enrolment, which this command cannot perform, so an
    /// administrator is never tagged here and is listed), (4) does not carry the emergency flag, and (5) still has, under the row lock, exactly the covered state the report digested. A disposition naming a user that cannot be
    /// tagged under these rules refuses the WHOLE run before any write (a typo never half-applies). A row that already has a tag, valid or not, is never touched (a tampered tagged row is never blessed). Everything written is one
    /// transaction with one audit event per tagged user (reason included) and a summary event naming the report hash and the digest of the dispositions.
    /// </summary>
    public static async Task<ReviewedResult> TagReviewedAsync(string adminConnectionString, string readConnectionString, AuditVerifier verifier, IdentityKeys keys, TimeProvider clock, AuditTrail audit,
        string expectedReportHash, IdentityDispositions.Parsed dispositions, string? operatorName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(operatorName) || OfflineOperator.Sanitize(operatorName) == "unknown") return ReviewedResult.Refused("operator_required");   // OD-3 / D-242: the NAMED security operator is recorded in every event
        var operatorText = OfflineOperator.Sanitize(operatorName);
        if (!dispositions.Ok) return ReviewedResult.Refused(dispositions.Error!.StartsWith("dispositions_", StringComparison.Ordinal) ? dispositions.Error : "dispositions_" + dispositions.Error);
        if (expectedReportHash is null || expectedReportHash.Length != 64 || !expectedReportHash.All(Uri.IsHexDigit)) return ReviewedResult.Refused("report_hash_malformed");
        var key = keys.Active();                                                                                  // fails closed (EncryptionUnavailableException) without a key
        var report = await IdentityAuditReport.BuildAsync(readConnectionString, verifier, keys, ct);
        if (report.Refused) return ReviewedResult.Refused("report_refused");
        if (!string.Equals(report.Hash, expectedReportHash, StringComparison.OrdinalIgnoreCase)) return ReviewedResult.Refused("report_changed", report.Hash);

        var entries = report.Entries.ToDictionary(e => e.UserId);
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var toTag = new List<(UserRow Row, string Reason)>();
        int noDisposition = 0, refusedAdmin = 0, refusedEmergency = 0, refusedFlagged = 0, already = 0, invalid = 0;
        foreach (var e in entries.Values.OrderBy(e => e.UserId))
        {
            var row = await UserRow.LoadAsync(conn, tx, e.UserId, forUpdate: true, ct);
            if (row is null) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("report_changed", report.Hash); }
            if (row.Tag is not null) { if (row.IsValid(keys)) already++; else invalid++; if (dispositions.Accepted.ContainsKey(e.UserId)) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("disposition_not_applicable", report.Hash); } continue; }
            dispositions.Accepted.TryGetValue(e.UserId, out var reason);
            if (!string.Equals(Convert.ToHexStringLower(row.ReportDigest()), e.Digest, StringComparison.Ordinal)) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("report_changed", report.Hash); }
            if (row.IsEmergency) { refusedEmergency++; if (reason is not null) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("disposition_not_applicable", report.Hash); } continue; }
            if (row.IsAdministrator) { refusedAdmin++; if (reason is not null) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("disposition_not_applicable", report.Hash); } continue; }
            if (!e.Eligible) { refusedFlagged++; if (reason is not null) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("disposition_not_applicable", report.Hash); } continue; }
            if (reason is null) { noDisposition++; continue; }
            toTag.Add((row, reason));
        }
        if (dispositions.Accepted.Keys.Any(id => !entries.ContainsKey(id))) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("disposition_unknown_user", report.Hash); }

        var receipts = new List<AuditReceipt>();
        var now = AuditCanonical.FromMicros(AuditCanonical.ToMicros(clock.GetUtcNow()));
        var taggedIds = new List<Guid>();
        foreach (var (row, reason) in toTag)
        {
            var next = row with { KeyId = key.Id, Tag = null };
            await using var set = new NpgsqlCommand($"UPDATE {U.Table} SET {UT.KeyId} = @k, {UT.Tag} = @t WHERE {U.Id} = @id AND {UT.Tag} IS NULL", conn, tx);
            set.Parameters.AddWithValue("k", key.Id);
            set.Parameters.AddWithValue("t", next.ComputeTag(keys, key));
            set.Parameters.AddWithValue("id", row.Id);
            if (await set.ExecuteNonQueryAsync(ct) != 1) { await tx.RollbackAsync(ct); return ReviewedResult.Refused("report_changed", report.Hash); }
            taggedIds.Add(row.Id);
            receipts.Add(await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(MfaAuditEvents.IdentityRecordsTagged, null, row.Id, null,
                $"identity-tag (reviewed): user tagged under key {key.Id}; report {report.Hash[..16]}; disposition: accept; operator: {operatorText}; reason: {reason}"), ct));
        }
        receipts.Add(await audit.AppendAsync(conn, tx, AuditStream.System, now, new AuditEventData(MfaAuditEvents.IdentityRecordsTagged, null, null, null,
            $"identity-tag (reviewed): {taggedIds.Count} user(s) tagged under key {key.Id}; report {report.Hash}; dispositions {dispositions.Digest}; operator {operatorText}; {noDisposition} without disposition; {refusedAdmin} administrator(s), {refusedEmergency} emergency row(s), {refusedFlagged} flagged row(s) not tagged; {already} already tagged; {invalid} with an invalid tag untouched"), ct));
        await audit.CommitAsync(tx, receipts, ct);
        return new ReviewedResult(null, taggedIds.Count, noDisposition, refusedAdmin, refusedEmergency, refusedFlagged, already, invalid, report.Hash, taggedIds);
    }
}
