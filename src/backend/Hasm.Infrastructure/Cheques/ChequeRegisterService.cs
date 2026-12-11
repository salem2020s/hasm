using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using C = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque;
using T = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeTransition;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;

namespace Hasm.Infrastructure.Cheques;

/// <summary>
/// Phase 3.19 slice b: the cheque register, its transitions, audit and idempotency. NO POSTING: no journal entry, stock or bank movement is written (D-214 closed). The state machine is enforced twice, by
/// <see cref="ChequeStateMachine"/> here and by the rule function and guards in PostgreSQL (company migration 0071, provisional, NOT AUTHORIZED). Endorsement is refused from every state (R-01 pending). A state is left at most once
/// (unique cheque + from state), so a cheque is never deposited or collected twice. Every mutation is ONE company transaction with its audit event, idempotent per (actor, key) for a registration and per (cheque, key) for a
/// transition (a replay returns the original; a reused key with another payload is refused). No authorization here by design: a management wrapper would carry the permission (open question Q-CHQ-4). Each company is its own
/// database, so company isolation is the resolver's.
/// </summary>
public sealed partial class ChequeRegisterService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    [GeneratedRegex("^[A-Za-z0-9._:-]{8,64}$")] private static partial Regex KeyPattern();
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private sealed class Abort(ConfigStatus status, string code) : Exception(code) { public ConfigStatus Status { get; } = status; public string Code { get; } = code; }
    private sealed class ReplayOf(ChequeTransitionResult? result, Guid? chequeId) : Exception("replay") { public ChequeTransitionResult? Result { get; } = result; public Guid? ChequeId { get; } = chequeId; }

    private const string Columns = $"{C.Id}, {C.Direction}, {C.State}, {C.BranchId}, {C.BankName}, {C.ChequeNumber}, {C.PartyId}, {C.CurrencyCode}, {C.Amount}, {C.IssueDate}, {C.DueDate}, {C.Revision}, {C.CreatedBy}, {C.CreatedAtUtc}, {C.UpdatedAtUtc}";

    private static ChequeView Read(NpgsqlDataReader r, bool replayed = false) => new(r.GetGuid(0), (ChequeDirection)(r.GetInt16(1) - 1), (ChequeState)r.GetInt16(2), r.GetGuid(3), r.GetString(4), r.GetString(5),
        r.IsDBNull(6) ? null : r.GetGuid(6), r.GetString(7).Trim(), r.GetDecimal(8), r.GetFieldValue<DateOnly>(9), r.GetFieldValue<DateOnly>(10), r.GetInt64(11), r.GetGuid(12),
        r.GetFieldValue<DateTimeOffset>(13), r.GetFieldValue<DateTimeOffset>(14), replayed);

    private static bool Clean(string s, int max) => s.Length >= 1 && s.Length <= max && !s.Any(char.IsControl);

    /// <summary>An unambiguous payload hash: every field is length-prefixed ("n:text"), so no choice of field contents can make two different payloads collide.</summary>
    private static string Hash(params object?[] parts) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(parts.Select(p => Convert.ToString(p, CultureInfo.InvariantCulture) ?? "\u0000").Select(t => $"{t.Length}:{t};"))))).ToLowerInvariant();

    /// <summary>
    /// Registers a cheque in the portfolio state. Refusals: validation (<c>validation_failed</c> with field codes), <c>branch_not_found</c>, <c>branch_inactive</c>, <c>party_not_found</c>, <c>currency_not_enabled</c>, <c>duplicate_cheque</c>
    /// (same direction, bank and number), <c>idempotency_key_reused</c> (same actor and key, another payload). A replay returns the original with <c>Replayed</c>.
    /// </summary>
    public async Task<ConfigResult<ChequeView>> RegisterAsync(Guid actor, Guid companyId, ChequeInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<ChequeView>.Invalid([new FieldError("input", "required")]);
        var errors = new List<FieldError>();
        var bank = input.BankName?.Trim() ?? ""; var number = input.ChequeNumber?.Trim() ?? ""; var key = input.IdempotencyKey?.Trim() ?? "";
        var currency = input.CurrencyCode?.Trim().ToUpperInvariant() ?? "";
        if (input.Direction is not (ChequeDirection.Incoming or ChequeDirection.Outgoing)) errors.Add(new("direction", "required"));
        if (input.BranchId is null || input.BranchId == Guid.Empty) errors.Add(new("branchId", "required"));
        if (!Clean(bank, 200)) errors.Add(new("bankName", "required"));
        if (!Clean(number, 64)) errors.Add(new("chequeNumber", "required"));
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper)) errors.Add(new("currencyCode", "invalid"));
        if (input.Amount is not { } amount || amount <= 0 || amount >= 1_000_000_000_000_000_000m || decimal.Round(amount, 6) != amount) errors.Add(new("amount", "out_of_range"));
        if (input.IssueDate is null) errors.Add(new("issueDate", "required"));
        if (input.DueDate is null) errors.Add(new("dueDate", "required"));
        else if (input.IssueDate is { } issue0 && input.DueDate < issue0) errors.Add(new("dueDate", "before_issue_date"));
        if (!KeyPattern().IsMatch(key)) errors.Add(new("idempotencyKey", "idempotency_key_invalid"));
        if (errors.Count > 0) return ConfigResult<ChequeView>.Invalid(errors);
        var hash = Hash(input.Direction, input.BranchId, bank, number, input.PartyId, currency, input.Amount!.Value.ToString("0.######", CultureInfo.InvariantCulture), input.IssueDate, input.DueDate);
        var id = Guid.NewGuid();
        try
        {
            return ConfigResult<ChequeView>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                if (await FindByKey(work, actor, key) is { } found) throw found.Hash == hash ? new ReplayOf(null, found.Id) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                if (await Scalar<bool?>(work, $"SELECT {Br.IsActive} FROM {Br.Table} WHERE {Br.Id} = @a", ("a", input.BranchId!.Value)) is not { } active) throw new Abort(ConfigStatus.NotFound, "branch_not_found");
                if (!active) throw new Abort(ConfigStatus.Conflict, "branch_inactive");
                if (input.PartyId is { } party && !await Scalar<bool>(work, $"SELECT EXISTS (SELECT 1 FROM {CompanySchema.LocalParty.Table} WHERE {CompanySchema.LocalParty.Id} = @a)", ("a", party))) throw new Abort(ConfigStatus.NotFound, "party_not_found");
                if (!await Scalar<bool>(work, $"SELECT EXISTS (SELECT 1 FROM {Cc.Table} WHERE {Cc.Code} = @a AND {Cc.Enabled})", ("a", currency))) throw new Abort(ConfigStatus.Conflict, "currency_not_enabled");
                await using (var ins = new NpgsqlCommand($"INSERT INTO {C.Table} ({C.Id}, {C.Direction}, {C.State}, {C.BranchId}, {C.BankName}, {C.ChequeNumber}, {C.PartyId}, {C.CurrencyCode}, {C.Amount}, {C.IssueDate}, {C.DueDate}, {C.Revision}, {C.IdempotencyKey}, {C.PayloadHash}, {C.CreatedBy}, {C.CreatedAtUtc}, {C.UpdatedAtUtc}) " +
                    "VALUES (@id, @dir, 0, @br, @bank, @num, @party, @cur, @amt, @issue, @due, 1, @key, @h, @by, @now, @now)", work.Connection, work.Transaction))
                {
                    ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("dir", (short)((int)input.Direction!.Value + 1)); ins.Parameters.AddWithValue("br", input.BranchId!.Value);
                    ins.Parameters.AddWithValue("bank", bank); ins.Parameters.AddWithValue("num", number); ins.Parameters.Add(new NpgsqlParameter("party", NpgsqlDbType.Uuid) { Value = (object?)input.PartyId ?? DBNull.Value });
                    ins.Parameters.AddWithValue("cur", currency); ins.Parameters.Add(new NpgsqlParameter("amt", NpgsqlDbType.Numeric) { Value = input.Amount!.Value });
                    ins.Parameters.Add(new NpgsqlParameter("issue", NpgsqlDbType.Date) { Value = input.IssueDate!.Value }); ins.Parameters.Add(new NpgsqlParameter("due", NpgsqlDbType.Date) { Value = input.DueDate!.Value });
                    ins.Parameters.AddWithValue("key", key); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", Now);
                    await ins.ExecuteNonQueryAsync(ct);
                }
                await work.AppendAuditAsync(new AuditEventData(ChequeAuditEvents.Registered, ActorUserId: actor, SubjectId: id,
                    Detail: $"cheque registered direction={(int)input.Direction!.Value + 1} currency={currency} amount={input.Amount!.Value.ToString("0.######", CultureInfo.InvariantCulture)}"), ct);
                return (await Load(work, id))!;
            }, ct));
        }
        catch (ReplayOf replay) { return ConfigResult<ChequeView>.Ok((await GetAsync(companyId, replay.ChequeId!.Value, ct))! with { Replayed = true }); }
        catch (Abort a) { return ConfigResult<ChequeView>.Fail(a.Status, a.Code); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName is C.UqIdempotency or C.UqIdentity)
        {
            // a concurrent request committed first: the SAME request (same actor, key and payload) is a replay of it, anything else is a duplicate identity or a reused key
            var found = await FindByKeyOutside(companyId, actor, key, ct);
            if (found is { } f) return f.Hash == hash ? ConfigResult<ChequeView>.Ok((await GetAsync(companyId, f.Id, ct))! with { Replayed = true }) : ConfigResult<ChequeView>.Fail(ConfigStatus.Conflict, "idempotency_key_reused");
            return ConfigResult<ChequeView>.Fail(ConfigStatus.Conflict, ex.ConstraintName == C.UqIdentity ? "duplicate_cheque" : "idempotency_key_reused");
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) { return ConfigResult<ChequeView>.Fail(ConfigStatus.Conflict, "reference_not_found"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<ChequeView>.Fail(ConfigStatus.Conflict, "invariant_violation"); }
    }

    /// <summary>
    /// Moves a cheque to <paramref name="input"/>.<c>ToState</c> along the state machine. Refusals: <c>precondition_required</c>, <c>cheque_not_found</c>, <c>revision_conflict</c> (412), <c>endorsement_not_supported</c> (from every state),
    /// <c>illegal_transition</c> (includes every move out of a terminal state and a second deposit or collection), <c>idempotency_key_reused</c>. A replay (same cheque, key and payload) returns the original transition.
    /// Nothing is posted.
    /// </summary>
    public async Task<ConfigResult<ChequeTransitionResult>> TransitionAsync(Guid actor, Guid companyId, Guid chequeId, long? expectedRevision, ChequeTransitionInput? input, CancellationToken ct = default)
    {
        if (expectedRevision is null) return ConfigResult<ChequeTransitionResult>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        if (input is null) return ConfigResult<ChequeTransitionResult>.Invalid([new FieldError("input", "required")]);
        var errors = new List<FieldError>();
        var key = input.IdempotencyKey?.Trim() ?? ""; var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (input.ToState is not { } to || !Enum.IsDefined(to)) errors.Add(new("toState", "required"));
        if (note is not null && !Clean(note, 500)) errors.Add(new("note", "invalid"));
        if (!KeyPattern().IsMatch(key)) errors.Add(new("idempotencyKey", "idempotency_key_invalid"));
        if (errors.Count > 0) return ConfigResult<ChequeTransitionResult>.Invalid(errors);
        var target = input.ToState!.Value;
        var hash = Hash(actor, chequeId, (int)target, note);   // the actor is part of the payload: another actor reusing a key is refused, never a silent replay
        try
        {
            return ConfigResult<ChequeTransitionResult>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                // the cheque row first (FOR UPDATE: concurrent transitions of one cheque serialize here), then the key is checked AGAIN with the lock held
                ChequeView cheque;
                await using (var q = new NpgsqlCommand($"SELECT {Columns} FROM {C.Table} WHERE {C.Id} = @id FOR UPDATE", work.Connection, work.Transaction))
                {
                    q.Parameters.AddWithValue("id", chequeId);
                    await using var rd = await q.ExecuteReaderAsync(ct);
                    if (!await rd.ReadAsync(ct)) throw new Abort(ConfigStatus.NotFound, "cheque_not_found");
                    cheque = Read(rd);
                }
                if (await FindTransition(work, chequeId, key) is { } found)
                    throw found.Hash == hash ? new ReplayOf(new ChequeTransitionResult(cheque, found.View, true), null) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                if (cheque.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict");
                if (target == ChequeState.Endorsed) throw new Abort(ConfigStatus.Conflict, "endorsement_not_supported");
                if (!ChequeStateMachine.CanTransition(cheque.Direction, cheque.State, target)) throw new Abort(ConfigStatus.Conflict, "illegal_transition");
                var tid = Guid.NewGuid();
                await using (var ins = new NpgsqlCommand($"INSERT INTO {T.Table} ({T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.IdempotencyKey}, {T.PayloadHash}, {T.ActorId}, {T.OccurredAtUtc}, {T.Note}, {T.TxId}) VALUES (@id, @c, @f, @t, @key, @h, @by, @now, @note, 0)", work.Connection, work.Transaction))
                {
                    ins.Parameters.AddWithValue("id", tid); ins.Parameters.AddWithValue("c", chequeId); ins.Parameters.AddWithValue("f", (short)cheque.State); ins.Parameters.AddWithValue("t", (short)target);
                    ins.Parameters.AddWithValue("key", key); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", Now);
                    ins.Parameters.Add(new NpgsqlParameter("note", NpgsqlDbType.Varchar) { Value = (object?)note ?? DBNull.Value });
                    await ins.ExecuteNonQueryAsync(ct);
                }
                await using (var upd = new NpgsqlCommand($"UPDATE {C.Table} SET {C.State} = @t, {C.Revision} = {C.Revision} + 1, {C.UpdatedAtUtc} = @now WHERE {C.Id} = @id AND {C.Revision} = @rev", work.Connection, work.Transaction))
                {
                    upd.Parameters.AddWithValue("t", (short)target); upd.Parameters.AddWithValue("now", Now); upd.Parameters.AddWithValue("id", chequeId); upd.Parameters.AddWithValue("rev", cheque.Revision);
                    if (await upd.ExecuteNonQueryAsync(ct) != 1) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict");
                }
                await work.AppendAuditAsync(new AuditEventData(ChequeAuditEvents.Transitioned, ActorUserId: actor, SubjectId: chequeId, Detail: $"cheque transition {(int)cheque.State}->{(int)target}"), ct);
                var after = (await Load(work, chequeId))!;
                return new ChequeTransitionResult(after, new ChequeTransitionView(tid, chequeId, cheque.State, target, actor, new DateTimeOffset(Now, TimeSpan.Zero), note), false);
            }, ct));
        }
        catch (ReplayOf replay) { return ConfigResult<ChequeTransitionResult>.Ok(replay.Result!); }
        catch (Abort a) { return ConfigResult<ChequeTransitionResult>.Fail(a.Status, a.Code); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<ChequeTransitionResult>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<ChequeTransitionResult>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<ChequeTransitionResult>.Fail(ConfigStatus.Conflict, "invariant_violation"); }
    }

    public async Task<ChequeView?> GetAsync(Guid companyId, Guid chequeId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {Columns} FROM {C.Table} WHERE {C.Id} = @id", conn);
        q.Parameters.AddWithValue("id", chequeId);
        await using var rd = await q.ExecuteReaderAsync(ct);
        return await rd.ReadAsync(ct) ? Read(rd) : null;
    }

    public async Task<IReadOnlyList<ChequeTransitionView>> TransitionsAsync(Guid companyId, Guid chequeId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.ActorId}, {T.OccurredAtUtc}, {T.Note} FROM {T.Table} WHERE {T.ChequeId} = @id ORDER BY {T.FromState}", conn);
        q.Parameters.AddWithValue("id", chequeId);
        var list = new List<ChequeTransitionView>();
        await using var rd = await q.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) list.Add(ReadTransition(rd));
        return list;
    }

    private static ChequeTransitionView ReadTransition(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetGuid(1), (ChequeState)r.GetInt16(2), (ChequeState)r.GetInt16(3), r.GetGuid(4), r.GetFieldValue<DateTimeOffset>(5), r.IsDBNull(6) ? null : r.GetString(6));

    private async Task<ChequeView?> Load(CompanyAuditedWork work, Guid id)
    {
        await using var q = new NpgsqlCommand($"SELECT {Columns} FROM {C.Table} WHERE {C.Id} = @id", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("id", id);
        await using var rd = await q.ExecuteReaderAsync();
        return await rd.ReadAsync() ? Read(rd) : null;
    }

    private static async Task<(Guid Id, string Hash)?> FindByKey(CompanyAuditedWork work, Guid actor, string key)
    {
        await using var q = new NpgsqlCommand($"SELECT {C.Id}, {C.PayloadHash} FROM {C.Table} WHERE {C.CreatedBy} = @a AND {C.IdempotencyKey} = @k", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("a", actor); q.Parameters.AddWithValue("k", key);
        await using var rd = await q.ExecuteReaderAsync();
        return await rd.ReadAsync() ? (rd.GetGuid(0), rd.GetString(1).Trim()) : null;
    }

    private async Task<(Guid Id, string Hash)?> FindByKeyOutside(Guid companyId, Guid actor, string key, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {C.Id}, {C.PayloadHash} FROM {C.Table} WHERE {C.CreatedBy} = @a AND {C.IdempotencyKey} = @k", conn);
        q.Parameters.AddWithValue("a", actor); q.Parameters.AddWithValue("k", key);
        await using var rd = await q.ExecuteReaderAsync(ct);
        return await rd.ReadAsync(ct) ? (rd.GetGuid(0), rd.GetString(1).Trim()) : null;
    }

    private static async Task<(ChequeTransitionView View, string Hash)?> FindTransition(CompanyAuditedWork work, Guid chequeId, string key)
    {
        await using var q = new NpgsqlCommand($"SELECT {T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.ActorId}, {T.OccurredAtUtc}, {T.Note}, {T.PayloadHash} FROM {T.Table} WHERE {T.ChequeId} = @c AND {T.IdempotencyKey} = @k", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("c", chequeId); q.Parameters.AddWithValue("k", key);
        await using var rd = await q.ExecuteReaderAsync();
        return await rd.ReadAsync() ? (ReadTransition(rd), rd.GetString(7).Trim()) : null;
    }

    private static async Task<TV> Scalar<TV>(CompanyAuditedWork work, string sql, params (string Name, object Value)[] ps)
    {
        await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction);
        foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
        var o = await q.ExecuteScalarAsync();
        return o is null or DBNull ? default! : (TV)o;
    }
}
