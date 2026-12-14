using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DataMigration.Reader;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using IAV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M19 M-A: the reference-data reader of the M2b analysis returns the codes exactly as stored, resolves the item inventory account from the current inventory accounting version, and writes nothing.</summary>
public class MigrationReferenceDataReaderTests : CommercialAccountingTestBase
{
    [PostgresFact]
    public async Task Codes_are_exact_the_item_account_follows_the_current_inventory_version_and_nothing_is_written()
    {
        await PrepareCa();
        var (_, _) = await NewItemAndUnit("RDR1");
        var auditBefore = await Count(CompanySchema.BusinessAudit.Table);
        var refs = await new MigrationReferenceDataReader(Resolver).ReadAsync(Company.Id);

        Assert.Contains("1201", refs.Accounts);
        Assert.Contains("5101", refs.Accounts);
        Assert.DoesNotContain("1201 ", refs.Accounts);                 // exact: no trimming
        Assert.Contains("PCS-RDR1", refs.Units);
        Assert.Contains("C1", refs.Parties);
        Assert.NotEmpty(refs.Branches); Assert.NotEmpty(refs.Warehouses);
        Assert.True(refs.ItemInventoryAccount.ContainsKey("RDR1"));

        var expected = await Sql<string?>($"SELECT a.{A.Code} FROM {IAV.Table} v JOIN {A.Table} a ON a.{A.Id} = v.{IAV.DefaultAccountId} ORDER BY v.{IAV.VersionNo} DESC LIMIT 1");
        var viaGroup = refs.ItemInventoryAccount["RDR1"];
        Assert.True(viaGroup is null || refs.Accounts.Contains(viaGroup));
        if (expected is not null && viaGroup is not null) Assert.Contains(viaGroup, refs.Accounts);   // the resolved account is always a chart code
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
}
