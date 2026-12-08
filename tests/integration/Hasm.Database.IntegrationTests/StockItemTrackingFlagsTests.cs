using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Backend contract addendum (issue 628, D-521; no migration): the server-owned tracking flags isLot, isSerial, hasExpiry on the stock-document and stocktake item picker (<see cref="StockItemRef"/>) and on every
/// stock-document and stocktake line, readable under the stock-document or stocktake permission alone (no inventory-master permission), company scoped. Disposable cluster only.
/// </summary>
public class StockItemTrackingFlagsTests : StocktakeTestBase
{
    private ItemView LotI = null!, SerI = null!, ExpI = null!;

    private async Task Prepare_(bool gate)
    {
        await StartApi();
        await PrepareStocktake();
        ItemView Make(string code, bool lot, bool serial, bool expiry) =>
            Ok(Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Apple.GroupId, Pcs.Id, null, null, lot, serial, expiry, null, [])).GetAwaiter().GetResult());
        LotI = Make("FLOT", true, false, false);
        SerI = Make("FSER", false, true, false);
        ExpI = Make("FEXP", false, false, true);
        if (gate) await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
    }

    private static (bool, bool, bool) Flags(StockItemRef i) => (i.IsLot, i.IsSerial, i.HasExpiry);

    [PostgresFact]
    public async Task The_picker_reports_the_flags_of_each_item_and_offers_tracked_items_only_while_the_gate_is_on()
    {
        await Prepare_(false);
        var off = await Docs.SearchItemsAsync(Company.Id, "");
        Assert.Equal((false, false, false), Flags(off.Single(i => i.Code == "APPLE")));
        Assert.DoesNotContain(off, i => i.Code is "FLOT" or "FSER" or "FEXP");                                    // gate OFF: unchanged behaviour
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        var on = await Docs.SearchItemsAsync(Company.Id, "");
        Assert.Equal((false, false, false), Flags(on.Single(i => i.Code == "APPLE")));
        Assert.Equal((true, false, false), Flags(on.Single(i => i.Code == "FLOT")));
        Assert.Equal((false, true, false), Flags(on.Single(i => i.Code == "FSER")));
        Assert.Equal((false, false, true), Flags(on.Single(i => i.Code == "FEXP")));
        Assert.Equal((true, false, false), Flags(on.Single(i => i.Code == "LOT")));
    }

    [PostgresFact]
    public async Task The_flags_are_offered_under_the_document_or_stocktake_permission_without_any_inventory_master_permission()
    {
        await Prepare_(true);
        var (maker, _) = await Member([PermissionCatalog.Codes.StockDocsView, PermissionCatalog.Codes.StockDocsCreate], ScopeKind.Company, null);
        var docs = Ok(await DocMgmt.SearchItemsAsync(maker.Id, Company.Id, "FLOT"));
        Assert.Equal((true, false, false), Flags(docs.Single()));
        var (counter, _) = await Member([PermissionCatalog.Codes.StocktakeView, PermissionCatalog.Codes.StocktakeCreate], ScopeKind.Company, null);
        var take = Ok(await TakeMgmt.SearchItemsAsync(counter.Id, Company.Id, "FSER"));
        Assert.Equal((false, true, false), Flags(take.Single()));
        var (viewer, _) = await Member([PermissionCatalog.Codes.StockDocsView], ScopeKind.Company, null);
        Fails(await DocMgmt.SearchItemsAsync(viewer.Id, Company.Id, "FLOT"), ConfigStatus.Forbidden, "forbidden");   // unchanged: viewing alone opens no item search
        // the serialized shape: camelCase, only the three flags added (no other master field)
        var json = JsonSerializer.Serialize(docs.Single(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(new[] { "code", "hasExpiry", "id", "isLot", "isSerial", "nameAr", "nameEn", "units" }, doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    [PostgresFact]
    public async Task Existing_document_and_stocktake_lines_carry_the_flags_even_when_the_picker_no_longer_offers_the_item()
    {
        await Prepare_(true);
        var plain = await Draft(Receipt(W1, "2026-03-10", L(Apple)));
        Assert.Equal((false, false, false), (plain.Lines[0].IsLot, plain.Lines[0].IsSerial, plain.Lines[0].HasExpiry));
        var tracked = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10",
            new StockLineInput(LotI.Id, Pcs.Id, 5m, null, [new StockTrackingInput("L1", 5m, null, null, null)]),
            new StockLineInput(SerI.Id, Pcs.Id, 2m, null, [new StockTrackingInput(null, null, null, null, "S1"), new StockTrackingInput(null, null, null, null, "S2")]),
            new StockLineInput(ExpI.Id, Pcs.Id, 3m, null, [new StockTrackingInput(null, 3m, "2027-01-31", null, null)]))));
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), false);   // the picker now hides tracked items
        Assert.DoesNotContain(await Docs.SearchItemsAsync(Company.Id, ""), i => i.Code == "FLOT");
        var read = (await Docs.GetAsync(Company.Id, tracked.Id))!;
        Assert.Equal(new[] { (true, false, false), (false, true, false), (false, false, true) }, read.Lines.OrderBy(l => l.LineNo).Select(l => (l.IsLot, l.IsSerial, l.HasExpiry)).ToArray());

        var take = await Draft2(L: [C(Fifo, Pcs, 1m)]);
        Assert.Equal((false, false, false), (take.Lines[0].IsLot, take.Lines[0].IsSerial, take.Lines[0].HasExpiry));
    }

    [PostgresFact]
    public async Task Stocktake_lines_of_lot_serial_and_expiry_items_carry_their_flags_when_counted_per_lot_and_serial()
    {
        await Prepare_(true);
        StocktakeTrackingCountInput Row(string? lot, string? serial, string? exp, decimal q) => new(null, null, lot, serial, null, exp, q);
        StocktakeLineInput Line(ItemView item, decimal q, StocktakeTrackingCountInput row) => new(item.Id, Pcs.Id, q, null, [row]);
        var take = Ok(await Takes.CreateAsync(Admin.Id, Company.Id, Head(W1, CountDate,
            Line(LotI, 2m, Row("N1", null, null, 2m)), Line(SerI, 1m, Row(null, "SN1", null, 1m)), Line(ExpI, 1m, Row("2027-01-31", null, "2027-01-31", 1m)), C(Apple, Pcs, 1m))));
        var byCode = take.Lines.ToDictionary(l => l.ItemCode, l => (l.IsLot, l.IsSerial, l.HasExpiry));
        Assert.Equal((true, false, false), byCode["FLOT"]);
        Assert.Equal((false, true, false), byCode["FSER"]);
        Assert.Equal((false, false, true), byCode["FEXP"]);
        Assert.Equal((false, false, false), byCode["APPLE"]);
        var read = (await Takes.GetAsync(Company.Id, take.Id))!;                                                       // the same flags on a later read
        Assert.Equal(byCode, read.Lines.ToDictionary(l => l.ItemCode, l => (l.IsLot, l.IsSerial, l.HasExpiry)));
    }

    private async Task<StocktakeView> Draft2(StocktakeLineInput[] L) => Ok(await Takes.CreateAsync(Admin.Id, Company.Id, Head(W1, CountDate, L)));

    [PostgresFact]
    public async Task The_flags_never_cross_companies()
    {
        await Prepare_(true);
        var b = await ReadyCompany();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(b.PhysicalDatabaseName), true);
        var adminB = await NewAdminOf(b);
        var resolver = SinglePrincipalResolver(b);                                                                     // registers B's credential; A's is already known to Credentials
        Credentials.Set(Company.Id, new Hasm.Infrastructure.CompanyDatabase.CompanyCredential(Hasm.Infrastructure.CompanyDatabase.CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName), "unused-in-single-principal-tests"));
        var tx = new Hasm.Infrastructure.CompanyDatabase.CompanyAuditedTransactions(resolver, Audit, Clock);
        var invB = new CompanyInventoryService(resolver, tx, Clock);
        var docs = new StockDocumentService(resolver, tx, Clock);
        var unit = Ok(await invB.CreateUnitAsync(adminB.Id, b.Id, new UnitInput("PCS", "قطعة", "Piece", 0)));
        var group = Ok(await invB.CreateGroupAsync(adminB.Id, b.Id, new ItemGroupInput("G", "مجموعة", "Group", null, 1)));
        Ok(await invB.CreateItemAsync(adminB.Id, b.Id, new ItemInput("BONLY", null, "BONLY", 1, group.Id, unit.Id, null, null, false, true, false, null, [])));
        var inB = await docs.SearchItemsAsync(b.Id, "");
        Assert.Equal("BONLY", inB.Single().Code);
        Assert.Equal((false, true, false), Flags(inB.Single()));
        Assert.DoesNotContain(await docs.SearchItemsAsync(Company.Id, ""), i => i.Code == "BONLY");
        Assert.DoesNotContain(inB, i => i.Code == "FLOT");
    }
}
