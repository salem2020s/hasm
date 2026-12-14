using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Sales;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M2 / Phase 3.17 R4 (WRITTEN, NOT RUN by the author; Cloud registers and runs): the enforcement seam inside the real approval transaction. Warn-only never refuses and the document approves exactly as without it; the explicit Refuse policy (test only) aborts the approval and leaves the document submitted. Disposable cluster only.</summary>
public class ReceivableCreditLimitEnforcementTests : SalesSkeletonBase
{
    private sealed class Source(params CreditExposureItem[] items) : IReceivableExposureSource
    {
        public Task<IReadOnlyList<CreditExposureItem>> ExposureAsync(Guid companyId, Guid customerId, Guid excludeDocumentId, CancellationToken ct) => Task.FromResult<IReadOnlyList<CreditExposureItem>>(items);
    }
    private sealed class Sink : ICreditLimitWarningSink
    {
        public List<CreditLimitWarning> Warnings { get; } = [];
        public Task RecordAsync(CreditLimitWarning w, CancellationToken ct) { Warnings.Add(w); return Task.CompletedTask; }
    }

    private async Task<Guid> NewCustomer(string code, decimal? limit)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'c', true, 1, 1, '{Admin.Id}', now(), now())");
        Ok(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(id, PartyRoleKind.Customer, PartyPaymentMode.Credit, 30, limit, null, null)));
        return id;
    }

    private CommercialDocumentService With(ICreditLimitCheck seam) =>
        new(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, Skeleton, Pricing, Tax, null, null, seam);

    [PostgresFact]
    public async Task Warn_only_records_an_exceeded_warning_and_the_document_still_approves()
    {
        await PrepareSkeleton();
        var sink = new Sink();
        SDocs = With(new ReceivableCreditLimitCheck(new Source(new CreditExposureItem(Guid.NewGuid(), CommercialStatus.Approved, "JOD", 4m)), sink));
        var customer = await NewCustomer("RCL1", 5m);
        var s = await Submitted(SalesDocumentTypes.SalesInvoice, [2m], party: customer);
        Assert.Equal(CommercialStatus.Approved, Ok(await SDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision)).Status);
        var w = Assert.Single(sink.Warnings);
        Assert.Equal(CreditLimitStatus.Exceeded, w.Decision.Status);
        Assert.Equal(CreditLimitPolicy.WarnOnly, w.Policy);
    }

    [PostgresFact]
    public async Task Within_the_limit_records_nothing()
    {
        await PrepareSkeleton();
        var sink = new Sink();
        SDocs = With(new ReceivableCreditLimitCheck(new Source(), sink));
        var customer = await NewCustomer("RCL2", 1_000_000m);
        var s = await Submitted(SalesDocumentTypes.SalesInvoice, [2m], party: customer);
        Ok(await SDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        Assert.Empty(sink.Warnings);
    }

    [PostgresFact]
    public async Task Explicit_refuse_policy_aborts_the_approval_and_the_document_stays_submitted()
    {
        await PrepareSkeleton();
        SDocs = With(new ReceivableCreditLimitCheck(new Source(), new Sink(), CreditLimitPolicy.Refuse));
        var customer = await NewCustomer("RCL3", 0m);
        var s = await Submitted(SalesDocumentTypes.SalesInvoice, [2m], party: customer);
        await Assert.ThrowsAsync<CreditLimitExceededException>(() => SDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        Assert.Equal(CommercialStatus.Submitted, (await SDocs.GetAsync(Company.Id, s.Id))!.Status);
    }
}
