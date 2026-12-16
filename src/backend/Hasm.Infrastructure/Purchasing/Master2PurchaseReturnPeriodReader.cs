using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>The company fiscal period that contains a date (wiring supplies <c>FiscalCalendarService.FindPeriodAsync</c>); null when no period contains it.</summary>
public delegate Task<FiscalPeriodView?> ReturnPeriodLookup(Guid companyId, DateOnly date, CancellationToken ct);

/// <summary>The prefetched period fact of one return date. <see cref="IsOpen"/> is true ONLY for a period in the Open state.</summary>
public sealed record Master2ReturnPeriodFact(DateOnly ReturnDate, bool IsOpen, string? RefusalCode)
{
    public bool Readable => RefusalCode is null;
}

/// <summary>
/// M2-PUR-06: reads the period-open fact of the return date ONCE from the company fiscal calendar (prefetch for the synchronous <c>IPurchaseReturnFactsSource.IsPeriodOpen</c>). A date in no period, in a soft-closed or final-closed period reads as NOT open
/// (the planner then refuses <c>period_not_open</c>); a lookup that fails is a refusal (never "open"). It checks no statutory or tax confirmation and opens no posting gate. Read only, INERT.
/// </summary>
public sealed class Master2PurchaseReturnPeriodReader(ReturnPeriodLookup lookup)
{
    public const string RequestInvalid = "return_period_request_invalid";
    public const string LookupFailed = "return_period_lookup_failed";

    public async Task<Master2ReturnPeriodFact> ReadAsync(Guid companyId, DateOnly returnDate, CancellationToken ct)
    {
        if (companyId == Guid.Empty || returnDate == default) return new(returnDate, false, RequestInvalid);
        FiscalPeriodView? period;
        try { period = await lookup(companyId, returnDate, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return new(returnDate, false, LookupFailed); }
        // a period that does not actually contain the date is not evidence for it
        var open = period is { State: FiscalPeriodState.Open } p && p.StartDate <= returnDate && returnDate <= p.EndDate;
        return new(returnDate, open, null);
    }
}
