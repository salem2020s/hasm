using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Infrastructure.Recurring;

public enum RecurringRunStatus : short { Claimed = 1, Produced = 2, Failed = 3 }

public sealed record RecurringRunView(Guid Id, Guid TemplateId, int CycleIndex, DateOnly CycleDate, RecurringRunStatus Status, string? DocumentType, Guid? DocumentId, string? FailureReason,
    int Attempt, Guid ClaimedBy, DateTimeOffset ClaimedAtUtc, DateTimeOffset? CompletedAtUtc, long Revision);

/// <summary>The outcome of a claim: <see cref="Created"/> is true for exactly ONE caller per (template, cycle); every other caller (concurrent or later) gets the existing run and must create nothing.</summary>
public sealed record RecurringRunClaim(bool Created, RecurringRunView Run);

public static class RecurringAuditEvents
{
    public const short RunClaimed = 2500;
    public const short RunProduced = 2501;
    public const short RunFailed = 2502;
    public const short RunRetried = 2503;
}

/// <summary>
/// Phase 3.21 slice (a): the recurring run ledger (company migration of tools/schema/company-0073-recurring-run-ledger.cjs; NOT AUTHORIZED, branch only). INERT: nothing calls it in production, it creates NO document, posts nothing and
/// approves nothing (auto approval stays an open owner question, AR-34). <b>No authorization here by design</b>: the future scheduler slice wraps it with the permission and separation-of-duties checks. Idempotency is PostgreSQL's:
/// the unique (template, cycle) pair; the cycle date must equal <see cref="RecurrenceSchedule.CycleDate"/> of the supplied rule and must not be in the future of the company-local date the caller supplies. Every change is one
/// <see cref="CompanyAuditedTransactions"/> unit (change and audit event commit together).
/// </summary>
public sealed class RecurringRunLedgerService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    private static readonly string Select =
        $"SELECT {R.Id}, {R.TemplateId}, {R.CycleIndex}, {R.CycleDate}, {R.Status}, {R.DocumentType}, {R.DocumentId}, {R.FailureReason}, {R.Attempt}, {R.ClaimedBy}, {R.ClaimedAtUtc}, {R.CompletedAtUtc}, {R.Revision} FROM {R.Table}";

    private sealed class Abort(ConfigStatus status, string code) : Exception(code) { public ConfigStatus Status { get; } = status; }
    private static ConfigResult<T> Failed<T>(Abort a) => ConfigResult<T>.Fail(a.Status, a.Message);

    private static RecurringRunView Read(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetFieldValue<DateOnly>(3), (RecurringRunStatus)r.GetInt16(4),
        r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? null : r.GetGuid(6), r.IsDBNull(7) ? null : r.GetString(7), r.GetInt32(8), r.GetGuid(9),
        r.GetFieldValue<DateTimeOffset>(10), r.IsDBNull(11) ? null : r.GetFieldValue<DateTimeOffset>(11), r.GetInt64(12));

    private static async Task<RecurringRunView?> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string where, Action<NpgsqlCommand> bind, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"{Select} WHERE {where}", conn, tx);
        bind(cmd);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    /// <summary>Claims one cycle. Fail closed: an invalid rule, a cycle past the rule's end or beyond the date range, a date that is not the rule's cycle date, or a cycle that is not yet due is refused and writes nothing.</summary>
    public async Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct = default)
    {
        if (templateId == Guid.Empty || actor == Guid.Empty) return ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.Invalid, "recurring_run_invalid");
        if (rule is null || !rule.IsValid || cycleIndex < 0) return ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.Invalid, "recurring_rule_invalid");
        if (RecurrenceSchedule.CycleDate(rule, cycleIndex) is not { } cycleDate) return ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.Invalid, "recurring_cycle_out_of_range");
        if (cycleDate > today) return ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.PreconditionFailed, "recurring_cycle_not_due");
        try
        {
            var created = await transactions.ExecuteAsync(companyId, async work =>
            {
                var now = clock.GetUtcNow();
                var id = Guid.NewGuid();
                await using var ins = new NpgsqlCommand($"INSERT INTO {R.Table} ({R.Id}, {R.TemplateId}, {R.CycleIndex}, {R.CycleDate}, {R.Status}, {R.Attempt}, {R.ClaimedBy}, {R.ClaimedAtUtc}, {R.Revision}) " +
                    $"VALUES (@id, @t, @i, @d, 1, 1, @by, @now, 1) ON CONFLICT ({R.TemplateId}, {R.CycleIndex}) DO NOTHING", work.Connection, work.Transaction);
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("t", templateId); ins.Parameters.AddWithValue("i", cycleIndex);
                ins.Parameters.AddWithValue("d", cycleDate); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", now);
                if (await ins.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.Ok, "already_claimed");   // nothing written, so no audit event: leave the transaction
                await work.AppendAuditAsync(new AuditEventData(RecurringAuditEvents.RunClaimed, ActorUserId: actor, SubjectId: id, Detail: $"recurring run claimed id={id:N} template={templateId:N} cycle={cycleIndex} date={cycleDate:yyyy-MM-dd}"), ct);
                return id;
            }, ct);
            return ConfigResult<RecurringRunClaim>.Ok(new RecurringRunClaim(true, (await GetAsync(companyId, created, ct))!));
        }
        catch (Abort a) when (a.Message == "already_claimed")
        {
            await using var conn = await resolver.OpenAsync(companyId, ct);
            var existing = await LoadAsync(conn, null, $"{R.TemplateId} = @t AND {R.CycleIndex} = @i", c => { c.Parameters.AddWithValue("t", templateId); c.Parameters.AddWithValue("i", cycleIndex); }, ct);
            return existing is null ? ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.Conflict, "recurring_run_state_unknown") : ConfigResult<RecurringRunClaim>.Ok(new RecurringRunClaim(false, existing));
        }
    }

    /// <summary>Records the document the claimed cycle produced. The document id may belong to one run only (PostgreSQL). Only a Claimed run can be completed.</summary>
    public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string documentType, Guid documentId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(documentType) || documentType != documentType.Trim() || documentType.Length > 64 || documentId == Guid.Empty)
            return Task.FromResult(ConfigResult<RecurringRunView>.Fail(ConfigStatus.Invalid, "recurring_document_invalid"));
        return TransitionAsync(actor, companyId, runId, expectedRevision, RecurringRunStatus.Claimed, RecurringAuditEvents.RunProduced,
            $"{R.Status} = 2, {R.DocumentType} = @dt, {R.DocumentId} = @did, {R.CompletedAtUtc} = @now",
            c => { c.Parameters.AddWithValue("dt", documentType); c.Parameters.AddWithValue("did", documentId); },
            id => $"recurring run produced id={id:N} document={documentType}/{documentId:N}", ct);
    }

    /// <summary>Keeps a failure with its reason (short code or text, at most 200 characters). A failed cycle is never skipped silently: it stays Failed until retried.</summary>
    public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason != reason.Trim() || reason.Length > 200)
            return Task.FromResult(ConfigResult<RecurringRunView>.Fail(ConfigStatus.Invalid, "recurring_failure_reason_invalid"));
        return TransitionAsync(actor, companyId, runId, expectedRevision, RecurringRunStatus.Claimed, RecurringAuditEvents.RunFailed,
            $"{R.Status} = 3, {R.FailureReason} = @reason, {R.CompletedAtUtc} = @now", c => c.Parameters.AddWithValue("reason", reason),
            id => $"recurring run failed id={id:N} reason={reason}", ct);
    }

    /// <summary>Moves a Failed run back to Claimed for another attempt (the attempt counter advances; the history stays in the audit stream).</summary>
    public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, CancellationToken ct = default) =>
        TransitionAsync(actor, companyId, runId, expectedRevision, RecurringRunStatus.Failed, RecurringAuditEvents.RunRetried,
            $"{R.Status} = 1, {R.FailureReason} = NULL, {R.CompletedAtUtc} = NULL, {R.Attempt} = {R.Attempt} + 1, {R.ClaimedBy} = @by, {R.ClaimedAtUtc} = @now", c => c.Parameters.AddWithValue("by", actor),
            id => $"recurring run retried id={id:N}", ct);

    private async Task<ConfigResult<RecurringRunView>> TransitionAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, RecurringRunStatus from, short auditType, string set,
        Action<NpgsqlCommand> bind, Func<Guid, string> detail, CancellationToken ct)
    {
        if (actor == Guid.Empty || runId == Guid.Empty) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.Invalid, "recurring_run_invalid");
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                var current = await LoadAsync(work.Connection, work.Transaction, $"{R.Id} = @id FOR UPDATE", c => c.Parameters.AddWithValue("id", runId), ct) ?? throw new Abort(ConfigStatus.NotFound, "recurring_run_not_found");
                if (current.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_mismatch");
                if (current.Status != from) throw new Abort(ConfigStatus.Conflict, "recurring_run_state_conflict");
                await using var u = new NpgsqlCommand($"UPDATE {R.Table} SET {set}, {R.Revision} = {R.Revision} + 1 WHERE {R.Id} = @id", work.Connection, work.Transaction);
                u.Parameters.AddWithValue("id", runId); u.Parameters.AddWithValue("now", clock.GetUtcNow()); bind(u);
                try { await u.ExecuteNonQueryAsync(ct); }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { throw new Abort(ConfigStatus.Conflict, "recurring_document_already_produced"); }
                await work.AppendAuditAsync(new AuditEventData(auditType, ActorUserId: actor, SubjectId: runId, Detail: detail(runId)), ct);
                return true;
            }, ct);
            return ConfigResult<RecurringRunView>.Ok((await GetAsync(companyId, runId, ct))!);
        }
        catch (Abort a) { return Failed<RecurringRunView>(a); }
    }

    public async Task<RecurringRunView?> GetAsync(Guid companyId, Guid runId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadAsync(conn, null, $"{R.Id} = @id", c => c.Parameters.AddWithValue("id", runId), ct);
    }

    /// <summary>The history of one template, oldest cycle first (failures included).</summary>
    public async Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var cmd = new NpgsqlCommand($"{Select} WHERE {R.TemplateId} = @t ORDER BY {R.CycleIndex}", conn);
        cmd.Parameters.AddWithValue("t", templateId);
        var list = new List<RecurringRunView>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(Read(r));
        return list;
    }
}
