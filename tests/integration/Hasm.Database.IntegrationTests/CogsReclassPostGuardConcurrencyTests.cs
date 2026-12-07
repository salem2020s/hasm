using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-5j(b), the concurrency tests of the posting-path guard (test only, no production change): <see cref="CogsReclassProtection"/> locks the issue journals FOR SHARE in id order BEFORE it reads them, so a concurrent cancel, reversal or edit of an
/// issue journal (each of which holds the journal row FOR UPDATE first) and the reclass posting serialise. Part 1 holds the row exactly as such a writer does (a real transaction that locks the issue journal row FOR UPDATE and then changes it), starts the real reclass posting,
/// proves that the posting WAITS (it does not read the old state), and proves that once the writer commits the posting sees the committed change and refuses with its deterministic code. Part 2 races the REAL service operations against the posting: exactly one consistent outcome, no deadlock.
/// A lock order (item 4 of the brief) cannot be tested by two reclass posts: FOR SHARE locks do not conflict with each other, and a document of the fixtures has one issue journal; see D-469. Disposable cluster only.
/// </summary>
public class CogsReclassPostGuardConcurrencyTests : CogsReclassBase
{
    private async Task<Guid> Reclass()
    {
        await Issue();
        var (r, _) = await Run();
        Assert.False(r.IsRefused);
        return await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(F.Doc.Id)}'");
    }

    private async Task<ConfigResult<JournalEntryView>> TryPost(Guid id)
    {
        var poster = (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, id))!.Header;
        var revision = d.Status == JournalStatus.Draft ? Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Revision)).Header.Revision : d.Revision;
        return await Journal.PostAsync(poster.Id, Company.Id, id, revision, false);
    }

    private async Task<JournalStatus> StatusOf(Guid id) => (await Journal.GetAsync(Company.Id, id))!.Header.Status;

    private static async Task Within(Task task, string what)
    {
        var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(60)));
        Assert.True(done == task, $"{what}: no result within 60 seconds (a deadlock or a lost lock)");
        await task;
    }

    private static async Task<T> Within<T>(Task<T> task, string what)
    {
        var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(60)));
        Assert.True(done == task, $"{what}: no result within 60 seconds (a deadlock or a lost lock)");
        return await task;
    }

    /// <summary>
    /// A writer transaction as the ordinary journal operations start: the issue journal row FOR UPDATE; then the reclass posting is started and must WAIT; then the writer applies <paramref name="change"/> and commits; the posting finishes and its result is returned.
    /// </summary>
    private async Task<ConfigResult<JournalEntryView>> PostWhileWriterHolds(Guid reclass, Guid issue, string? triggerTable, string change)
    {
        // Test-only (isolated database): the user triggers of the held table are disabled while the writer holds the row lock and re-enabled in finally (review L-2).
        if (triggerTable is not null) await Sql($"ALTER TABLE {triggerTable} DISABLE TRIGGER USER");
        try
        {
            await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            await using (var lk = new NpgsqlCommand($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Id} = '{issue}' FOR UPDATE", conn, tx)) await lk.ExecuteScalarAsync();
            var post = Task.Run(() => TryPost(reclass));
            var early = await Task.WhenAny(post, Task.Delay(TimeSpan.FromSeconds(2)));
            Assert.True(early != post, "the reclass posting did not wait for the writer that holds the issue journal row (the issue journals are not locked FOR SHARE before they are read)");
            await using (var c = new NpgsqlCommand(change, conn, tx)) await c.ExecuteNonQueryAsync();
            await tx.CommitAsync();
            return await Within(post, "the reclass posting after the writer committed");
        }
        finally { if (triggerTable is not null) await Sql($"ALTER TABLE {triggerTable} ENABLE TRIGGER USER"); }
    }

    [PostgresFact]
    public async Task A_reclass_posting_waits_for_a_concurrent_cancel_of_the_issue_journal_and_is_then_refused_as_not_posted()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;                                                                                          // the issue journal is a Draft: the cancel is possible
        var r = await PostWhileWriterHolds(reclass, issue, null, $"UPDATE {JE.Table} SET {JE.Status} = 6 WHERE {JE.Id} = '{issue}'");
        Assert.Equal((ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted), (r.Status, r.Code));
        Assert.Equal((JournalStatus.Cancelled, false), (await StatusOf(issue), await StatusOf(reclass) == JournalStatus.Posted));
    }

    [PostgresFact]
    public async Task A_reclass_posting_waits_for_a_concurrent_reversal_of_the_issue_journal_and_is_then_refused_as_not_posted()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        await PostJournal(issue);                                                                                                           // Posted: the reversal workflow is the ordinary way out
        var r = await PostWhileWriterHolds(reclass, issue, JE.Table, $"UPDATE {JE.Table} SET {JE.Status} = 5 WHERE {JE.Id} = '{issue}'");
        Assert.Equal((ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted), (r.Status, r.Code));
        Assert.Equal((JournalStatus.Reversed, false), (await StatusOf(issue), await StatusOf(reclass) == JournalStatus.Posted));
    }

    [PostgresFact]
    public async Task A_reclass_posting_waits_for_a_concurrent_edit_of_the_issue_journal_and_is_then_refused_as_inconsistent()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        await PostJournal(issue);
        var other = await Make("asset");                                                                                                    // the committed edit moves the debit away from the recorded holder
        var r = await PostWhileWriterHolds(reclass, issue, JL.Table, $"UPDATE {JL.Table} SET {JL.Account} = '{other}' WHERE {JL.Entry} = '{issue}' AND {JL.BaseDebit} > 0");
        Assert.Equal((ConfigStatus.Conflict, CommercialAccountingEffectCodes.EffectInconsistent), (r.Status, r.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }

    [PostgresFact]
    public async Task A_reclass_posting_does_not_wait_for_nor_block_a_writer_that_holds_no_issue_journal_lock()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        await PostJournal(issue);
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var lk = new NpgsqlCommand($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Id} = '{issue}' FOR SHARE", conn, tx)) await lk.ExecuteScalarAsync();   // a concurrent share lock is compatible: no wait
        Assert.Equal(JournalStatus.Posted, (await Within(TryPost(reclass), "the posting beside a share lock")).Value!.Header.Status);
        await tx.RollbackAsync();
    }

    /// <summary>Races the REAL operation against the REAL posting from a common start; exactly one consistent path, no exception (a deadlock would surface as a PostgreSQL 40P01 error), a deterministic code on refusal.</summary>
    private async Task<(ConfigResult<JournalEntryView> Post, bool OpDone)> Race(Guid reclass, Func<Task> operation)
    {
        var go = new TaskCompletionSource();
        var op = Task.Run(async () => { await go.Task; await operation(); });
        var post = Task.Run(async () => { await go.Task; return await TryPost(reclass); });
        go.SetResult();
        await Within(Task.WhenAll(op, post), "the concurrent operation and the reclass posting");
        return (await post, op.IsCompletedSuccessfully);
    }

    [PostgresFact]
    public async Task A_reclass_posting_racing_a_real_cancel_of_the_issue_journal_has_one_consistent_outcome_without_deadlock()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        var d = (await Journal.GetAsync(Company.Id, issue))!.Header;
        var (post, done) = await Race(reclass, async () => Ok(await Journal.CancelAsync(Admin.Id, Company.Id, issue, d.Revision)));
        Assert.True(done);
        Assert.Equal((ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted), (post.Status, post.Code));
        Assert.Equal((JournalStatus.Cancelled, false), (await StatusOf(issue), await StatusOf(reclass) == JournalStatus.Posted));
    }

    [PostgresFact]
    public async Task A_reclass_posting_racing_a_real_reversal_of_the_issue_journal_has_one_consistent_outcome_without_deadlock()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;
        await PostJournal(issue);
        var (post, done) = await Race(reclass, async () =>
        {
            var posted = (await Journal.GetAsync(Company.Id, issue))!.Header;
            var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, issue, posted.Revision, new ReversalInput(Day, "reverse")));
            await PostJournal(rev.Header.Id);
        });
        Assert.True(done);
        Assert.Equal(JournalStatus.Reversed, await StatusOf(issue));
        // either the posting won the race (posted before the reversal) or it was refused because the issue journal is no longer Posted; never anything else
        if (post.IsOk) Assert.Equal(JournalStatus.Posted, await StatusOf(reclass));
        else { Assert.Equal((ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted), (post.Status, post.Code)); Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass)); }
    }

    [PostgresFact]
    public async Task A_reclass_posting_racing_a_real_edit_of_the_issue_journal_has_one_consistent_outcome_without_deadlock()
    {
        var reclass = await Reclass();
        var issue = F.Stock.JournalEntryId!.Value;                                                                                          // a Draft issue journal: the ordinary draft edit
        var view = (await Journal.GetAsync(Company.Id, issue))!;
        var other = await Make("asset");
        var input = new JournalInput(view.Header.EntryDate, "edited", view.Header.BranchId,
            [.. view.Lines.Select(l => new JournalLineInput(l.Debit > 0m ? other : l.AccountId, l.Description, l.Currency, l.Debit > 0m ? l.Debit : null, l.Credit > 0m ? l.Credit : null, l.BranchId, null, null, null))], null);
        var (post, done) = await Race(reclass, async () => Ok(await Journal.UpdateDraftAsync(Admin.Id, Company.Id, issue, view.Header.Revision, input, false)));
        Assert.True(done);
        Assert.Equal((ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted), (post.Status, post.Code));
        Assert.NotEqual(JournalStatus.Posted, await StatusOf(reclass));
    }
}
