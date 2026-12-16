using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class SupplierInvoiceClearingStateTests
{
    private static GrniReceiptLine L(decimal recv = 10m, decimal val = 100m, decimal qc = 0m, decimal ac = 0m, decimal qr = 0m, decimal ar = 0m) =>
        new(Guid.NewGuid(), 1, Guid.NewGuid(), "JOD", recv, val, qc, ac, qr, ar);
    private static ReceiptLineClearingStateResult D(GrniReceiptLine l, bool fin = false) => SupplierInvoiceClearingState.Derive(l, "JOD", fin);

    [Fact] public void Nothing_cleared_is_uncleared() { Assert.Equal(ReceiptLineClearingState.Uncleared, D(L()).State); }
    [Fact] public void Partial_invoice_is_partially_cleared() { Assert.Equal(ReceiptLineClearingState.PartiallyCleared, D(L(qc: 4m, ac: 40m)).State); }
    [Fact] public void Full_invoice_is_cleared() { Assert.Equal(ReceiptLineClearingState.Cleared, D(L(qc: 10m, ac: 100m)).State); }
    [Fact] public void D204_final_residual_case() { var d = D(L(3m, 10m, qc: 3m, ac: 10m), fin: true); Assert.Equal(ReceiptLineClearingState.FinalResidualCleared, d.State); }
    [Fact] public void D204_three_partials_sum_then_final_residual() { Assert.Equal(ReceiptLineClearingState.PartiallyCleared, D(L(3m, 10m, qc: 2m, ac: 6.67m)).State); Assert.Equal(ReceiptLineClearingState.FinalResidualCleared, D(L(3m, 10m, qc: 3m, ac: 10m), true).State); }
    [Fact] public void Final_flag_ignored_when_not_fully_cleared() { Assert.Equal(ReceiptLineClearingState.PartiallyCleared, D(L(qc: 4m, ac: 40m), fin: true).State); }
    [Fact] public void Over_cleared_quantity_is_inconsistency() { var d = D(L(qc: 11m, ac: 50m)); Assert.Null(d.State); Assert.Equal(GrniInconsistencyCodes.ClearedExceedsReceived, d.InconsistencyCode); }
    [Fact] public void Over_cleared_value_is_inconsistency() { Assert.Equal(GrniInconsistencyCodes.ClearedValueExceedsValuation, D(L(qc: 5m, ac: 101m)).InconsistencyCode); }
    [Fact] public void Fully_cleared_quantity_with_value_left_is_inconsistency() { Assert.Equal(GrniInconsistencyCodes.FullyClearedWithValueLeft, D(L(qc: 10m, ac: 90m)).InconsistencyCode); }
    [Fact] public void Negative_figure_is_inconsistency() { Assert.Equal(GrniInconsistencyCodes.NegativeFigure, D(L(qc: -1m)).InconsistencyCode); }
    [Fact] public void Foreign_currency_reported_with_existing_code() { Assert.Equal(GrniInconsistencyCodes.ForeignCurrencyNotSupported, SupplierInvoiceClearingState.Derive(L(), "USD").InconsistencyCode); }
    [Fact] public void Fully_returned_uninvoiced_is_cleared() { Assert.Equal(ReceiptLineClearingState.Cleared, D(L(qr: 10m, ar: 100m)).State); }
    [Fact] public void States_are_mutually_exclusive_over_a_sweep()
    {
        for (var q = 0; q <= 10; q++) foreach (var fin in new[] { false, true })
        {
            var d = D(L(qc: q, ac: q * 10m), fin);
            Assert.NotNull(d.State); Assert.Null(d.InconsistencyCode);
            Assert.Equal(q == 0 ? ReceiptLineClearingState.Uncleared : q < 10 ? ReceiptLineClearingState.PartiallyCleared : fin ? ReceiptLineClearingState.FinalResidualCleared : ReceiptLineClearingState.Cleared, d.State);
        }
    }
}
