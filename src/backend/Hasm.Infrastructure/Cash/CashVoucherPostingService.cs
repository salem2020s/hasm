using Hasm.Infrastructure.Access;
using System.Globalization;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval;
using BR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;
using FY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashPostingReview;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherVoid;

namespace Hasm.Infrastructure.Cash;

/// <summary>Stable refusal codes of the S2b posting path (texts AR/EN under <c>cash.error.*</c>).</summary>
public static class CashVoucherPostingCodes
{
    /// <summary>The D-214 gate is closed: the independent accounting review and the independent security review are not both recorded for this company. Nothing is approved, numbered or posted.</summary>
    public const string NotEnabled = "cash_posting_not_enabled";
    public const string NotSubmitted = "cash_voucher_not_submitted";
    public const string ApproverNotIndependent = "cash_voucher_approver_not_independent";
    public const string AlreadyApproved = "cash_voucher_already_approved";
    public const string NotApproved = "cash_voucher_not_approved";
    public const string AlreadyReversed = "cash_voucher_already_reversed";
    /// <summary>D-213: a payment that would take the cashbox or bank account below zero. No overdraft facility is modelled, so no account may go negative.</summary>
    public const string InsufficientFunds = "cash_insufficient_funds";
    public const string EntryState = "cash_voucher_entry_state";
}

/// <summary>The independent review records that open the D-214 gate. The gate is OPEN only when BOTH are recorded; the rows are written on the owner connection (offline administrative command), never by the runtime role.</summary>
public static class CashPostingGate
{
    public const short AccountingReview = 1, SecurityReview = 2;

    /// <summary>True only when both reviews are recorded. Read inside the caller's transaction; PostgreSQL enforces the same rule on the approval row itself.</summary>
    public static async Task<bool> IsOpenAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT count(*) FROM {RV.Table} WHERE {RV.Kind} IN (1, 2)", conn, tx);
        return Convert.ToInt64(await q.ExecuteScalarAsync(ct)) == 2;
    }
}

