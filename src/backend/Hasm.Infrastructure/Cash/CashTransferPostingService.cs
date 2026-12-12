using Hasm.Infrastructure.Access;
using System.Globalization;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferApproval;
using BR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using FY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferVoid;

namespace Hasm.Infrastructure.Cash;

/// <summary>Stable refusal codes of the S3b posting path (texts AR/EN under <c>cash.error.*</c>). The closed-gate code is the one of the voucher path (<see cref="CashVoucherPostingCodes.NotEnabled"/>): there is ONE gate for all cash and bank posting.</summary>
public static class CashTransferPostingCodes
{
    public const string NotSubmitted = "cash_transfer_not_submitted";
    public const string ApproverNotIndependent = "cash_transfer_approver_not_independent";
    public const string AlreadyApproved = "cash_transfer_already_approved";
    public const string NotApproved = "cash_transfer_not_approved";
    public const string AlreadyReversed = "cash_transfer_already_reversed";
    public const string EntryState = "cash_transfer_entry_state";
}

/// <summary>
/// Phase 3.14 slice S3b (docs/PHASE-3.14.md sections 5b and 6; D-157, D-211 Q7, D-212, D-213, D-214): approval of a submitted cash transfer by an independent approver, the official number, the ONE two-sided journal entry (source key
/// <c>cashtransfer:&lt;id&gt;</c>: debit the target account's ledger account, credit the source account's) and the privileged transfer-level reverse action. <b>INERT:</b> every operation first checks the D-214 gate (the one of company migration 0064,
/// <see cref="CashPostingGate"/>) and refuses with <see cref="CashVoucherPostingCodes.NotEnabled"/> until both independent reviews are recorded; PostgreSQL refuses the approval row as well, so the gate cannot be bypassed by a code path that
/// forgets it. This file mirrors <see cref="CashVoucherPostingService"/> (S2b) and adds nothing the plan does not state: where the plan is silent the behaviour is fail closed and listed in docs/PHASE-3.14-S3B-MIGRATION-0065-OWNER-PACKAGE.md.
/// <para>Approval (one audited transaction, so a failure at any step leaves no number consumed and no entry): gate, transfer row lock and revision fence (If-Match), the approver is neither creator, last editor nor submitter, BOTH cash account rows locked
/// FOR UPDATE in id order (a single order for every transfer, so two opposite transfers cannot deadlock), the account rules again, the fiscal period of the transfer date (Open only; a soft-closed period is refused, fail closed), the funds of the SOURCE
/// account (D-213), the number, the entry (a pending draft: the journal workflow posts it, Q4), the approval row. The approval is final: the transfer row can never change again.</para>
/// <para>Reverse: the entry is cancelled (still pending: void kind 1) or a reversal entry is drafted (already posted: void kind 2) in the same transaction as the void row; the number stays void and is never reused.
/// The reversal of a POSTED transfer credits the TARGET account (it returns the money), so it takes the funds check of D-213 on the target (the lesson of review M-1 of PR 662).</para>
/// </summary>
public sealed partial class CashTransferPostingService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, JournalService journal, TimeProvider clock)
{
    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }
    /// <summary>A retry of an approval that already happened: nothing is written (the transaction is rolled back by this exception) and the existing state is returned with <c>Replayed</c>.</summary>
    private sealed class Replay : Exception { public Replay() : base("replay") { } }

    [GeneratedRegex("^cash_[a-z_]{3,60}$")] private static partial Regex GuardCode();

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private async Task<ConfigResult<CashTransferView>> Mutate(Guid companyId, Func<CompanyAuditedWork, Task> work, CancellationToken ct)
    {
        try { await transactions.ExecuteAsync(companyId, work, ct); return ConfigResult<CashTransferView>.Ok(default!); }
        catch (Replay) { return ConfigResult<CashTransferView>.Ok(default!) with { Code = "replay" }; }
        catch (Abort a) { return a.To<CashTransferView>(); }
        catch (CashTransferService.Abort a) { return a.To<CashTransferView>(); }   // the account rules of the transfer service (400 with its field errors, or 409)
        catch (JournalService.Abort a) { return a.To<CashTransferView>(); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<CashTransferView>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation) { return ConfigResult<CashTransferView>.Fail(ConfigStatus.Conflict, "concurrent_change"); }   // a racing writer won; nothing was written
        // a database guard refused what the checks above let through: nothing was written. A guard that names its rule is reported by that stable code.
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<CashTransferView>.Fail(ConfigStatus.Conflict, GuardCode().IsMatch(ex.MessageText) ? ex.MessageText : "invariant_violation"); }
    }

    /// <summary>Runs <paramref name="change"/> on the locked transfer and returns the transfer as stored afterwards.</summary>
    private async Task<ConfigResult<CashTransferView>> Run(Guid companyId, Guid id, long? expectedRevision, Func<CompanyAuditedWork, CashTransferView, Task> change, CancellationToken ct)
    {
        if (expectedRevision is null) return ConfigResult<CashTransferView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        var r = await Mutate(companyId, async work =>
        {
            // the gate first: while it is closed nothing else is read, locked or written
            if (!await CashPostingGate.IsOpenAsync(work.Connection, work.Transaction, ct)) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.NotEnabled);
            var cur = await CashTransferService.LoadAsync(work.Connection, work.Transaction, id, true, false, ct) ?? throw new Abort(ConfigStatus.NotFound, "cash_transfer_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            await change(work, cur);
        }, ct);
        if (!r.IsOk) return r;
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var view = (await CashTransferService.LoadAsync(conn, null, id, false, true, ct))!;
        return ConfigResult<CashTransferView>.Ok(r.Code == "replay" ? view with { Replayed = true } : view);
    }

    /// <summary>Locks BOTH cash account rows FOR UPDATE in id order (the one lock order of every transfer operation) and returns the ledger account bound to each. Every journal line insert on such a ledger account share-locks the same row (migration 0064), so the lock serialises this transaction with every other writer of either account.</summary>
    private static async Task<(Guid FromGl, Guid ToGl)> LockAccountsAsync(CompanyAuditedWork work, CashTransferView cur, CancellationToken ct)
    {
        var gl = new Dictionary<Guid, Guid>();
        await using (var q = new NpgsqlCommand($"SELECT {CA.Id}, {CA.AccountId} FROM {CA.Table} WHERE {CA.Id} = ANY(@ids) ORDER BY {CA.Id} FOR UPDATE", work.Connection, work.Transaction))
        {
            q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = new[] { cur.FromAccountId, cur.ToAccountId } });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) gl[r.GetGuid(0)] = r.GetGuid(1);
        }
        if (!gl.TryGetValue(cur.FromAccountId, out var from) || !gl.TryGetValue(cur.ToAccountId, out var to)) throw new Abort(ConfigStatus.Conflict, "cash_account_not_found");
        return (from, to);
    }

    // ================================================================================================================ approve

    /// <summary>
    /// Approval inbox (D-576, FR-NC-1): the checks of <see cref="ApproveAsync"/> that come before its locks, period gate and funds rule, read without a transaction: the D-214 gate, submitted and not approved yet, the independent
    /// approver (<see cref="ApprovalEligibility.IsNotIndependent"/>) and the single-step approval policy. Null = an approval would pass these checks; otherwise the refusal code. Reads only, records nothing.
    /// </summary>
    internal async Task<string?> DecisionRefusalAsync(Guid actor, Guid companyId, CashTransferView cur, IReadOnlyList<GrantedRole>? approverGrants, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        if (!await CashPostingGate.IsOpenAsync(conn, null, ct)) return CashVoucherPostingCodes.NotEnabled;
        if (cur.Approval is not null) return CashTransferPostingCodes.AlreadyApproved;
        if (cur.Status != CashTransferStatus.Submitted) return CashTransferPostingCodes.NotSubmitted;
        if (cur.SubmittedBy is null || ApprovalEligibility.IsNotIndependent(actor, cur.CreatedBy, cur.UpdatedBy, cur.SubmittedBy)) return CashTransferPostingCodes.ApproverNotIndependent;
        // L-2: the branch ApproveAsync uses is the one of the cash account as it is NOW (RequireValidAsync), not the one stored at creation: read it the same way (an unknown account falls back to the stored branch; the decide path re-checks)
        var branchId = cur.BranchId;
        await using (var q = new NpgsqlCommand($"SELECT {CA.BranchId} FROM {CA.Table} WHERE {CA.Id} = @a", conn))
        {
            q.Parameters.AddWithValue("a", cur.FromAccountId);
            if (await q.ExecuteScalarAsync(ct) is Guid current) branchId = current;
        }
        return await CashApprovalPolicy.CheckAsync(conn, null, DocumentTypes.CashTransfer, branchId, cur.Amount, approverGrants, ct);
    }

    public Task<ConfigResult<CashTransferView>> ApproveAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, IReadOnlyList<GrantedRole>? approverGrants = null, bool allowSoftClosed = false, CancellationToken ct = default) =>
        Run(companyId, id, expectedRevision, async (work, cur) =>
        {
            if (cur.Approval is { } existing)
            {
                if (existing.ApprovedBy == actor && existing.ApprovedRevision == cur.Revision) throw new Replay();
                throw new Abort(ConfigStatus.Conflict, CashTransferPostingCodes.AlreadyApproved);
            }
            if (cur.Status != CashTransferStatus.Submitted) throw new Abort(ConfigStatus.Conflict, CashTransferPostingCodes.NotSubmitted);
            if (cur.SubmittedBy is null || ApprovalEligibility.IsNotIndependent(actor, cur.CreatedBy, cur.UpdatedBy, cur.SubmittedBy)) throw new Abort(ConfigStatus.Conflict, CashTransferPostingCodes.ApproverNotIndependent);

            // both cash account rows are locked FIRST, in id order (before the share locks the validation takes on them): approvals, payments and transfers on either account run one after the other, which is what makes the no-negative rule race-free (D-213)
            var (fromGl, toGl) = await LockAccountsAsync(work, cur, ct);
            var (branchId, _) = await CashTransferService.RequireValidAsync(work, cur.FromAccountId, cur.ToAccountId, cur.Amount, null, ct);   // the account rules again (an account can change after submission)

            // PA-5 (D-545, D-212): the approval-policy engine decides who may do the SINGLE approval step; refused before the period gate, the funds rule, the number and the entry
            if (await CashApprovalPolicy.CheckAsync(work, DocumentTypes.CashTransfer, branchId, cur.Amount, approverGrants, ct) is { } policyRefusal) throw new Abort(ConfigStatus.Conflict, policyRefusal);

            var gate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.TransferDate, allowSoftClosed, ct);   // PA-1 (D-157): true only when the caller holds company.journalsoftclosed.post (company scope); Final Closed and missing periods are always refused
            if (!gate.Allowed) throw new Abort(ConfigStatus.Conflict, gate.Reason ?? "period_not_open");

            await RequireFundsAsync(work, cur.Amount, fromGl, ct);   // D-213: the money leaves the SOURCE account

            Guid yearId; int yearLabel; string branchCode;
            await using (var q = new NpgsqlCommand($"SELECT y.{FY.Id}, EXTRACT(YEAR FROM y.{FY.StartDate})::int FROM {CompanySchema.FiscalPeriod.Table} p JOIN {FY.Table} y ON y.{FY.Id} = p.{CompanySchema.FiscalPeriod.YearId} WHERE p.{CompanySchema.FiscalPeriod.Id} = @p", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("p", gate.PeriodId!.Value);
                await using var r = await q.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                yearId = r.GetGuid(0); yearLabel = r.GetInt32(1);
            }
            await using (var q = new NpgsqlCommand($"SELECT {BR.Code} FROM {BR.Table} WHERE {BR.Id} = @b", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("b", branchId);
                branchCode = (string)(await q.ExecuteScalarAsync(ct))!;
            }

            var now = Now;
            var number = await NumberingService.IssueOrRefuseAsync(
                () => NumberingService.IssueAsync(work.Connection, work.Transaction, DocumentTypes.CashTransfer, new NumberScope(branchId, branchCode, yearId, yearLabel.ToString(CultureInfo.InvariantCulture)), cur.Id, actor, now, ct),
                DocumentTypes.CashTransfer, null, () => new Abort(ConfigStatus.Conflict, NumberingService.NumberAlreadyIssued));

            // the entry: exactly two lines, both in the transfer's branch (D-211 Q7): the target account's ledger account is debited, the source account's is credited
            JournalLineInput Line(Guid account, decimal amount, bool debit) => new(account, null, null, debit ? amount : null, debit ? null : amount, cur.BranchId, null, null, null);
            var lines = new List<JournalLineInput> { Line(toGl, cur.Amount, true), Line(fromGl, cur.Amount, false) };
            var entry = await journal.CreateInWorkAsync(work, actor, new JournalInput(cur.TransferDate, $"Cash transfer {number.Number}", cur.BranchId, lines, null), false, DocumentSource.Automatic, CashTransferRules.JournalKey(cur.Id), ct);

            await using (var ins = new NpgsqlCommand(
                $"INSERT INTO {AP.Table} ({AP.TransferId}, {AP.TransferRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Amount}) VALUES (@v, @r, @by, @at, @n, @y, @j, @t)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("v", cur.Id); ins.Parameters.AddWithValue("r", cur.Revision); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("at", now);
                ins.Parameters.AddWithValue("n", number.Number); ins.Parameters.AddWithValue("y", yearId); ins.Parameters.AddWithValue("j", entry.Header.Id); ins.Parameters.AddWithValue("t", cur.Amount);
                await ins.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(CashTransferAuditEvents.Approved, ActorUserId: actor, SubjectId: cur.Id,
                Detail: $"cash transfer approved r{cur.Revision} number={number.Number} entry={entry.Header.Id:N} amount={cur.Amount.ToString(CultureInfo.InvariantCulture)}{(gate.State == FiscalPeriodState.SoftClosed && allowSoftClosed ? " softclosed=permitted" : "")}"), ct);
        }, ct);

    /// <summary>
    /// D-213 (owner text: "a physical cashbox must not go negative ... otherwise refuse insufficient funds"): money leaving (or being returned from) <paramref name="gl"/> is refused (<c>cash_insufficient_funds</c>, the code of the voucher path)
    /// when AVAILABLE money is below <paramref name="amount"/>. Available = the POSTED balance of the account's ledger account (entries Posted or Reversed) minus every PENDING credit to that ledger account (entries Draft, Pending approval or
    /// Approved). Both figures come from ONE statement (one snapshot) taken AFTER the cash account row is locked FOR UPDATE; a journal line insert on this account takes a SHARE lock on that row (company migration 0064), so a line committed
    /// before the lock is seen and a line being written waits for this transaction. Identical in meaning to <see cref="CashVoucherPostingService"/>; No overdraft facility is modelled (fail closed, owner question Q-E).
    /// The posted balance excludes the fiscal-year carryforward entries and their reversals (review H-1 of PR 714). The same rule is also applied when a pending entry is POSTED and to every manual journal (<c>CashFundsAtPosting</c>, called from <c>JournalService.PostAsync</c>).
    /// </summary>
    private static async Task RequireFundsAsync(CompanyAuditedWork work, decimal amount, Guid gl, CancellationToken ct)
    {
        decimal available;
        await using (var q = new NpgsqlCommand(
            $"SELECT COALESCE(sum(CASE WHEN e.{JE.Status} IN (4, 5) THEN y.{JL.BaseDebit} - y.{JL.BaseCredit} ELSE -y.{JL.BaseCredit} END), 0) FROM {JL.Table} y JOIN {JE.Table} e ON e.{JE.Id} = y.{JL.Entry} " +
            $"WHERE y.{JL.Account} = @gl AND e.{JE.Status} IN (1, 2, 3, 4, 5) AND {CashFundsAtPosting.NotCarryforward("e")}", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("gl", gl);
            available = (decimal)(await q.ExecuteScalarAsync(ct))!;
        }
        if (available < amount) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.InsufficientFunds);
    }

    // ================================================================================================================ reverse (void)

    /// <summary>
    /// The privileged transfer-level reverse action (a mandatory reason). While the entry is still pending it is CANCELLED and the transfer is voided (void kind 1); once posted a reversal entry is drafted dated <paramref name="reversalDate"/>
    /// (required then) and the transfer is marked reversed (void kind 2); the reversal entry follows the journal workflow. The official number stays void and is never reused. Refused while the D-214 gate is closed.
    /// </summary>
    public Task<ConfigResult<CashTransferView>> ReverseAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, DateOnly? reversalDate, bool allowSoftClosed = false, CancellationToken ct = default)
    {
        var text = reason?.Trim() ?? "";
        if (text.Length is < 1 or > CashTransferRules.MaxTextLength || text.Any(char.IsControl)) return Task.FromResult(ConfigResult<CashTransferView>.Invalid([new FieldError("reason", "reason_required")]));
        return Run(companyId, id, expectedRevision, async (work, cur) =>
        {
            if (cur.Approval is not { } approval) throw new Abort(ConfigStatus.Conflict, CashTransferPostingCodes.NotApproved);
            if (approval.Void is not null) throw new Abort(ConfigStatus.Conflict, CashTransferPostingCodes.AlreadyReversed);
            // D-213 (the lesson of review M-1 of PR 662): the reversal of a posted transfer credits the TARGET account, so both account rows are locked first, exactly as an approval does, before anything of either account is read or written
            var (_, toGl) = await LockAccountsAsync(work, cur, ct);
            var entry = await JournalService.LoadViewAsync(work.Connection, work.Transaction, approval.JournalEntryId, true, ct) ?? throw new Abort(ConfigStatus.Conflict, CashTransferPostingCodes.EntryState);
            Guid? reversalId = null;
            short kind;
            var softClosedUsed = false;
            switch (entry.Header.Status)
            {
                case JournalStatus.Draft or JournalStatus.PendingApproval or JournalStatus.Approved:
                    kind = 1;
                    await InsertVoidAsync(work, cur.Id, kind, text, actor, null, ct);   // the void row first: PostgreSQL lets the entry be cancelled only once it exists
                    await journal.CancelInWorkAsync(work, actor, approval.JournalEntryId, entry.Header.Revision, ct);
                    // the number of a transfer that never reached the ledger is VOIDED in the numbering register, like a cancelled stock document (a posted transfer that is reversed keeps its number: its posted entry stays in the books)
                    await NumberingService.VoidAsync(work.Connection, work.Transaction, DocumentTypes.CashTransfer, approval.OfficialNumber, actor, text.Length > 200 ? text[..200] : text, Now, ct);
                    break;
                case JournalStatus.Posted:
                    kind = 2;
                    if (reversalDate is null) throw new Abort(ConfigStatus.Invalid, "validation_failed", [new FieldError("reversalDate", "required")]);
                    // PR 702 review L-2: a reversal that could never post (its date in a Soft Closed, Final Closed or missing period) can also never be cancelled, so it is refused up front, before anything is drafted
                    var reversalGate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, reversalDate.Value, allowSoftClosed, ct);
                    if (!reversalGate.Allowed) throw new Abort(ConfigStatus.Conflict, reversalGate.Reason ?? "period_not_open");
                    softClosedUsed = reversalGate.State == FiscalPeriodState.SoftClosed && allowSoftClosed;   // PA-1 review L-1
                    // the money the transfer brought to the target may have been spent since: the credit of its reversal needs the funds like a payment does (the pending reversal then commits them)
                    await RequireFundsAsync(work, cur.Amount, toGl, ct);
                    var description = $"Reversal of cash transfer {approval.OfficialNumber}";
                    var reversal = await journal.ReverseInWorkAsync(work, actor, approval.JournalEntryId, entry.Header.Revision, new ReversalInput(reversalDate, description), description, ct);
                    reversalId = reversal.Header.Id;
                    await InsertVoidAsync(work, cur.Id, kind, text, actor, reversalId, ct);
                    break;
                default:
                    throw new Abort(ConfigStatus.Conflict, CashTransferPostingCodes.EntryState);
            }
            await work.AppendAuditAsync(new AuditEventData(CashTransferAuditEvents.Reversed, ActorUserId: actor, SubjectId: cur.Id,
                Detail: $"cash transfer {(kind == 1 ? "voided" : "reversed")} number={approval.OfficialNumber} entry={approval.JournalEntryId:N}{(reversalId is { } r ? $" reversal={r:N}" : "")}{(softClosedUsed ? " softclosed=permitted" : "")}"), ct);
        }, ct);
    }

    private async Task InsertVoidAsync(CompanyAuditedWork work, Guid transferId, short kind, string reason, Guid actor, Guid? reversalId, CancellationToken ct)
    {
        await using var ins = new NpgsqlCommand($"INSERT INTO {VD.Table} ({VD.TransferId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}, {VD.ReversalEntryId}) VALUES (@v, @k, @r, @a, @at, @re)", work.Connection, work.Transaction);
        ins.Parameters.AddWithValue("v", transferId); ins.Parameters.AddWithValue("k", kind); ins.Parameters.AddWithValue("r", reason); ins.Parameters.AddWithValue("a", actor); ins.Parameters.AddWithValue("at", Now);
        ins.Parameters.Add(new NpgsqlParameter("re", NpgsqlDbType.Uuid) { Value = reversalId is { } g ? g : DBNull.Value });
        await ins.ExecuteNonQueryAsync(ct);
    }
}
