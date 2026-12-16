using System.Data;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using T = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringTemplate;
using K = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRunSkip;

namespace Hasm.Infrastructure.Recurring.Template;

/// <summary>
/// PostgreSQL template store on the installed company migrations 0073/0079 and the approved N-3 contract (SPEC-atomic-replace-sql.md). INERT: nothing registers it. No DDL, no new grant, no migration.
/// The company is the one the store was constructed for; connections come from the company resolver, so PostgreSQL itself refuses any other company database.
/// <see cref="WithTemplateLockAsync{T}"/>: ONE connection and ONE READ COMMITTED transaction; the FIRST statement is the row lock (Edit: <c>FOR NO KEY UPDATE</c>, Claim: <c>FOR SHARE</c>), the template is read by a SEPARATE statement afterwards, so it is the committed row after any wait.
/// The unit's <c>ReplaceAsync</c> and <c>AddSkipAsync</c> run in that same transaction and exist in Edit mode only (Claim mode throws before any SQL). The ledger does NOT join the unit transaction (it opens its own).
/// Rows are never deleted. 0079 trigger and CHECK refusals surface as <see cref="RecurringTemplateRuleViolationException"/>; every other database error is not swallowed.
/// </summary>
public sealed class SqlRecurringTemplateStore(CompanyDatabaseResolver resolver, Guid companyId, TimeProvider? clock = null) : IRecurringTemplateStore
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    private static readonly string Columns =
        $"{T.Id}, {T.DocumentType}, {T.PayloadReference}, {T.Unit}, {T.Every}, {T.StartDate}, {T.EndDate}, {T.TimeZone}, {T.IsPaused}, {T.PausedAtUtc}, {T.PausedBy}, {T.Revision}, {T.CreatedBy}, {T.CreatedAtUtc}, {T.UpdatedBy}, {T.UpdatedAtUtc}";
    private static readonly string SelectTemplate = $"SELECT {Columns} FROM {T.Table}";

    private static RecurringTemplate Read(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), (RecurrenceUnit)r.GetInt16(3), r.GetInt32(4), r.GetFieldValue<DateOnly>(5),
        r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6), r.GetString(7), r.GetBoolean(8), r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9), r.IsDBNull(10) ? null : r.GetGuid(10),
        r.GetInt64(11), r.GetGuid(12), r.GetFieldValue<DateTimeOffset>(13), r.GetGuid(14), r.GetFieldValue<DateTimeOffset>(15));

    private static RecurringSkip ReadSkip(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetInt32(1), r.GetFieldValue<DateOnly>(2), r.GetString(3), r.GetGuid(4), r.GetFieldValue<DateTimeOffset>(5));

    /// <summary>Stable code of the 0079 refusal "a cycle that has a run cannot be skipped" (the Cloud-owned rule list has none; the trigger raises a plain P0001 with no constraint name, so the message is the only discriminator). The service pre-check answers the same condition with <c>RecurringTemplateCodes.CycleHasRun</c> ("recurring_cycle_has_run"); this code is the database-side race answer, kept distinct (L-02).</summary>
    public const string SkipCycleHasRunRule = "skip_cycle_has_run";

    /// <summary>Maps the refusals of the 0079 CHECK constraints and triggers to the rule exception of the contract; any other database error is returned as null (the caller rethrows it unchanged).</summary>
    private static RecurringTemplateRuleViolationException? Rule(PostgresException ex)
    {
        if (ex.SqlState == PostgresErrorCodes.CheckViolation)
            return new(ex.ConstraintName == T.CkPause ? RecurringTemplateRules.PauseShape : RecurringTemplateRules.CheckConstraint);
        if (ex.SqlState != PostgresErrorCodes.RaiseException) return null;
        var m = ex.MessageText;
        if (m.Contains("starts at revision 1", StringComparison.Ordinal)) return new(RecurringTemplateRules.StartsAtRevisionOne);
        if (m.Contains("never change", StringComparison.Ordinal)) return new(RecurringTemplateRules.FrozenColumns);
        if (m.Contains("advances by one", StringComparison.Ordinal)) return new(RecurringTemplateRules.RevisionAdvancesByOne);
        if (m.Contains("never deleted", StringComparison.Ordinal)) return new(RecurringTemplateRules.NeverDeleted);
        if (m.Contains("existing recurring template only", StringComparison.Ordinal)) return new(RecurringTemplateRules.SkipUnknownTemplate);
        if (m.Contains("written once", StringComparison.Ordinal)) return new(RecurringTemplateRules.SkipWritten);
        if (m.Contains("cannot be skipped", StringComparison.Ordinal)) return new(SkipCycleHasRunRule);
        return null;
    }

    private static void BindTemplate(NpgsqlCommand cmd, RecurringTemplate t)
    {
        cmd.Parameters.AddWithValue("id", t.Id); cmd.Parameters.AddWithValue("dt", t.DocumentType); cmd.Parameters.AddWithValue("pr", t.PayloadRef);
        cmd.Parameters.AddWithValue("un", (short)t.Unit); cmd.Parameters.AddWithValue("ev", t.Every); cmd.Parameters.AddWithValue("sd", t.Start);
        cmd.Parameters.Add(new NpgsqlParameter("ed", NpgsqlTypes.NpgsqlDbType.Date) { Value = t.End is { } e ? e : DBNull.Value });
        cmd.Parameters.AddWithValue("tz", t.TimeZoneId); cmd.Parameters.AddWithValue("pa", t.Paused);
        cmd.Parameters.Add(new NpgsqlParameter("pat", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = t.PausedAtUtc is { } p ? p : DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("pby", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = t.PausedBy is { } b ? b : DBNull.Value });
        cmd.Parameters.AddWithValue("rev", t.Revision); cmd.Parameters.AddWithValue("cb", t.CreatedBy); cmd.Parameters.AddWithValue("cat", t.CreatedAtUtc);
        cmd.Parameters.AddWithValue("ub", t.UpdatedBy); cmd.Parameters.AddWithValue("uat", t.UpdatedAtUtc);
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct) => await resolver.OpenAsync(companyId, ct);

    public async Task<bool> InsertAsync(RecurringTemplate template, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(template);
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand($"INSERT INTO {T.Table} ({Columns}) VALUES (@id, @dt, @pr, @un, @ev, @sd, @ed, @tz, @pa, @pat, @pby, @rev, @cb, @cat, @ub, @uat) ON CONFLICT ({T.Id}) DO NOTHING", conn);
        BindTemplate(cmd, template);
        try { return await cmd.ExecuteNonQueryAsync(ct) == 1; }
        catch (PostgresException ex) when (Rule(ex) is { } rule) { throw rule; }
    }

    public async Task<RecurringTemplate?> GetAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        return await LoadAsync(conn, null, id, ct);
    }

    private static async Task<RecurringTemplate?> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"{SelectTemplate} WHERE {T.Id} = @id", conn, tx);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    public async Task<IReadOnlyList<RecurringTemplate>> ListAsync(CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand($"{SelectTemplate} ORDER BY {T.CreatedAtUtc}, {T.Id}", conn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<RecurringTemplate>();
        while (await r.ReadAsync(ct)) list.Add(Read(r));
        return list;
    }

    private static void BindMutable(NpgsqlCommand cmd, RecurringTemplate t)
    {
        cmd.Parameters.AddWithValue("id", t.Id); cmd.Parameters.AddWithValue("pr", t.PayloadRef);
        cmd.Parameters.Add(new NpgsqlParameter("ed", NpgsqlTypes.NpgsqlDbType.Date) { Value = t.End is { } e ? e : DBNull.Value });
        cmd.Parameters.AddWithValue("pa", t.Paused);
        cmd.Parameters.Add(new NpgsqlParameter("pat", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = t.PausedAtUtc is { } p ? p : DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("pby", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = t.PausedBy is { } b ? b : DBNull.Value });
        cmd.Parameters.AddWithValue("rev", t.Revision); cmd.Parameters.AddWithValue("ub", t.UpdatedBy); cmd.Parameters.AddWithValue("uat", t.UpdatedAtUtc);
    }

    /// <summary>Compare-and-set UPDATE on the given connection/transaction. ONLY the runtime-granted mutable columns are SET (end date, payload reference, pause columns, revision, updated by/at): PostgreSQL requires UPDATE privilege on every column named in SET.
    /// A frozen-column change is refused here in C#, from the row read in the same transaction, BEFORE the UPDATE; the 0079 trigger stays as defence in depth.</summary>
    private static async Task<ConfigResult<RecurringTemplate>> ReplaceCoreAsync(NpgsqlConnection conn, NpgsqlTransaction tx, RecurringTemplate next, long expectedRevision, CancellationToken ct)
    {
        var current = await LoadAsync(conn, tx, next.Id, ct);
        if (current is null) return ConfigResult<RecurringTemplate>.Fail(ConfigStatus.NotFound, RecurringTemplateCodes.NotFound);
        if (!current.FrozenColumnsEqual(next)) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.FrozenColumns);
        await using var cmd = new NpgsqlCommand(
            $"UPDATE {T.Table} SET {T.PayloadReference} = @pr, {T.EndDate} = @ed, {T.IsPaused} = @pa, {T.PausedAtUtc} = @pat, {T.PausedBy} = @pby, " +
            $"{T.Revision} = @rev, {T.UpdatedBy} = @ub, {T.UpdatedAtUtc} = @uat WHERE {T.Id} = @id AND {T.Revision} = @expected", conn, tx);
        BindMutable(cmd, next);
        cmd.Parameters.AddWithValue("expected", expectedRevision);
        int rows;
        try { rows = await cmd.ExecuteNonQueryAsync(ct); }
        catch (PostgresException ex) when (Rule(ex) is { } rule) { throw rule; }
        if (rows == 1) return ConfigResult<RecurringTemplate>.Ok(next);
        var cur = await LoadAsync(conn, tx, next.Id, ct);
        return cur is null
            ? ConfigResult<RecurringTemplate>.Fail(ConfigStatus.NotFound, RecurringTemplateCodes.NotFound)
            : ConfigResult<RecurringTemplate>.Fail(ConfigStatus.PreconditionFailed, RecurringTemplateCodes.RevisionMismatch, cur.Revision);
    }

    public async Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate next, long expectedRevision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(next);
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var result = await ReplaceCoreAsync(conn, tx, next, expectedRevision, ct);
        if (result.IsOk) await tx.CommitAsync(ct); else await tx.RollbackAsync(ct);
        return result;
    }

    public async Task<TResult> WithTemplateLockAsync<TResult>(Guid templateId, RecurringTemplateLockMode mode, Func<IRecurringTemplateUnit, Task<TResult>> work, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(work);
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            // FIRST statement of the unit: the row lock (no row: nothing is locked and the unit sees no template)
            var lockClause = mode == RecurringTemplateLockMode.Edit ? "FOR NO KEY UPDATE" : "FOR SHARE";
            await using (var lk = new NpgsqlCommand($"SELECT 1 FROM {T.Table} WHERE {T.Id} = @id {lockClause}", conn, tx))
            {
                lk.Parameters.AddWithValue("id", templateId);
                await lk.ExecuteScalarAsync(ct);
            }
            var result = await work(new Unit(conn, tx, templateId, mode, _clock.GetUtcNow()));
            await tx.CommitAsync(ct);
            return result;
        }
        catch
        {
            try { await tx.RollbackAsync(CancellationToken.None); } catch { /* the connection may already be broken: the server rolls back */ }
            throw;
        }
    }

    public async Task<IReadOnlyList<RecurringSkip>> ListSkipsAsync(Guid templateId, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand($"SELECT {K.TemplateId}, {K.CycleIndex}, {K.CycleDate}, {K.Reason}, {K.SkippedBy}, {K.SkippedAtUtc} FROM {K.Table} WHERE {K.TemplateId} = @id ORDER BY {K.CycleIndex}", conn);
        cmd.Parameters.AddWithValue("id", templateId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<RecurringSkip>();
        while (await r.ReadAsync(ct)) list.Add(ReadSkip(r));
        return list;
    }

    /// <summary>Templates are never deleted (0079 f_86f61b90). Refused here before any SQL.</summary>
    public Task DeleteAsync(Guid id, CancellationToken ct) => throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.NeverDeleted);

    private sealed class Unit(NpgsqlConnection conn, NpgsqlTransaction tx, Guid id, RecurringTemplateLockMode mode, DateTimeOffset now) : IRecurringTemplateUnit
    {
        public RecurringTemplateLockMode Mode => mode;
        public DateTimeOffset NowUtc => now;
        private void NeedEdit() { if (mode != RecurringTemplateLockMode.Edit) throw new InvalidOperationException("this template unit was opened for a claim, not for an edit"); }

        public Task<RecurringTemplate?> GetAsync(CancellationToken ct) => LoadAsync(conn, tx, id, ct);

        public async Task<bool> IsSkippedAsync(int cycleIndex, CancellationToken ct)
        {
            await using var cmd = new NpgsqlCommand($"SELECT 1 FROM {K.Table} WHERE {K.TemplateId} = @id AND {K.CycleIndex} = @i", conn, tx);
            cmd.Parameters.AddWithValue("id", id); cmd.Parameters.AddWithValue("i", cycleIndex);
            return await cmd.ExecuteScalarAsync(ct) is not null;
        }

        public Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate next, long expectedRevision, CancellationToken ct)
        {
            NeedEdit();
            ArgumentNullException.ThrowIfNull(next);
            if (next.Id != id) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.FrozenColumns);
            return ReplaceCoreAsync(conn, tx, next, expectedRevision, ct);
        }

        public async Task<bool> AddSkipAsync(RecurringSkip skip, CancellationToken ct)
        {
            NeedEdit();
            ArgumentNullException.ThrowIfNull(skip);
            if (skip.TemplateId != id) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.SkipUnknownTemplate);
            await using var cmd = new NpgsqlCommand($"INSERT INTO {K.Table} ({K.TemplateId}, {K.CycleIndex}, {K.CycleDate}, {K.Reason}, {K.SkippedBy}, {K.SkippedAtUtc}) VALUES (@t, @i, @d, @r, @by, @at) ON CONFLICT ({K.TemplateId}, {K.CycleIndex}) DO NOTHING", conn, tx);
            cmd.Parameters.AddWithValue("t", skip.TemplateId); cmd.Parameters.AddWithValue("i", skip.CycleIndex); cmd.Parameters.AddWithValue("d", skip.CycleDate);
            cmd.Parameters.AddWithValue("r", skip.Reason); cmd.Parameters.AddWithValue("by", skip.SkippedBy); cmd.Parameters.AddWithValue("at", skip.SkippedAtUtc);
            try { return await cmd.ExecuteNonQueryAsync(ct) == 1; }
            catch (PostgresException ex) when (Rule(ex) is { } rule) { throw rule; }
        }
    }
}
