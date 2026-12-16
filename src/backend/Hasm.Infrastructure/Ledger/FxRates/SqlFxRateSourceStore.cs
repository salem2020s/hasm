using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger.Fx;
using Npgsql;
using CLS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxAccountClassification;
using RATE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxSourcedRate;
using SRC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxRateSource;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>
/// M-FX-01/02/04: the PostgreSQL <see cref="IFxRateRecordStore"/> and <see cref="IFxClassificationStore"/> over the installed company migration 0081 (physical names only from <see cref="CompanySchema"/>; no DDL, no seed rate, no seed source).
/// One store per company: the company IS the database (resolved through <see cref="CompanyDatabaseResolver"/> with the per-company runtime role), so a row of another company cannot be read. Every operation runs in one transaction; inside
/// <see cref="InTransactionAsync{T}"/> all calls share one connection and transaction (the deferred supersede constraint of 0081 fires at that commit, and a violation there surfaces as <see cref="FxRuleViolationException"/>). The database triggers and CHECKs are the authority:
/// a refused write is mapped to the stable rule/code the in-memory reference store throws. No audit event number exists for the FX decisions, so these are plain database transactions, not <see cref="CompanyAuditedTransactions"/> units.
/// <see cref="NowUtc"/> is the application instant; every stored decision and entry time is clamped to the database transaction instant (LEAST), so the 0081 rule "not in the future" always holds and the database clock has the last word. INERT: not registered, no route.
/// </summary>
public sealed class SqlFxRateSourceStore(Guid companyId, CompanyDatabaseResolver resolver, TimeProvider? clock = null) : IFxRateRecordStore, IFxClassificationStore
{
    private sealed record Ambient(NpgsqlConnection Connection, NpgsqlTransaction Transaction);

    private readonly AsyncLocal<Ambient?> ambient = new();
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    public Guid CompanyId => companyId;
    public DateTimeOffset NowUtc => time.GetUtcNow();

    private const string RateColumns = $"{RATE.Id}, {RATE.CurrencyCode}, {RATE.Kind}, {RATE.Rate}, {RATE.EffectiveDate}, {RATE.SourceId}, {RATE.SourceReference}, {RATE.EvidenceReference}, {RATE.EstimateNote}, {RATE.EnteredBy}, {RATE.EnteredAtUtc}, {RATE.Status}, {RATE.DecidedBy}, {RATE.DecidedAtUtc}, {RATE.DecisionNote}, {RATE.SupersededBy}, {RATE.ExchangeRateId}, {RATE.Revision}";
    private const string SourceColumns = $"{SRC.Id}, {SRC.Code}, {SRC.NameAr}, {SRC.NameEn}, {SRC.Description}, {SRC.IsActive}, {SRC.Revision}, {SRC.CreatedBy}, {SRC.CreatedAtUtc}, {SRC.UpdatedAtUtc}";

