using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.History;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>M-REC-04: read service over the real template service, in-memory ledger and store.</summary>
public class MasterRecurringReadServiceTests
{
    private static readonly DateTimeOffset T0 = RecurringTemplateServiceTests.T0;   // 2026-12-15 10:00 UTC
    private readonly Guid _actor = Guid.NewGuid(), _company = Guid.NewGuid();
    private readonly TplClock _clock = new(T0);
    private readonly InMemoryRecurringTemplateStore _store;
    private readonly TplRunStore _runs;
    private readonly RecurringTemplateService _svc;
    private readonly MasterRecurringReadService _read;

    public MasterRecurringReadServiceTests()
    {
        _store = new InMemoryRecurringTemplateStore(_clock); _runs = new TplRunStore(_clock);
        _svc = new RecurringTemplateService(_store, _runs, new RecurringTemplateGate(true), _clock);
        _read = new MasterRecurringReadService(_store, _svc.GuardedRunStore, new RecurringTemplateGate(true), _clock);
    }

    private async Task<RecurringTemplate> Make(DateOnly start) => (await _svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(start))).Value!;

    private sealed class Authority(bool yes) : IRecurringReadAuthority { public int Calls; public Task<bool> MayReadAsync(Guid a, Guid c, CancellationToken ct) { Calls++; return Task.FromResult(yes); } }

    [Fact] public async Task The_actor_entry_points_deny_without_an_actor_or_an_independent_authority_grant_before_any_read()
    {
        var t = await Make(new DateOnly(2026, 12, 20));
        MasterRecurringReadService Svc(IRecurringReadAuthority? a) => new(_store, _svc.GuardedRunStore, new RecurringTemplateGate(true), _clock, a);
        var yes = new Authority(true); var no = new Authority(false);
        foreach (var (svc, actor) in new (MasterRecurringReadService, Guid)[] { (Svc(null), _actor), (Svc(no), _actor), (Svc(yes), Guid.Empty) })
        {
            var h = await svc.HistoryForActorAsync(actor, _company, t.Id, 0, 10);
            var f = await svc.ForecastForActorAsync(actor, _company, t.Id, 3);
            Assert.Equal((ConfigStatus.Forbidden, MasterRecurringReadService.ReadNotAuthorized), (h.Status, h.Code));
            Assert.Equal((ConfigStatus.Forbidden, MasterRecurringReadService.ReadNotAuthorized), (f.Status, f.Code));
        }
        Assert.Equal(0, yes.Calls);   // an anonymous actor never even reaches the authority
        Assert.True((await Svc(yes).HistoryForActorAsync(_actor, _company, t.Id, 0, 10)).IsOk);
        Assert.True((await Svc(yes).ForecastForActorAsync(_actor, _company, t.Id, 3)).IsOk);
    }

    [Fact] public async Task Gate_off_refuses_and_unknown_or_empty_ids_are_not_found()
    {
        var off = new MasterRecurringReadService(_store, _runs, new RecurringTemplateGate(), _clock);
        Assert.Equal(RecurringTemplateCodes.NotEnabled, (await off.HistoryAsync(_company, Guid.NewGuid(), 0, 10)).Code);
        Assert.Equal(RecurringTemplateCodes.NotEnabled, (await off.ForecastAsync(_company, Guid.NewGuid(), 3)).Code);
        Assert.Equal(ConfigStatus.NotFound, (await _read.HistoryAsync(_company, Guid.NewGuid(), 0, 10)).Status);
        Assert.Equal(ConfigStatus.NotFound, (await _read.HistoryAsync(Guid.Empty, Guid.NewGuid(), 0, 10)).Status);
        Assert.Equal(ConfigStatus.NotFound, (await _read.ForecastAsync(_company, Guid.Empty, 3)).Status);
    }

    [Fact] public async Task Template_binding_is_checked_before_paging_so_bad_paging_on_an_unknown_template_is_not_found()
    {
        var r = await _read.HistoryAsync(_company, Guid.NewGuid(), -5, 9999);
        Assert.Equal(ConfigStatus.NotFound, r.Status);
        var t = await Make(new DateOnly(2026, 10, 1));
        Assert.Equal(RecurringRunHistoryProjection.InvalidPaging, (await _read.HistoryAsync(_company, t.Id, 0, RecurringRunHistoryProjection.MaxLimit + 1)).Code);
        Assert.Equal(RecurringRunHistoryProjection.InvalidPaging, (await _read.HistoryAsync(_company, t.Id, -1, 10)).Code);
    }

    [Fact] public async Task History_reads_the_real_ledger_and_only_for_the_bound_template()
    {
        var a = await Make(new DateOnly(2026, 10, 1)); var b = await Make(new DateOnly(2026, 10, 1));
        var today = new DateOnly(2026, 12, 15);
        await _svc.ClaimAsync(_actor, _company, a.Id, 0, today); await _svc.ClaimAsync(_actor, _company, a.Id, 1, today); await _svc.ClaimAsync(_actor, _company, b.Id, 0, today);
        var h = (await _read.HistoryAsync(_company, a.Id, 0, 1)).Value!;
        Assert.Equal(2, h.Total); Assert.Equal(2, h.Claimed); Assert.Single(h.Page); Assert.Equal(0, h.Page[0].CycleIndex);
        Assert.Equal(1, (await _read.HistoryAsync(_company, a.Id, 1, 10)).Value!.Page[0].CycleIndex);
        Assert.Equal(1, (await _read.HistoryAsync(_company, b.Id, 0, 10)).Value!.Total);
    }

    [Fact] public async Task Forecast_excludes_recorded_runs_and_skipped_cycles_and_is_bounded()
    {
        var t = await Make(new DateOnly(2026, 12, 1));   // cycles: 12-01, 01-01, 02-01 ...; today is 2026-12-15
        await _svc.SkipAsync(_actor, _company, t.Id, 1, "holiday");
        var f = (await _read.ForecastAsync(_company, t.Id, 2)).Value!;
        Assert.Equal(new DateOnly(2026, 12, 15), f.Today);
        Assert.Equal([2, 3], f.Upcoming.Select(c => c.CycleIndex));   // cycle 0 is in the past, cycle 1 is skipped
        Assert.Equal([1], f.Excluded.Select(c => c.CycleIndex));
        Assert.Equal(RecurringForecast_InvalidCount, (await _read.ForecastAsync(_company, t.Id, 0)).Code);
        Assert.Equal(RecurringForecast_InvalidCount, (await _read.ForecastAsync(_company, t.Id, 367)).Code);
    }

    private const string RecurringForecast_InvalidCount = "recurring_forecast_invalid_count";

    [Fact] public async Task Forecast_uses_the_company_local_date_not_the_utc_date()
    {
        var req = RecurringTemplateServiceTests.Req(new DateOnly(2026, 12, 1)) with { TimeZoneId = "Pacific/Kiritimati" };   // UTC+14: local date is 12-16 at 10:00 UTC on 12-15
        var t = (await _svc.CreateAsync(_actor, req)).Value!;
        var f = (await _read.ForecastAsync(_company, t.Id, 1)).Value!;
        Assert.Equal(new DateOnly(2026, 12, 16), f.Today);
    }

    [Fact] public async Task Read_service_never_writes()
    {
        var t = await Make(new DateOnly(2026, 10, 1));
        await _read.HistoryAsync(_company, t.Id, 0, 10); await _read.ForecastAsync(_company, t.Id, 5);
        Assert.Equal(0, _runs.ClaimCalls); Assert.Empty(_runs.All); Assert.Empty(await _store.ListSkipsAsync(t.Id, default));
    }
}
