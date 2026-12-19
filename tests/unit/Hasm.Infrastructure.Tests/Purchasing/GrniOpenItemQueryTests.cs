using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class GrniOpenItemQueryTests
{
    private static readonly Guid S1 = new(1, 0, 0, new byte[8]), S2 = new(2, 0, 0, new byte[8]);
    private static Guid Doc(int n) => new(n, 0, 0, new byte[8]);
    private static GrniOpenItem I(int doc, int line, Guid? sup = null, string cur = "JOD", decimal v = 10m) => new(Doc(doc), line, sup ?? S1, cur, 1m, v);

    [Fact] public void Order_is_receipt_then_line() { var p = GrniOpenItemQuery.Run([I(2, 1), I(1, 2), I(1, 1)], null, null, 0, 10); Assert.Equal([(Doc(1), 1), (Doc(1), 2), (Doc(2), 1)], p.Items.Select(i => (i.ReceiptDocumentId, i.LineNo))); }
    [Fact] public void Supplier_filter() { Assert.Equal(1, GrniOpenItemQuery.Run([I(1, 1, S1), I(1, 2, S2)], S2, null, 0, 10).Total); }
    [Fact] public void Currency_filter() { Assert.Equal(1, GrniOpenItemQuery.Run([I(1, 1, cur: "JOD"), I(1, 2, cur: "USD")], null, "USD", 0, 10).Total); }
    [Fact] public void Filters_compose() { Assert.Equal(1, GrniOpenItemQuery.Run([I(1, 1, S1, "JOD"), I(1, 2, S2, "JOD"), I(1, 3, S1, "USD")], S1, "JOD", 0, 10).Total); }
    [Fact] public void Totals_independent_of_paging() { var items = Enumerable.Range(1, 7).Select(n => I(1, n, v: n)).ToList(); var a = GrniOpenItemQuery.Run(items, null, null, 0, 2); var b = GrniOpenItemQuery.Run(items, null, null, 4, 3); Assert.Equal(a.SupplierTotals, b.SupplierTotals); Assert.Equal(28m, a.SupplierTotals.Single().OpenValue); Assert.Equal(7, a.SupplierTotals.Single().OpenItems); Assert.Equal(7, a.Total); }
    [Fact] public void Totals_equal_sum_of_all_filtered_items_not_page() { var items = new[] { I(1, 1, v: 5m), I(1, 2, v: 7m) }; var p = GrniOpenItemQuery.Run(items, null, null, 0, 1); Assert.Single(p.Items); Assert.Equal(12m, p.SupplierTotals.Single().OpenValue); }
    [Fact] public void Paging_window() { var p = GrniOpenItemQuery.Run(Enumerable.Range(1, 5).Select(n => I(1, n)), null, null, 1, 2); Assert.Equal([2, 3], p.Items.Select(i => i.LineNo)); }
    [Fact] public void Empty_input_valid() { var p = GrniOpenItemQuery.Run([], null, null, 0, 10); Assert.Equal(0, p.Total); Assert.Empty(p.SupplierTotals); }
    [Theory] [InlineData(-1, 5)] [InlineData(0, 0)] [InlineData(0, 201)]
    public void Limit_bounds_refused(int o, int l) { Assert.Throws<ArgumentOutOfRangeException>(() => GrniOpenItemQuery.Run([], null, null, o, l)); }
    [Fact] public void Totals_grouped_per_supplier_and_currency_ordered() { var p = GrniOpenItemQuery.Run([I(1, 1, S2, "JOD"), I(1, 2, S1, "USD"), I(1, 3, S1, "JOD")], null, null, 0, 10); Assert.Equal([(S1, "JOD"), (S1, "USD"), (S2, "JOD")], p.SupplierTotals.Select(t => (t.SupplierId, t.CurrencyCode))); }
}
