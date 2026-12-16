using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanLine;
using CJ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecutionJournal;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// The REAL <see cref="ICompensationJournalWriter"/> (executor plan section 4, workstream CI). INERT: nothing in production composition constructs it (executor registration is slice E5, gated), the executor itself is
/// unregistered and has no caller, and the runtime role cannot write the execution tables. From the approved plan's compensation lines it creates, INSIDE the execution transaction, the compensation journals as
/// ordinary DRAFT journals of the SYSTEM source (<see cref="DocumentSource.Automatic"/>, source key plan id + bucket, so a repeat cannot create a second set), through the existing journal creation path
/// (<see cref="JournalService.CreateInWorkAsync"/>): accounts, branches and dates are validated by the journal service, the approval policy and posting rules apply unchanged (TM-D9), nothing is auto-posted, and no original
/// journal or cost operation is touched. It then links every journal to the execution (<c>CompensationPlanExecutionJournal</c>) and verifies, before the transaction can commit, that the lines the journals hold are exactly
/// the plan's lines. Any refusal throws, and the whole execution rolls back. It invents no amount, account, date or period: everything comes from the approved plan (D-044, TM-D8(a)).
/// </summary>
internal sealed class CompensationJournalWriter(JournalService journals) : ICompensationJournalWriter
{
    public bool CanWrite(int lineCount) => true;

    public async Task WriteAsync(CompanyAuditedWork work, Guid planId, Guid executionId, int lineCount, CancellationToken ct)
    {
        var lines = await ReadLinesAsync(work, planId, ct);
        if (lines.Count != lineCount) throw new CostingException("compensation_line_count_mismatch");
        if (lineCount == 0) return;
        var actor = await ExecutorAsync(work, executionId, ct);
        foreach (var bucket in CompensationJournalBuckets.Group(planId, lines, await HeaderBranchesAsync(work, lines, ct)))
        {
            var input = new JournalInput(bucket.Date, $"Stock replay compensation {planId:D} #{bucket.BucketNo}"   // English-only like every server-written journal description (cash vouchers, year-end closing)
                , bucket.BranchId,
                [.. bucket.Lines.Select(l => new JournalLineInput(l.AccountId, null, null, l.Debit > 0m ? l.Debit : null, l.Credit > 0m ? l.Credit : null, l.BranchId, null, null, null))], null);
            var view = await journals.CreateInWorkAsync(work, actor, input, false, DocumentSource.Automatic, bucket.SourceKey, ct);   // JournalService.Abort propagates: the executor maps it and rolls back
            if (view.Header.Status != JournalStatus.Draft || view.Header.Source != DocumentSource.Automatic || view.Header.SourceKey != bucket.SourceKey || view.Header.EntryDate != bucket.Date)
                throw new CostingException("compensation_journal_mismatch");
            if (!CompensationJournalBuckets.Equal(bucket, view.Lines.Select(l => (l.AccountId, l.BranchId, l.BaseDebit, l.BaseCredit)))) throw new CostingException("compensation_journal_mismatch");
            await using var q = new NpgsqlCommand($"INSERT INTO {CJ.Table} ({CJ.ExecutionId}, {CJ.BucketNo}, {CJ.JournalEntryId}) VALUES (@x, @b, @j)", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("x", executionId); q.Parameters.AddWithValue("b", bucket.BucketNo); q.Parameters.AddWithValue("j", view.Header.Id);
            await q.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>The branch of the header of each affected ORIGINAL posting's journal (the compensation journal is filed in the same branch as the entry it corrects).</summary>
    private static async Task<Dictionary<Guid, Guid>> HeaderBranchesAsync(CompanyAuditedWork work, List<CompensationLine> lines, CancellationToken ct)
    {
        var result = new Dictionary<Guid, Guid>();
        await using var q = new NpgsqlCommand($"SELECT p.{SP.Id}, j.{JE.Branch} FROM {SP.Table} p JOIN {JE.Table} j ON j.{JE.Id} = p.{SP.JournalEntryId} WHERE p.{SP.Id} = ANY(@ids)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("ids", lines.Select(l => l.PostingId).Distinct().ToArray());
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) result[r.GetGuid(0)] = r.GetGuid(1);
        return result;
    }

    private static async Task<List<CompensationLine>> ReadLinesAsync(CompanyAuditedWork work, Guid planId, CancellationToken ct)
    {
        var result = new List<CompensationLine>();
        await using var q = new NpgsqlCommand($"SELECT {CL.PostingId}, {CL.EntryDate}, {CL.PeriodId}, {CL.BranchId}, {CL.AccountId}, {CL.Debit}, {CL.Credit} FROM {CL.Table} WHERE {CL.PlanId} = @p ORDER BY {CL.LineNo}", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("p", planId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            result.Add(new CompensationLine(r.GetGuid(0), DateOnly.FromDateTime(r.GetDateTime(1)), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetGuid(3), r.GetGuid(4), r.GetDecimal(5), r.GetDecimal(6)));
        return result;
    }

    /// <summary>The user who executes (read from the execution row of this transaction): the journals' originating user, as every automatic entry carries its initiating user.</summary>
    private static async Task<Guid> ExecutorAsync(CompanyAuditedWork work, Guid executionId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {CX.ExecutedBy} FROM {CX.Table} WHERE {CX.Id} = @x", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("x", executionId);
        return await q.ExecuteScalarAsync(ct) is Guid g ? g : throw new CostingException("compensation_execution_missing");
    }
}