    private FxRateRecord ReadRate(NpgsqlDataReader r) => new(r.GetGuid(0), companyId, r.GetString(1), (FxRateKind)r.GetInt16(2), r.GetDecimal(3), r.GetFieldValue<DateOnly>(4),
        r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8),
        r.GetGuid(9), r.GetFieldValue<DateTimeOffset>(10), (FxRateStatus)r.GetInt16(11), r.IsDBNull(12) ? null : r.GetGuid(12), r.IsDBNull(13) ? null : r.GetFieldValue<DateTimeOffset>(13),
        r.IsDBNull(14) ? null : r.GetString(14), r.IsDBNull(15) ? null : r.GetGuid(15), r.IsDBNull(16) ? null : r.GetInt64(16), r.GetInt64(17));

    /// <summary>Maps a 0081 refusal to the stable rule name the in-memory reference store throws (messages of the RAISE EXCEPTIONs are static and data free).</summary>
    internal static string RuleOf(PostgresException e)
    {
        if (e.SqlState == PostgresErrorCodes.UniqueViolation)
            return e.ConstraintName == RATE.UqActive ? FxRateCodes.DuplicateConfirmed : e.ConstraintName == RATE.UqLink ? "posting_rate_link_unique" : e.ConstraintName == SRC.UqCode ? FxRateCodes.SourceDuplicateCode : "duplicate_id";
        if (e.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            return e.ConstraintName == RATE.FkSource ? FxRateCodes.SourceNotFound : e.ConstraintName == RATE.FkKind ? FxRateCodes.KindInvalid : e.ConstraintName == RATE.FkCurrency ? FxRateCodes.CurrencyInvalid : "foreign_key";
        if (e.SqlState == PostgresErrorCodes.CheckViolation)
            return e.ConstraintName switch
            {
                var c when c == RATE.CkDecision => "decision_shape_check",
                var c when c == RATE.CkLink => "link_only_for_confirmed_or_superseded",
                var c when c == RATE.CkValues => FxRateCodes.RateInvalid,
                var c when c == SRC.CkValues => FxRateCodes.SourceNameInvalid,
                var c when c == CLS.CkValues => FxRateCodes.ClassificationInvalid,
                _ => "check_violation",
            };
        var m = e.MessageText ?? "";
        if (m.Contains("starts at revision 1", StringComparison.Ordinal)) return "source_starts_at_revision_1";
        if (m.Contains("is proposed first", StringComparison.Ordinal)) return FxRateCodes.NotProposed;
        if (m.Contains("estimated rate needs", StringComparison.Ordinal)) return FxRateCodes.EstimatedNeedsNoteAndEvidence;
        if (m.Contains("observed rate needs", StringComparison.Ordinal)) return FxRateCodes.ObservedNeedsSourceAndEvidence;
        if (m.Contains("content of a sourced rate never changes", StringComparison.Ordinal) || m.Contains("code and creation stamps", StringComparison.Ordinal)) return "content_never_changes";
        if (m.Contains("advances by one", StringComparison.Ordinal)) return "revision_advances_by_one";
        if (m.Contains("confirmation evidence", StringComparison.Ordinal)) return "decided_evidence_never_changes";
        if (m.Contains("status change is not allowed", StringComparison.Ordinal)) return "status_change_not_allowed";
        if (m.Contains("decision time", StringComparison.Ordinal)) return "decision_time_not_future_not_before_entry";
        if (m.Contains("links a posting rate exactly", StringComparison.Ordinal)) return FxRateCodes.LinkRule;
        if (m.Contains("set at confirmation only", StringComparison.Ordinal)) return "link_set_at_confirmation_only";
        if (m.Contains("linked posting rate must", StringComparison.Ordinal)) return "linked_posting_rate_must_match";
        if (m.Contains("cannot supersede itself", StringComparison.Ordinal)) return FxRateCodes.SupersedeSelf;
        if (m.Contains("needs a confirmed superseding rate", StringComparison.Ordinal)) return "superseded_needs_confirmed_superseding_rate_same_currency_kind_date";
        if (m.Contains("never deleted", StringComparison.Ordinal) || m.Contains("never changed or deleted", StringComparison.Ordinal)) return "never_deleted";
        if (m.Contains("written once", StringComparison.Ordinal)) return "classification_written_once";
        return "database_guard";
    }

    private static bool IsRule(PostgresException e) => e.SqlState is PostgresErrorCodes.RaiseException or PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation;

    private async Task<T> RunAsync<T>(Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> work, CancellationToken ct)
    {
        if (ambient.Value is { } a) return await work(a.Connection, a.Transaction);
        return await InTransactionAsync(() => RunAsync(work, ct), ct);
    }

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        if (ambient.Value is not null) return await work();
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        ambient.Value = new Ambient(conn, tx);
        try
        {
            var result = await work();
            await tx.CommitAsync(ct);   // the deferred supersede constraint fires here
            return result;
        }
        catch (PostgresException e) when (IsRule(e)) { throw new FxRuleViolationException(RuleOf(e)); }
        finally { ambient.Value = null; }   // an uncommitted transaction rolls back when disposed
    }

    public Task<bool> AddSourceAsync(FxRateSource s, CancellationToken ct) => RunAsync(async (c, t) =>
    {
        if (FxRateSourceRules.ValidateSource(new FxRateSourceInput(s.Code, s.NameAr, s.NameEn, s.Description)) is { } code) throw new FxRuleViolationException(code);
        try
        {
            await using var q = new NpgsqlCommand($"INSERT INTO {SRC.Table} ({SourceColumns}) VALUES (@id, @code, @ar, @en, @d, @active, @rev, @by, LEAST(@created, transaction_timestamp()), LEAST(@updated, transaction_timestamp())) ON CONFLICT DO NOTHING", c, t);
            q.Parameters.AddWithValue("id", s.Id); q.Parameters.AddWithValue("code", s.Code); q.Parameters.AddWithValue("ar", s.NameAr); q.Parameters.AddWithValue("en", s.NameEn);
            q.Parameters.AddWithValue("d", (object?)s.Description ?? DBNull.Value); q.Parameters.AddWithValue("active", s.Active); q.Parameters.AddWithValue("rev", s.Revision);
            q.Parameters.AddWithValue("by", s.CreatedBy); q.Parameters.AddWithValue("created", s.CreatedAtUtc); q.Parameters.AddWithValue("updated", s.UpdatedAtUtc);
            return await q.ExecuteNonQueryAsync(ct) == 1;
        }
        catch (PostgresException e) when (IsRule(e)) { throw new FxRuleViolationException(RuleOf(e)); }
    }, ct);

    public Task<FxRateSource?> GetSourceAsync(Guid id, CancellationToken ct) => RunAsync<FxRateSource?>(async (c, t) =>
    {
        await using var q = new NpgsqlCommand($"SELECT {SourceColumns} FROM {SRC.Table} WHERE {SRC.Id} = @id", c, t);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)
            ? new FxRateSource(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetBoolean(5), r.GetInt64(6), r.GetGuid(7), r.GetFieldValue<DateTimeOffset>(8), r.GetFieldValue<DateTimeOffset>(9))
            : null;
    }, ct);

    public Task AddAsync(FxRateRecord r, CancellationToken ct) => RunAsync(async (c, t) =>
    {
        if (r.CompanyId != companyId) throw new FxRuleViolationException(FxRateCodes.RateNotFound);   // a record of another company is never written through this store
        if (FxRateSourceRules.ValidateProposal(r) is { } code) throw new FxRuleViolationException(code);
        try
        {
            await using var q = new NpgsqlCommand(
                $"INSERT INTO {RATE.Table} ({RateColumns}) VALUES (@id, @ccy, @kind, @rate, @date, @src, @sref, @ev, @note, @by, LEAST(@entered, transaction_timestamp()), 1, NULL, NULL, NULL, NULL, NULL, 1)", c, t);
            q.Parameters.AddWithValue("id", r.Id); q.Parameters.AddWithValue("ccy", r.CurrencyCode); q.Parameters.AddWithValue("kind", (short)r.Kind); q.Parameters.AddWithValue("rate", r.Rate);
            q.Parameters.AddWithValue("date", r.AsOf); q.Parameters.AddWithValue("src", (object?)r.SourceId ?? DBNull.Value); q.Parameters.AddWithValue("sref", (object?)r.SourceReference ?? DBNull.Value);
            q.Parameters.AddWithValue("ev", (object?)r.EvidenceReference ?? DBNull.Value); q.Parameters.AddWithValue("note", (object?)r.EstimateNote ?? DBNull.Value);
            q.Parameters.AddWithValue("by", r.EnteredBy); q.Parameters.AddWithValue("entered", r.EnteredAtUtc);
            await q.ExecuteNonQueryAsync(ct);
            return 0;
        }
        catch (PostgresException e) when (IsRule(e)) { throw new FxRuleViolationException(RuleOf(e)); }
    }, ct);

    public Task<FxRateRecord?> GetAsync(Guid company, Guid id, CancellationToken ct) => company != companyId ? Task.FromResult<FxRateRecord?>(null) : RunAsync<FxRateRecord?>(async (c, t) =>
    {
        await using var q = new NpgsqlCommand($"SELECT {RateColumns} FROM {RATE.Table} WHERE {RATE.Id} = @id", c, t);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadRate(r) : null;
    }, ct);

    public Task<IReadOnlyList<FxRateRecord>> ListForDateAsync(Guid company, string currencyCode, DateOnly asOf, CancellationToken ct) => company != companyId ? Task.FromResult<IReadOnlyList<FxRateRecord>>([]) : RunAsync<IReadOnlyList<FxRateRecord>>(async (c, t) =>
    {
        await using var q = new NpgsqlCommand($"SELECT {RateColumns} FROM {RATE.Table} WHERE {RATE.CurrencyCode} = @ccy AND {RATE.EffectiveDate} = @d ORDER BY {RATE.EnteredAtUtc}, {RATE.Id}", c, t);
        q.Parameters.AddWithValue("ccy", (currencyCode ?? "").ToUpperInvariant()); q.Parameters.AddWithValue("d", asOf);
        await using var r = await q.ExecuteReaderAsync(ct);
        var list = new List<FxRateRecord>();
        while (await r.ReadAsync(ct)) list.Add(ReadRate(r));
        return list;
    }, ct);

    /// <summary>Writes only the decision columns the runtime role may update (status, decider, decision time and note, superseder, posting-rate link, revision); a changed content column is refused by the database guard exactly like the in-memory store. The update is a compare-and-set on the revision.</summary>
    public Task UpdateAsync(FxRateRecord next, CancellationToken ct) => RunAsync(async (c, t) =>
    {
        try
        {
            // only the decision columns are written, so a changed content column must be refused here (the runtime role has no UPDATE on it; the in-memory store throws the same rule)
            await using (var cur = new NpgsqlCommand($"SELECT {RateColumns} FROM {RATE.Table} WHERE {RATE.Id} = @id FOR NO KEY UPDATE", c, t))
            {
                cur.Parameters.AddWithValue("id", next.Id);
                await using var r = await cur.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    var old = ReadRate(r);
                    if (old.CurrencyCode != next.CurrencyCode || old.Kind != next.Kind || old.Rate != next.Rate || old.AsOf != next.AsOf || old.SourceId != next.SourceId || old.SourceReference != next.SourceReference
                        || old.EvidenceReference != next.EvidenceReference || old.EstimateNote != next.EstimateNote || old.EnteredBy != next.EnteredBy || old.CompanyId != next.CompanyId)
                        throw new FxRuleViolationException("content_never_changes");
                }
            }
            await using var q = new NpgsqlCommand(
                $"UPDATE {RATE.Table} SET {RATE.Status} = @status, {RATE.DecidedBy} = @by, {RATE.DecidedAtUtc} = LEAST(@at, transaction_timestamp()), {RATE.DecisionNote} = @note, {RATE.SupersededBy} = @sup, {RATE.ExchangeRateId} = @link, {RATE.Revision} = @rev " +
                $"WHERE {RATE.Id} = @id AND {RATE.Revision} = @rev - 1", c, t);
            q.Parameters.AddWithValue("status", (short)next.Status); q.Parameters.AddWithValue("by", (object?)next.DecidedBy ?? DBNull.Value);
            q.Parameters.Add(new NpgsqlParameter("at", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = (object?)next.DecidedAtUtc ?? DBNull.Value });
            q.Parameters.AddWithValue("note", (object?)next.DecisionNote ?? DBNull.Value); q.Parameters.AddWithValue("sup", (object?)next.SupersededBy ?? DBNull.Value);
            q.Parameters.Add(new NpgsqlParameter("link", NpgsqlTypes.NpgsqlDbType.Bigint) { Value = (object?)next.PostingRateLink ?? DBNull.Value });
            q.Parameters.AddWithValue("rev", next.Revision); q.Parameters.AddWithValue("id", next.Id);
            if (await q.ExecuteNonQueryAsync(ct) != 1)
                throw new FxRuleViolationException(await Exists(c, t, next.Id, ct) ? "revision_advances_by_one" : FxRateCodes.RateNotFound);   // stale revision or unknown rate
            return 0;
        }
        catch (PostgresException e) when (IsRule(e)) { throw new FxRuleViolationException(RuleOf(e)); }
    }, ct);

    private static async Task<bool> Exists(NpgsqlConnection c, NpgsqlTransaction t, Guid id, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT 1 FROM {RATE.Table} WHERE {RATE.Id} = @id", c, t);
        q.Parameters.AddWithValue("id", id);
        return await q.ExecuteScalarAsync(ct) is not null;
    }

    // ----------------------------------------------------------------------------------------------- classification (insert-only)

    public Task<bool> TryAddAsync(FxClassificationRow row, CancellationToken ct) => RunAsync(async (c, t) =>
    {
        if (FxClassificationRules.Validate(row) is { } code) throw new FxRuleViolationException(code);
        try
        {
            await using var q = new NpgsqlCommand(
                $"INSERT INTO {CLS.Table} ({CLS.AccountId}, {CLS.EffectiveFrom}, {CLS.Classification}, {CLS.Basis}, {CLS.ProposedBy}, {CLS.ApprovedBy}, {CLS.ApprovedAtUtc}) VALUES (@a, @from, @cls, @basis, @p, @ap, transaction_timestamp()) ON CONFLICT ({CLS.AccountId}, {CLS.EffectiveFrom}) DO NOTHING", c, t);
            q.Parameters.AddWithValue("a", row.AccountId); q.Parameters.AddWithValue("from", row.EffectiveFrom); q.Parameters.AddWithValue("cls", (short)row.Class);
            q.Parameters.AddWithValue("basis", row.Basis); q.Parameters.AddWithValue("p", row.ProposedBy); q.Parameters.AddWithValue("ap", row.ApprovedBy);
            return await q.ExecuteNonQueryAsync(ct) == 1;
        }
        catch (PostgresException e) when (IsRule(e)) { throw new FxRuleViolationException(RuleOf(e)); }
    }, ct);

    public Task<FxClassificationRow?> EffectiveAsync(Guid accountId, DateOnly asOf, CancellationToken ct) => RunAsync<FxClassificationRow?>(async (c, t) =>
    {
        await using var q = new NpgsqlCommand(
            $"SELECT {CLS.AccountId}, {CLS.EffectiveFrom}, {CLS.Classification}, {CLS.Basis}, {CLS.ProposedBy}, {CLS.ApprovedBy}, {CLS.ApprovedAtUtc} FROM {CLS.Table} WHERE {CLS.AccountId} = @a AND {CLS.EffectiveFrom} <= @d ORDER BY {CLS.EffectiveFrom} DESC LIMIT 1", c, t);
        q.Parameters.AddWithValue("a", accountId); q.Parameters.AddWithValue("d", asOf);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)
            ? new FxClassificationRow(r.GetGuid(0), r.GetFieldValue<DateOnly>(1), (FxClassificationValue)r.GetInt16(2), r.GetString(3), r.GetGuid(4), r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6))
            : null;
    }, ct);
}
