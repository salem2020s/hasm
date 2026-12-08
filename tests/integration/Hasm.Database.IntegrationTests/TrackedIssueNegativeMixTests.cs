using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.8C S2d, D-479 (6), review of PR 606 (M-1): MUTATION NOTE: the guard in StockPosting.cs is defense in depth; removing it alone, and even also giving the negative branch the engine opt-in, still leaves this test green because the negative-stock plan locks positions without the opt-in (a third layer). A document that mixes a tracked line with an untracked line carrying an APPROVED negative-stock exception fails closed, nothing written.</summary>
public class TrackedIssueNegativeMixTests : NegativeStockTestBase
{
    [PostgresFact]
    public async Task A_tracked_line_with_an_approved_negative_stock_exception_on_another_line_is_refused_fail_closed_and_nothing_is_written()
    {
        await PrepareNegative();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        var lot = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("MIXLOT", null, "MIXLOT", 1, Avg.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", new StockLineInput(lot.Id, Pcs.Id, 5, null, [new StockTrackingInput("L1", 5, null, null, null)]))), Amounts(50m)));
        await ReceiveDoc(Avg, 3m, 15m, "2026-03-10");
        var doc = await Approved(Issue(W1, "2026-03-12", L(Avg, Pcs, 10m), new StockLineInput(lot.Id, Pcs.Id, 2, null, [new StockTrackingInput("L1", 2, null, null, null)])));
        Ok(await NegMgmt.ApproveAsync(Excepter.Id, Company.Id, doc.Id, doc.Revision, Why()));
        var before = (await Sql<long>($"SELECT count(*) FROM {SP.Table}"), await Sql<long>($"SELECT count(*) FROM {TE.Table}"), await NegCounts());
        Fails(await Post(doc), ConfigStatus.Conflict, "tracked_item_not_supported_yet");
        Assert.Equal(before, (await Sql<long>($"SELECT count(*) FROM {SP.Table}"), await Sql<long>($"SELECT count(*) FROM {TE.Table}"), await NegCounts()));
        Assert.Equal(5m, (await Pos(lot)).Quantity);
        Assert.Equal(3m, (await Pos(Avg)).Quantity);
    }
}
