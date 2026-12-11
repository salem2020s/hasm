using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using P = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequePolicyVersion;

namespace Hasm.Infrastructure.Cheques;

/// <summary>
/// Phase 3.19 slice c: the per-company cheque policy (OD-13), INERT. Versions are append-only; no row means DISABLED. The mapping accounts are optional, validated to exist, be postable and active, and pairwise different; no code is preset
/// and no account type is judged. ENABLING IS REFUSED (<see cref="ChequePolicyGate.ActivationAuthorized"/>, R-01/D-550 legal evidence pending) and nothing reads the policy for a posting (slice e, D-214 closed). No authorization here
/// by design (management wrapper not built, Q-CHQ-4); a maker-checker approval of a version is an open question (Q-CHQ-5), not invented.
/// </summary>
public sealed partial class ChequePolicyService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    [GeneratedRegex("^[A-Za-z0-9._:-]{8,64}$")] private static partial Regex KeyPattern();
    private sealed class Abort(ConfigStatus status, string code) : Exception(code) { public ConfigStatus Status { get; } = status; public string Code { get; } = code; }
    private sealed class ReplayOf(long version) : Exception("replay") { public long Version { get; } = version; }
    private const string Cols = $"{P.Version}, {P.Enabled}, {P.EvidenceReference}, {P.ReceivableAccountId}, {P.UnderCollectionAccountId}, {P.ReturnedAccountId}, {P.Note}, {P.CreatedBy}, {P.CreatedAtUtc}, {P.PayloadHash}";

    private static ChequePolicyView Read(NpgsqlDataReader r, bool replayed = false) => new(r.GetInt64(0), r.GetBoolean(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.IsDBNull(4) ? null : r.GetGuid(4),
        r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetGuid(7), r.GetFieldValue<DateTimeOffset>(8), replayed);

    /// <summary>The effective policy: the highest version, or <see cref="ChequePolicyView.Disabled"/> when none was ever written (fail closed).</summary>
    public async Task<ChequePolicyView> GetEffectiveAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {Cols} FROM {P.Table} ORDER BY {P.Version} DESC LIMIT 1", conn);
        await using var rd = await q.ExecuteReaderAsync(ct);
        return await rd.ReadAsync(ct) ? Read(rd) : ChequePolicyView.Disabled;
    }

    /// <summary>
    /// Appends a policy version. Refusals: validation, <c>policy_activation_not_authorized</c> (any enabled version), <c>account_not_found</c>, <c>account_not_postable</c>, <c>account_inactive</c>, <c>accounts_not_distinct</c>,
    /// <c>idempotency_key_reused</c>. A replay (same actor, key and payload) returns the original version.
    /// </summary>
    public async Task<ConfigResult<ChequePolicyView>> PutAsync(Guid actor, Guid companyId, ChequePolicyInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<ChequePolicyView>.Invalid([new FieldError("input", "required")]);
        var errors = new List<FieldError>();
        var key = input.IdempotencyKey?.Trim() ?? ""; var evidence = string.IsNullOrWhiteSpace(input.EvidenceReference) ? null : input.EvidenceReference.Trim(); var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (input.Enabled is null) errors.Add(new("enabled", "required"));
        if (evidence is not null && (evidence.Length > 500 || evidence.Any(char.IsControl))) errors.Add(new("evidenceReference", "invalid"));
        if (note is not null && (note.Length > 500 || note.Any(char.IsControl))) errors.Add(new("note", "invalid"));
        if (!KeyPattern().IsMatch(key)) errors.Add(new("idempotencyKey", "idempotency_key_invalid"));
        if (errors.Count > 0) return ConfigResult<ChequePolicyView>.Invalid(errors);
        if (input.Enabled == true && !ChequePolicyGate.ActivationAuthorized) return ConfigResult<ChequePolicyView>.Fail(ConfigStatus.Conflict, "policy_activation_not_authorized");
        if (input.Enabled == true && evidence is null) return ConfigResult<ChequePolicyView>.Invalid([new FieldError("evidenceReference", "required")]);
        Guid?[] accounts = [input.ReceivableAccountId, input.UnderCollectionAccountId, input.ReturnedAccountId];
        if (accounts.Any(a => a == Guid.Empty)) return ConfigResult<ChequePolicyView>.Invalid([new FieldError("accounts", "invalid")]);
        if (accounts.Where(a => a is not null).GroupBy(a => a).Any(g => g.Count() > 1)) return ConfigResult<ChequePolicyView>.Fail(ConfigStatus.Conflict, "accounts_not_distinct");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(new object?[] { input.Enabled, evidence, input.ReceivableAccountId, input.UnderCollectionAccountId, input.ReturnedAccountId, note }.Select(p => Convert.ToString(p, System.Globalization.CultureInfo.InvariantCulture) ?? "\u0000").Select(t => $"{t.Length}:{t};"))))).ToLowerInvariant();
        try
        {
            return ConfigResult<ChequePolicyView>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                await using (var f = new NpgsqlCommand($"SELECT {P.Version}, {P.PayloadHash} FROM {P.Table} WHERE {P.CreatedBy} = @a AND {P.IdempotencyKey} = @k", work.Connection, work.Transaction))
                {
                    f.Parameters.AddWithValue("a", actor); f.Parameters.AddWithValue("k", key);
                    await using var rd = await f.ExecuteReaderAsync(ct);
                    if (await rd.ReadAsync(ct)) throw rd.GetString(1).Trim() == hash ? new ReplayOf(rd.GetInt64(0)) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                }
                foreach (var a in accounts.Where(a => a is not null))
                {
                    await using var q = new NpgsqlCommand($"SELECT {A.IsGroup}, {A.IsActive} FROM {A.Table} WHERE {A.Id} = @a", work.Connection, work.Transaction);
                    q.Parameters.AddWithValue("a", a!.Value);
                    await using var rd = await q.ExecuteReaderAsync(ct);
                    if (!await rd.ReadAsync(ct)) throw new Abort(ConfigStatus.NotFound, "account_not_found");
                    if (rd.GetBoolean(0)) throw new Abort(ConfigStatus.Conflict, "account_not_postable");
                    if (!rd.GetBoolean(1)) throw new Abort(ConfigStatus.Conflict, "account_inactive");
                }
                long next;
                await using (var m = new NpgsqlCommand($"SELECT COALESCE(max({P.Version}), 0) + 1 FROM {P.Table}", work.Connection, work.Transaction)) next = (long)(await m.ExecuteScalarAsync(ct))!;
                await using (var ins = new NpgsqlCommand($"INSERT INTO {P.Table} ({P.Version}, {P.Enabled}, {P.EvidenceReference}, {P.ReceivableAccountId}, {P.UnderCollectionAccountId}, {P.ReturnedAccountId}, {P.Note}, {P.IdempotencyKey}, {P.PayloadHash}, {P.CreatedBy}, {P.CreatedAtUtc}) " +
                    "VALUES (@v, @en, @ev, @a1, @a2, @a3, @note, @key, @h, @by, @now)", work.Connection, work.Transaction))
                {
                    ins.Parameters.AddWithValue("v", next); ins.Parameters.AddWithValue("en", input.Enabled!.Value);
                    ins.Parameters.Add(new NpgsqlParameter("ev", NpgsqlDbType.Varchar) { Value = (object?)evidence ?? DBNull.Value });
                    ins.Parameters.Add(new NpgsqlParameter("a1", NpgsqlDbType.Uuid) { Value = (object?)input.ReceivableAccountId ?? DBNull.Value });
                    ins.Parameters.Add(new NpgsqlParameter("a2", NpgsqlDbType.Uuid) { Value = (object?)input.UnderCollectionAccountId ?? DBNull.Value });
                    ins.Parameters.Add(new NpgsqlParameter("a3", NpgsqlDbType.Uuid) { Value = (object?)input.ReturnedAccountId ?? DBNull.Value });
                    ins.Parameters.Add(new NpgsqlParameter("note", NpgsqlDbType.Varchar) { Value = (object?)note ?? DBNull.Value });
                    ins.Parameters.AddWithValue("key", key); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", clock.GetUtcNow().UtcDateTime);
                    await ins.ExecuteNonQueryAsync(ct);
                }
                await work.AppendAuditAsync(new AuditEventData(ChequeAuditEvents.PolicyVersionWritten, ActorUserId: actor, Detail: $"cheque policy version={next} enabled={input.Enabled.Value}"), ct);
                await using var r = new NpgsqlCommand($"SELECT {Cols} FROM {P.Table} WHERE {P.Version} = @v", work.Connection, work.Transaction);
                r.Parameters.AddWithValue("v", next);
                await using var rr = await r.ExecuteReaderAsync(ct);
                await rr.ReadAsync(ct);
                return Read(rr);
            }, ct));
        }
        catch (ReplayOf replay)
        {
            await using var conn = await resolver.OpenAsync(companyId, ct);
            await using var q = new NpgsqlCommand($"SELECT {Cols} FROM {P.Table} WHERE {P.Version} = @v", conn);
            q.Parameters.AddWithValue("v", replay.Version);
            await using var rd = await q.ExecuteReaderAsync(ct);
            await rd.ReadAsync(ct);
            return ConfigResult<ChequePolicyView>.Ok(Read(rd, true));
        }
        catch (Abort a) { return ConfigResult<ChequePolicyView>.Fail(a.Status, a.Code); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.RaiseException)
        {
            // a concurrent request committed first: when it is the SAME request (actor, key, payload) this one is its replay; a raced version number is a retry; a database refusal otherwise stays an invariant violation
            await using var conn = await resolver.OpenAsync(companyId, ct);
            await using var q = new NpgsqlCommand($"SELECT {Cols} FROM {P.Table} WHERE {P.CreatedBy} = @a AND {P.IdempotencyKey} = @k", conn);
            q.Parameters.AddWithValue("a", actor); q.Parameters.AddWithValue("k", key);
            await using var rd = await q.ExecuteReaderAsync(ct);
            if (await rd.ReadAsync(ct)) return rd.GetString(9).Trim() == hash ? ConfigResult<ChequePolicyView>.Ok(Read(rd, true)) : ConfigResult<ChequePolicyView>.Fail(ConfigStatus.Conflict, "idempotency_key_reused");
            return ConfigResult<ChequePolicyView>.Fail(ConfigStatus.Conflict, ex.SqlState == PostgresErrorCodes.UniqueViolation ? "concurrent_change" : "invariant_violation");
        }
    }
}
