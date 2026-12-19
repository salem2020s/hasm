using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class QuotationConversionPlannerTests
{
    private static readonly Guid Cust = Guid.NewGuid(), Br = Guid.NewGuid(), It = Guid.NewGuid();
    private static QuotationFact Q(CommercialStatus s = CommercialStatus.Approved, string? no = "QT-0001", params QuotationLineFact[] lines) =>
        new(no, s, Cust, Br, "JOD", lines.Length == 0 ? [new(It, 3m)] : lines);

    [Fact] public void Approved_quotation_converts_with_reference_text() { var r = QuotationConversionPlanner.Plan(Q()); Assert.True(r.Accepted); Assert.Equal("QT-0001", r.Plan!.Header.ReferenceText); Assert.Equal(Cust, r.Plan.Header.CustomerId); Assert.Equal(Br, r.Plan.Header.BranchId); Assert.Equal("JOD", r.Plan.Header.CurrencyCode); }
    [Fact] public void Lines_carry_item_and_quantity_and_price_from_quote_path() { var l = QuotationConversionPlanner.Plan(Q()).Plan!.Lines.Single(); Assert.Equal(It, l.ItemId); Assert.Equal(3m, l.Quantity); Assert.True(l.PriceFromQuotePath); }
    [Theory] [InlineData(CommercialStatus.Draft)] [InlineData(CommercialStatus.Submitted)] [InlineData(CommercialStatus.Rejected)] [InlineData(CommercialStatus.Cancelled)]
    public void Non_approved_refused(CommercialStatus s) { Assert.Equal("quotation_not_approved", QuotationConversionPlanner.Plan(Q(s)).RefusalCode); }
    [Fact] public void No_price_member_exists_in_plan_types() { var names = new[] { typeof(OrderHeaderPlan), typeof(OrderLinePlan), typeof(QuotationConversionPlan), typeof(QuotationLineFact) }.SelectMany(t => t.GetProperties()).Select(p => p.Name.ToLowerInvariant()); Assert.DoesNotContain(names, n => n.Contains("price") && n != "pricefromquotepath" || n.Contains("amount") || n.Contains("discount") || n.Contains("tax") || n.Contains("total")); }
    [Fact] public void No_link_object_in_plan() { var names = typeof(QuotationConversionPlan).GetProperties().Select(p => p.PropertyType.Name + p.Name).Concat(typeof(OrderHeaderPlan).GetProperties().Select(p => p.Name)); Assert.DoesNotContain(names, n => n.Contains("Link", StringComparison.OrdinalIgnoreCase) || n.Contains("Converts", StringComparison.OrdinalIgnoreCase)); }
    [Fact] public void Missing_number_refused() { Assert.Equal("quotation_number_missing", QuotationConversionPlanner.Plan(Q(no: " ")).RefusalCode); }
    [Fact] public void No_lines_refused() { Assert.Equal("quotation_has_no_lines", QuotationConversionPlanner.Plan(new("QT", CommercialStatus.Approved, Cust, Br, "JOD", [])).RefusalCode); }
    [Fact] public void Non_positive_quantity_refused() { Assert.Equal("quantity_not_positive", QuotationConversionPlanner.Plan(Q(lines: new QuotationLineFact(It, 0m))).RefusalCode); }
    [Fact] public void Null_or_incomplete_refused() { Assert.Equal("quotation_incomplete", QuotationConversionPlanner.Plan(null).RefusalCode); Assert.Equal("quotation_incomplete", QuotationConversionPlanner.Plan(new("QT", CommercialStatus.Approved, Cust, Br, "", [new(It, 1m)])).RefusalCode); }
    [Fact] public void Plan_is_deterministic() { Assert.Equal(QuotationConversionPlanner.Plan(Q()).Plan!.Header, QuotationConversionPlanner.Plan(Q()).Plan!.Header); }
}
