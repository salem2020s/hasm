using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class Master2SalesDraftAdapterTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();

    private static CommercialDocumentInput Input(string type = "sales_order") =>
        new(type, Guid.NewGuid(), Guid.NewGuid(), "USD", new DateOnly(2026, 1, 1), 1, "ref", "key-1", [new CommercialLineInput(Guid.NewGuid(), null, 2m, null)]);

    private static CommercialDocumentView View() =>
        new(Guid.NewGuid(), "sales_order", Guid.NewGuid(), Guid.NewGuid(), "USD", new DateOnly(2026, 1, 1), CommercialMode.Direct, CommercialStatus.Draft, null, null, 1, Actor, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], []);

    private sealed class Service(ConfigResult<CommercialDocumentView> answer) : IMaster2SalesDraftService
    {
        public List<(Guid Actor, Guid Company, CommercialDocumentInput Input)> Calls { get; } = [];
        public Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct) { Calls.Add((actor, companyId, input)); return Task.FromResult(answer); }
    }

    [Fact]
    public async Task A_created_draft_is_the_service_result_unchanged_and_the_input_is_passed_as_is()
    {
        var ok = ConfigResult<CommercialDocumentView>.Ok(View());
        var svc = new Service(ok);
        var input = Input();
        var r = await new Master2SalesDraftAdapter(svc).CreateDraftAsync(Actor, Company, input);
        Assert.Same(ok, r);
        var call = Assert.Single(svc.Calls);
        Assert.Equal((Actor, Company), (call.Actor, call.Company));
        Assert.Same(input, call.Input);
        Assert.Equal(CommercialStatus.Draft, r.Value!.Status);
    }

    [Fact]
    public async Task Unregistered_unsupported_conflicting_and_invalid_results_are_the_service_result_unchanged()
    {
        var results = new[]
        {
            ConfigResult<CommercialDocumentView>.Invalid([new FieldError("docType", "document_type_not_registered")]),
            ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.Conflict, "idempotency_key_reused"),
            ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.Invalid, "mode_not_allowed_for_type"),
        };
        foreach (var expected in results)
            Assert.Same(expected, await new Master2SalesDraftAdapter(new Service(expected)).CreateDraftAsync(Actor, Company, Input("ghost")));
    }

    [Fact]
    public async Task An_empty_actor_or_company_is_refused_before_any_service_call()
    {
        var svc = new Service(ConfigResult<CommercialDocumentView>.Ok(View()));
        var adapter = new Master2SalesDraftAdapter(svc);
        foreach (var (a, c) in new[] { (Guid.Empty, Company), (Actor, Guid.Empty) })
        {
            var r = await adapter.CreateDraftAsync(a, c, Input());
            Assert.Equal((ConfigStatus.Invalid, "sales_draft_scope_invalid"), (r.Status, r.Code));
        }
        Assert.Empty(svc.Calls);
    }

    [Fact]
    public void The_input_type_carries_no_price_and_the_adapter_exposes_the_create_call_only()
    {
        var names = typeof(CommercialDocumentInput).GetProperties().Select(p => p.Name).Concat(typeof(CommercialLineInput).GetProperties().Select(p => p.Name)).ToArray();
        Assert.DoesNotContain(names, n => n.Contains("Price", StringComparison.OrdinalIgnoreCase) || n.Contains("Tax", StringComparison.OrdinalIgnoreCase));
        var members = typeof(IMaster2SalesDraftService).GetMethods().Select(m => m.Name).ToArray();
        Assert.Equal(new[] { "CreateAsync" }, members);
        Assert.Equal(new[] { "CreateDraftAsync" }, typeof(ISalesDraftPort).GetMethods().Select(m => m.Name).ToArray());
    }

    [Fact]
    public async Task The_adapter_composes_into_the_existing_draft_workflow_for_a_quotation_conversion()
    {
        var svc = new Service(ConfigResult<CommercialDocumentView>.Ok(View()));
        var branch = Guid.NewGuid(); var customer = Guid.NewGuid(); var item = Guid.NewGuid();
        var reader = new Reader(new QuotationFact("Q-1", CommercialStatus.Approved, customer, branch, "USD", [new QuotationLineFact(item, 3m)]));
        var wf = new MasterSalesDraftWorkflow(reader, new Master2SalesDraftAdapter(svc));
        var r = await wf.ConvertQuotationAsync(Actor, Company, Guid.NewGuid(), CommercialMode.Direct, new DateOnly(2026, 2, 1), "conv-1");
        Assert.True(r.IsOk);
        var sent = Assert.Single(svc.Calls).Input;
        Assert.Equal(("sales_order", branch, customer, "conv-1"), (sent.DocType, sent.BranchId, sent.PartyId, sent.IdempotencyKey));
        Assert.Equal(item, Assert.Single(sent.Lines!).ItemId);
    }

    private sealed class Reader(QuotationFact? fact) : IQuotationReader
    {
        public Task<QuotationFact?> ReadAsync(Guid companyId, Guid quotationId, CancellationToken ct = default) => Task.FromResult(fact);
    }
}
