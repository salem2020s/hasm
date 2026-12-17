using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Recurring.Scheduler;

/// <summary>The outcome of one company in a driver tick: the scheduler's report, or only the exception TYPE name when that company's tick failed (never the message).</summary>
public sealed record RecurringCompanyTickReport(Guid CompanyId, RecurringTickReport? Tick, string? Failure);

/// <summary>
/// T-PRT-002 remainder: the tick DRIVER as a plain class. It is NOT a <c>BackgroundService</c> and is registered nowhere (the hosted service and its DI wiring are Cloud's, B-5). The company enumerator, the per-company
/// template store factory and the clock are injected. <see cref="TickOnceAsync"/> calls <see cref="RecurringScheduler.TickAsync"/> once per company; one company's failure never stops the others and cancellation propagates.
/// <see cref="RunAsync"/> repeats the tick on the injected clock until cancelled. Nothing here creates a document: that stays the engine's registered factory (none in production).
/// </summary>
public sealed class RecurringTickDriver(
    RecurringScheduler scheduler,
    Func<CancellationToken, Task<IReadOnlyList<Guid>>> companies,
    Func<Guid, IRecurringTemplateStore> storeFor,
    Guid actor,
    TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<IReadOnlyList<RecurringCompanyTickReport>> TickOnceAsync(CancellationToken ct = default)
    {
        var reports = new List<RecurringCompanyTickReport>();
        if (actor == Guid.Empty) return reports;
        IReadOnlyList<Guid> ids;
        try { ids = await companies(ct) ?? []; }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { reports.Add(new(Guid.Empty, null, ex.GetType().Name)); return reports; }
        foreach (var companyId in ids.Where(c => c != Guid.Empty).Distinct())
        {
            ct.ThrowIfCancellationRequested();
            try { reports.Add(new(companyId, await scheduler.TickAsync(actor, companyId, storeFor(companyId), ct), null)); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { reports.Add(new(companyId, null, ex.GetType().Name)); }
        }
        return reports;
    }

    /// <summary>Ticks, then waits <paramref name="interval"/> on the injected clock, until <paramref name="ct"/> is cancelled (which ends the loop normally).</summary>
    public async Task RunAsync(TimeSpan interval, CancellationToken ct)
    {
        if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await TickOnceAsync(ct);
                await Task.Delay(interval, _clock, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }
}
