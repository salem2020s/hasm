using Hasm.Infrastructure.Recurring;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// N7-T4 invariants of the EXISTING recurring run ledger (company 0073; no new schema). Written by Local, run only through scripts/test-pg/local-pg-test.sh (class-exact, strict). LOCAL EVIDENCE.
/// Where RecurringRunLedgerTests pins single behaviours, these pin the ACCOUNTING invariants that must hold after any sequence: one run per (template, cycle); a produced run is final and owns a document that no other run owns; only a produced run has a document;
/// attempts and audit events reconcile to the transitions made; the database (not only the service) refuses the shortcuts.
/// </summary>
public class RecurringRunLedgerInvariantTests : B6TestBase
{
    private static readonly RecurrenceRule Daily = new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null);
    private static readonly DateOnly Today = new(2026, 6, 30);
    private RecurringRunLedgerService Svc = null!;

    private async Task Prep() { await PrepareB6(); Svc = new RecurringRunLedgerService(Resolver, Atx, Clock); }

    [PostgresFact]
    public async Task After_a_random_sequence_of_claims_failures_retries_and_completions_the_ledger_reconciles()
    {
        await Prep();
        var rnd = new Random(73);
        var templates = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var model = new Dictionary<(Guid, int), (Guid RunId, long Revision, RecurringRunStatus Status)>();
        int fails = 0, retries = 0;
        for (var step = 0; step < 90; step++)
        {
            var t = templates[rnd.Next(templates.Length)];
            var cycle = rnd.Next(0, 4);
            var claim = Ok(await Svc.ClaimAsync(Actor, Company.Id, t, Daily, cycle, Today));
            var key = (t, cycle);
            if (claim.Created) model[key] = (claim.Run.Id, claim.Run.Revision, claim.Run.Status);
            else Assert.True(model.ContainsKey(key));
            var (id, rev, status) = model[key];
            var live = (await Svc.GetAsync(Company.Id, id))!;
            Assert.Equal((rev, status), (live.Revision, live.Status));
            switch (live.Status)
            {
                case RecurringRunStatus.Claimed when rnd.Next(2) == 0:
                    var done = Ok(await Svc.CompleteAsync(Actor, Company.Id, id, rev, "journal_entry", Guid.NewGuid()));
                    model[key] = (id, done.Revision, done.Status); break;
                case RecurringRunStatus.Claimed:
                    var f = Ok(await Svc.FailAsync(Actor, Company.Id, id, rev, "reason"));
                    fails++; model[key] = (id, f.Revision, f.Status); break;
                case RecurringRunStatus.Failed:
                    var r = Ok(await Svc.RetryAsync(Actor, Company.Id, id, rev));
                    retries++; model[key] = (id, r.Revision, r.Status); break;
            }
        }
        Assert.Equal((long)model.Count, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal((long)model.Count, await Sql<long>($"SELECT count(DISTINCT ({Rr.TemplateId}, {Rr.CycleIndex})) FROM {Rr.Table}"));
        var produced = await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.Status} = 2");
        Assert.Equal(produced, await Sql<long>($"SELECT count(DISTINCT {Rr.DocumentId}) FROM {Rr.Table} WHERE {Rr.DocumentId} IS NOT NULL"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE ({Rr.Status} = 2) <> ({Rr.DocumentId} IS NOT NULL)"));        // only a produced run has a document, every produced run has one
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.Status} <> 3 AND {Rr.FailureReason} IS NOT NULL"));        // a failure reason lives only on a failed run
        Assert.Equal((long)retries, await Sql<long>($"SELECT coalesce(sum({Rr.Attempt} - 1), 0) FROM {Rr.Table}"));                              // attempts reconcile to the retries made
        Assert.Equal((long)model.Count, await Events(RecurringAuditEvents.RunClaimed));
        Assert.Equal(produced, await Events(RecurringAuditEvents.RunProduced));
        Assert.Equal((long)fails, await Events(RecurringAuditEvents.RunFailed));
        Assert.Equal((long)retries, await Events(RecurringAuditEvents.RunRetried));
        foreach (var (key, m) in model) Assert.Equal(m.Revision, await Sql<long>($"SELECT {Rr.Revision} FROM {Rr.Table} WHERE {Rr.Id} = '{m.RunId}'"));
    }

    [PostgresFact]
    public async Task A_produced_run_is_final_in_the_database_and_cannot_be_reopened_or_given_a_second_document()
    {
        await Prep();
        var run = Ok(await Svc.ClaimAsync(Actor, Company.Id, Guid.NewGuid(), Daily, 0, Today)).Run;
        var done = Ok(await Svc.CompleteAsync(Actor, Company.Id, run.Id, run.Revision, "journal_entry", Guid.NewGuid()));
        Assert.NotNull(await Fails($"UPDATE {Rr.Table} SET {Rr.Status} = 1, {Rr.DocumentId} = NULL, {Rr.CompletedAtUtc} = NULL, {Rr.Revision} = {done.Revision + 1} WHERE {Rr.Id} = '{run.Id}'"));
        Assert.NotNull(await Fails($"UPDATE {Rr.Table} SET {Rr.Status} = 3, {Rr.FailureReason} = 'x', {Rr.DocumentId} = NULL, {Rr.Revision} = {done.Revision + 1} WHERE {Rr.Id} = '{run.Id}'"));
        Assert.NotNull(await Fails($"UPDATE {Rr.Table} SET {Rr.DocumentId} = '{Guid.NewGuid()}', {Rr.Revision} = {done.Revision + 1} WHERE {Rr.Id} = '{run.Id}'"));
        var live = (await Svc.GetAsync(Company.Id, run.Id))!;
        Assert.Equal((RecurringRunStatus.Produced, done.DocumentId, done.Revision), (live.Status, live.DocumentId, live.Revision));
    }

    [PostgresFact]
    public async Task One_document_cannot_belong_to_two_runs_even_by_direct_sql()
    {
        await Prep();
        var t = Guid.NewGuid();
        var a = Ok(await Svc.ClaimAsync(Actor, Company.Id, t, Daily, 0, Today)).Run;
        var b = Ok(await Svc.ClaimAsync(Actor, Company.Id, t, Daily, 1, Today)).Run;
        var doc = Guid.NewGuid();
        Ok(await Svc.CompleteAsync(Actor, Company.Id, a.Id, a.Revision, "journal_entry", doc));
        Assert.NotNull(await Fails($"UPDATE {Rr.Table} SET {Rr.Status} = 2, {Rr.DocumentType} = 'journal_entry', {Rr.DocumentId} = '{doc}', {Rr.CompletedAtUtc} = now(), {Rr.Revision} = {b.Revision + 1} WHERE {Rr.Id} = '{b.Id}'"));
        Assert.Equal(RecurringRunStatus.Claimed, (await Svc.GetAsync(Company.Id, b.Id))!.Status);
    }

    [PostgresFact]
    public async Task A_run_cannot_skip_states_in_the_database_a_claimed_run_cannot_carry_a_reason_and_a_failed_run_needs_one()
    {
        await Prep();
        var run = Ok(await Svc.ClaimAsync(Actor, Company.Id, Guid.NewGuid(), Daily, 0, Today)).Run;
        Assert.NotNull(await Fails($"UPDATE {Rr.Table} SET {Rr.FailureReason} = 'x', {Rr.Revision} = {run.Revision + 1} WHERE {Rr.Id} = '{run.Id}'"));                        // claimed with a reason
        Assert.NotNull(await Fails($"UPDATE {Rr.Table} SET {Rr.Status} = 3, {Rr.Revision} = {run.Revision + 1} WHERE {Rr.Id} = '{run.Id}'"));                                  // failed without a reason
        Assert.NotNull(await Fails($"UPDATE {Rr.Table} SET {Rr.Status} = 2, {Rr.Revision} = {run.Revision + 1} WHERE {Rr.Id} = '{run.Id}'"));                                  // produced without a document
        Assert.Equal(RecurringRunStatus.Claimed, (await Svc.GetAsync(Company.Id, run.Id))!.Status);
    }

    [PostgresFact]
    public async Task Racing_completions_of_one_run_produce_exactly_one_document_and_one_event()
    {
        await Prep();
        var run = Ok(await Svc.ClaimAsync(Actor, Company.Id, Guid.NewGuid(), Daily, 0, Today)).Run;
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Svc.CompleteAsync(Actor, Company.Id, run.Id, run.Revision, "journal_entry", Guid.NewGuid())));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Contains(r.Code, new[] { "revision_mismatch", "recurring_run_state_conflict" }));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.Status} = 2 AND {Rr.DocumentId} IS NOT NULL"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunProduced));
    }
}
