using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CJ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecutionJournal;

namespace Hasm.Infrastructure.Ledger;

/// <summary>
/// Phase 3.8D (T2 design 4.8, "Requirement on CI", review M-2): a compensation journal of a replay execution is either posted or BOUND so that its lines cannot change before posting. The application part of the
/// binding: the public draft-edit paths (<see cref="JournalService.UpdateDraftAsync"/> and the return to draft by <see cref="JournalService.WithdrawAsync"/>) refuse an entry linked in
/// <c>CompanySchema.CompensationPlanExecutionJournal</c>. Cancelling stays possible (the close probe then blocks until repair, TM-D5). A no-op for every other entry (and for every company until a replay was ever executed: the table is empty).
/// The database binding (slice A4, a migration) and the read-side comparison of workstream P are separate E5 prerequisites (OWNERSHIP-STATE).
/// </summary>
internal static class CompensationJournalProtection
{
    public const string Code = "compensation_journal_protected";

    public static async Task GuardAsync(CompanyAuditedWork work, Guid entryId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {CJ.Table} WHERE {CJ.JournalEntryId} = @id)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("id", entryId);
        if ((bool)(await q.ExecuteScalarAsync(ct))!) throw new JournalService.Abort(ConfigStatus.Conflict, Code);
    }
}
