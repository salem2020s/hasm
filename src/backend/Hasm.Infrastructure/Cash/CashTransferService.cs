using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using BR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using CU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Currency;
using CT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransfer;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferEvent;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferApproval;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferVoid;

namespace Hasm.Infrastructure.Cash;

/// <summary>
/// The audited company-side store of cash transfers (Phase 3.14 slice S3a): draft, submitted and cancelled (from submitted the only move is the cancellation: there is no withdrawal). <b>No authorization here by design:</b>
/// <see cref="CashTransferManagementService"/> wraps it. Every write is ONE company transaction: the transfer row is locked, the revision is fenced, and the change, its history event and its audit event commit together.
/// Creation is idempotent per (creator, key); a key reused with another payload is refused. A transfer moves one amount between two different cash or bank accounts of ONE branch in the BASE currency (D-211 Q7, decided:
/// anything else is refused). <b>This service creates NO journal entry, allocates NO number and has NO ledger or balance effect</b> (D-214). It has no approve, reject, number, journal or reversal operation.
/// </summary>
public sealed partial class CashTransferService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    internal sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }
    /// <summary>A replayed create writes nothing (so it carries no audit event): the transaction is rolled back by this exception and the original is returned.</summary>
    private sealed class Replay(Guid id) : Exception("replay") { public Guid Id { get; } = id; }
    private static Abort Invalid(string field, string code) => new(ConfigStatus.Invalid, code, [new FieldError(field, code)]);
    private static Abort Invalid(IReadOnlyList<FieldError> fields) => new(ConfigStatus.Invalid, "validation_failed", fields);

    [GeneratedRegex("^[A-Za-z0-9._:-]{8,64}$")] private static partial Regex KeyPattern();
    [GeneratedRegex("^cash_[a-z_]{3,60}$")] private static partial Regex GuardCode();

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static NpgsqlParameter Text(string name, string? v) => new(name, NpgsqlDbType.Varchar) { Value = (object?)v ?? DBNull.Value };

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == CT.UqIdempotency) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "idempotency_race"); }   // a concurrent create with the same key won
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }   // an event revision: a racing writer won, nothing was written
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return ConfigResult<T>.Invalid([ex.ConstraintName == CT.FkFromAccount ? new FieldError("fromAccountId", "cash_account_not_found") : ex.ConstraintName == CT.FkToAccount ? new FieldError("toAccountId", "cash_account_not_found") : new FieldError("reference", "reference_not_found")]);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }   // a retryable conflict, never a 500
        // a database guard refused a change the checks above let through (a race with a deactivation or a binding): nothing was written. A guard that names its rule is reported by that stable code.
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, GuardCode().IsMatch(ex.MessageText) ? ex.MessageText : "invariant_violation"); }
    }

    // ================================================================================================================ reading

    private const string Cols = $"t.{CT.Id}, t.{CT.FromAccountId}, t.{CT.ToAccountId}, t.{CT.BranchId}, t.{CT.Currency}, t.{CT.TransferDate}, t.{CT.Amount}, t.{CT.Reference}, t.{CT.Note}, t.{CT.Status}, t.{CT.SubmittedBy}, t.{CT.UpdatedBy}, t.{CT.Revision}, " +
        $"t.{CT.CreatedBy}, t.{CT.CreatedAtUtc}, t.{CT.UpdatedAtUtc}";

    private static CashTransferView ReadHeader(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetString(4).Trim(), r.GetFieldValue<DateOnly>(5), r.GetDecimal(6),
        r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), (CashTransferStatus)r.GetInt16(9), r.IsDBNull(10) ? null : r.GetGuid(10), r.GetGuid(11), r.GetInt64(12),
        r.GetGuid(13), r.GetFieldValue<DateTimeOffset>(14), r.GetFieldValue<DateTimeOffset>(15), []);

    /// <summary>The transfer (and, when asked, its history). <paramref name="forUpdate"/> locks the row for a revision-fenced change.</summary>
    internal static async Task<CashTransferView?> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, bool forUpdate, bool withEvents, CancellationToken ct)
    {
        CashTransferView head;
        await using (var q = new NpgsqlCommand($"SELECT {Cols} FROM {CT.Table} t WHERE t.{CT.Id} = @id{(forUpdate ? " FOR UPDATE" : "")}", conn, tx))
        {
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            head = ReadHeader(r);
        }
        var events = new List<CashTransferEventView>();
        if (withEvents)
        {
            await using var q = new NpgsqlCommand($"SELECT {TE.Kind}, {TE.FromStatus}, {TE.ToStatus}, {TE.Revision}, {TE.ActorUserId}, {TE.Reason}, {TE.AtUtc} FROM {TE.Table} WHERE {TE.TransferId} = @id ORDER BY {TE.Revision}", conn, tx);
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                events.Add(new CashTransferEventView((CashTransferEventKind)r.GetInt16(0), r.IsDBNull(1) ? null : (CashTransferStatus)r.GetInt16(1), (CashTransferStatus)r.GetInt16(2), r.GetInt64(3), r.GetGuid(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetFieldValue<DateTimeOffset>(6)));
        }
        return head with { Events = events, Approval = await ApprovalAsync(conn, tx, id, ct) };
    }

    /// <summary>The approval of the transfer with its derived accounting state; null while it is not approved (S3b). One query, no lock: the transfer row lock of a writer already serialises approval and void.</summary>
    internal static async Task<CashTransferApprovalView?> ApprovalAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT a.{AP.ApprovedBy}, a.{AP.ApprovedAtUtc}, a.{AP.TransferRevision}, a.{AP.OfficialNumber}, a.{AP.JournalEntryId}, e.{JE.Status}, d.{VD.Kind}, d.{VD.Reason}, d.{VD.ActorId}, d.{VD.AtUtc}, d.{VD.ReversalEntryId} " +
            $"FROM {AP.Table} a JOIN {JE.Table} e ON e.{JE.Id} = a.{AP.JournalEntryId} LEFT JOIN {VD.Table} d ON d.{VD.TransferId} = a.{AP.TransferId} WHERE a.{AP.TransferId} = @id", conn, tx);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        short? voidKind = r.IsDBNull(6) ? null : r.GetInt16(6);
        var entryStatus = r.GetInt16(5);
        var v = voidKind is null ? null : new CashTransferVoidView(voidKind.Value, r.GetString(7), r.GetGuid(8), r.GetFieldValue<DateTimeOffset>(9), r.IsDBNull(10) ? null : r.GetGuid(10));
        return new CashTransferApprovalView(r.GetGuid(0), r.GetFieldValue<DateTimeOffset>(1), r.GetInt64(2), r.GetString(3), r.GetGuid(4), entryStatus, CashVoucherRules.Derive(true, entryStatus, voidKind), v);
    }

    public async Task<CashTransferView?> GetAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadAsync(conn, null, id, false, true, ct);
    }

    /// <summary>Headers (no events). <see cref="CashTransferFilter.AllowedBranches"/> restricts the query itself, so paging only walks transfers the caller may see.</summary>
    public async Task<IReadOnlyList<CashTransferView>> ListAsync(Guid companyId, CashTransferFilter filter, CancellationToken ct = default) => (await ListPagedAsync(companyId, filter, ct)).Items;

    /// <summary>
    /// <see cref="ListAsync"/> with the row count of the SAME filtered, permission-scoped set (PAGINATION-1 slice 4a-2, D-367): <c>count(*) OVER ()</c> on the page query (one scan, identical WHERE, hidden branches never counted);
    /// only an offset beyond the last row has no row to carry it, then the same WHERE is counted once.
    /// </summary>
    public async Task<Paged<CashTransferView>> ListPagedAsync(Guid companyId, CashTransferFilter filter, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var where = new List<string>();
        await using var q = new NpgsqlCommand { Connection = conn };
        if (filter.Status is { } st) { where.Add($"t.{CT.Status} = @st"); q.Parameters.AddWithValue("st", (short)st); }
        if (filter.CashAccountId is { } a) { where.Add($"(t.{CT.FromAccountId} = @a OR t.{CT.ToAccountId} = @a)"); q.Parameters.AddWithValue("a", a); }
        if (filter.BranchId is { } b) { where.Add($"t.{CT.BranchId} = @br"); q.Parameters.AddWithValue("br", b); }
        if (filter.AllowedBranches is { } allowed) { where.Add($"t.{CT.BranchId} = ANY(@ab)"); q.Parameters.Add(new NpgsqlParameter("ab", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed.ToArray() }); }
        var whereSql = where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where);
        var lim = Math.Clamp(filter.Limit, 1, 200); var off = Math.Max(0, filter.Offset);
        q.CommandText = $"SELECT {Cols}, count(*) OVER () FROM {CT.Table} t{whereSql} ORDER BY t.{CT.CreatedAtUtc} DESC, t.{CT.Id} LIMIT @lim OFFSET @off";
        q.Parameters.AddWithValue("lim", lim); q.Parameters.AddWithValue("off", off);
        var rows = new List<CashTransferView>();
        long total = 0;
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) { rows.Add(ReadHeader(r)); total = r.GetInt64(16); }
        if (rows.Count == 0 && off > 0)
        {
            q.Parameters.RemoveAt("lim"); q.Parameters.RemoveAt("off");
            q.CommandText = $"SELECT count(*) FROM {CT.Table} t{whereSql}";
            total = (long)(await q.ExecuteScalarAsync(ct))!;
        }
        return new Paged<CashTransferView>(rows, total, off, lim);
    }

    // ================================================================================================================ validation

    private sealed record Body(DateOnly Date, decimal Amount, string? Reference, string? Note);

    private static string Canonical(Guid from, Guid to, Body b)
    {
        var sb = new StringBuilder();
        sb.Append(from).Append('|').Append(to).Append('|').Append(b.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('|').Append(b.Amount.ToString("0.####", CultureInfo.InvariantCulture)).Append('|').Append(b.Reference).Append('\u001f').Append(b.Note);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    /// <summary>The shape of a body (everything that needs no database): the date, the amount's presence and range, the texts. The amount's decimals are checked against the base currency in the transaction.</summary>
    private static List<FieldError> CheckBody(CashTransferInput input, out Body body)
    {
        var errors = new List<FieldError>();
        if (input.TransferDate is null) errors.Add(new FieldError("transferDate", "required"));
        else if (input.TransferDate < new DateOnly(2000, 1, 1) || input.TransferDate > new DateOnly(2100, 12, 31)) errors.Add(new FieldError("transferDate", "out_of_range"));
        if (input.Amount is null) errors.Add(new FieldError("amount", "required"));
        else if (input.Amount <= 0 || input.Amount > CashVoucherRules.MaxAmount) errors.Add(new FieldError("amount", "out_of_range"));
        if (!CashVoucherRules.TryText(input.Reference, CashTransferRules.MaxReferenceLength, out var reference)) errors.Add(new FieldError("reference", "reference_invalid"));
        if (!CashVoucherRules.TryText(input.Note, CashTransferRules.MaxTextLength, out var note)) errors.Add(new FieldError("note", "note_invalid"));
        body = new Body(input.TransferDate ?? default, input.Amount ?? 0m, reference, note);
        return errors;
    }

    /// <summary>
    /// Everything the plan requires of a transfer that is written or submitted (docs/PHASE-3.14.md sections 6 and 7, D-211 Q7 as decided): a selected base currency with defined minor units; two DIFFERENT, ACTIVE cash or bank
    /// accounts, both in the base currency and both in ONE branch, an active branch; an amount with no more decimals than the base currency. Anything else is refused (no inter-branch and no foreign-currency transfer).
    /// <paramref name="mayUseBranch"/> (create only) is the caller's authorization for the branch of EACH account: an account of a branch the caller does not hold answers exactly like an unknown account, before any
    /// comparison of the two branches can reveal where it is. Returns the common branch and the currency. The fiscal period of the date is NOT checked: the plan checks it at approval and at posting.
    /// PostgreSQL enforces the account rules again (migration 0041).
    /// </summary>
    internal static async Task<(Guid BranchId, string Currency)> RequireValidAsync(CompanyAuditedWork work, Guid fromId, Guid toId, decimal amount, Func<Guid, bool>? mayUseBranch, CancellationToken ct)
    {
        string? baseCode = null; int? minor = null;
        await using (var c = new NpgsqlCommand($"SELECT cc.{CC.Code}, cu.{CU.MinorUnits} FROM {CC.Table} cc JOIN {CU.Table} cu ON cu.{CU.Code} = cc.{CC.Code} WHERE cc.{CC.IsBase} AND cc.{CC.Enabled}", work.Connection, work.Transaction))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) { baseCode = r.GetString(0).Trim(); minor = r.IsDBNull(1) ? null : r.GetInt16(1); }
        if (baseCode is null) throw new Abort(ConfigStatus.Conflict, "base_currency_not_selected");
        if (minor is null) throw new Abort(ConfigStatus.Conflict, "base_currency_minor_units_undefined");
        if (fromId == toId) throw Invalid("toAccountId", "same_account");

        var found = new Dictionary<Guid, (Guid Branch, bool Active, string Currency)>();
        // the share locks, taken in id order, keep both accounts as they are read until this transaction ends: neither is deactivated or re-bound beside this transfer
        await using (var q = new NpgsqlCommand($"SELECT {CA.Id}, {CA.BranchId}, {CA.IsActive}, {CA.Currency} FROM {CA.Table} WHERE {CA.Id} = ANY(@ids) ORDER BY {CA.Id} FOR SHARE", work.Connection, work.Transaction))
        {
            q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = new[] { fromId, toId } });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) found[r.GetGuid(0)] = (r.GetGuid(1), r.GetBoolean(2), r.GetString(3).Trim());
        }
        var errors = new List<FieldError>();
        foreach (var (id, field) in new[] { (fromId, "fromAccountId"), (toId, "toAccountId") })
        {
            if (!found.TryGetValue(id, out var a) || (mayUseBranch is not null && !mayUseBranch(a.Branch))) errors.Add(new FieldError(field, "cash_account_not_found"));
            else if (!a.Active) errors.Add(new FieldError(field, "cash_account_inactive"));
            else if (a.Currency != baseCode) errors.Add(new FieldError(field, "cash_account_currency_not_base"));
        }
        if (errors.Count > 0) throw Invalid(errors);
        if (found[fromId].Branch != found[toId].Branch) throw Invalid("toAccountId", "branch_mismatch");   // D-211 Q7: one branch only
        var branch = found[fromId].Branch;
        await using (var q = new NpgsqlCommand($"SELECT {BR.IsActive} FROM {BR.Table} WHERE {BR.Id} = @b FOR SHARE", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("b", branch);
            if (await q.ExecuteScalarAsync(ct) is not true) throw Invalid("fromAccountId", "branch_inactive");
        }
        if (CashTransferRules.AmountError(amount, minor.Value) is { } amountError) throw Invalid("amount", amountError);
        return (branch, found[fromId].Currency);
    }

    /// <summary>The history event and the audit event of one revision (written AFTER the change, in its transaction: PostgreSQL requires the event to carry the transfer's current revision and status, and every revision to have one).</summary>
    private async Task AppendEventAsync(CompanyAuditedWork work, Guid transferId, CashTransferEventKind kind, CashTransferStatus? from, CashTransferStatus to, long revision, Guid actor, string? reason, short auditType, string detail, CancellationToken ct)
    {
        await using (var ins = new NpgsqlCommand($"INSERT INTO {TE.Table} ({TE.Id}, {TE.TransferId}, {TE.Kind}, {TE.FromStatus}, {TE.ToStatus}, {TE.Revision}, {TE.ActorUserId}, {TE.Reason}, {TE.AtUtc}) VALUES (@id, @t, @k, @f, @to, @r, @a, @re, @now)", work.Connection, work.Transaction))
        {
            ins.Parameters.AddWithValue("id", Guid.NewGuid()); ins.Parameters.AddWithValue("t", transferId); ins.Parameters.AddWithValue("k", (short)kind);
            ins.Parameters.Add(new NpgsqlParameter("f", NpgsqlDbType.Smallint) { Value = from is { } f ? (short)f : DBNull.Value });
            ins.Parameters.AddWithValue("to", (short)to); ins.Parameters.AddWithValue("r", revision); ins.Parameters.AddWithValue("a", actor); ins.Parameters.Add(Text("re", reason)); ins.Parameters.AddWithValue("now", Now);
            await ins.ExecuteNonQueryAsync(ct);
        }
        await work.AppendAuditAsync(new AuditEventData(auditType, ActorUserId: actor, SubjectId: transferId, Detail: detail), ct);
    }

    // ================================================================================================================ create

    /// <summary>
    /// Creates a draft between two active cash or bank accounts of one branch in the base currency. Idempotent per (creator, key): the same key with the same payload returns the original transfer (<c>Replayed</c>); the same key
    /// with another payload is refused (<c>idempotency_key_reused</c>). Simultaneous creates with one key produce exactly one transfer (the unique index decides; the loser returns the winner).
    /// <paramref name="mayUseBranch"/> is the caller's authorization for the branch of each account, decided inside the transaction on the branches read under the locks.
    /// </summary>
    public async Task<ConfigResult<CashTransferView>> CreateAsync(Guid actor, Guid companyId, CashTransferInput? input, Func<Guid, bool>? mayUseBranch = null, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<CashTransferView>.Invalid([new FieldError("input", "required")]);
        var errors = CheckBody(input, out var body);
        if (input.FromAccountId is null || input.FromAccountId == Guid.Empty) errors.Add(new FieldError("fromAccountId", "required"));
        if (input.ToAccountId is null || input.ToAccountId == Guid.Empty) errors.Add(new FieldError("toAccountId", "required"));
        else if (input.ToAccountId == input.FromAccountId) errors.Add(new FieldError("toAccountId", "same_account"));
        var key = input.IdempotencyKey?.Trim() ?? "";
        if (!KeyPattern().IsMatch(key)) errors.Add(new FieldError("idempotencyKey", "idempotency_key_invalid"));
        if (errors.Count > 0) return ConfigResult<CashTransferView>.Invalid(errors);
        var from = input.FromAccountId!.Value; var to = input.ToAccountId!.Value;
        var hash = Canonical(from, to, body);
        var id = Guid.NewGuid();
        ConfigResult<Guid> r;
        try
        {
            r = await Mutate(companyId, async work =>
            {
                if (await FindByKeyAsync(work.Connection, work.Transaction, actor, key, ct) is { } existing) throw existing.Hash == hash ? new Replay(existing.Id) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                var (branch, currency) = await RequireValidAsync(work, from, to, body.Amount, mayUseBranch, ct);
                var now = Now;
                await using (var ins = new NpgsqlCommand(
                    $"INSERT INTO {CT.Table} ({CT.Id}, {CT.FromAccountId}, {CT.ToAccountId}, {CT.BranchId}, {CT.Currency}, {CT.TransferDate}, {CT.Amount}, {CT.Reference}, {CT.Note}, {CT.Status}, {CT.IdempotencyKey}, {CT.PayloadHash}, " +
                    $"{CT.UpdatedBy}, {CT.Revision}, {CT.CreatedBy}, {CT.CreatedAtUtc}, {CT.UpdatedAtUtc}) VALUES (@id, @f, @t, @br, @cur, @d, @amt, @ref, @note, 1, @key, @h, @by, 1, @by, @now, @now)", work.Connection, work.Transaction))
                {
                    ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("f", from); ins.Parameters.AddWithValue("t", to); ins.Parameters.AddWithValue("br", branch); ins.Parameters.AddWithValue("cur", currency);
                    ins.Parameters.Add(new NpgsqlParameter("d", NpgsqlDbType.Date) { Value = body.Date }); ins.Parameters.Add(new NpgsqlParameter("amt", NpgsqlDbType.Numeric) { Value = body.Amount });
                    ins.Parameters.Add(Text("ref", body.Reference)); ins.Parameters.Add(Text("note", body.Note));
                    ins.Parameters.AddWithValue("key", key); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", now);
                    await ins.ExecuteNonQueryAsync(ct);
                }
                await AppendEventAsync(work, id, CashTransferEventKind.Created, null, CashTransferStatus.Draft, 1, actor, null, CashTransferAuditEvents.Created, $"cash transfer created from={from:N} to={to:N}", ct);
                return id;
            }, ct);
        }
        catch (Replay replay) { return ConfigResult<CashTransferView>.Ok((await GetAsync(companyId, replay.Id, ct))! with { Replayed = true }); }
        if (r.IsOk) return ConfigResult<CashTransferView>.Ok((await GetAsync(companyId, r.Value, ct))!);
        // a concurrent create with the same key won the unique index: return it (or refuse a different payload)
        if (r.Code == "idempotency_race") return await ResolveRaceAsync(companyId, actor, key, hash, ct) ?? ConfigResult<CashTransferView>.Fail(r.Status, r.Code!);
        return ConfigResult<CashTransferView>.Fail(r.Status, r.Code!) with { Fields = r.Fields };
    }

    private static async Task<(Guid Id, string Hash)?> FindByKeyAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid actor, string key, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {CT.Id}, {CT.PayloadHash} FROM {CT.Table} WHERE {CT.CreatedBy} = @u AND {CT.IdempotencyKey} = @k", conn, tx);
        q.Parameters.AddWithValue("u", actor); q.Parameters.AddWithValue("k", key);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetGuid(0), r.GetString(1).Trim()) : null;
    }

    private async Task<ConfigResult<CashTransferView>?> ResolveRaceAsync(Guid companyId, Guid actor, string key, string hash, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        if (await FindByKeyAsync(conn, null, actor, key, ct) is not { } winner) return null;
        if (winner.Hash != hash) return ConfigResult<CashTransferView>.Fail(ConfigStatus.Conflict, "idempotency_key_reused");
        return ConfigResult<CashTransferView>.Ok((await LoadAsync(conn, null, winner.Id, false, true, ct))! with { Replayed = true });
    }

    // ================================================================================================================ update and transitions

    private async Task<ConfigResult<CashTransferView>> Transition(Guid companyId, Guid id, long? expectedRevision, Func<CompanyAuditedWork, CashTransferView, Task> change, CancellationToken ct)
    {
        if (expectedRevision is null) return ConfigResult<CashTransferView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        var r = await Mutate(companyId, async work =>
        {
            var cur = await LoadAsync(work.Connection, work.Transaction, id, true, false, ct) ?? throw new Abort(ConfigStatus.NotFound, "cash_transfer_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            await change(work, cur);
            return true;
        }, ct);
        return r.IsOk ? ConfigResult<CashTransferView>.Ok((await GetAsync(companyId, id, ct))!) : ConfigResult<CashTransferView>.Fail(r.Status, r.Code!, r.CurrentRevision) with { Fields = r.Fields };
    }

    private async Task SetStatusAsync(CompanyAuditedWork work, CashTransferView cur, CashTransferStatus to, Guid? submittedBy, CancellationToken ct)
    {
        await using var upd = new NpgsqlCommand($"UPDATE {CT.Table} SET {CT.Status} = @s, {CT.SubmittedBy} = @sb, {CT.Revision} = {CT.Revision} + 1, {CT.UpdatedAtUtc} = @now WHERE {CT.Id} = @id", work.Connection, work.Transaction);
        upd.Parameters.AddWithValue("id", cur.Id); upd.Parameters.AddWithValue("s", (short)to); upd.Parameters.Add(new NpgsqlParameter("sb", NpgsqlDbType.Uuid) { Value = submittedBy is { } g ? g : DBNull.Value }); upd.Parameters.AddWithValue("now", Now);
        await upd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Replaces the date, amount, reference and note of a DRAFT (revision-fenced). The two accounts and the key never change. The actor becomes the last editor.</summary>
    public Task<ConfigResult<CashTransferView>> UpdateAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CashTransferInput? input, CancellationToken ct = default)
    {
        if (input is null) return Task.FromResult(ConfigResult<CashTransferView>.Invalid([new FieldError("input", "required")]));
        var errors = CheckBody(input, out var body);
        if (errors.Count > 0) return Task.FromResult(ConfigResult<CashTransferView>.Invalid(errors));
        return Transition(companyId, id, expectedRevision, async (work, cur) =>
        {
            if (cur.Approval is not null) throw new Abort(ConfigStatus.Conflict, "cash_transfer_approved_is_final");   // S3b: an approved transfer is final
            if (cur.Status != CashTransferStatus.Draft) throw new Abort(ConfigStatus.Conflict, "cash_transfer_not_draft");
            if (input.FromAccountId is { } f && f != cur.FromAccountId) throw Invalid("fromAccountId", "cash_account_immutable");
            if (input.ToAccountId is { } t && t != cur.ToAccountId) throw Invalid("toAccountId", "cash_account_immutable");
            await RequireValidAsync(work, cur.FromAccountId, cur.ToAccountId, body.Amount, null, ct);
            await using (var upd = new NpgsqlCommand(
                $"UPDATE {CT.Table} SET {CT.TransferDate} = @d, {CT.Amount} = @amt, {CT.Reference} = @ref, {CT.Note} = @note, {CT.UpdatedBy} = @by, {CT.Revision} = {CT.Revision} + 1, {CT.UpdatedAtUtc} = @now WHERE {CT.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", cur.Id); upd.Parameters.Add(new NpgsqlParameter("d", NpgsqlDbType.Date) { Value = body.Date }); upd.Parameters.Add(new NpgsqlParameter("amt", NpgsqlDbType.Numeric) { Value = body.Amount });
                upd.Parameters.Add(Text("ref", body.Reference)); upd.Parameters.Add(Text("note", body.Note)); upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", Now);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await AppendEventAsync(work, cur.Id, CashTransferEventKind.Updated, CashTransferStatus.Draft, CashTransferStatus.Draft, cur.Revision + 1, actor, null, CashTransferAuditEvents.Updated, $"cash transfer updated r{cur.Revision + 1}", ct);
        }, ct);
    }

    /// <summary>
    /// Draft to submitted. Everything a draft was checked for is checked again (an account may have changed since). The submitter is recorded: the independent-approver rule of the later slice compares against it. Submitting
    /// approves nothing and posts nothing. A submitted transfer does not return to draft in this slice (the approved state machine has no withdrawal): it can only be cancelled.
    /// </summary>
    public Task<ConfigResult<CashTransferView>> SubmitAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Transition(companyId, id, expectedRevision, async (work, cur) =>
        {
            if (cur.Status != CashTransferStatus.Draft) throw new Abort(ConfigStatus.Conflict, "cash_transfer_not_draft");
            await RequireValidAsync(work, cur.FromAccountId, cur.ToAccountId, cur.Amount, null, ct);
            await SetStatusAsync(work, cur, CashTransferStatus.Submitted, actor, ct);
            await AppendEventAsync(work, cur.Id, CashTransferEventKind.Submitted, CashTransferStatus.Draft, CashTransferStatus.Submitted, cur.Revision + 1, actor, null, CashTransferAuditEvents.Submitted, $"cash transfer submitted r{cur.Revision + 1}", ct);
        }, ct);

    /// <summary>Draft or submitted to cancelled (final), with a mandatory reason. Nothing was numbered or posted, so nothing is voided or reversed: a cancelled transfer never consumed a number.</summary>
    public Task<ConfigResult<CashTransferView>> CancelAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, CancellationToken ct = default)
    {
        var text = reason?.Trim() ?? "";
        if (text.Length is < 1 or > CashTransferRules.MaxTextLength || text.Any(char.IsControl)) return Task.FromResult(ConfigResult<CashTransferView>.Invalid([new FieldError("reason", "reason_required")]));
        return Transition(companyId, id, expectedRevision, async (work, cur) =>
        {
            if (cur.Approval is not null) throw new Abort(ConfigStatus.Conflict, "cash_transfer_approved_is_final");   // S3b: an approved transfer is final; only the privileged reverse action undoes it
            if (cur.Status is not (CashTransferStatus.Draft or CashTransferStatus.Submitted)) throw new Abort(ConfigStatus.Conflict, "cash_transfer_not_cancellable");
            await SetStatusAsync(work, cur, CashTransferStatus.Cancelled, cur.SubmittedBy, ct);
            await AppendEventAsync(work, cur.Id, CashTransferEventKind.Cancelled, cur.Status, CashTransferStatus.Cancelled, cur.Revision + 1, actor, text, CashTransferAuditEvents.Cancelled, $"cash transfer cancelled r{cur.Revision + 1}", ct);
        }, ct);
    }
}
