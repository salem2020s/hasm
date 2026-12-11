using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Sales;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.16 slice S4 (Q-S5 answered A by D-530): the credit-limit seam is called once in the approval of a credit or mixed SALES document, never earlier, never for a cash customer, and it enforces nothing. Disposable cluster only.</summary>
public class SalesCreditLimitSeamTests : SalesSkeletonBase
{
    private sealed class Recorder(Func<CreditLimitRequest, CreditLimitOutcome>? answer = null) : ICreditLimitCheck
    {
        public List<CreditLimitRequest> Calls { get; } = [];
        public Task<CreditLimitOutcome> EvaluateAsync(CompanyAuditedWork work, CreditLimitRequest request, CancellationToken ct)
        {
            Calls.Add(request);
            Assert.NotNull(work.Transaction);   // inside the approval transaction
            return Task.FromResult(answer?.Invoke(request) ?? CreditLimitOutcome.NotEvaluated);
        }
    }

    private async Task<Guid> NewCustomer(string code, PartyPaymentMode mode, decimal? limit)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'c', true, 1, 1, '{Admin.Id}', now(), now())");
        Ok(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(id, PartyRoleKind.Customer, mode, mode == PartyPaymentMode.Cash ? null : 30, limit, null, null)));
        return id;
    }

    private CommercialDocumentService WithSeam(ICreditLimitCheck? seam) =>
        new(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, Skeleton, Pricing, Tax, null, null, seam);

    [PostgresFact]
    public async Task The_seam_is_called_once_at_approval_for_a_credit_or_mixed_customer_with_the_document_facts_and_never_for_a_cash_customer_or_before_approval()
    {
        await PrepareSkeleton();
        var rec = new Recorder();
        SDocs = WithSeam(rec);
        var credit = await NewCustomer("CR1", PartyPaymentMode.Credit, 1000m);
        var mixed = await NewCustomer("MX1", PartyPaymentMode.Mixed, null);
        // draft and submit never call it
        var s = await Submitted(SalesDocumentTypes.SalesInvoice, [2m], party: credit);
        Assert.Empty(rec.Calls);
        var a = Ok(await SDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        Assert.Equal(CommercialStatus.Approved, a.Status);
        var call = Assert.Single(rec.Calls);
        Assert.Equal((s.Id, SalesDocumentTypes.SalesInvoice, Branch, credit, PartyPaymentMode.Credit, 1000m, 23.2m, "jod", "JOD", 1m), (call.DocumentId, call.DocType, call.BranchId, call.CustomerId, call.PaymentMode, call.CreditLimit, call.DocumentGrossTotal, call.DocumentCurrency.ToLowerInvariant() == "jod" ? "jod" : call.DocumentCurrency, call.BaseCurrency, call.RateToBase));
        await Approved(SalesDocumentTypes.SalesOrder, [1m], party: mixed);
        Assert.Equal(2, rec.Calls.Count);
        Assert.Equal((PartyPaymentMode.Mixed, null), (rec.Calls[1].PaymentMode, rec.Calls[1].CreditLimit));
        // a cash customer (the fixture customer) never reaches the seam
        await Approved(SalesDocumentTypes.Quotation, [1m]);
        Assert.Equal(2, rec.Calls.Count);
        // a refused approval (independence) does not count as a call
        var own = await Submitted(SalesDocumentTypes.SalesOrder, [1m], party: credit);
        Assert.False((await SDocs.ApproveAsync(Admin.Id, Company.Id, own.Id, own.Revision)).IsOk);
        Assert.Equal(2, rec.Calls.Count);
    }

    [PostgresFact]
    public async Task The_default_seam_is_a_no_op_and_the_credit_document_approves_exactly_as_without_it()
    {
        await PrepareSkeleton();
        var credit = await NewCustomer("CR2", PartyPaymentMode.Credit, 5m);   // a limit far below the document total: nothing is enforced (Q-S5)
        var effects = await Effects();
        foreach (var seam in new ICreditLimitCheck?[] { null, NoOpCreditLimitCheck.Instance })
        {
            SDocs = WithSeam(seam);
            var d = await Approved(SalesDocumentTypes.SalesInvoice, [50m], party: credit);
            Assert.Equal(CommercialStatus.Approved, d.Status);
            Assert.StartsWith("INV-", d.OfficialNumber!);
        }
        Assert.Equal(effects, await Effects());
    }

    [PostgresFact]
    public async Task A_replacement_that_answers_an_undefined_outcome_or_throws_aborts_the_whole_approval_and_nothing_is_numbered_or_written()
    {
        await PrepareSkeleton();
        var credit = await NewCustomer("CR3", PartyPaymentMode.Credit, 10m);
        var numbers = await Sql<long>($"SELECT count(*) FROM {CompanySchema.NumberIssue.Table}");
        SDocs = WithSeam(new Recorder(_ => (CreditLimitOutcome)7));
        var d = await Submitted(SalesDocumentTypes.SalesOrder, [1m], party: credit);
        var refused = await SDocs.ApproveAsync(Approver, Company.Id, d.Id, d.Revision);
        Assert.Equal((ConfigStatus.Conflict, "credit_limit_outcome_unsupported"), (refused.Status, refused.Code));
        Assert.Equal(CommercialStatus.Submitted, (await SDocs.GetAsync(Company.Id, d.Id))!.Status);
        SDocs = WithSeam(new Recorder(_ => throw new InvalidOperationException("seam failed")));
        await Assert.ThrowsAnyAsync<Exception>(() => SDocs.ApproveAsync(Approver, Company.Id, d.Id, d.Revision));
        Assert.Equal(CommercialStatus.Submitted, (await SDocs.GetAsync(Company.Id, d.Id))!.Status);
        Assert.Equal(numbers, await Sql<long>($"SELECT count(*) FROM {CompanySchema.NumberIssue.Table}"));
        Assert.Equal((0L, 0L, 0L, 0L), await Effects());
    }

    /// <summary>Review L-1 of the 3.16 branch: under a multi-stage approval policy the seam runs ONCE per document, at the decision that completes the plan, not at every stage decision.</summary>
    [PostgresFact]
    public async Task Under_a_two_stage_approval_policy_the_seam_is_called_once_at_the_final_decision_only()
    {
        await PrepareSkeleton();
        var rec = new Recorder();
        SDocs = WithSeam(rec);
        var policies = new Hasm.Infrastructure.Ledger.ApprovalPolicyService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, Skeleton);
        Ok(await policies.CreateAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.Ledger.ApprovalPolicyInput(SalesDocumentTypes.SalesOrder, "any", null, 0m, null, "سياسة", "Two stages", Stages: [new(1, null), new(1, null)])));
        var credit = await NewCustomer("CR4", PartyPaymentMode.Credit, 100m);
        var second = await NewApprover();
        var d = await Submitted(SalesDocumentTypes.SalesOrder, [1m], party: credit);
        var afterFirst = Ok(await SDocs.ApproveAsync(Approver, Company.Id, d.Id, d.Revision));
        Assert.Equal(CommercialStatus.Submitted, afterFirst.Status);   // stage 1 of 2: still submitted
        Assert.Empty(rec.Calls);
        var done = Ok(await SDocs.ApproveAsync(second, Company.Id, d.Id, d.Revision));
        Assert.Equal(CommercialStatus.Approved, done.Status);
        Assert.Single(rec.Calls);
    }
}
