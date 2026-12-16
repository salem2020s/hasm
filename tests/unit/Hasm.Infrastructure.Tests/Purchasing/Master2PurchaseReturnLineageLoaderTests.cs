using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class Master2PurchaseReturnLineageLoaderTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Doc = Guid.NewGuid();

    private sealed class Rows(Func<ReturnLineageFacts?> answer) : IReturnLineageRows
    {
        public int Calls; public Guid? Company; public Guid? Doc; public int? Line;
        public Task<ReturnLineageFacts?> ReadAsync(Guid companyId, Guid originalDocumentId, int originalLineNo, CancellationToken ct) { Calls++; Company = companyId; Doc = originalDocumentId; Line = originalLineNo; return Task.FromResult(answer()); }
    }

    private static EarlierReturnRow Row(ReturnTarget pool, decimal q, decimal a, decimal t = 0m, Guid? ret = null, Guid? doc = null, int line = 1) => new(ret ?? Guid.NewGuid(), doc ?? Doc, line, pool, q, a, t);

    [Fact]
    public async Task Partial_then_final_returns_sum_per_pool_reproducibly_from_the_stored_rows()
    {
        var first = Row(ReturnTarget.Uninvoiced, 2m, 20m, 1m);
        var second = Row(ReturnTarget.Uninvoiced, 3m, 30m, 2m);
        var invoiced = Row(ReturnTarget.Invoiced, 1m, 12m, 3m);
        var src = new Rows(() => new(true, [first, second, invoiced]));
        var loader = new Master2PurchaseReturnLineageLoader(src);
        var a = await loader.LoadAsync(Company, Doc, 1, default);
        Assert.Equal(new Master2ReturnedFigures(5m, 50m, 3m, 1m, 12m, 3m), a.Figures);
        Assert.Equal(a.Figures, (await loader.LoadAsync(Company, Doc, 1, default)).Figures);     // reproducible
        Assert.Equal((Company, Doc, 1), (src.Company!.Value, src.Doc!.Value, src.Line!.Value));
    }

    [Fact]
    public async Task A_complete_empty_lineage_is_a_genuine_first_return_with_zero_figures()
    {
        var r = await new Master2PurchaseReturnLineageLoader(new Rows(() => new(true, []))).LoadAsync(Company, Doc, 1, default);
        Assert.Equal(new Master2ReturnedFigures(0m, 0m, 0m, 0m, 0m, 0m), r.Figures);
    }

    [Fact]
    public async Task A_stale_partial_or_absent_lineage_refuses_and_is_never_read_as_no_earlier_returns()
    {
        Assert.Equal("return_lineage_stale_or_absent", (await new Master2PurchaseReturnLineageLoader(new Rows(() => null)).LoadAsync(Company, Doc, 1, default)).RefusalCode);
        var stale = await new Master2PurchaseReturnLineageLoader(new Rows(() => new(false, []))).LoadAsync(Company, Doc, 1, default);
        Assert.Equal(("return_lineage_stale_or_absent", null), (stale.RefusalCode, stale.Figures));
    }

    [Fact]
    public async Task A_row_of_another_line_a_repeated_return_or_an_invalid_figure_refuses()
    {
        var dup = Guid.NewGuid();
        foreach (var bad in new[]
        {
            Row(ReturnTarget.Uninvoiced, 1m, 1m, doc: Guid.NewGuid()),          // another original document
            Row(ReturnTarget.Uninvoiced, 1m, 1m, line: 2),                      // another original line
            Row(ReturnTarget.Uninvoiced, 0m, 1m),                               // non-positive quantity
            Row(ReturnTarget.Uninvoiced, 1m, -1m),                              // negative amount
            Row(ReturnTarget.Invoiced, 1m, 1m, -1m),                            // negative tax
            Row(ReturnTarget.Uninvoiced, 1m, 1m, ret: Guid.Empty),
            Row((ReturnTarget)9, 1m, 1m),
        })
            Assert.Equal("return_lineage_row_invalid", (await new Master2PurchaseReturnLineageLoader(new Rows(() => new(true, [bad]))).LoadAsync(Company, Doc, 1, default)).RefusalCode);
        var twice = new Master2PurchaseReturnLineageLoader(new Rows(() => new(true, [Row(ReturnTarget.Uninvoiced, 1m, 1m, ret: dup), Row(ReturnTarget.Uninvoiced, 1m, 1m, ret: dup)])));
        Assert.Equal("return_lineage_row_invalid", (await twice.LoadAsync(Company, Doc, 1, default)).RefusalCode);
    }

    [Fact]
    public async Task A_throwing_source_and_an_invalid_request_refuse_without_a_read_or_exception_text()
    {
        var r = await new Master2PurchaseReturnLineageLoader(new Rows(() => throw new InvalidOperationException("Password=secret"))).LoadAsync(Company, Doc, 1, default);
        Assert.Equal("return_lineage_source_unreadable", r.RefusalCode);
        Assert.DoesNotContain("secret", r.RefusalCode);
        var src = new Rows(() => new(true, []));
        var loader = new Master2PurchaseReturnLineageLoader(src);
        Assert.Equal("return_lineage_request_invalid", (await loader.LoadAsync(Guid.Empty, Doc, 1, default)).RefusalCode);
        Assert.Equal("return_lineage_request_invalid", (await loader.LoadAsync(Company, Guid.Empty, 1, default)).RefusalCode);
        Assert.Equal("return_lineage_request_invalid", (await loader.LoadAsync(Company, Doc, 0, default)).RefusalCode);
        Assert.Equal(0, src.Calls);
    }
}
