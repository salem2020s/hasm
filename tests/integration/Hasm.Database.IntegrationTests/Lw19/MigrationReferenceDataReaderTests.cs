using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DataMigration.Reader;
using Hasm.Infrastructure.Inventory;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using It = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M19 M-A: the reference-data reader of the M2b analysis returns the codes exactly as stored, resolves the item inventory account from the CURRENT inventory accounting version (group mapping first, company default as fallback,
/// null when unconfigured), writes nothing and never reads another company's database. Every assertion is exact (intake review M-3).
/// </summary>
public class MigrationReferenceDataReaderTests : CommercialAccountingTestBase
{
    [PostgresFact]
    public async Task Codes_are_exact_the_item_account_follows_the_current_inventory_version_and_nothing_is_written()
    {
        await PrepareCa();
        await NewItemAndUnit("RDR1");   // will get a group mapping
        await NewItemAndUnit("RDR3");   // no group mapping: falls back to the company default
        var asset = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '1301'");
        var liability = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '2101'");
        var issue = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '5101'");
        var group1 = await Sql<Guid>($"SELECT {It.GroupId} FROM {It.Table} WHERE {It.Code} = 'RDR1'");
        var inv = new InventoryAccountingService(Resolver, Transactions, Clock);
        Assert.True((await inv.SaveAsync(Admin.Id, Company.Id, 1, new InventoryAccountingInput(asset, liability, issue, [new InventoryAccountingGroupInput(group1, Asset2)], null))).IsOk);   // version 2: group mapping for RDR1 only

        var defaultCode = await Sql<string>($"SELECT a.{A.Code} FROM {A.Table} a WHERE a.{A.Id} = '{asset}'");
        var mappedCode = await Sql<string>($"SELECT a.{A.Code} FROM {A.Table} a WHERE a.{A.Id} = '{Asset2}'");
        Assert.Equal("1301", defaultCode);
        Assert.Equal("1203", mappedCode);

        var auditBefore = await Count(CompanySchema.BusinessAudit.Table);
        var refs = await new MigrationReferenceDataReader(Resolver).ReadAsync(Company.Id);

        Assert.Contains("1201", refs.Accounts);
        Assert.Contains("5101", refs.Accounts);
        Assert.DoesNotContain("1201 ", refs.Accounts);                 // exact: no trimming
        Assert.Contains("PCS-RDR1", refs.Units);
        Assert.Contains("C1", refs.Parties) ;
        Assert.NotEmpty(refs.Branches); Assert.NotEmpty(refs.Warehouses);
        Assert.Equal("1203", refs.ItemInventoryAccount["RDR1"]);       // group mapping of the current version
        Assert.Equal("1301", refs.ItemInventoryAccount["RDR3"]);       // company default fallback
        Assert.Equal(auditBefore, await Count(CompanySchema.BusinessAudit.Table));
    }

    [PostgresFact]
    public async Task An_unconfigured_company_has_no_item_inventory_account()
    {
        await PrepareCa(inventoryAccounting: false);
        await NewItemAndUnit("RDR2");
        var refs = await new MigrationReferenceDataReader(Resolver).ReadAsync(Company.Id);
        Assert.Null(refs.ItemInventoryAccount["RDR2"]);                 // nothing is invented: no configuration, no account
    }

    [PostgresFact]
    public async Task A_second_company_is_read_from_its_own_database_only()
    {
        await PrepareCa();
        await NewItemAndUnit("RDRA");
        var b = await ReadyCompany();
        var resolverB = SinglePrincipalResolver(b);
        var txB = new CompanyAuditedTransactions(resolverB, Audit, Clock);
        var invB = new CompanyInventoryService(resolverB, txB, Clock);
        var unitB = Ok(await invB.CreateUnitAsync(Admin.Id, b.Id, new UnitInput("PCS-B", "وحدة", "Piece", 0)));
        var groupB = Ok(await invB.CreateGroupAsync(Admin.Id, b.Id, new ItemGroupInput("GB", "مجموعة", "Group", null, 1)));
        Ok(await invB.CreateItemAsync(Admin.Id, b.Id, new ItemInput("RDRB", "صنف", "Item", 1, groupB.Id, unitB.Id, null, null, false, false, false, null, [])));

        var refsA = await new MigrationReferenceDataReader(Resolver).ReadAsync(Company.Id);
        var refsB = await new MigrationReferenceDataReader(resolverB).ReadAsync(b.Id);

        Assert.True(refsA.ItemInventoryAccount.ContainsKey("RDRA"));
        Assert.False(refsA.ItemInventoryAccount.ContainsKey("RDRB"));
        Assert.DoesNotContain("PCS-B", refsA.Units);
        Assert.True(refsB.ItemInventoryAccount.ContainsKey("RDRB"));
        Assert.False(refsB.ItemInventoryAccount.ContainsKey("RDRA"));
        Assert.DoesNotContain("PCS-RDRA", refsB.Units);
        Assert.Contains("PCS-B", refsB.Units);
        Assert.Null(refsB.ItemInventoryAccount["RDRB"]);                // company B has no inventory accounting version
    }
}
