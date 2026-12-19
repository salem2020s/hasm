using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-SAL-01 LOCAL EVIDENCE (fake ports; no database).</summary>
public class MasterSalesDraftWorkflowTests
{
    internal static readonly Guid Co = Guid.NewGuid(), Actor = Guid.NewGuid(), Cust = Guid.NewGuid(), Branch = Guid.NewGuid(), Item = Guid.NewGuid();

    internal sealed class Quotes(QuotationFact? f) : IQuotationReader
    {
        public Guid? AskedCompany;
        public Task<QuotationFact?> ReadAsync(Guid c, Guid q, CancellationToken ct = default) { AskedCompany = c; return Task.FromResult(f); }
    }
    internal sealed class Drafts : ISalesDraftPort
    {
        public CommercialDocumentInput? Last; public int Calls;
        public Task<ConfigResult<CommercialDocumentView>> CreateDraftAsync(Guid a, Guid c, CommercialDocumentInput i, CancellationToken ct = default)
        {
            Calls++; Last = i;
            return Task.FromResult(ConfigResult<CommercialDocumentView>.Ok(new CommercialDocumentView(Guid.NewGuid(), i.DocType!, i.BranchId!.Value, i.PartyId!.Value, i.Currency!, i.DocumentDate!.Value, (CommercialMode)i.Mode!.Value, CommercialStatus.Draft, i.Note,
                null, 1, a, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], [])));
        }
    }
    internal static QuotationFact Q(CommercialStatus s = CommercialStatus.Approved, string? no = "QT-7") => new(no, s, Cust, Branch, "USD", [new(Item, 3m)]);

    [Fact]
    public async Task Approved_quotation_becomes_a_new_order_draft_with_reference_text_and_no_price()
    {
        var q = new Quotes(Q()); var d = new Drafts();
        var r = await new MasterSalesDraftWorkflow(q, d).ConvertQuotationAsync(Actor, Co, Guid.NewGuid(), CommercialMode.Separate, new(2026, 3, 1), "k1");
        Assert.Equal(ConfigStatus.Ok, r.Status);
        var i = d.Last!;
        Assert.Equal(SalesDocumentTypes.SalesOrder, i.DocType); Assert.Equal("QT-7", i.Note); Assert.Equal(Cust, i.PartyId); Assert.Equal(Branch, i.BranchId); Assert.Equal("USD", i.Currency);
        Assert.Equal((int)CommercialMode.Separate, i.Mode); Assert.Equal(Co, q.AskedCompany);
        var line = Assert.Single(i.Lines!); Assert.Equal(3m, line.Quantity); Assert.Null(line.Sources);
        Assert.Equal(CommercialStatus.Draft, r.Value!.Status);
    }

    [Theory]
    [InlineData(CommercialStatus.Draft)]
    [InlineData(CommercialStatus.Submitted)]
    [InlineData(CommercialStatus.Rejected)]
    [InlineData(CommercialStatus.Cancelled)]
    public async Task Only_an_approved_quotation_converts(CommercialStatus s)
    {
        var d = new Drafts();
        var r = await new MasterSalesDraftWorkflow(new Quotes(Q(s)), d).ConvertQuotationAsync(Actor, Co, Guid.NewGuid(), CommercialMode.Direct, new(2026, 3, 1), null);
        Assert.Equal(QuotationConversionPlanner.NotApproved, r.Code); Assert.Equal(0, d.Calls);
    }

    [Fact]
    public async Task Unknown_quotation_and_missing_number_refuse_without_creating_anything()
    {
        var d = new Drafts();
        Assert.Equal(SalesWorkflowRefusal.QuotationNotFound, (await new MasterSalesDraftWorkflow(new Quotes(null), d).ConvertQuotationAsync(Actor, Co, Guid.NewGuid(), CommercialMode.Direct, new(2026, 3, 1), null)).Code);
        Assert.Equal(QuotationConversionPlanner.NumberMissing, (await new MasterSalesDraftWorkflow(new Quotes(Q(no: " ")), d).ConvertQuotationAsync(Actor, Co, Guid.NewGuid(), CommercialMode.Direct, new(2026, 3, 1), null)).Code);
        Assert.Equal(0, d.Calls);
    }
}
