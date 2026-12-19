using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>
/// N-6 (Cloud-owned): an unknown or unavailable tax is never silently a valid zero-tax transaction in the sales draft and return application code. (1) The draft input type has no price or tax field, so the draft
/// workflow cannot carry or invent a tax; tax is produced only by the server quote path at submit, which refuses when the tax cannot be resolved (CommercialDocumentService: tax_failed / no saved policy). (2) The return application
/// takes tax ONLY from the sealed snapshot; when the snapshot is not available the plan is refused for every shape of return (partial, final, tracked) and never planned as a zero-tax return; an EXPLICIT sealed zero tax remains valid.
/// </summary>
public class SalesTaxFailClosedTests
{
    private static readonly Guid Co = Guid.NewGuid(), Doc = Guid.NewGuid(), Cust = Guid.NewGuid();

    private sealed class Facts(SalesReturnAmounts? snapshot, bool tracked = false) : ISalesReturnFactsSource
    {
        public SalesReturnOriginal? ReadOriginal(Guid c, Guid d, int n) => new(Doc, 1, Cust, "USD", true, 10m, 0m, tracked);
        public SalesReturnAmounts? ReadOriginalSnapshot(Guid c, Guid d, int n) => snapshot;
        public SalesReturnAmounts? ReadAlreadyReturned(Guid c, Guid d, int n) => new(0m, 0m, 0m);   // a PROVEN zero (O1: the port is nullable; null = earlier returns cannot be read)
        public Guid ReadItemId(Guid c, Guid d, int n) => Guid.NewGuid();
        public IReadOnlyList<SalesDeliveredIdentity> ReadDeliveredIdentities(Guid c, Guid d, int n) => [];
        public IReadOnlyList<SalesSerialFact> ReadSerials(Guid c, Guid i) => [];
        public IReadOnlyList<SalesLotFact>? ReadLots(Guid c, Guid i) => [];   // added on the newer base (3a741ace); an extra public member compiles on the older base too
        public int BaseMinorUnits => 2;
    }

    private static SalesReturnApplicationRequest Q(decimal qty) => new(Co, Doc, 1, new(Cust, "USD", true, qty), []);

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public void No_sealed_snapshot_refuses_a_partial_or_final_return_and_never_plans_zero_tax(int qty)
    {
        var r = new MasterSalesReturnApplication(new Facts(null)).Plan(Q(qty));
        Assert.False(r.Accepted); Assert.Null(r.Plan); Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, r.RefusalCode);
    }

    [Fact]
    public void No_sealed_snapshot_refuses_a_tracked_original_too_and_never_plans_zero_tax()
    {
        var r = new MasterSalesReturnApplication(new Facts(null, tracked: true)).Plan(Q(1m));
        Assert.False(r.Accepted); Assert.Null(r.Plan);
        Assert.Null(r.Plan?.Amounts);                                      // never a zero-tax plan, whatever the refusal code of the lineage planner
    }

    [Fact]
    public void A_missing_snapshot_is_distinguished_from_an_explicit_sealed_zero_tax()
    {
        var zero = new MasterSalesReturnApplication(new Facts(new(100m, 0m, 0m))).Plan(Q(5m));
        Assert.True(zero.Accepted); Assert.Equal(0m, zero.Plan!.Amounts.Tax);
        Assert.False(new MasterSalesReturnApplication(new Facts(null)).Plan(Q(5m)).Accepted);
    }

    [Fact]
    public async Task The_draft_workflow_carries_no_price_or_tax_so_none_can_default_to_zero()
    {
        Assert.DoesNotContain(typeof(CommercialLineInput).GetProperties(), p => p.Name.Contains("Tax", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Price", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Amount", StringComparison.OrdinalIgnoreCase));
        var d = new MasterSalesDraftWorkflowTests.Drafts();
        await new MasterSalesDraftWorkflow(new MasterSalesDraftWorkflowTests.Quotes(MasterSalesDraftWorkflowTests.Q()), d).ConvertQuotationAsync(MasterSalesDraftWorkflowTests.Actor, MasterSalesDraftWorkflowTests.Co, Guid.NewGuid(), CommercialMode.Separate, new(2026, 3, 1), "k");
        Assert.All(d.Last!.Lines!, l => Assert.Null(l.Sources));
    }

    [Fact]
    public void The_sales_application_sources_compute_no_tax_themselves()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        foreach (var f in new[] { "MasterSalesDraftWorkflow.cs", "MasterSalesReturnApplication.cs" })
            Assert.DoesNotMatch(@"(?i)tax\w*\s*(=|\*)|\bRate\b|TaxEngine|ITaxResolver", string.Join('\n', File.ReadAllLines(Path.Combine(d!.FullName, "src/backend/Hasm.Infrastructure/Sales", f)).Where(l => !l.TrimStart().StartsWith("///", StringComparison.Ordinal))));
    }
}
