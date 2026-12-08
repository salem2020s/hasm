using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S3a (plan section 6, CQ-3, CQ-5, CQ-6, T7; CT10, CT11, CT30), behind the per-company gate, against real PostgreSQL (disposable cluster only): no outflow of expired stock (issue or transfer, lot or serial), expired = the LATER of the effective date and the
/// posting date on or after the expiry date, no override, and a receipt whose expiry date is not after the receipt date is refused. A refusal writes nothing. The fake clock stands at 2026-11-09.
/// </summary>
public class TrackedExpiryTests : StockPostingTestBase
{
    private ItemView LotExp = null!, SerExp = null!;

    private async Task Prepare()
    {
        await PreparePosting();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        async Task<ItemView> Make(string code, bool lot, bool serial) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Fifo.GroupId, Pcs.Id, null, null, lot, serial, true, null, [])));
        LotExp = await Make("XLOT", true, false);
        SerExp = await Make("XSER", false, true);
    }

    private static StockTrackingInput Lt(string code, decimal q, string? exp) => new(code, q, exp, null, null);
    private static StockTrackingInput Sr(string serial, string? exp) => new(null, null, exp, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);
    private async Task<long> Entries() => await Rows(TE.Table);

    [PostgresFact]
    public async Task CT10_an_issue_or_transfer_of_an_expired_lot_is_refused_by_its_effective_date_and_nothing_is_written_while_an_unexpired_lot_leaves()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 10, Lt("OLD", 6, "2026-11-12"), Lt("NEW", 4, "2027-06-01")))), Amounts(100m)));
        var before = (await Entries(), await Rows(SP.Table), await Sql<decimal>($"SELECT coalesce(sum({TB.Quantity}),0) FROM {TB.Table}"));
        // the day before the expiry date is still valid; the expiry date itself is expired (on or after)
        Ok(await Post(await Approved(Issue(W1, "2026-11-11", TL_(LotExp, 1, Lt("OLD", 1, null))))));
        before = (await Entries(), await Rows(SP.Table), await Sql<decimal>($"SELECT coalesce(sum({TB.Quantity}),0) FROM {TB.Table}"));
        Fails(await Post(await Approved(Issue(W1, "2026-11-12", TL_(LotExp, 1, Lt("OLD", 1, null))))), ConfigStatus.Conflict, "lot_expired");
        Fails(await Post(await Approved(Issue(W1, "2026-11-15", TL_(LotExp, 1, Lt("OLD", 1, null))))), ConfigStatus.Conflict, "lot_expired");
        Fails(await Post(await Approved(Transfer(W1, W2, "2026-11-15", TL_(LotExp, 1, Lt("OLD", 1, null))))), ConfigStatus.Conflict, "lot_expired");
        Assert.Equal(before, (await Entries(), await Rows(SP.Table), await Sql<decimal>($"SELECT coalesce(sum({TB.Quantity}),0) FROM {TB.Table}")));
        // the unexpired lot of the same item still leaves, issue and transfer
        Ok(await Post(await Approved(Issue(W1, "2026-11-15", TL_(LotExp, 1, Lt("NEW", 1, null))))));
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-11-15", TL_(LotExp, 1, Lt("NEW", 1, null))))));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task CT30_a_document_dated_before_the_expiry_but_posted_after_it_is_refused_because_the_later_of_the_two_dates_counts()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 5, Lt("SOON", 5, "2026-12-01")))), Amounts(50m)));
        var issue = await Approved(Issue(W1, "2026-11-20", TL_(LotExp, 1, Lt("SOON", 1, null))));       // dated before the expiry date
        Clock.Advance(TimeSpan.FromDays(30));                                                                    // posted on 2026-12-09
        var entries = await Entries();
        Fails(await Post(issue), ConfigStatus.Conflict, "lot_expired");
        Assert.Equal(entries, await Entries());
        Assert.Equal(5m, await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table}"));
    }

    [PostgresFact]
    public async Task CT11_an_expired_serial_cannot_be_issued_or_transferred_and_stays_where_it_is()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(SerExp, 2, Sr("S-1", "2026-12-01"), Sr("S-2", "2027-06-01")))), Amounts(200m)));
        Fails(await Post(await Approved(Issue(W1, "2026-12-01", TL_(SerExp, 1, Sr("S-1", null))))), ConfigStatus.Conflict, "serial_expired");
        Fails(await Post(await Approved(Transfer(W1, W2, "2026-12-05", TL_(SerExp, 1, Sr("S-1", null))))), ConfigStatus.Conflict, "serial_expired");
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {SER.Table} WHERE {SER.State} = 1 AND {SER.WarehouseId} = '{W1.Id}'"));
        Ok(await Post(await Approved(Issue(W1, "2026-12-05", TL_(SerExp, 1, Sr("S-2", null))))));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task CQ6_a_receipt_whose_expiry_date_is_not_after_the_receipt_date_is_refused_for_lots_and_serials_and_writes_nothing()
    {
        await Prepare();
        var registers = (await Rows(LOT.Table), await Rows(SER.Table), await Entries());
        Fails(await Post(await Approved(Receipt(W1, "2026-12-01", TL_(LotExp, 3, Lt("E1", 3, "2026-12-01")))), Amounts(30m)), ConfigStatus.Conflict, "receipt_expired");   // equal to the receipt date
        Fails(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 3, Lt("E2", 3, "2026-11-09")))), Amounts(30m)), ConfigStatus.Conflict, "receipt_expired");   // equal to the posting date (the later date counts)
        Fails(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(SerExp, 1, Sr("E3", "2026-01-01")))), Amounts(10m)), ConfigStatus.Conflict, "receipt_expired");
        Assert.Equal(registers, (await Rows(LOT.Table), await Rows(SER.Table), await Entries()));
        Ok(await Post(await Approved(Receipt(W1, "2026-11-30", TL_(LotExp, 3, Lt("E4", 3, "2026-12-01")))), Amounts(30m)));                                             // one day after both dates
    }

    [Fact]
    public void The_derived_state_is_valid_expiring_soon_or_expired_and_the_later_of_the_two_dates_decides()
    {
        var op = TrackingExpiry.OperativeDate(new DateOnly(2026, 11, 20), new DateTime(2026, 12, 9, 1, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new DateOnly(2026, 12, 9), op);
        Assert.Equal(new DateOnly(2026, 12, 20), TrackingExpiry.OperativeDate(new DateOnly(2026, 12, 20), new DateTime(2026, 12, 9, 1, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(TrackingExpiryState.Valid, TrackingExpiry.StateOf(null, op, 30));
        Assert.Equal(TrackingExpiryState.Expired, TrackingExpiry.StateOf(new DateOnly(2026, 12, 9), op, 30));
        Assert.Equal(TrackingExpiryState.ExpiringSoon, TrackingExpiry.StateOf(new DateOnly(2026, 12, 10), op, 30));
        Assert.Equal(TrackingExpiryState.ExpiringSoon, TrackingExpiry.StateOf(new DateOnly(2027, 1, 8), op, 30));
        Assert.Equal(TrackingExpiryState.Valid, TrackingExpiry.StateOf(new DateOnly(2027, 1, 9), op, 30));
        Assert.Equal(TrackingExpiryState.Valid, TrackingExpiry.StateOf(new DateOnly(2026, 12, 10), op, 0));
    }
}
