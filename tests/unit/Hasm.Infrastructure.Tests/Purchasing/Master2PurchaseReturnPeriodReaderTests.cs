using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class Master2PurchaseReturnPeriodReaderTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 6, 15);

    private static FiscalPeriodView Period(FiscalPeriodState state, DateOnly? start = null, DateOnly? end = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 6, start ?? new DateOnly(2026, 6, 1), end ?? new DateOnly(2026, 6, 30), state, null, 1);

    private static (Master2PurchaseReturnPeriodReader Reader, int[] Calls) Make(Func<FiscalPeriodView?> answer)
    {
        var calls = new int[1];
        return (new Master2PurchaseReturnPeriodReader((_, _, _) => { calls[0]++; return Task.FromResult(answer()); }), calls);
    }

    [Fact]
    public async Task An_open_period_containing_the_date_reads_open_and_the_lookup_runs_once()
    {
        var (reader, calls) = Make(() => Period(FiscalPeriodState.Open));
        var f = await reader.ReadAsync(Company, Day, default);
        Assert.Equal((true, true, null), (f.IsOpen, f.Readable, f.RefusalCode));
        Assert.Equal(1, calls[0]);
    }

    [Theory]
    [InlineData(FiscalPeriodState.SoftClosed)]
    [InlineData(FiscalPeriodState.FinalClosed)]
    public async Task A_closed_period_reads_not_open(FiscalPeriodState state)
    {
        var f = await Make(() => Period(state)).Reader.ReadAsync(Company, Day, default);
        Assert.Equal((false, true), (f.IsOpen, f.Readable));
    }

    [Fact]
    public async Task A_date_outside_any_period_reads_not_open()
    {
        var f = await Make(() => null).Reader.ReadAsync(Company, Day, default);
        Assert.Equal((false, true), (f.IsOpen, f.Readable));
    }

    [Fact]
    public async Task A_period_that_does_not_contain_the_date_is_not_evidence_of_open()
    {
        var f = await Make(() => Period(FiscalPeriodState.Open, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))).Reader.ReadAsync(Company, Day, default);
        Assert.False(f.IsOpen);
    }

    [Fact]
    public async Task A_failing_lookup_or_an_invalid_request_is_a_refusal_never_open()
    {
        var (throwing, _) = Make(() => throw new InvalidOperationException("Password=secret"));
        var f = await throwing.ReadAsync(Company, Day, default);
        Assert.Equal((false, "return_period_lookup_failed"), (f.IsOpen, f.RefusalCode));
        var (ok, calls) = Make(() => Period(FiscalPeriodState.Open));
        Assert.Equal("return_period_request_invalid", (await ok.ReadAsync(Guid.Empty, Day, default)).RefusalCode);
        Assert.Equal("return_period_request_invalid", (await ok.ReadAsync(Company, default, default)).RefusalCode);
        Assert.Equal(0, calls[0]);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var (c, _) = Make(() => throw new OperationCanceledException());
        await Assert.ThrowsAsync<OperationCanceledException>(() => c.ReadAsync(Company, Day, default));
    }
}
