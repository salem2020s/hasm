using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-SAL-07 LOCAL EVIDENCE: unsupported-feature guard plus the existing credit-limit seam at the approval-preparation composition. The no-op seam ignores its work argument, so null is passed (no database). No credit policy is introduced.</summary>
public class MasterSalesApprovalPreparationTests
{
    private static CreditLimitRequest Req() => new(Guid.NewGuid(), "sales_invoice", Guid.NewGuid(), Guid.NewGuid(), PartyPaymentMode.Credit, 1000m, 5000m, "USD", "USD", 1m);
    private sealed class Counting(CreditLimitOutcome o) : ICreditLimitCheck { public int Calls; public Task<CreditLimitOutcome> EvaluateAsync(CompanyAuditedWork w, CreditLimitRequest r, CancellationToken ct) { Calls++; return Task.FromResult(o); } }
    private sealed class Bad : ICreditLimitCheck { public Task<CreditLimitOutcome> EvaluateAsync(CompanyAuditedWork w, CreditLimitRequest r, CancellationToken ct) => Task.FromResult((CreditLimitOutcome)7); }
    private static MasterSalesDraftWorkflow Wf(ICreditLimitCheck? c = null) => new(new MasterSalesDraftWorkflowTests.Quotes(null), new MasterSalesDraftWorkflowTests.Drafts(), c);

    // an unopened work object (no database): the seam is handed exactly the supplied unit of work, and a missing one is refused
    private static CompanyAuditedWork Work() => new(Guid.NewGuid(), null!, null!, null!, TimeProvider.System);
    private sealed class Capturing : ICreditLimitCheck
    {
        public CompanyAuditedWork? Seen;
        public Task<CreditLimitOutcome> EvaluateAsync(CompanyAuditedWork w, CreditLimitRequest r, CancellationToken ct) { Seen = w; return Task.FromResult(CreditLimitOutcome.NotEvaluated); }
    }

    [Fact]
    public async Task The_seam_receives_the_supplied_unit_of_work_and_a_missing_unit_of_work_is_refused()
    {
        var seam = new Capturing(); var work = Work();
        Assert.True((await Wf(seam).PrepareApprovalAsync(work, new SalesFeatureRequest(), Req())).Ready);
        Assert.Same(work, seam.Seen);
        await Assert.ThrowsAsync<ArgumentNullException>(() => Wf(seam).PrepareApprovalAsync(null!, new SalesFeatureRequest(), Req()));
    }

    [Fact]
    public async Task Credit_document_passes_and_default_seam_blocks_nothing_even_over_the_limit()
    {
        var r = await Wf().PrepareApprovalAsync(Work(),new SalesFeatureRequest(), Req());
        Assert.True(r.Ready); Assert.Equal(CreditLimitOutcome.NotEvaluated, r.CreditLimit);
    }

    [Theory]
    [InlineData(SalesPaymentMode.Cash)]
    [InlineData(SalesPaymentMode.Mixed)]
    public async Task Cash_and_mixed_fail_closed_before_the_seam_is_asked(SalesPaymentMode m)
    {
        var seam = new Counting(CreditLimitOutcome.NotEvaluated);
        var r = await Wf(seam).PrepareApprovalAsync(Work(),new SalesFeatureRequest(PaymentMode: m), Req());
        Assert.False(r.Ready); Assert.Contains(SalesUnsupportedFeatureGuard.PaymentMode, r.Codes); Assert.Equal(0, seam.Calls);
    }

    [Fact]
    public async Task Invoice_level_and_retrospective_adjustments_are_refused_together()
    {
        var r = await Wf().PrepareApprovalAsync(Work(),new SalesFeatureRequest(InvoiceLevelDiscount: true, RetrospectiveDiscount: true), Req());
        Assert.False(r.Ready); Assert.Contains(SalesUnsupportedFeatureGuard.InvoiceLevelAdjustment, r.Codes); Assert.Contains(SalesUnsupportedFeatureGuard.RetrospectiveAdjustment, r.Codes);
    }

    [Fact]
    public async Task A_replacement_seam_returning_any_other_outcome_is_refused_fail_closed_and_tracked_lines_are_not_a_refusal()
    {
        var r = await Wf(new Bad()).PrepareApprovalAsync(Work(),new SalesFeatureRequest(), Req());
        Assert.False(r.Ready); Assert.Equal([MasterSalesDraftWorkflow.UnsupportedCreditOutcome], r.Codes);
        var seam = new Counting(CreditLimitOutcome.NotEvaluated);
        Assert.True((await Wf(seam).PrepareApprovalAsync(Work(),new SalesFeatureRequest(HasTrackedLine: true), Req())).Ready);
        Assert.Equal(1, seam.Calls);
    }
}
