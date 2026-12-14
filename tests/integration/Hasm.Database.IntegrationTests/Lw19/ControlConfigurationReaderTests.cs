using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.DataMigration.Reader;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Receivables;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M19 M-A: the read-only snapshot reader of the M2b control-account analysis reads EXISTING company tables (party roles, commercial accounting mapping versions, inventory accounting versions) as chart CODES,
/// marks the highest mapping and inventory version as current, takes "receivable-creating" only from the allocation allow-list, and writes nothing (no audit row, no row count change). Disposable cluster only.
/// </summary>
public class ControlConfigurationReaderTests : CommercialAccountingTestBase
{
    private async Task<Guid> PartyWithRole(string code, PartyRoleKind kind, Guid? controlAccount)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'p', true, 1, 1, '{Admin.Id}', now(), now())");
        V(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(id, kind, PartyPaymentMode.Cash, null, null, controlAccount, null)));
        return id;
    }

    [PostgresFact]
    public async Task The_snapshot_has_codes_for_roles_mapping_and_inventory_versions_marks_current_and_writes_nothing()
    {
        await PrepareCa();
        await PartyWithRole("CUST1", PartyRoleKind.Customer, Receivable);
        await PartyWithRole("CUST2", PartyRoleKind.Customer, null);
        await Approved(Line(receivable: Receivable));
        await Approved(Line(receivable: Asset2));                       // second version: the highest number is current
        var auditBefore = await Count(CompanySchema.BusinessAudit.Table);
        var rolesBefore = await Count(CompanySchema.PartyRole.Table);

        var allow = new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification> { [T] = new(AllocationDirection.Receivable, "test basis") });
        var snap = await new ControlConfigurationReader(Resolver, allow).ReadAsync(Company.Id);

        Assert.Equal(["C1", "CUST1", "CUST2"], snap.PartyRoles.Select(r => r.PartyCode).Order(StringComparer.Ordinal));   // C1: the fixture's own customer, no control account
        Assert.Equal("1201", snap.PartyRoles.Single(r => r.PartyCode == "CUST1").ControlAccountCode);
        Assert.Null(snap.PartyRoles.Single(r => r.PartyCode == "CUST2").ControlAccountCode);
        Assert.All(snap.PartyRoles, r => { Assert.Equal(ControlPartyRole.Customer, r.Role); Assert.True(r.IsActive); });

        Assert.Equal([1L, 2L], snap.MappingVersions.Select(m => m.Version));
        Assert.Equal([false, true], snap.MappingVersions.Select(m => m.IsCurrent));
        Assert.Equal("1201", snap.MappingVersions[0].Lines.Single().ReceivableAccountCode);
        Assert.Equal("1203", snap.MappingVersions[1].Lines.Single().ReceivableAccountCode);
        Assert.All(snap.MappingVersions.SelectMany(m => m.Lines), l => Assert.True(l.CreatesCustomerReceivable));

        var inv = Assert.Single(snap.InventoryVersions);
        Assert.True(inv.IsCurrent);
        Assert.Equal("5101", inv.IssueCounterAccountCode);
        Assert.Null(inv.CommercialIssueCounterAccountCode);
        Assert.Empty(snap.ChequePolicies);

        Assert.Equal(auditBefore, await Count(CompanySchema.BusinessAudit.Table));   // no audit row
        Assert.Equal(rolesBefore, await Count(CompanySchema.PartyRole.Table));
    }

    [PostgresFact]
    public async Task A_document_type_that_is_not_on_the_allow_list_is_not_receivable_creating_and_an_empty_company_gives_an_empty_snapshot()
    {
        await PrepareCa(inventoryAccounting: false);
        var empty = await new ControlConfigurationReader(Resolver, NoAllocatableDocumentTypes.Instance).ReadAsync(Company.Id);
        Assert.Null(Assert.Single(empty.PartyRoles).ControlAccountCode);   // the fixture's customer C1 only; nothing else is seeded
        Assert.Empty(empty.MappingVersions); Assert.Empty(empty.InventoryVersions); Assert.Empty(empty.ChequePolicies);

        await Approved(Line());
        var snap = await new ControlConfigurationReader(Resolver, NoAllocatableDocumentTypes.Instance).ReadAsync(Company.Id);
        Assert.False(Assert.Single(Assert.Single(snap.MappingVersions).Lines).CreatesCustomerReceivable);   // fail closed: no candidate for the receivable set
        var credit = new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification> { [T] = new(AllocationDirection.Receivable, "credit", MaySource: true) });
        var snap2 = await new ControlConfigurationReader(Resolver, credit).ReadAsync(Company.Id);
        Assert.False(snap2.MappingVersions.Single().Lines.Single().CreatesCustomerReceivable);              // a credit-source type creates no receivable
    }

    [PostgresFact]
    public async Task The_reader_feeds_the_classifier_and_a_reading_never_changes_the_next_reading()
    {
        await PrepareCa();
        await PartyWithRole("CUST1", PartyRoleKind.Customer, Receivable);
        await Approved(Line(receivable: Receivable));
        var allow = new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification> { [T] = new(AllocationDirection.Receivable, "test basis") });
        var reader = new ControlConfigurationReader(Resolver, allow);
        var a = await reader.ReadAsync(Company.Id);
        var b = await reader.ReadAsync(Company.Id);
        var ca = ControlAccountClassifier.Build(a, new Dictionary<string, string?>());
        var cb = ControlAccountClassifier.Build(b, new Dictionary<string, string?>());
        Assert.Equal(ca.Get("1201").Status, cb.Get("1201").Status);
        Assert.Equal(ControlAccountStatus.Classified, ca.Get("1201").Status);
    }
}
