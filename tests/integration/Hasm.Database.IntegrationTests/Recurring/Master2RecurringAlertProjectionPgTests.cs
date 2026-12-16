using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Alerts;
using Hasm.Infrastructure.Recurring.Template;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-REC-07 LOCAL EVIDENCE (real PostgreSQL, installed 0073/0079 schema): the derived alert projection (M2-REC-04R, D-673) over the REAL run ledger. Rows are written only through the real RecurringRunLedgerService (Failed, exhausted,
/// stale Claimed, fresh Claimed, Produced) with a controllable clock; the projection derives exactly the expected alerts and DedupKeys, Produced and fresh rows give none, another company's rows never appear, and the projection writes nothing
/// (row counts, a content checksum of the ledger and the audit count are unchanged). No table, no durable once-per-key claim.
/// </summary>
public class Master2RecurringAlertProjectionPgTests : B6TestBase
{
    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly RecurringRunPolicy Policy = new(CatchUpWindowDays: 400, MaxAttempts: 2, StaleClaimAfter: TimeSpan.FromHours(2));

    private MutableClock _clock = null!;
    private RecurringRunLedgerService _ledger = null!;
    private SqlRecurringTemplateStore _store = null!;
    private RecurringTemplateService _svc = null!;

    private async Task Prep()
    {
        await PrepareB6();
        _clock = new MutableClock(T0);
        _store = new SqlRecurringTemplateStore(Resolver, Company.Id, _clock);
        _ledger = new RecurringRunLedgerService(Resolver, Atx, _clock);
        _svc = new RecurringTemplateService(_store, new RecurringRunLedgerStore(_ledger), new RecurringTemplateGate(true), _clock, new RecurringDraftPolicy(["sales_invoice"], ["payment_voucher"]));
    }

    private async Task<RecurringTemplate> Make(DateOnly start) => Ok(await _svc.CreateAsync(Actor, new RecurringTemplateRequest("sales_invoice", "payload-1", RecurrenceUnit.Month, 1, start, null, "UTC")));
    private static RecurrenceRule Rule(RecurringTemplate t) => t.Rule;

    private async Task<RecurringRunView> Claim(RecurringTemplate t, int cycle) => Ok(await _ledger.ClaimAsync(Actor, Company.Id, t.Id, Rule(t), cycle, Today)).Run;
    private async Task Fail(RecurringRunView run, string reason) => Ok(await _ledger.FailAsync(Actor, Company.Id, run.Id, run.Revision, reason));

    private Master2RecurringAlertProjection Projection(RecurringRunLedgerService? ledger = null, DateTimeOffset? at = null) =>
        new(new RecurringRunLedgerStore(ledger ?? _ledger), Policy, new MutableClock(at ?? _clock.Now));

    private async Task<(long Rows, string Checksum, long Audits)> Snapshot() => (
        await Sql<long>($"SELECT count(*) FROM {Rr.Table}"),
        await Sql<string>($"SELECT coalesce(md5(string_agg({Rr.Id}::text || ':' || {Rr.Status}::text || ':' || {Rr.Attempt}::text || ':' || {Rr.Revision}::text, ',' ORDER BY {Rr.Id})), '') FROM {Rr.Table}"),
        await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"));

    /// <summary>Failed (attempt 1) at cycle 0; exhausted (attempt 2) at cycle 1 of template 1; stale Claimed at cycle 0 and fresh Claimed at cycle 1 of template 2; Produced at cycle 0 of template 3.</summary>
    private async Task<(RecurringTemplate T1, RecurringTemplate T2, RecurringTemplate T3)> Seed()
    {
        var t1 = await Make(new DateOnly(2026, 11, 1)); var t2 = await Make(new DateOnly(2026, 11, 1)); var t3 = await Make(new DateOnly(2026, 11, 1));
        var f0 = await Claim(t1, 0); await Fail(f0, "downstream_down");
        var f1 = await Claim(t1, 1); await Fail(f1, "first");
        Ok(await _ledger.RetryAsync(Actor, Company.Id, f1.Id, (await _ledger.GetAsync(Company.Id, f1.Id))!.Revision));
        await Fail((await _ledger.GetAsync(Company.Id, f1.Id))!, "second");
        await Claim(t2, 0);                       // claimed at T0
        _clock.Now = T0.AddHours(3);
        await Claim(t2, 1);                       // claimed at T0 + 3h
        var p = await Claim(t3, 0);
        Ok(await _ledger.CompleteAsync(Actor, Company.Id, p.Id, p.Revision, "sales_invoice", Guid.NewGuid()));
        return (t1, t2, t3);
    }

    [PostgresFact]
    public async Task P01_failed_exhausted_and_stale_claimed_rows_derive_exactly_the_expected_alerts_and_dedup_keys()
    {
        await Prep();
        var (t1, t2, t3) = await Seed();
        var result = await Projection(at: T0.AddHours(3).AddMinutes(1)).ProjectAsync(Company.Id, [t1.Id, t2.Id, t3.Id], 0, 100, default);
        Assert.True(result.IsOk, result.RefusalCode);
        var expected = new[]
        {
            RecurringAlertBuilder.Build(t1.Id, 0, RecurringAlertKind.Failed),
            RecurringAlertBuilder.Build(t1.Id, 1, RecurringAlertKind.RetryExhausted),
            RecurringAlertBuilder.Build(t2.Id, 0, RecurringAlertKind.StaleClaimExpired),
        };
        Assert.Equal(expected.OrderBy(a => a.TemplateId).ThenBy(a => a.CycleIndex).ThenBy(a => (int)a.Kind).Select(a => a.DedupKey), result.Alerts.Select(a => a.DedupKey));
        Assert.Equal(3, result.TotalDerived);
        Assert.DoesNotContain(result.Alerts, a => a.TemplateId == t3.Id);                              // Produced: none
        Assert.DoesNotContain(result.Alerts, a => a.TemplateId == t2.Id && a.CycleIndex == 1);         // fresh Claimed: none
        Assert.Equal([Master2RecurringAlertProjection.NotDerivableTransient, Master2RecurringAlertProjection.NotDerivableAwaitingApproval], result.NotDerivable);
    }

    [PostgresFact]
    public async Task P02_the_same_facts_always_derive_the_same_alerts_and_a_later_instant_makes_the_fresh_claim_stale()
    {
        await Prep();
        var (t1, t2, t3) = await Seed();
        var at = T0.AddHours(3).AddMinutes(1);
        var a = await Projection(at: at).ProjectAsync(Company.Id, [t1.Id, t2.Id, t3.Id], 0, 100, default);
        var b = await Projection(at: at).ProjectAsync(Company.Id, [t1.Id, t2.Id, t3.Id], 0, 100, default);
        Assert.Equal(a.Alerts.Select(x => x.DedupKey), b.Alerts.Select(x => x.DedupKey));   // no durable once-per-key claim: the same facts give the same alerts again
        var later = await Projection(at: T0.AddHours(6)).ProjectAsync(Company.Id, [t2.Id], 0, 100, default);
        Assert.Equal([RecurringAlertBuilder.Build(t2.Id, 0, RecurringAlertKind.StaleClaimExpired).DedupKey, RecurringAlertBuilder.Build(t2.Id, 1, RecurringAlertKind.StaleClaimExpired).DedupKey], later.Alerts.Select(x => x.DedupKey));
    }

    [PostgresFact]
    public async Task P03_the_projection_performs_no_write_row_counts_checksum_and_audit_stay_identical()
    {
        await Prep();
        var (t1, t2, t3) = await Seed();
        var before = await Snapshot();
        Assert.Equal(5L, before.Rows);   // t1: 2, t2: 2, t3: 1
        for (var i = 0; i < 3; i++) Assert.True((await Projection(at: T0.AddHours(4)).ProjectAsync(Company.Id, [t1.Id, t2.Id, t3.Id], 0, 100, default)).IsOk);
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task P04_another_companys_rows_never_appear_and_the_projection_of_company_b_sees_none_of_company_a()
    {
        await Prep();
        var (t1, t2, t3) = await Seed();
        var b = await ReadyCompany();
        var resolverB = SinglePrincipalResolver(b);
        var ledgerB = new RecurringRunLedgerService(resolverB, new CompanyAuditedTransactions(resolverB, Audit, Clock), _clock);
        var storeB = new SqlRecurringTemplateStore(resolverB, b.Id, _clock);
        var svcB = new RecurringTemplateService(storeB, new RecurringRunLedgerStore(ledgerB), new RecurringTemplateGate(true), _clock, new RecurringDraftPolicy(["sales_invoice"], ["payment_voucher"]));
        var tb = Ok(await svcB.CreateAsync(Actor, new RecurringTemplateRequest("sales_invoice", "payload-b", RecurrenceUnit.Month, 1, new DateOnly(2026, 11, 1), null, "UTC")));
        var run = Ok(await ledgerB.ClaimAsync(Actor, b.Id, tb.Id, Rule(tb), 0, Today)).Run;
        Ok(await ledgerB.FailAsync(Actor, b.Id, run.Id, run.Revision, "b_failure"));
        var at = T0.AddHours(4);
        var aliceView = await Projection(at: at).ProjectAsync(Company.Id, [t1.Id, t2.Id, t3.Id, tb.Id], 0, 100, default);
        Assert.DoesNotContain(aliceView.Alerts, x => x.TemplateId == tb.Id);                 // B's template id asked in A's company: nothing
        Assert.Equal(3 + 1, aliceView.TotalDerived + 1);                                     // A's own three alerts only
        var bView = await Projection(ledgerB, at).ProjectAsync(b.Id, [tb.Id, t1.Id, t2.Id], 0, 100, default);
        Assert.Equal([RecurringAlertBuilder.Build(tb.Id, 0, RecurringAlertKind.Failed).DedupKey], bView.Alerts.Select(x => x.DedupKey));   // none of A's templates leak into B
    }

    [PostgresFact]
    public async Task P05_a_request_above_the_page_or_template_cap_is_refused_never_clamped_and_reads_nothing()
    {
        await Prep();
        var (t1, _, _) = await Seed();
        var p = Projection();
        Assert.Equal(Master2RecurringAlertProjection.PageTooLarge, (await p.ProjectAsync(Company.Id, [t1.Id], 0, Master2RecurringAlertProjection.MaxPageSize + 1, default)).RefusalCode);
        Assert.Equal(Master2RecurringAlertProjection.TooManyTemplates, (await p.ProjectAsync(Company.Id, Enumerable.Range(0, Master2RecurringAlertProjection.MaxTemplatesPerRequest + 1).Select(_ => Guid.NewGuid()).ToList(), 0, 10, default)).RefusalCode);
        var paged = await p.ProjectAsync(Company.Id, [t1.Id], 1, 1, default);
        Assert.Single(paged.Alerts); Assert.Equal(2, paged.TotalDerived);
    }
}
