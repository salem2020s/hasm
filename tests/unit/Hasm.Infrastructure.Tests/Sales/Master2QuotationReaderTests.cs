using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class Master2QuotationReaderTests
{
    private static readonly Guid CompanyA = Guid.NewGuid();
    private static readonly Guid CompanyB = Guid.NewGuid();
    private static readonly Guid Branch1 = Guid.NewGuid();
    private static readonly Guid Branch2 = Guid.NewGuid();
    private static readonly Guid Customer = Guid.NewGuid();
    private static readonly Guid Quote = Guid.NewGuid();
    private static readonly Guid ItemX = Guid.NewGuid();

    private static CommercialDocumentView Doc(Guid id, string type = "quotation", Guid? branch = null, CommercialStatus status = CommercialStatus.Approved, params CommercialLineView[] lines) =>
        new(id, type, branch ?? Branch1, Customer, "USD", new DateOnly(2026, 1, 1), CommercialMode.Direct, status, null, null, 3, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            lines.Length == 0 ? [new CommercialLineView(1, ItemX, UnitX, 4m, null, 99m, "hash")] : lines, [], false, "Q-2026-1");

    private sealed class Store
    {
        public Dictionary<(Guid, Guid), CommercialDocumentView> Docs { get; } = [];
        public int Reads;
        public Task<CommercialDocumentView?> Read(Guid company, Guid id, CancellationToken ct) { Reads++; return Task.FromResult(Docs.TryGetValue((company, id), out var d) ? d : null); }
    }

    private static readonly Guid UnitX = Guid.NewGuid();

    private static Master2QuotationReader Make(Store s, Master2QuotationBranchScope? scope) => new(s.Read, scope);

    [Fact]
    public async Task The_stored_quotation_facts_are_returned_without_any_price()
    {
        var s = new Store(); s.Docs[(CompanyA, Quote)] = Doc(Quote);
        var f = await Make(s, Master2QuotationBranchScope.Only([Branch1])).ReadAsync(CompanyA, Quote);
        Assert.Equal(("Q-2026-1", CommercialStatus.Approved, Customer, Branch1, "USD"), (f!.Number, f.Status, f.CustomerId, f.BranchId, f.CurrencyCode));
        Assert.Equal(new QuotationLineFact(ItemX, 4m, UnitX), Assert.Single(f.Lines));   // N-26: the stored line unit travels with the fact
    }

    [Fact]
    public async Task The_status_is_the_stored_status_so_a_draft_quotation_is_never_reported_as_approved()
    {
        var s = new Store(); s.Docs[(CompanyA, Quote)] = Doc(Quote, status: CommercialStatus.Draft);
        Assert.Equal(CommercialStatus.Draft, (await Make(s, Master2QuotationBranchScope.Only([Branch1])).ReadAsync(CompanyA, Quote))!.Status);
    }

    [Fact]
    public async Task Unknown_other_company_wrong_type_and_out_of_branch_all_answer_null_the_same_way()
    {
        var s = new Store();
        s.Docs[(CompanyA, Quote)] = Doc(Quote);
        var order = Guid.NewGuid(); s.Docs[(CompanyA, order)] = Doc(order, "sales_order");
        var otherBranch = Guid.NewGuid(); s.Docs[(CompanyA, otherBranch)] = Doc(otherBranch, branch: Branch2);
        var reader = Make(s, Master2QuotationBranchScope.Only([Branch1]));
        Assert.Null(await reader.ReadAsync(CompanyA, Guid.NewGuid()));          // unknown
        Assert.Null(await reader.ReadAsync(CompanyB, Quote));                    // another company (the store is company keyed)
        Assert.Null(await reader.ReadAsync(CompanyA, order));                    // not a quotation
        Assert.Null(await reader.ReadAsync(CompanyA, otherBranch));              // outside the branch scope
        Assert.NotNull(await reader.ReadAsync(CompanyA, Quote));                 // the control: the real one
    }

    [Fact]
    public async Task An_absent_or_empty_scope_reads_nothing_and_does_not_even_touch_the_store()
    {
        var s = new Store(); s.Docs[(CompanyA, Quote)] = Doc(Quote);
        Assert.Null(await Make(s, null).ReadAsync(CompanyA, Quote));
        Assert.Null(await Make(s, Master2QuotationBranchScope.None).ReadAsync(CompanyA, Quote));
        Assert.Null(await Make(s, Master2QuotationBranchScope.Only([])).ReadAsync(CompanyA, Quote));
        Assert.Null(await Make(s, Master2QuotationBranchScope.Only([Branch1])).ReadAsync(Guid.Empty, Quote));
        Assert.Null(await Make(s, Master2QuotationBranchScope.Only([Branch1])).ReadAsync(CompanyA, Guid.Empty));
        Assert.Equal(0, s.Reads);                                                // no store read at all
    }

    [Fact]
    public async Task A_document_of_a_different_id_a_throwing_store_and_an_unusable_line_answer_null()
    {
        var s = new Store(); s.Docs[(CompanyA, Quote)] = Doc(Guid.NewGuid());   // the store answered another document
        Assert.Null(await Make(s, Master2QuotationBranchScope.Only([Branch1])).ReadAsync(CompanyA, Quote));
        var throwing = new Master2QuotationReader((_, _, _) => throw new InvalidOperationException("Password=secret"), Master2QuotationBranchScope.Only([Branch1]));
        Assert.Null(await throwing.ReadAsync(CompanyA, Quote));
        var bad = new Store(); bad.Docs[(CompanyA, Quote)] = Doc(Quote, lines: new CommercialLineView(1, ItemX, Guid.NewGuid(), 0m, null));
        Assert.Null(await Make(bad, Master2QuotationBranchScope.Only([Branch1])).ReadAsync(CompanyA, Quote));
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var r = new Master2QuotationReader((_, _, _) => throw new OperationCanceledException(), Master2QuotationBranchScope.Only([Branch1]));
        await Assert.ThrowsAsync<OperationCanceledException>(() => r.ReadAsync(CompanyA, Quote));
    }
}
