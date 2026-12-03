using System.Data;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The attempts of an accounting event (OQ-7, designed for re-creation): contiguous from 1, a new attempt only when the journal of the previous attempt is CANCELLED (which freed its key), a Reversed journal keeps its key and allows none, so exactly one LIVE record
/// exists per document; the attempt guard takes its lock first, so concurrent approvals of one invoice write one record and concurrent re-creations of one cancelled reclassification have one winner (the loser is refused by the guard, attempts stay contiguous).
/// </summary>
public class AccountingEventRecordAttemptTests : AccountingEventBase
{
    [PostgresFact]
    public async Task Attempts_are_contiguous_a_cancelled_journal_frees_the_key_and_the_record_is_re_created_with_exactly_one_live_record()
    {
        await PrepareEvent();
        var f = await Fix();
        var ev = await Issued(f);
        var j1 = await NewJournal(f.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(f, ev, j1)));
        Assert.Equal(1L, await LiveRecords(f.Doc.Id));
        // while attempt 1 is live: attempt 1 again, attempt 2, a gap: all refused
        Assert.Equal(Guard, (await Rc(Std(f, ev, j1, attempt: 1))).State);
        var live = await Rc(Std(f, ev, j1, attempt: 2));
        Assert.Equal(Guard, live.State);
        Assert.Contains("previous attempt is cancelled", live.Message);
        Assert.Equal(Guard, (await Rc(Std(f, ev, j1, attempt: 3))).State);
        // the journal is cancelled: its key is free, but the cancelled journal cannot back the new attempt, and attempt 3 is a gap
        await CancelJournal(j1);
        Assert.Equal(0L, await LiveRecords(f.Doc.Id));
        var reuse = await Rc(Std(f, ev, j1, attempt: 2));
        Assert.Equal(Guard, reuse.State);
        Assert.Contains("neither cancelled nor reversed", reuse.Message);
        var j2 = await NewJournal(f.Doc.Id);
        Assert.Equal(Guard, (await Rc(Std(f, ev, j2, attempt: 3))).State);
        Assert.Equal(Guard, (await Rc(Std(f, ev, j2, attempt: 1))).State);
        // the re-creation: attempt 2 with its own lines and journal; the cancelled attempt stays as history; exactly one live record
        Assert.Equal((null, ""), await Rc(Std(f, ev, j2, attempt: 2)));
        Assert.Equal((2L, 4L, 1L), (await Headers(), await Lines(), await LiveRecords(f.Doc.Id)));
        Assert.Equal("1,2", await Sql<string>($"SELECT string_agg({AER.Attempt}::text, ',' ORDER BY {AER.Attempt}) FROM {AER.Table} WHERE {AER.DocumentId} = '{f.Doc.Id}'"));
        // a second re-creation while attempt 2 is live is refused, also when the journal of attempt 2 is posted
        Assert.Equal(Guard, (await Rc(Std(f, ev, j2, attempt: 3))).State);
        await PostJournal(j2);
        Assert.Equal(Guard, (await Rc(Std(f, ev, j2, attempt: 3))).State);
        // a document of its own shows a third attempt (cancel, re-create, cancel, re-create)
        var g = await Fix();
        var eg = await Issued(g);
        var g1 = await NewJournal(g.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(g, eg, g1)));
        await CancelJournal(g1);
        var g2 = await NewJournal(g.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(g, eg, g2, attempt: 2)));
        await CancelJournal(g2);
        var g3 = await NewJournal(g.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(g, eg, g3, attempt: 3)));
        Assert.Equal((3L, 1L), (await Sql<long>($"SELECT count(*) FROM {AER.Table} WHERE {AER.DocumentId} = '{g.Doc.Id}'"), await LiveRecords(g.Doc.Id)));
        Assert.Equal(1L, await LiveRecords(f.Doc.Id));                                                                                        // the attempts of one document never touch another
    }

    [PostgresFact]
    public async Task A_reversed_journal_keeps_its_key_and_allows_no_new_attempt()
    {
        await PrepareEvent();
        var f = await Fix();
        var ev = await Issued(f);
        var j1 = await NewJournal(f.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(f, ev, j1)));
        await ReverseJournal(j1);
        var refused = await Rc(Std(f, ev, j1, attempt: 2));
        Assert.Equal(Guard, refused.State);
        Assert.Contains("previous attempt is cancelled", refused.Message);
        Assert.Equal(1L, await LiveRecords(f.Doc.Id));                                                                                        // a Reversed journal is not cancelled: its record stays the live one
        // the key stays taken: no second journal can be created under it (the journal service returns the reversed one), so no attempt 2 can be backed
        var again = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(KeyOf(f.Doc.Id), new JournalInput(Day, "again", Branch,
            [new JournalLineInput(C, null, "jod", 30m, null, Branch, null, null, null), new JournalLineInput(K, null, "jod", null, 30m, Branch, null, null, null)], null)), false));
        Assert.Equal(j1, again.Header.Id);
        Assert.Equal((1L, 2L), (await Headers(), await Lines()));
    }

    private async Task<(string? State, string Message)[]> Race(int n, Func<string[]> sqls)
    {
        var conns = new List<NpgsqlConnection>();
        try
        {
            for (var i = 0; i < n; i++)
            {
                var c = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
                await c.OpenAsync();
                conns.Add(c);
            }
            var gate = new TaskCompletionSource();
            var tasks = conns.Select(async c =>
            {
                await gate.Task;
                await using var tx = await c.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    foreach (var sql in sqls()) { await using var cmd = new NpgsqlCommand(sql, c, tx); await cmd.ExecuteNonQueryAsync(); }
                    await tx.CommitAsync();
                    return ((string?)null, "");
                }
                catch (PostgresException ex) { await tx.RollbackAsync(); return (ex.SqlState, ex.MessageText); }
            }).ToArray();
            gate.SetResult();
            return await Task.WhenAll(tasks);
        }
        finally { foreach (var c in conns) await c.DisposeAsync(); }
    }

    [PostgresFact]
    public async Task Sixteen_concurrent_approvals_of_one_invoice_write_one_record_and_sixteen_concurrent_re_creations_have_one_winner_with_contiguous_attempts()
    {
        await PrepareEvent();
        var f = await Fix();
        var ev = await Issued(f);
        var j1 = await NewJournal(f.Doc.Id);
        // 16 transactions race for attempt 1 (the same journal: one live journal per key): the attempt guard serialises them on the document row, the losers find attempt 1 and are refused
        var first = await Race(16, () => Std(f, ev, j1));
        Assert.Equal(1, first.Count(r => r.State is null));
        Assert.All(first.Where(r => r.State is not null), r => Assert.Equal(Guard, r.State));
        Assert.Equal((1L, 2L), (await Headers(), await Lines()));
        // the reclassification is cancelled and 16 transactions race to re-create it (attempt 2): one wins, the other 15 are refused by the guard, attempts stay 1 and 2
        await CancelJournal(j1);
        var j2 = await NewJournal(f.Doc.Id);
        var second = await Race(16, () => Std(f, ev, j2, attempt: 2));
        Assert.Equal(1, second.Count(r => r.State is null));
        Assert.All(second.Where(r => r.State is not null), r => Assert.Equal(Guard, r.State));
        Assert.Equal("1,2", await Sql<string>($"SELECT string_agg({AER.Attempt}::text, ',' ORDER BY {AER.Attempt}) FROM {AER.Table} WHERE {AER.DocumentId} = '{f.Doc.Id}'"));
        Assert.Equal((2L, 4L, 1L), (await Headers(), await Lines(), await LiveRecords(f.Doc.Id)));
        // two documents at the same time: the lock is per document, both records are written
        var g = await Fix();
        var eg = await Issued(g);
        var h = await Fix();
        var eh = await Issued(h);
        var jg = await NewJournal(g.Doc.Id);
        var jh = await NewJournal(h.Doc.Id);
        var both = await Task.WhenAll(Rc(Std(g, eg, jg)), Rc(Std(h, eh, jh)));
        Assert.All(both, r => Assert.Equal((null, ""), r));
        Assert.Equal(4L, await Headers());
    }
}
