using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class Master2GrniLedgerFactsReaderTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Grni = Guid.NewGuid();
    private static readonly DateOnly AsOf = new(2026, 12, 15);

    private static TrialBalanceRow Row(Guid id, decimal closing, bool group = false) =>
        new(id, "2110", "ar", "GRNI", null, 1, group, 2, 2, 0m, 0m, 0m, closing);

    private static TrialBalanceView View(params TrialBalanceRow[] rows) => new(AsOf, AsOf, "USD", rows, 0m, 0m, 0m, 0m, true);

    private sealed class Spy
    {
        public int TbCalls; public ReportScope? Scope; public bool? IncludeZero; public Guid? TbCompany;
    }

    private static Master2GrniLedgerFactsReader Make(Spy spy, Guid? account, TrialBalanceView? view, int? pending = 0, bool pendingRegistered = true, Exception? tbThrows = null, Exception? accountThrows = null) =>
        new((_, _) => accountThrows is null ? Task.FromResult(account) : throw accountThrows,
            (c, s, z, _) => { spy.TbCalls++; spy.TbCompany = c; spy.Scope = s; spy.IncludeZero = z; return tbThrows is null ? Task.FromResult(view!) : throw tbThrows; },
            pendingRegistered ? (_, _) => Task.FromResult(pending) : null);

    [Fact]
    public async Task A_credit_balance_is_positive_and_a_debit_balance_negative_from_the_signed_closing_balance()
    {
        var spy = new Spy();
        var credit = await Make(spy, Grni, View(Row(Grni, -250.75m)), pending: 3).ReadAsync(Company, AsOf, default);
        Assert.True(credit.IsOk);
        Assert.Equal((250.75m, 3), (credit.Facts!.LedgerBalanceCreditPositive, credit.Facts.PendingPurchaseAccountingEntries));
        var debit = await Make(new Spy(), Grni, View(Row(Grni, 40m))).ReadAsync(Company, AsOf, default);
        Assert.Equal(-40m, debit.Facts!.LedgerBalanceCreditPositive);
    }

    [Fact]
    public async Task The_read_is_company_scoped_company_wide_to_the_as_of_date_and_includes_zero_rows()
    {
        var spy = new Spy();
        await Make(spy, Grni, View(Row(Grni, 0m))).ReadAsync(Company, AsOf, default);
        Assert.Equal((Company, true, AsOf), (spy.TbCompany!.Value, spy.IncludeZero!.Value, spy.Scope!.To));
        Assert.Null(spy.Scope.BranchId); Assert.Null(spy.Scope.Branches); Assert.Null(spy.Scope.CostCenterId);
    }

    [Fact]
    public async Task A_genuine_zero_row_is_a_zero_balance_but_an_absent_row_is_never_a_zero()
    {
        var zero = await Make(new Spy(), Grni, View(Row(Grni, 0m))).ReadAsync(Company, AsOf, default);
        Assert.True(zero.IsOk); Assert.Equal(0m, zero.Facts!.LedgerBalanceCreditPositive);
        var absent = await Make(new Spy(), Grni, View(Row(Guid.NewGuid(), -5m))).ReadAsync(Company, AsOf, default);
        Assert.Equal((false, "grni_account_not_in_ledger"), (absent.IsOk, absent.RefusalCode));
        Assert.Null(absent.Facts);
    }

    [Fact]
    public async Task An_absent_account_identity_refuses_before_any_ledger_read()
    {
        var spy = new Spy();
        Assert.Equal("grni_account_not_configured", (await Make(spy, null, View()).ReadAsync(Company, AsOf, default)).RefusalCode);
        Assert.Equal("grni_account_not_configured", (await Make(spy, Guid.Empty, View()).ReadAsync(Company, AsOf, default)).RefusalCode);
        Assert.Equal(0, spy.TbCalls);
    }

    [Fact]
    public async Task A_group_account_a_refused_read_and_a_throwing_identity_refuse_with_stable_codes_and_no_exception_text()
    {
        Assert.Equal("grni_account_is_group", (await Make(new Spy(), Grni, View(Row(Grni, -1m, group: true))).ReadAsync(Company, AsOf, default)).RefusalCode);
        var refused = await Make(new Spy(), Grni, null, tbThrows: new InvalidOperationException("Password=secret")).ReadAsync(Company, AsOf, default);
        Assert.Equal("grni_ledger_read_refused", refused.RefusalCode);
        Assert.DoesNotContain("secret", refused.RefusalCode);
        Assert.Equal("grni_ledger_read_refused", (await Make(new Spy(), Grni, null, accountThrows: new InvalidOperationException("x")).ReadAsync(Company, AsOf, default)).RefusalCode);
    }

    [Fact]
    public async Task Pending_entries_with_no_authoritative_read_or_no_answer_refuse_and_are_never_zero()
    {
        var spy = new Spy();
        var none = await Make(spy, Grni, View(Row(Grni, -5m)), pendingRegistered: false).ReadAsync(Company, AsOf, default);
        Assert.Equal(("grni_pending_entries_unknown", null), (none.RefusalCode, none.Facts));
        Assert.Equal(0, spy.TbCalls);                                                              // refused before reading the ledger
        Assert.Equal("grni_pending_entries_unknown", (await Make(new Spy(), Grni, View(Row(Grni, -5m)), pending: null).ReadAsync(Company, AsOf, default)).RefusalCode);
        Assert.Equal("grni_pending_entries_unknown", (await Make(new Spy(), Grni, View(Row(Grni, -5m)), pending: -1).ReadAsync(Company, AsOf, default)).RefusalCode);
        var throwing = new Master2GrniLedgerFactsReader((_, _) => Task.FromResult<Guid?>(Grni), (_, _, _, _) => Task.FromResult(View(Row(Grni, -5m))), (_, _) => throw new InvalidOperationException("boom"));
        Assert.Equal("grni_pending_entries_unknown", (await throwing.ReadAsync(Company, AsOf, default)).RefusalCode);
    }

    [Fact]
    public async Task An_invalid_request_is_refused_and_cancellation_is_not_swallowed()
    {
        var spy = new Spy();
        Assert.Equal("grni_ledger_request_invalid", (await Make(spy, Grni, View()).ReadAsync(Guid.Empty, AsOf, default)).RefusalCode);
        Assert.Equal("grni_ledger_request_invalid", (await Make(spy, Grni, View()).ReadAsync(Company, new DateOnly(1800, 1, 1), default)).RefusalCode);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Make(spy, Grni, null, tbThrows: new OperationCanceledException()).ReadAsync(Company, AsOf, default));
    }
}
