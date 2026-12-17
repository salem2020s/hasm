using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>Q-L2 LOCAL EVIDENCE (real PostgreSQL): manual requeue of a Failed run through the REAL run ledger (0073) and RecurringRunEngine.RequeueAsync; the document factory is a test double. Run only through scripts/test-pg/local-pg-test.sh.</summary>
public class RecurringRequeuePgTests : B6TestBase
{
    private sealed class Factory : IRecurringDocumentFactory
    {
        public bool IsRegistered => true;
        public int Calls;
        public Func<RecurringDocumentOutcome> Behaviour { get; set; } = () => RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct) { Interlocked.Increment(ref Calls); return Task.FromResult(Behaviour()); }
    }

    private static readonly RecurrenceRule Rule = new(RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 31), null);
    private static readonly DateOnly Today = new(2026, 6, 30);
    private RecurringRunLedgerService _ledger = null!;

    private async Task<(RecurringRunEngine engine, Factory factory, RecurringTemplateState tpl, RecurringRunView failed)> Prep(int maxAttempts = 3, int attempt = 1)
    {
        await PrepareB6();
        _ledger = new RecurringRunLedgerService(Resolver, Atx, Clock);
        var tplId = Guid.NewGuid();
        var claim = Ok(await _ledger.ClaimAsync(Actor, Company.Id, tplId, Rule, 1, Today));
        var failed = Ok(await _ledger.FailAsync(Actor, Company.Id, claim.Run.Id, claim.Run.Revision, "real_reason"));
        var f = new Factory();
        return (new RecurringRunEngine(new RecurringRunLedgerStore(_ledger), f, Clock, new RecurringRunPolicy(MaxAttempts: maxAttempts)), f, new RecurringTemplateState(tplId, Rule, "UTC"), failed);
    }

    [PostgresFact]
    public async Task Requeue_moves_the_failed_run_back_and_produces_it_once_with_one_audit_event_per_step()
    {
        var (e, f, t, run) = await Prep();
        var r = await e.RequeueAsync(Actor, Company.Id, t, run.Id, run.Revision);
        Assert.True(r.Requeued, r.Code); Assert.Equal(RecurringCycleResult.Produced, r.Outcome!.Result);
        var row = (await _ledger.ListAsync(Company.Id, t.TemplateId)).Single();
        Assert.Equal((RecurringRunStatus.Produced, 2, "test_doc"), (row.Status, row.Attempt, row.DocumentType));
        Assert.Equal(1, f.Calls); Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunRetried)); Assert.Equal(1L, await Events(RecurringAuditEvents.RunProduced));
    }

    [PostgresFact]
    public async Task Eight_parallel_requeues_of_the_same_revision_create_exactly_one_document_call_and_one_row()
    {
        var (e, f, t, run) = await Prep();
        var rs = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => e.RequeueAsync(Actor, Company.Id, t, run.Id, run.Revision))));
        Assert.Equal(1, rs.Count(r => r.Requeued));
        Assert.All(rs.Where(r => !r.Requeued), r => Assert.Contains(r.Code, new[] { "revision_mismatch", "recurring_run_state_conflict", "recurring_run_not_failed" }));
        Assert.Equal(1, f.Calls); Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal(2, (await _ledger.ListAsync(Company.Id, t.TemplateId)).Single().Attempt); Assert.Equal(1L, await Events(RecurringAuditEvents.RunRetried));
    }

    [PostgresFact]
    public async Task Requeue_with_a_failing_factory_stops_at_MaxAttempts_and_keeps_the_last_real_reason()
    {
        var (e, f, t, run) = await Prep(maxAttempts: 3);
        f.Behaviour = () => RecurringDocumentOutcome.Failure("downstream_refused");
        var codes = new List<string?>();
        for (var i = 0; i < 4; i++)
        {
            var cur = (await _ledger.ListAsync(Company.Id, t.TemplateId)).Single();
            codes.Add((await e.RequeueAsync(Actor, Company.Id, t, cur.Id, cur.Revision)).Code);
        }
        Assert.Equal([null, null, "recurring_retry_exhausted", "recurring_retry_exhausted"], codes);
        var row = (await _ledger.ListAsync(Company.Id, t.TemplateId)).Single();
        Assert.Equal((RecurringRunStatus.Failed, 3, "downstream_refused"), (row.Status, row.Attempt, row.FailureReason));
        Assert.Equal(2, f.Calls); Assert.Equal(2L, await Events(RecurringAuditEvents.RunRetried));
    }
}
