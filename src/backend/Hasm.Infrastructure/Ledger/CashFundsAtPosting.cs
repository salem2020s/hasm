using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using FK = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYearCarryforward;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Infrastructure.Ledger;

/// <summary>
/// Phase 3.14 pre-activation follow-up (D-213, owner decision D-535 follow-up 5; docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md section 4): the no-negative-cash rule at the ONE place an entry becomes Posted
/// (<see cref="JournalService.PostAsync"/>), for EVERY entry (a manual journal, a voucher or transfer entry, a reversal). An entry that carries a net CREDIT <c>c</c> on a ledger account bound to a cash or bank account is refused
/// (<c>cash_insufficient_funds</c>, 409) unless <c>posted - c - committed_others &gt;= 0</c>, where <c>posted</c> is the base balance of the entries Posted or Reversed and <c>committed_others</c> is the money that approved vouchers and
/// transfers (and the reversals of their entries, which can never be cancelled) have already reserved in OTHER pending entries. So a manual journal can neither overdraw the account nor take money an approved payment needs, an owned
/// entry never fails this rule after its approval (approval proved <c>posted - allPending &gt;= amount</c> under the same row lock), and two MANUAL drafts are checked in posting order (a manual draft never blocks another).
/// The cash account rows of the credited accounts are locked FOR UPDATE in ascending id order BEFORE the entry row is locked (the order of the transfer approval and the transfer reverse: cash rows, then the entry), then ONE statement per account reads both figures, so approvals, payments, transfers and
/// postings of one account run one after the other. The figures exclude carryforward entries (review H-1). A debit-only entry is never refused. No overdraft facility is modelled (Q-E), so banks follow the same rule. A no-op for an entry that touches no cash-bound ledger account.
/// Residual (stated): a writer that bypasses the service (direct SQL on the owner connection) is not stopped by this rule; an optional database guard is an owner question (audit section 7, PA-2).
/// </summary>
internal static class CashFundsAtPosting
{
    public const string Code = "cash_insufficient_funds";

    /// <summary>
    /// Review H-1 of PR 714: the fiscal-year opening-balance (carryforward) entries and their reversals only RESTATE balances that history already holds, so no cash figure may count them (the ledger excludes them the same way,
    /// company migration 0009 <c>f_1246db8b</c>). SQL condition over the entry alias <paramref name="e"/>; shared by this rule and by the approval-time checks of vouchers and transfers.
    /// </summary>
    internal static string NotCarryforward(string e) =>
        $"NOT EXISTS (SELECT 1 FROM {FK.Table} k WHERE k.{FK.EntryId} = {e}.{JE.Id} OR k.{FK.EntryId} = {e}.{JE.Reverses})";

    /// <summary>
    /// Step 1, BEFORE the journal entry row is locked (review M-1 of PR 714: the transfer reverse locks the cash rows and then the entry, so posting must take the same order): reads the credited cash-bound accounts of the entry and locks
    /// their cash account rows FOR UPDATE in ascending id order. A carryforward entry (or its reversal) is exempt (it restates balances, never moves money) and returns nothing.
    /// </summary>
    private static async Task<List<(Guid CashId, Guid Gl, decimal Net)>> ReadCreditedAsync(CompanyAuditedWork work, Guid entryId, CancellationToken ct)
    {
        var credited = new List<(Guid CashId, Guid Gl, decimal Net)>();
        await using var q = new NpgsqlCommand(
            $"SELECT c.{CA.Id}, c.{CA.AccountId}, sum(l.{JL.BaseCredit} - l.{JL.BaseDebit}) FROM {JL.Table} l JOIN {JE.Table} e ON e.{JE.Id} = l.{JL.Entry} JOIN {CA.Table} c ON c.{CA.AccountId} = l.{JL.Account} " +
            $"WHERE l.{JL.Entry} = @e AND {NotCarryforward("e")} GROUP BY c.{CA.Id}, c.{CA.AccountId} HAVING sum(l.{JL.BaseCredit} - l.{JL.BaseDebit}) > 0 ORDER BY c.{CA.Id}", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("e", entryId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) credited.Add((r.GetGuid(0), r.GetGuid(1), r.GetDecimal(2)));
        return credited;
    }

    public static async Task<IReadOnlyList<(Guid CashId, Guid Gl, decimal Net)>> LockAsync(CompanyAuditedWork work, Guid entryId, CancellationToken ct)
    {
        var credited = await ReadCreditedAsync(work, entryId, ct);
        // the rows are locked in ascending id order, one statement at a time (the order of the transfer approval), before any figure is read
        foreach (var c in credited)
        {
            await using var lk = new NpgsqlCommand($"SELECT 1 FROM {CA.Table} WHERE {CA.Id} = @id FOR UPDATE", work.Connection, work.Transaction);
            lk.Parameters.AddWithValue("id", c.CashId);
            await lk.ExecuteScalarAsync(ct);
        }
        return credited;
    }

    /// <summary>Step 2, after the entry was loaded and found Approved: the rule, on the accounts locked by <see cref="LockAsync"/>. The credited lines are re-read under the entry lock and must equal the step 1 list (else 409 concurrent_change).</summary>
    public static async Task CheckAsync(CompanyAuditedWork work, Guid entryId, IReadOnlyList<(Guid CashId, Guid Gl, decimal Net)> credited, CancellationToken ct)
    {
        // review L-4 of PR 714: the lines were read before the entry row was locked; now that it is locked and found Approved they are read again, and any difference (a draft edited in between) is a retryable conflict, never a skipped check
        var again = await ReadCreditedAsync(work, entryId, ct);
        if (!again.SequenceEqual(credited)) throw new JournalService.Abort(ConfigStatus.Conflict, "concurrent_change");
        foreach (var c in credited)
        {
            decimal posted, committed;
            await using (var q = new NpgsqlCommand(
                $"SELECT COALESCE(sum(CASE WHEN e.{JE.Status} IN (4, 5) THEN y.{JL.BaseDebit} - y.{JL.BaseCredit} ELSE 0 END), 0), " +
                $"COALESCE(sum(CASE WHEN e.{JE.Status} IN (1, 2, 3) AND e.{JE.Id} <> @e AND " +
                $"(e.{JE.SourceKey} LIKE 'cashvoucher:%' OR e.{JE.SourceKey} LIKE 'cashtransfer:%' OR o.{JE.SourceKey} LIKE 'cashvoucher:%' OR o.{JE.SourceKey} LIKE 'cashtransfer:%') THEN y.{JL.BaseCredit} ELSE 0 END), 0) " +
                $"FROM {JL.Table} y JOIN {JE.Table} e ON e.{JE.Id} = y.{JL.Entry} LEFT JOIN {JE.Table} o ON o.{JE.Id} = e.{JE.Reverses} AND e.{JE.Type} = 2 " +
                $"WHERE y.{JL.Account} = @gl AND e.{JE.Status} IN (1, 2, 3, 4, 5) AND {NotCarryforward("e")}", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("gl", c.Gl); q.Parameters.AddWithValue("e", entryId);
                await using var r = await q.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                posted = r.GetDecimal(0); committed = r.GetDecimal(1);
            }
            if (posted - c.Net - committed < 0) throw new JournalService.Abort(ConfigStatus.Conflict, Code);
        }
    }
}