/// <summary>
/// Phase 3.14 slice S2b (docs/PHASE-3.14.md sections 5a and 6; D-157, D-212, D-213, D-214, D-522): approval of a submitted cash voucher by an independent approver, the official number, the ONE journal entry (source key
/// <c>cashvoucher:&lt;id&gt;</c>) and the privileged voucher-level reverse action. <b>INERT:</b> every operation first checks the D-214 gate and refuses with <see cref="CashVoucherPostingCodes.NotEnabled"/> until both independent
/// reviews are recorded; PostgreSQL refuses the approval row as well, so the gate cannot be bypassed by a code path that forgets it.
/// <para>Approval (one audited transaction, so a failure at any step leaves no number consumed and no entry): gate, voucher row lock, revision fence (If-Match), the approver is neither creator, last editor nor submitter, the
/// account and counter-account rules again, the fiscal period of the voucher date (Open only; a soft-closed period is refused, fail closed), the cash account row lock that serialises payments (D-213), the number, the entry
/// (a pending draft: the journal workflow posts it, Q4), the approval row. The approval is final: the voucher row can never change again.</para>
/// <para>Reverse: the entry is cancelled (still pending: void kind 1) or a reversal entry is drafted (already posted: void kind 2) in the same transaction as the void row; the number stays void and is never reused.</para>
/// </summary>
public sealed partial class CashVoucherPostingService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, JournalService journal, TimeProvider clock)
{
    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }
    /// <summary>A retry of an approval that already happened: nothing is written (the transaction is rolled back by this exception) and the existing state is returned with <c>Replayed</c>.</summary>
    private sealed class Replay : Exception { public Replay() : base("replay") { } }

    [GeneratedRegex("^cash_[a-z_]{3,60}$")] private static partial Regex GuardCode();

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private async Task<ConfigResult<CashVoucherView>> Mutate(Guid companyId, Func<CompanyAuditedWork, Task> work, CancellationToken ct)
    {
        try { await transactions.ExecuteAsync(companyId, work, ct); return ConfigResult<CashVoucherView>.Ok(default!); }
        catch (Replay) { return ConfigResult<CashVoucherView>.Ok(default!) with { Code = "replay" }; }
        catch (Abort a) { return a.To<CashVoucherView>(); }
        catch (CashVoucherService.Abort a) { return a.To<CashVoucherView>(); }   // the account and counter-account rules of the voucher service (400 with its field errors, or 409)
        catch (JournalService.Abort a) { return a.To<CashVoucherView>(); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<CashVoucherView>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation) { return ConfigResult<CashVoucherView>.Fail(ConfigStatus.Conflict, "concurrent_change"); }   // a racing writer won; nothing was written
        // a database guard refused what the checks above let through: nothing was written. A guard that names its rule is reported by that stable code.
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<CashVoucherView>.Fail(ConfigStatus.Conflict, GuardCode().IsMatch(ex.MessageText) ? ex.MessageText : "invariant_violation"); }
    }

    /// <summary>Runs <paramref name="change"/> on the locked voucher and returns the voucher as stored afterwards.</summary>
    private async Task<ConfigResult<CashVoucherView>> Run(Guid companyId, Guid id, long? expectedRevision, Func<CompanyAuditedWork, CashVoucherView, Task> change, CancellationToken ct)
    {
        if (expectedRevision is null) return ConfigResult<CashVoucherView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        var r = await Mutate(companyId, async work =>
        {
            // the gate first: while it is closed nothing else is read, locked or written
            if (!await CashPostingGate.IsOpenAsync(work.Connection, work.Transaction, ct)) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.NotEnabled);
            var cur = await CashVoucherService.LoadAsync(work.Connection, work.Transaction, id, true, false, ct) ?? throw new Abort(ConfigStatus.NotFound, "cash_voucher_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            await change(work, cur);
        }, ct);
        if (!r.IsOk) return r;
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var view = (await CashVoucherService.LoadAsync(conn, null, id, false, true, ct))!;
        return ConfigResult<CashVoucherView>.Ok(r.Code == "replay" ? view with { Replayed = true } : view);
    }

    // ================================================================================================================ approve

    /// <summary>
    /// Approval inbox (D-576, FR-NC-1): the checks of <see cref="ApproveAsync"/> that come before its locks, period gate and funds rule, read without a transaction: the D-214 gate, submitted and not approved yet, the independent
    /// approver (<see cref="ApprovalEligibility.IsNotIndependent"/>) and the single-step approval policy. Null = an approval would pass these checks; otherwise the refusal code. Reads only, records nothing.
    /// </summary>
    internal async Task<string?> DecisionRefusalAsync(Guid actor, Guid companyId, CashVoucherView cur, IReadOnlyList<GrantedRole>? approverGrants, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        if (!await CashPostingGate.IsOpenAsync(conn, null, ct)) return CashVoucherPostingCodes.NotEnabled;
        if (cur.Approval is not null) return CashVoucherPostingCodes.AlreadyApproved;
        if (cur.Status != CashVoucherStatus.Submitted) return CashVoucherPostingCodes.NotSubmitted;
        if (cur.SubmittedBy is null || ApprovalEligibility.IsNotIndependent(actor, cur.CreatedBy, cur.UpdatedBy, cur.SubmittedBy)) return CashVoucherPostingCodes.ApproverNotIndependent;
        // L-2: the branch ApproveAsync uses is the one of the cash account as it is NOW (RequireValidAsync), not the one stored at creation: read it the same way (an unknown account falls back to the stored branch; the decide path re-checks)
        var branchId = cur.BranchId;
        await using (var q = new NpgsqlCommand($"SELECT {CA.BranchId} FROM {CA.Table} WHERE {CA.Id} = @a", conn))
        {
            q.Parameters.AddWithValue("a", cur.CashAccountId);
            if (await q.ExecuteScalarAsync(ct) is Guid current) branchId = current;
        }
        return await CashApprovalPolicy.CheckAsync(conn, null, DocumentTypes.CashVoucher, branchId, cur.Total, approverGrants, ct);
    }

    public Task<ConfigResult<CashVoucherView>> ApproveAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, IReadOnlyList<GrantedRole>? approverGrants = null, bool allowSoftClosed = false, CancellationToken ct = default) =>
        Run(companyId, id, expectedRevision, async (work, cur) =>
        {
            if (cur.Approval is { } existing)
            {
                if (existing.ApprovedBy == actor && existing.ApprovedRevision == cur.Revision) throw new Replay();
                throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.AlreadyApproved);
            }
            if (cur.Status != CashVoucherStatus.Submitted) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.NotSubmitted);
            if (cur.SubmittedBy is null || ApprovalEligibility.IsNotIndependent(actor, cur.CreatedBy, cur.UpdatedBy, cur.SubmittedBy)) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.ApproverNotIndependent);

            // the cash account row is locked FIRST (before the share lock the validation takes on it): approvals and payments of one account run one after the other, which is what makes the no-negative rule race-free (D-213)
            Guid gl;
            await using (var q = new NpgsqlCommand($"SELECT {CA.AccountId} FROM {CA.Table} WHERE {CA.Id} = @a FOR UPDATE", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("a", cur.CashAccountId);
                gl = await q.ExecuteScalarAsync(ct) is Guid g ? g : throw new Abort(ConfigStatus.Conflict, "cash_account_not_found");
            }
            var (branchId, _) = await CashVoucherService.RequireValidAsync(work, cur.CashAccountId, cur.Lines, null, ct);   // the account and counter-account rules again (an account can change after submission)

            // PA-5 (D-545, D-212): the approval-policy engine decides who may do the SINGLE approval step; refused before the period gate, the funds rule, the number and the entry
            if (await CashApprovalPolicy.CheckAsync(work, DocumentTypes.CashVoucher, branchId, cur.Total, approverGrants, ct) is { } policyRefusal) throw new Abort(ConfigStatus.Conflict, policyRefusal);

            var gate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.VoucherDate, allowSoftClosed, ct);   // PA-1 (D-157): true only when the caller holds company.journalsoftclosed.post (company scope); Final Closed and missing periods are always refused
            if (!gate.Allowed) throw new Abort(ConfigStatus.Conflict, gate.Reason ?? "period_not_open");

            if (cur.Kind == CashVoucherKind.Payment) await RequireFundsAsync(work, cur, gl, ct);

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
                () => NumberingService.IssueAsync(work.Connection, work.Transaction, DocumentTypes.CashVoucher, new NumberScope(branchId, branchCode, yearId, yearLabel.ToString(CultureInfo.InvariantCulture)), cur.Id, actor, now, ct),
                DocumentTypes.CashVoucher, null, () => new Abort(ConfigStatus.Conflict, NumberingService.NumberAlreadyIssued));

            // the entry: the cash line on the account's ledger account, one counter line per voucher line on the opposite side (a receipt debits the cash account; a payment credits it)
            var receipt = cur.Kind == CashVoucherKind.Receipt;
            JournalLineInput Line(Guid account, string? description, decimal amount, bool debit) => new(account, description, null, debit ? amount : null, debit ? null : amount, cur.BranchId, null, null, null);
            var lines = new List<JournalLineInput> { Line(gl, null, cur.Total, receipt) };
            lines.AddRange(cur.Lines.Select(l => Line(l.AccountId, l.Description, l.Amount, !receipt)));
            var entry = await journal.CreateInWorkAsync(work, actor, new JournalInput(cur.VoucherDate, $"Cash {CashVoucherRules.KindName(cur.Kind)} voucher {number.Number}", cur.BranchId, lines, null), false, DocumentSource.Automatic, CashVoucherRules.JournalKey(cur.Id), ct);

            await using (var ins = new NpgsqlCommand(
                $"INSERT INTO {AP.Table} ({AP.VoucherId}, {AP.VoucherRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Total}) VALUES (@v, @r, @by, @at, @n, @y, @j, @t)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("v", cur.Id); ins.Parameters.AddWithValue("r", cur.Revision); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("at", now);
                ins.Parameters.AddWithValue("n", number.Number); ins.Parameters.AddWithValue("y", yearId); ins.Parameters.AddWithValue("j", entry.Header.Id); ins.Parameters.AddWithValue("t", cur.Total);
                await ins.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(CashVoucherAuditEvents.Approved, ActorUserId: actor, SubjectId: cur.Id,
                Detail: $"cash voucher approved r{cur.Revision} number={number.Number} entry={entry.Header.Id:N} total={cur.Total.ToString(CultureInfo.InvariantCulture)}{(gate.State == FiscalPeriodState.SoftClosed && allowSoftClosed ? " softclosed=permitted" : "")}"), ct);
        }, ct);

    /// <summary>
    /// D-213 (owner text: "a physical cashbox must not go negative ... otherwise refuse insufficient funds"): a payment is refused (<c>cash_insufficient_funds</c>) when AVAILABLE money is below its amount. Available = the POSTED balance of the
    /// account's ledger account (entries Posted or Reversed) minus every PENDING credit to that ledger account (entries Draft, Pending approval or Approved): the money of a payment approved and not yet posted, of the reversal of a posted receipt
    /// that is not yet posted, and of any other pending journal credit is committed. Pending DEBITS are not counted (a receipt is not money until it posts). Both figures come from ONE statement (one snapshot) taken AFTER the cash account row is
    /// locked FOR UPDATE; a journal line insert on this account takes a SHARE lock on that row (company migration 0064), so a line committed before the lock is seen and a line being written waits for this transaction: the approval cannot overdraw
    /// beside a journal entry. A posting moves an entry from pending to posted, which leaves the figure unchanged for a credit and can only raise it for a debit. No overdraft facility is modelled, so the same rule applies to bank accounts (fail closed).
    /// The posted balance excludes the fiscal-year carryforward entries and their reversals (review H-1 of PR 714). The same rule is also applied when a pending entry is POSTED and to every manual journal (<c>CashFundsAtPosting</c>, called from <c>JournalService.PostAsync</c>).
    /// </summary>
    private static async Task RequireFundsAsync(CompanyAuditedWork work, CashVoucherView cur, Guid gl, CancellationToken ct)
    {
        decimal available;
        await using (var q = new NpgsqlCommand(
            $"SELECT COALESCE(sum(CASE WHEN e.{JE.Status} IN (4, 5) THEN y.{JL.BaseDebit} - y.{JL.BaseCredit} ELSE -y.{JL.BaseCredit} END), 0) FROM {JL.Table} y JOIN {JE.Table} e ON e.{JE.Id} = y.{JL.Entry} " +
            $"WHERE y.{JL.Account} = @gl AND e.{JE.Status} IN (1, 2, 3, 4, 5) AND {CashFundsAtPosting.NotCarryforward("e")}", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("gl", gl);
            available = (decimal)(await q.ExecuteScalarAsync(ct))!;
        }
        if (available < cur.Total) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.InsufficientFunds);
    }

    // ================================================================================================================ reverse (void)

    /// <summary>
    /// The privileged voucher-level reverse action (a mandatory reason). While the entry is still pending it is CANCELLED and the voucher is voided (void kind 1); once posted a reversal entry is drafted dated <paramref name="reversalDate"/>
    /// (required then) and the voucher is marked reversed (void kind 2); the reversal entry follows the journal workflow. The official number stays void and is never reused. Refused while the D-214 gate is closed.
    /// </summary>
    public Task<ConfigResult<CashVoucherView>> ReverseAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, DateOnly? reversalDate, bool allowSoftClosed = false, CancellationToken ct = default)
    {
        var text = reason?.Trim() ?? "";
        if (text.Length is < 1 or > CashVoucherRules.MaxTextLength || text.Any(char.IsControl)) return Task.FromResult(ConfigResult<CashVoucherView>.Invalid([new FieldError("reason", "reason_required")]));
        return Run(companyId, id, expectedRevision, async (work, cur) =>
        {
            if (cur.Approval is not { } approval) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.NotApproved);
            if (approval.Void is not null) throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.AlreadyReversed);
            // D-213 (review M-1): the reversal of a RECEIPT credits the cash account, so it takes the same row lock as an approval before anything else of this account is read or written
            Guid gl = Guid.Empty;
            if (cur.Kind == CashVoucherKind.Receipt)
            {
                await using var lockQ = new NpgsqlCommand($"SELECT {CA.AccountId} FROM {CA.Table} WHERE {CA.Id} = @a FOR UPDATE", work.Connection, work.Transaction);
                lockQ.Parameters.AddWithValue("a", cur.CashAccountId);
                gl = await lockQ.ExecuteScalarAsync(ct) is Guid g ? g : throw new Abort(ConfigStatus.Conflict, "cash_account_not_found");
            }
            var entry = await JournalService.LoadViewAsync(work.Connection, work.Transaction, approval.JournalEntryId, true, ct) ?? throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.EntryState);
            Guid? reversalId = null;
            short kind;
            var softClosedUsed = false;
            switch (entry.Header.Status)
            {
                case JournalStatus.Draft or JournalStatus.PendingApproval or JournalStatus.Approved:
                    kind = 1;
                    await InsertVoidAsync(work, cur.Id, kind, text, actor, null, ct);   // the void row first: PostgreSQL lets the entry be cancelled only once it exists
                    await journal.CancelInWorkAsync(work, actor, approval.JournalEntryId, entry.Header.Revision, ct);
                    // the number of a voucher that never reached the ledger is VOIDED in the numbering register, like a cancelled stock document (a posted voucher that is reversed keeps its number: its posted entry stays in the books)
                    await NumberingService.VoidAsync(work.Connection, work.Transaction, DocumentTypes.CashVoucher, approval.OfficialNumber, actor, text.Length > 200 ? text[..200] : text, Now, ct);
                    break;
                case JournalStatus.Posted:
                    kind = 2;
                    if (reversalDate is null) throw new Abort(ConfigStatus.Invalid, "validation_failed", [new FieldError("reversalDate", "required")]);
                    // PR 662 review r3 L-1 / PR 702 review L-2: a reversal that could never post (its date in a Soft Closed, Final Closed or missing period) can also never be cancelled, so it is refused up front, before anything is drafted
                    var reversalGate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, reversalDate.Value, allowSoftClosed, ct);
                    if (!reversalGate.Allowed) throw new Abort(ConfigStatus.Conflict, reversalGate.Reason ?? "period_not_open");
                    softClosedUsed = reversalGate.State == FiscalPeriodState.SoftClosed && allowSoftClosed;   // PA-1 review L-1
                    // the money the receipt brought may have been spent since: the credit of its reversal needs the funds like a payment does (the same single-statement figure; the pending reversal then commits them)
                    if (cur.Kind == CashVoucherKind.Receipt) await RequireFundsAsync(work, cur, gl, ct);
                    var description = $"Reversal of cash voucher {approval.OfficialNumber}";
                    var reversal = await journal.ReverseInWorkAsync(work, actor, approval.JournalEntryId, entry.Header.Revision, new ReversalInput(reversalDate, description), description, ct);
                    reversalId = reversal.Header.Id;
                    await InsertVoidAsync(work, cur.Id, kind, text, actor, reversalId, ct);
                    break;
                default:
                    throw new Abort(ConfigStatus.Conflict, CashVoucherPostingCodes.EntryState);
            }
            await work.AppendAuditAsync(new AuditEventData(CashVoucherAuditEvents.Reversed, ActorUserId: actor, SubjectId: cur.Id,
                Detail: $"cash voucher {(kind == 1 ? "voided" : "reversed")} number={approval.OfficialNumber} entry={approval.JournalEntryId:N}{(reversalId is { } r ? $" reversal={r:N}" : "")}{(softClosedUsed ? " softclosed=permitted" : "")}"), ct);
        }, ct);
    }

    private async Task InsertVoidAsync(CompanyAuditedWork work, Guid voucherId, short kind, string reason, Guid actor, Guid? reversalId, CancellationToken ct)
    {
        await using var ins = new NpgsqlCommand($"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}, {VD.ReversalEntryId}) VALUES (@v, @k, @r, @a, @at, @re)", work.Connection, work.Transaction);
        ins.Parameters.AddWithValue("v", voucherId); ins.Parameters.AddWithValue("k", kind); ins.Parameters.AddWithValue("r", reason); ins.Parameters.AddWithValue("a", actor); ins.Parameters.AddWithValue("at", Now);
        ins.Parameters.Add(new NpgsqlParameter("re", NpgsqlDbType.Uuid) { Value = reversalId is { } g ? g : DBNull.Value });
        await ins.ExecuteNonQueryAsync(ct);
    }
}
