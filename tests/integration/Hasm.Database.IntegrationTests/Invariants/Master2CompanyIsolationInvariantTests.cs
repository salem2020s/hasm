using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Sales.Returns;
using Hasm.Infrastructure.Taxes;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-QA-01 LOCAL EVIDENCE (real PostgreSQL, two REAL companies with their own databases, the real sales skeleton registry in both): the new MASTER-02 sales adapters (Master2QuotationReader, Master2SalesDraftAdapter, MasterSalesFulfilmentService over the Cloud reader adapter,
/// SalesReturnFactsLoader) answer company A's questions about company B's ids (and B's about A's) with the SAME answer as an unknown id (null, NotFound, an empty source): neither content nor existence is revealed, and no row of either company is written. A positive control per adapter proves
/// the answers are not null merely because the fixture is broken. The other new adapters are isolated in their own PostgreSQL classes (recurring: Master2RecurringRestartIsolationPgTests; designs: Master2ReportDesignerAuthorizationPgTests; FX rates: Master2FxRateCompositionPgTests;
/// clearing register: Master2GrniClearingCompositionPgTests G05; reservations: Master2ReservationAvailabilityPgTests A06) because those compositions need different fixture bases; this class does not repeat them.
/// </summary>
public class Master2CompanyIsolationInvariantTests : SalesSkeletonBase
{
    private sealed record Side(CompanyRecord Record, Guid Branch, Guid Party, Guid Item, Guid Unit, CommercialDocumentService Docs, DocumentLinkService Links)
    {
        public Guid CompanyId => Record.Id;
    }

    private async Task<Side> CompanyB()
    {
        var b = await ReadyCompany();
        var resolverB = SinglePrincipalResolver(b);
        var txB = new CompanyAuditedTransactions(resolverB, Audit, Clock);
        var docsB = new CommercialDocumentService(resolverB, txB, Clock, Skeleton, new PricingConfigService(resolverB, txB, Clock), new TaxConfigService(resolverB, txB, Clock));
        var linksB = new DocumentLinkService(resolverB, txB, Clock, Skeleton);
        var invB = new CompanyInventoryService(resolverB, txB, Clock);
        var rolesB = new PartyRoleService(resolverB, txB, Clock);
        var branch = Guid.NewGuid(); var party = Guid.NewGuid();
        await Sql($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{branch}', 'BB', 'BB', true, false, 1, 1, now(), now())", b);
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{party}', 'C1', 'p', true, 1, 1, '{Admin.Id}', now(), now())", b);
        Ok(await rolesB.CreateRoleAsync(Admin.Id, b.Id, new PartyRoleInput(party, PartyRoleKind.Customer, PartyPaymentMode.Cash, null, null, null, null)));
        var unit = Ok(await invB.CreateUnitAsync(Admin.Id, b.Id, new UnitInput("PCS", "وحدة", "Piece", 0)));
        var group = Ok(await invB.CreateGroupAsync(Admin.Id, b.Id, new ItemGroupInput("G1", "مجموعة", "Group", null, 1)));
        var item = Ok(await invB.CreateItemAsync(Admin.Id, b.Id, new ItemInput("I1", "صنف", "Item", 1, group.Id, unit.Id, null, null, false, false, false, null, [])));
        return new(b, branch, party, item.Id, unit.Id, docsB, linksB);
    }

    private Task<ConfigResult<CommercialDocumentView>> Draft(Side s, string type, string key) =>
        s.Docs.CreateAsync(Admin.Id, s.CompanyId, new CommercialDocumentInput(type, s.Branch, s.Party, "jod", Day, 1, null, key, [new(s.Item, s.Unit, 2m, null)]));

    [PostgresFact]
    public async Task Q01_the_quotation_reader_answers_a_foreign_company_id_exactly_like_an_unknown_id_and_still_reads_its_own()
    {
        await PrepareSkeleton();
        var quotationA = await Approved(SalesDocumentTypes.Quotation, [2m]);
        var b = await CompanyB();
        var quotationB = Ok(await Draft(b, SalesDocumentTypes.Quotation, "iso-q-b-000001"));
        var docsA = await DocCount();
        Master2QuotationReader ReaderFor(Guid company, Guid branch) => new((c, id, ct) => (company == Company.Id ? SDocs : b.Docs).GetAsync(c, id, ct), Master2QuotationBranchScope.Only([branch]));

        var readerA = ReaderFor(Company.Id, Branch); var readerB = ReaderFor(b.CompanyId, b.Branch);
        Assert.NotNull(await readerA.ReadAsync(Company.Id, quotationA.Id));                 // positive controls
        Assert.NotNull(await readerB.ReadAsync(b.CompanyId, quotationB.Id));
        Assert.Null(await readerA.ReadAsync(Company.Id, quotationB.Id));                    // B's id inside A: not found
        Assert.Null(await readerB.ReadAsync(b.CompanyId, quotationA.Id));
        Assert.Null(await readerA.ReadAsync(b.CompanyId, quotationB.Id));                   // B's own id asked in B's company with A's branch scope: out of branch, same answer
        Assert.Null(await readerA.ReadAsync(Company.Id, Guid.NewGuid()));                   // an unknown id answers identically
        Assert.Equal(docsA, await DocCount());
    }

    [PostgresFact]
    public async Task Q02_the_fulfilment_service_and_the_return_loader_reveal_nothing_about_the_other_companys_orders_and_invoices()
    {
        await PrepareSkeleton();
        var orderA = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var invoiceA = await Approved(SalesDocumentTypes.SalesInvoice, [4m]);
        var b = await CompanyB();
        var orderB = Ok(await Draft(b, SalesDocumentTypes.SalesOrder, "iso-o-b-000001"));
        var fulfilA = new MasterSalesFulfilmentService(new SalesFulfilmentReaderAdapter(SDocs, SLinks));
        var fulfilB = new MasterSalesFulfilmentService(new SalesFulfilmentReaderAdapter(b.Docs, b.Links));
        Assert.True((await fulfilA.ProgressAsync(Company.Id, orderA.Id, SalesBranchScope.Only([Branch]))).IsOk);              // positive controls
        Assert.True((await fulfilB.ProgressAsync(b.CompanyId, orderB.Id, SalesBranchScope.Only([b.Branch]))).IsOk);
        var notFound = (ConfigStatus.NotFound, MasterSalesFulfilmentService.NotFound);
        foreach (var r in new[]
        {
            await fulfilA.ProgressAsync(Company.Id, orderB.Id, SalesBranchScope.Only([Branch, b.Branch])),   // B's order through A, even with B's branch in the scope
            await fulfilB.ProgressAsync(b.CompanyId, orderA.Id, SalesBranchScope.Only([Branch, b.Branch])),
            await fulfilA.ProgressAsync(Company.Id, Guid.NewGuid(), SalesBranchScope.Only([Branch])),               // unknown
        }) Assert.Equal(notFound, (r.Status, r.Code));

        // the return facts loader: a foreign or unknown document is an EMPTY source (no original), indistinguishable from each other
        var loaderA = new SalesReturnFactsLoader(SDocs, SLinks, Resolver);
        var own = await loaderA.LoadAsync(Company.Id, invoiceA.Id, 1, 3);
        Assert.NotNull(own!.ReadOriginal(Company.Id, invoiceA.Id, 1));
        var foreign = await loaderA.LoadAsync(b.CompanyId, invoiceA.Id, 1, 3);                // A's invoice id asked inside B
        var unknown = await loaderA.LoadAsync(Company.Id, Guid.NewGuid(), 1, 3);
        Assert.Null(foreign!.ReadOriginal(b.CompanyId, invoiceA.Id, 1));
        Assert.Null(unknown!.ReadOriginal(Company.Id, Guid.NewGuid(), 1));
        Assert.Null(own.ReadOriginal(b.CompanyId, invoiceA.Id, 1));                           // a source loaded for A answers nothing for B
    }

    [PostgresFact]
    public async Task Q03_the_sales_draft_adapter_writes_only_into_the_company_it_is_given_and_a_foreign_branch_or_party_creates_nothing()
    {
        await PrepareSkeleton();
        var b = await CompanyB();
        var adapter = new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs));
        var docsA = await DocCount(); var docsB = await Count(b.Record, CompanySchema.CommercialDocument.Table);
        // B's branch and party inside A's company: validation refusal, nothing created in either company
        var foreignInput = new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, b.Branch, b.Party, "jod", Day, 1, null, "iso-d-000001", [new(Item, Unit, 1m, null)]);
        var refused = await adapter.CreateDraftAsync(Admin.Id, Company.Id, foreignInput);
        Assert.False(refused.IsOk);
        Assert.Equal(ConfigStatus.Invalid, refused.Status);
        // A's own identifiers create exactly one draft in A and none in B
        var own = await adapter.CreateDraftAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "iso-d-000002", [new(Item, Unit, 1m, null)]));
        Assert.True(own.IsOk, own.Code);
        Assert.Equal(docsA + 1, await DocCount());
        Assert.Equal(docsB, await Count(b.Record, CompanySchema.CommercialDocument.Table));
        // an empty company or actor is refused before any call
        Assert.Equal(Master2SalesDraftAdapter.ScopeInvalid, (await adapter.CreateDraftAsync(Admin.Id, Guid.Empty, foreignInput)).Code);
        Assert.Equal(Master2SalesDraftAdapter.ScopeInvalid, (await adapter.CreateDraftAsync(Guid.Empty, Company.Id, foreignInput)).Code);
        Assert.Equal(docsA + 1, await DocCount());
    }

}
