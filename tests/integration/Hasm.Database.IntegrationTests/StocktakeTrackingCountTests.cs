using Hasm.Infrastructure.Companies;
using System.Net;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using CO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockAdjustment;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using ST = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Stocktake;
using STL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StocktakeLine;
using TC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StocktakeTrackingCount;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared set-up of the S4a suites (Phase 3.8C, CQ-14, D-490, D-491, company migration 0063): a lot item, an expiry-only item and a serial item with stock received through REAL postings (gate ON), and the helpers to count them per lot or serial.
/// </summary>
public abstract class StocktakeTrackingCountTestBase : StockAdjustmentTestBase
{
    protected const string Guard = "P0001";
    protected ItemView LotItem = null!, SerItem = null!, ExpItem = null!, LotAlt = null!;
    protected virtual CompanyDatabaseResolver ServiceResolver => Resolver;

    protected async Task PrepareTracked(bool gateOn = true)
    {
        await PrepareAdjustments();
        LotItem = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TLOT", null, "TLOT", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        ExpItem = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TEXP", null, "TEXP", 1, Fifo.GroupId, Pcs.Id, null, null, false, false, true, null, [])));
        LotAlt = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TALT", null, "TALT", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, false, null, [new ItemUnitInput(Box.Id, 12m)])));
        SerItem = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TSER", null, "TSER", 1, Fifo.GroupId, Pcs.Id, null, null, false, true, false, null, [])));
        if (gateOn) await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        var tx = new CompanyAuditedTransactions(ServiceResolver, Audit, Clock);
        Takes = new StocktakeService(ServiceResolver, tx, Clock);
        Adj = new StockAdjustmentService(ServiceResolver, tx, Cost, Journal, Clock);
    }

    protected async Task ReceiveLots(ItemView item, string date, params (string Lot, decimal Qty, string? Exp)[] lots) =>
        Ok(await Post(await Approved(Receipt(W1, date, new StockLineInput(item.Id, Pcs.Id, lots.Sum(l => l.Qty), null, [.. lots.Select(l => new StockTrackingInput(l.Lot, l.Qty, l.Exp, null, null))]))), Amounts(lots.Sum(l => l.Qty) * 10m)));

    protected async Task ReceiveSerials(ItemView item, string date, params string[] serials) =>
        Ok(await Post(await Approved(Receipt(W1, date, new StockLineInput(item.Id, Pcs.Id, serials.Length, null, [.. serials.Select(s => new StockTrackingInput(null, null, null, null, s))]))), Amounts(serials.Length * 10m)));

    protected static StocktakeTrackingCountInput L(string code, decimal q, string? exp = null, string? mfg = null) => new(null, null, code, null, mfg, exp, q);
    protected static StocktakeTrackingCountInput S(string serial, decimal q, string? exp = null) => new(null, null, null, serial, null, exp, q);
    protected static StocktakeTrackingCountInput LId(Guid id, decimal q) => new(id, null, null, null, null, null, q);
    protected StocktakeLineInput T(ItemView item, decimal? total, string? reason, params StocktakeTrackingCountInput[] rows) => new(item.Id, Pcs.Id, total, reason, rows);

    protected Task<ConfigResult<StocktakeView>> Count(params StocktakeLineInput[] lines) => Takes.CreateAsync(Admin.Id, Company.Id, new StocktakeInput(W1.Id, CountDate, "COUNT", null, lines));

    protected async Task<Guid> LotIdOf(ItemView item, string code) => await Sql<Guid>($"SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.ItemId} = '{item.Id}' AND {LOT.LotCode} = '{code}'");

    /// <summary>A digest of everything cost and accounting: operations, entries, positions, stock postings, journals and tracking entries.</summary>
    protected async Task<string> CostDigest() => string.Join("|", await Task.WhenAll(new[] { CO.Table, CE.Table, CP.Table, SP.Table, JE.Table, TE.Table, SA.Table }.Select(t =>
        Sql<string>($"SELECT '{t}=' || COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));

    protected async Task<(string? State, string? Message)> Owner(params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        return await Run(conn, statements);
    }

    protected static async Task<(string? State, string? Message)> Run(NpgsqlConnection conn, params string[] statements)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    protected Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {TC.Table}");
}

public class StocktakeTrackingCountTests : StocktakeTrackingCountTestBase
{
    [PostgresFact]
    public async Task With_the_gate_OFF_a_tracked_item_is_still_refused_as_before()
    {
        await PrepareTracked(gateOn: false);
        var r = await Count(T(LotItem, null, null));
        Invalid(r, "lines[0].itemId", "tracked_item_not_supported_yet");
        Assert.Equal(0L, await Rows());
    }

    [PostgresFact]
    public async Task A_lot_item_is_counted_per_lot_the_line_is_the_exact_sum_and_the_variance_is_per_lot_and_net_CT14()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        var d = Ok(await Count(T(LotItem, null, "two pieces of A missing, one of B found", L("A", 4m), L("B", 5m))));
        var line = d.Lines.Single();
        Assert.Equal((9m, 9m, 10m, -1m), (line.CountedQuantity!.Value, line.CountedBaseQuantity!.Value, line.BookQuantity, line.Variance!.Value));
        Assert.Equal(["A:4:6:-2", "B:5:4:1"], line.Tracking!.Select(t => $"{t.LotCode}:{t.CountedQuantity:0.##########}:{t.BookQuantity:0.##########}:{t.Variance:0.##########}"));
        Assert.All(line.Tracking!, t => Assert.True(t.Registered && t.LotId is not null));
        Assert.Equal(2L, await Rows());
        // the figure given by the caller must equal the rows EXACTLY; one figure without rows is refused; a row without a quantity is refused
        Invalid(await Count(T(LotItem, 8m, null, L("A", 4m), L("B", 5m))), "lines[0].countedQuantity", "tracking_incomplete");
        Invalid(await Count(T(LotItem, 9m, null)), "lines[0].tracking", "tracking_required");
        Invalid(await Count(T(LotItem, null, null, new StocktakeTrackingCountInput(null, null, "A", null, null, null, null))), "lines[0].tracking[0].countedQuantity", "required");
        Invalid(await Count(T(LotItem, null, null, L("A", 1m), L("a ", 2m))), "lines[0].tracking[1]", "tracking_duplicate");
        Invalid(await Count(T(LotItem, null, null, S("S1", 1m))), "lines[0].tracking[0]", "tracking_kind_mismatch");
        Invalid(await Count(T(LotItem, null, null, new StocktakeTrackingCountInput(Guid.NewGuid(), null, null, null, null, null, 1m))), "lines[0].tracking[0].lotId", "tracking_not_found");
        Invalid(await Count(T(LotItem, null, null, L("A", 1m, exp: "2027-01-01"))), "lines[0].tracking[0]", "lot_attribute_mismatch");
        // a count in a unit that is not the base unit is refused (the rows are base quantities)
        Invalid(await Takes.CreateAsync(Admin.Id, Company.Id, new StocktakeInput(W1.Id, CountDate, null, null, [new StocktakeLineInput(LotAlt.Id, Box.Id, null, null)])), "lines[0].unitId", "tracked_count_base_unit_required");
    }

    [PostgresFact]
    public async Task A_surplus_lot_that_is_not_registered_is_counted_by_code_with_its_dates_and_book_zero()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null));
        var d = Ok(await Count(T(LotItem, null, "found a new lot", L("A", 6m), L("new-1", 2m, mfg: "2026-01-01"))));
        var line = d.Lines.Single();
        Assert.Equal((8m, 6m, 2m), (line.CountedBaseQuantity!.Value, line.BookQuantity, line.Variance!.Value));
        var row = line.Tracking!.Single(t => !t.Registered);
        Assert.Equal(("NEW-1", null, 0m, 2m, "2026-01-01"), (row.LotCode, row.LotId, row.BookQuantity, row.Variance, row.ManufacturingDate));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LOT.Table} WHERE {LOT.ItemId} = '{LotItem.Id}' AND {LOT.LotCode} = 'NEW-1'"));   // nothing registers it here (the register row is the adjustment's, S1b)
        // an expiry item needs the expiry date, and its lot code is that date (CQ-8)
        Invalid(await Count(T(ExpItem, null, null, L("2027-01-01", 1m))), "lines[0].tracking[0].expiryDate", "expiry_date_required");
        Invalid(await Count(T(ExpItem, null, null, L("X", 1m, exp: "2027-01-01"))), "lines[0].tracking[0].lotCode", "lot_attribute_mismatch");
        Assert.Equal(1m, Ok(await Count(T(ExpItem, null, null, L("2027-01-01", 1m, exp: "2027-01-01")))).Lines.Single().CountedBaseQuantity);
        // a lot item takes no expiry date, a serial row carries neither manufacturing date nor, without the expiry flag, an expiry date
        Invalid(await Count(T(LotItem, null, null, L("Z", 1m, exp: "2027-01-01"))), "lines[0].tracking[0].expiryDate", "tracking_not_allowed");
        Invalid(await Count(T(SerItem, null, null, S("X1", 1m, exp: "2027-01-01"))), "lines[0].tracking[0].expiryDate", "tracking_not_allowed");
    }

    [PostgresFact]
    public async Task A_serial_item_is_counted_per_serial_one_or_zero_and_the_net_is_the_number_of_missing_or_found_serials()
    {
        await PrepareTracked();
        await ReceiveSerials(SerItem, "2026-03-10", "S-1", "S-2", "S-3");
        var d = Ok(await Count(T(SerItem, null, "S-2 not found", S("S-1", 1m), S("S-2", 0m), S("S-3", 1m), S("S-9", 1m))));
        var line = d.Lines.Single();
        Assert.Equal((3m, 3m, 0m), (line.CountedBaseQuantity!.Value, line.BookQuantity, line.Variance!.Value));
        Assert.Equal(["S-1:1:1", "S-2:0:1", "S-3:1:1", "S-9:1:0"], line.Tracking!.OrderBy(t => t.Serial).Select(t => $"{t.Serial}:{t.CountedQuantity:0.##########}:{t.BookQuantity:0.##########}"));
        Invalid(await Count(T(SerItem, null, null, S("S-1", 2m))), "lines[0].tracking[0].countedQuantity", "serial_quantity_not_whole");
        Invalid(await Count(T(SerItem, null, null, L("S-1", 1m))), "lines[0].tracking[0]", "tracking_kind_mismatch");
    }

    [PostgresFact]
    public async Task Submit_needs_every_lot_with_stock_named_and_a_reason_for_every_variance_even_when_the_net_is_zero()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        var partial = Ok(await Count(T(LotItem, null, "x", L("A", 10m))));                                  // B holds stock but is not counted: never silently zero
        var r = await Takes.SubmitAsync(Admin.Id, Company.Id, partial.Id, partial.Revision);
        Invalid(r, "lines[0].tracking", "tracked_count_incomplete");
        Assert.Equal(1, (await Takes.GetAsync(Company.Id, partial.Id))!.Status);
        // a lot may be counted zero explicitly; a net of zero with per-lot differences still needs its reason
        var swap = Ok(await Count(T(LotItem, null, null, L("A", 7m), L("B", 3m))));
        Invalid(await Takes.SubmitAsync(Admin.Id, Company.Id, swap.Id, swap.Revision), "lines[0].reason", "required_for_variance");
        var swapped = Ok(await Takes.UpdateAsync(Admin.Id, Company.Id, swap.Id, swap.Revision, new StocktakeInput(W1.Id, CountDate, "COUNT", null, [T(LotItem, null, "moved a piece from B to A", L("A", 7m), L("B", 3m))])));
        var submitted = Ok(await Takes.SubmitAsync(Admin.Id, Company.Id, swapped.Id, swapped.Revision));
        var line = submitted.Lines.Single();
        Assert.Equal((0m, 2), (line.Variance!.Value, line.Tracking!.Count));
        // a draft save replaces the rows with the lines; a submitted sheet cannot change
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {TC.Table} WHERE {TC.StocktakeId} = '{submitted.Id}'"));
        Fails(await Takes.UpdateAsync(Admin.Id, Company.Id, submitted.Id, submitted.Revision, new StocktakeInput(W1.Id, CountDate, null, null, [T(LotItem, null, "y", L("A", 1m), L("B", 9m))])), ConfigStatus.Conflict, "invalid_status");
        var back = Ok(await Takes.WithdrawAsync(Admin.Id, Company.Id, submitted.Id, submitted.Revision));
        var again = Ok(await Takes.UpdateAsync(Admin.Id, Company.Id, back.Id, back.Revision, new StocktakeInput(W1.Id, CountDate, null, null, [T(LotItem, null, "y", L("A", 5m), L("B", 5m))])));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {TC.Table} WHERE {TC.StocktakeId} = '{again.Id}'"));
    }

    [PostgresFact]
    public async Task A_zero_net_count_posts_no_cost_entry_or_journal_and_changes_no_figure_CT25()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        var before = await CostDigest();
        var take = await ApprovedTake(W1, T(LotItem, null, "one piece of B was stored with A", L("A", 7m), L("B", 3m)));
        Assert.Equal(0m, take.Lines.Single().Variance!.Value);
        Fails(await Generate(take), ConfigStatus.Conflict, "no_variance");                                    // a zero net generates no adjustment: no cost entry, no journal, no stock change
        Assert.Equal(before, await CostDigest());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SA.Table}"));
        // the per-lot book of the ledger is untouched (a transfer between lots is the reassignment document of S4b)
        Assert.Equal(6m, await Sql<decimal>($"SELECT b.{CompanySchema.ItemTrackingBalance.Quantity} FROM {CompanySchema.ItemTrackingBalance.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{CompanySchema.ItemTrackingBalance.LotId} WHERE l.{LOT.LotCode} = 'A'"));
    }

    [PostgresFact]
    public async Task A_net_shortage_of_a_tracked_item_fails_closed_before_anything_is_written_and_with_the_gate_OFF_keeps_the_old_refusal()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        await Receive(Fifo, 10m, 100m);
        var take = await ApprovedTake(W1, T(LotItem, null, "one missing", L("A", 5m), L("B", 4m)), C(Fifo, Pcs, 8m, "two missing"));
        var before = await CostDigest();
        // OQ-8: the tracking entry table has no parent a stock adjustment may write; the whole generation is refused (no partial adjustment of the untracked line either)
        Fails(await Generate(take), ConfigStatus.Conflict, "tracked_adjustment_posting_not_available");
        Assert.Equal(before, await CostDigest());
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), false);
        Invalid(await Generate(take), "lines[0].itemId", "tracked_item_not_supported_yet");
        Assert.Equal(before, await CostDigest());
    }

    [PostgresFact]
    public async Task The_database_refuses_forged_changed_or_stale_count_rows_for_every_writer()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        await ReceiveSerials(SerItem, "2026-03-10", "S-1");
        var d = Ok(await Count(T(LotItem, null, "x", L("A", 6m), L("B", 3m)), T(SerItem, null, "y", S("S-1", 1m))));
        var aId = await LotIdOf(LotItem, "A");
        string Row(Guid st, int line, int row, Guid item, string idCols, string idVals, decimal counted, decimal book) =>
            $"INSERT INTO {TC.Table} ({TC.StocktakeId}, {TC.LineNo}, {TC.RowNo}, {TC.ItemId}, {idCols}, {TC.CountedQuantity}, {TC.BookQuantity}) VALUES ('{st}', {line}, {row}, '{item}', {idVals}, {counted}, {book})";
        Assert.Equal(Guard, (await Owner($"UPDATE {TC.Table} SET {TC.CountedQuantity} = 1")).State);
        Assert.Equal(Guard, (await Owner($"TRUNCATE {TC.Table}")).State);
        Assert.Equal(Guard, (await Owner($"DELETE FROM {TC.Table} WHERE {TC.LotId} = '{aId}'")).State);                   // a removed row leaves the line unbalanced: refused at commit
        Assert.Equal(3L, await Rows());
        // an INSERT: wrong item for the line, serial row for a lot item, code row for a registered lot, a row twice, a figure that does not add up (checked at commit)
        Assert.Equal(Guard, (await Owner(Row(d.Id, 1, 9, SerItem.Id, $"{TC.LotCode}", "'Q'", 1, 0))).State);
        Assert.Equal(Guard, (await Owner(Row(d.Id, 1, 9, LotItem.Id, $"{TC.SerialNo}", "'Q'", 1, 0))).State);
        Assert.Equal(Guard, (await Owner(Row(d.Id, 1, 9, LotItem.Id, $"{TC.LotCode}", "'A'", 1, 0))).State);
        Assert.Equal("23505", (await Owner(Row(d.Id, 1, 9, LotItem.Id, $"{TC.LotId}", $"'{aId}'", 1, 6))).State);
        Assert.Equal("23514", (await Owner(Row(d.Id, 1, 9, LotItem.Id, $"{TC.LotCode}", "'Q'", 1, 5))).State);                                    // a code row has book zero
        Assert.Equal(Guard, (await Owner(Row(d.Id, 1, 9, LotItem.Id, $"{TC.LotCode}, {TC.SerialNo}", "'Q2', 'Q3'", 0, 0))).State);                  // two identifications (refused by the guard first, by the CHECK otherwise)
        var sum = await Owner(Row(d.Id, 1, 9, LotItem.Id, $"{TC.LotCode}", "'Q'", 1, 0));
        Assert.Equal(Guard, sum.State);                                                                                                          // the rows no longer add up to the counted base quantity of the line
        // M1: the LINE side. A draft line can still be updated: a figure its rows do not add up to, or another item, is refused at commit
        Assert.Equal(Guard, (await Owner($"UPDATE {STL.Table} SET {STL.CountedQuantity} = 99, {STL.CountedBaseQuantity} = 99, {STL.Variance} = 99 - {STL.BookQuantity} WHERE {STL.StocktakeId} = '{d.Id}' AND {STL.LineNo} = 1")).State);
        Assert.Equal(Guard, (await Owner($"UPDATE {STL.Table} SET {STL.ItemId} = '{ExpItem.Id}' WHERE {STL.StocktakeId} = '{d.Id}' AND {STL.LineNo} = 1")).State);
        // a line updated and updated back within ONE transaction is judged by its final state (net no change passes)
        Assert.Null((await Owner($"UPDATE {STL.Table} SET {STL.CountedQuantity} = 99, {STL.CountedBaseQuantity} = 99, {STL.Variance} = 99 - {STL.BookQuantity} WHERE {STL.StocktakeId} = '{d.Id}' AND {STL.LineNo} = 1",
            $"UPDATE {STL.Table} SET {STL.CountedQuantity} = 9, {STL.CountedBaseQuantity} = 9, {STL.Variance} = 9 - {STL.BookQuantity} WHERE {STL.StocktakeId} = '{d.Id}' AND {STL.LineNo} = 1")).State);
        Assert.Equal(9m, await Sql<decimal>($"SELECT {STL.CountedBaseQuantity} FROM {STL.Table} WHERE {STL.StocktakeId} = '{d.Id}' AND {STL.LineNo} = 1"));
        // the row number is assigned by the guard, never by the writer; a sum-neutral extra row (counted 0) is accepted and numbered 3
        Assert.Null((await Owner(Row(d.Id, 1, 77, LotItem.Id, $"{TC.LotCode}", "'ZERO'", 0, 0))).State);
        Assert.Equal(3, await Sql<int>($"SELECT max({TC.RowNo}) FROM {TC.Table} WHERE {TC.StocktakeId} = '{d.Id}' AND {TC.LineNo} = 1"));
        // submitted: neither insert nor delete
        var sub = Ok(await Takes.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        Assert.Equal(Guard, (await Owner($"DELETE FROM {TC.Table} WHERE {TC.StocktakeId} = '{sub.Id}'")).State);
        Assert.Equal(Guard, (await Owner(Row(sub.Id, 1, 9, LotItem.Id, $"{TC.LotCode}", "'Q'", 0, 0))).State);
        Assert.Equal(4L, await Rows());
    }
}

/// <summary>
/// The same flow THROUGH the restricted runtime role (the lessons of the S3b/S4b reviews): the service holds no privilege the role does not hold, the privileges on the new table are exactly SELECT, INSERT and DELETE (no UPDATE
/// anywhere, no TRUNCATE, nothing for PUBLIC), and every forgery, change and bypass attempted AS that role is refused by PostgreSQL.
/// </summary>
public class StocktakeTrackingCountRuntimeRoleTests : StocktakeTrackingCountTestBase
{
    protected override bool RolesRequired => true;

    private async Task<(NpgsqlConnectionStringBuilder Cs, string Role)> GrantAndConnect()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var db = Company.PhysicalDatabaseName;
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(db, credential.Username, credential.Password)) { Pooling = false };
        return (cs, CompanyRuntimeRole.NameFor(db));
    }

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_flow_works_the_privileges_are_exact_and_every_forgery_and_bypass_is_refused()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        var (cs, role) = await GrantAndConnect();
        await using var rt = new NpgsqlConnection(cs.ConnectionString);
        await rt.OpenAsync();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal("DELETE,INSERT,SELECT", await Sql<string>($"SELECT COALESCE(string_agg(privilege_type, ',' ORDER BY privilege_type), '') FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{TC.Table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}')"));
        Assert.Equal("", await Sql<string>($"SELECT COALESCE(string_agg(attname, ',' ORDER BY attname), '') FROM pg_attribute WHERE attrelid = '{TC.Table}'::regclass AND attnum > 0 AND NOT attisdropped AND has_column_privilege('{role}', attrelid, attnum, 'UPDATE')"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{TC.Table}'::regclass)) WHERE grantee = 0"));   // nothing for PUBLIC

        // the whole counting flow THROUGH the role: create, re-save (DELETE and INSERT of the rows), submit
        var tx = new CompanyAuditedTransactions(RealResolver(), Audit, Clock);
        Takes = new StocktakeService(RealResolver(), tx, Clock);
        var d = Ok(await Count(T(LotItem, null, "x", L("A", 5m), L("B", 4m), L("N-1", 1m))));
        var d2 = Ok(await Takes.UpdateAsync(Admin.Id, Company.Id, d.Id, d.Revision, new StocktakeInput(W1.Id, CountDate, "COUNT", null, [T(LotItem, null, "y", L("A", 6m), L("B", 3m))])));
        Assert.Equal(2L, await Rows());
        var sub = Ok(await Takes.SubmitAsync(Admin.Id, Company.Id, d2.Id, d2.Revision));
        Assert.Equal(2, sub.Status);

        // AS the runtime role: no UPDATE, no TRUNCATE, no change of the guard, no forged or late rows, no removal once submitted
        Assert.Equal("42501", (await Run(rt, $"UPDATE {TC.Table} SET {TC.CountedQuantity} = 1")).State);
        Assert.Equal("42501", (await Run(rt, $"TRUNCATE {TC.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {TC.Table} DISABLE TRIGGER {TC.TrRow}")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {TC.Table} DISABLE TRIGGER {TC.TrCheck}")).State);
        Assert.Equal("42501", (await Run(rt, $"DROP TABLE {TC.Table}")).State);
        Assert.Equal(Guard, (await Run(rt, $"DELETE FROM {TC.Table} WHERE {TC.StocktakeId} = '{sub.Id}'")).State);                 // submitted: the rows never change
        Assert.Equal(Guard, (await Run(rt, $"INSERT INTO {TC.Table} ({TC.StocktakeId}, {TC.LineNo}, {TC.RowNo}, {TC.ItemId}, {TC.LotCode}, {TC.CountedQuantity}, {TC.BookQuantity}) VALUES ('{sub.Id}', 1, 7, '{LotItem.Id}', 'LATE', 0, 0)")).State);
        var draft = Ok(await Count(T(LotItem, null, "x", L("A", 6m), L("B", 4m))));
        Assert.Equal(Guard, (await Run(rt, $"INSERT INTO {TC.Table} ({TC.StocktakeId}, {TC.LineNo}, {TC.RowNo}, {TC.ItemId}, {TC.LotCode}, {TC.CountedQuantity}, {TC.BookQuantity}) VALUES ('{draft.Id}', 1, 7, '{SerItem.Id}', 'FORGED', 1, 0)")).State);   // another item than its line
        Assert.Equal(Guard, (await Run(rt, $"INSERT INTO {TC.Table} ({TC.StocktakeId}, {TC.LineNo}, {TC.RowNo}, {TC.ItemId}, {TC.LotCode}, {TC.CountedQuantity}, {TC.BookQuantity}) VALUES ('{draft.Id}', 1, 7, '{LotItem.Id}', 'EXTRA', 1, 0)")).State);   // does not add up at commit
        // M1 AS the runtime role (it holds UPDATE on the line table): a figure the rows do not add up to, or another item, is refused at commit
        Assert.Equal(Guard, (await Run(rt, $"UPDATE {STL.Table} SET {STL.CountedQuantity} = 99, {STL.CountedBaseQuantity} = 99, {STL.Variance} = 99 - {STL.BookQuantity} WHERE {STL.StocktakeId} = '{draft.Id}' AND {STL.LineNo} = 1")).State);
        Assert.Equal(Guard, (await Run(rt, $"UPDATE {STL.Table} SET {STL.ItemId} = '{ExpItem.Id}' WHERE {STL.StocktakeId} = '{draft.Id}' AND {STL.LineNo} = 1")).State);
        Assert.Equal(4L, await Rows());
    }

    private async Task<NpgsqlConnection> Open(NpgsqlConnectionStringBuilder cs) { var c = new NpgsqlConnection(cs.ConnectionString); await c.OpenAsync(); return c; }
    private static async Task<(string? State, string? Message)> InTx(NpgsqlConnection c, NpgsqlTransaction tx, string sql, bool commit)
    {
        try { await using var cmd = new NpgsqlCommand(sql, c, tx); await cmd.ExecuteNonQueryAsync(); if (commit) await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    /// <summary>A draft tracked line counted zero WITHOUT rows (so a change of its item alone is consistent), set up by the owner.</summary>
    private async Task<StocktakeView> ZeroLine()
    {
        var d = Ok(await Count(T(LotItem, null, null)));
        Assert.Null((await Owner($"UPDATE {STL.Table} SET {STL.CountedQuantity} = 0, {STL.CountedBaseQuantity} = 0, {STL.Variance} = 0 - {STL.BookQuantity} WHERE {STL.StocktakeId} = '{d.Id}' AND {STL.LineNo} = 1")).State);
        return d;
    }

    private string ZeroRow(Guid st, string code) => $"INSERT INTO {TC.Table} ({TC.StocktakeId}, {TC.LineNo}, {TC.RowNo}, {TC.ItemId}, {TC.LotCode}, {TC.CountedQuantity}, {TC.BookQuantity}) VALUES ('{st}', 1, 1, '{LotItem.Id}', '{code}', 0, 0)";

    [PostgresRoleFact]
    public async Task Concurrent_runtime_role_writers_of_one_line_serialise_in_either_order_so_a_row_never_names_another_item_than_its_line()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null));
        var (cs, _) = await GrantAndConnect();
        string Switch(Guid st) => $"UPDATE {STL.Table} SET {STL.ItemId} = '{ExpItem.Id}' WHERE {STL.StocktakeId} = '{st}' AND {STL.LineNo} = 1";
        string ItemOfRows(Guid st) => $"SELECT count(*) FROM {TC.Table} c JOIN {STL.Table} l ON l.{STL.StocktakeId} = c.{TC.StocktakeId} AND l.{STL.LineNo} = c.{TC.LineNo} WHERE c.{TC.StocktakeId} = '{st}' AND c.{TC.ItemId} <> l.{STL.ItemId}";

        // ORDER 1: T1 changes the item (holds the line lock), T2 inserts a sum-neutral row for the OLD item: T2 must WAIT, and after T1 commits it must be REFUSED
        var d1 = await ZeroLine();
        await using (var c1 = await Open(cs)) await using (var c2 = await Open(cs))
        {
            await using var t1 = await c1.BeginTransactionAsync();
            Assert.Null((await InTx(c1, t1, Switch(d1.Id), commit: false)).State);
            await using var t2 = await c2.BeginTransactionAsync();
            var second = InTx(c2, t2, ZeroRow(d1.Id, "RACE-1"), commit: false);
            await Task.Delay(1500);
            Assert.False(second.IsCompleted, "the row guard must wait for the transaction that changes the item of its line");
            await t1.CommitAsync();
            Assert.Equal(Guard, (await second).State);
        }
        Assert.Equal(0L, await Sql<long>(ItemOfRows(d1.Id)));

        // ORDER 2: T2 inserts the row first (holds the line lock), T1 changes the item: T1 must WAIT, and it is REFUSED at its commit (the row names the old item)
        var d2 = await ZeroLine();
        await using (var c1 = await Open(cs)) await using (var c2 = await Open(cs))
        {
            await using var t2 = await c2.BeginTransactionAsync();
            Assert.Null((await InTx(c2, t2, ZeroRow(d2.Id, "RACE-2"), commit: false)).State);
            await using var t1 = await c1.BeginTransactionAsync();
            var first = InTx(c1, t1, Switch(d2.Id), commit: false);
            await Task.Delay(1500);
            Assert.False(first.IsCompleted, "the item change must wait for the transaction that inserts a row of its line");
            await t2.CommitAsync();
            Assert.Null((await first).State);
            try { await t1.CommitAsync(); Assert.Fail("the commit must be refused"); }
            catch (PostgresException ex) { Assert.Equal(Guard, ex.SqlState); }
        }
        Assert.Equal(0L, await Sql<long>(ItemOfRows(d2.Id)));

        // two concurrent inserts into one line never collide on the row number (the second waits for the first and gets the next number)
        var d3 = await ZeroLine();
        await using (var c1 = await Open(cs)) await using (var c2 = await Open(cs))
        {
            await using var t1 = await c1.BeginTransactionAsync();
            Assert.Null((await InTx(c1, t1, ZeroRow(d3.Id, "R-A"), commit: false)).State);
            await using var t2 = await c2.BeginTransactionAsync();
            var other = InTx(c2, t2, ZeroRow(d3.Id, "R-B"), commit: true);
            await Task.Delay(1000);
            Assert.False(other.IsCompleted);
            await t1.CommitAsync();
            Assert.Null((await other).State);
        }
        Assert.Equal("1,2", await Sql<string>($"SELECT string_agg({TC.RowNo}::text, ',' ORDER BY {TC.RowNo}) FROM {TC.Table} WHERE {TC.StocktakeId} = '{d3.Id}'"));
    }

    [PostgresRoleFact]
    public async Task A_delete_of_the_rows_of_a_line_serialises_with_a_concurrent_update_of_the_line_so_the_sum_never_breaks_as_the_runtime_role()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        var (cs, _) = await GrantAndConnect();
        var d = Ok(await Count(T(LotItem, null, "x", L("A", 6m), L("B", 4m))));
        await using var c1 = await Open(cs); await using var c2 = await Open(cs);
        // T1 deletes both rows (its own check sees no rows and passes) and holds the line lock; T2 updating the line to 12 must WAIT (without the lock in the DELETE branch it completes at once)
        await using var t1 = await c1.BeginTransactionAsync();
        Assert.Null((await InTx(c1, t1, $"DELETE FROM {TC.Table} WHERE {TC.StocktakeId} = '{d.Id}'", commit: false)).State);
        await using var t2 = await c2.BeginTransactionAsync();
        var update = InTx(c2, t2, $"UPDATE {STL.Table} SET {STL.CountedQuantity} = 12, {STL.CountedBaseQuantity} = 12, {STL.Variance} = 12 - {STL.BookQuantity} WHERE {STL.StocktakeId} = '{d.Id}' AND {STL.LineNo} = 1", commit: false);
        await Task.Delay(1500);
        Assert.False(update.IsCompleted, "the line update must wait for the transaction that deletes the rows of its line");
        await t1.CommitAsync();
        Assert.Null((await update).State);
        Assert.Null((await InTx(c2, t2, ZeroRow(d.Id, "X").Replace(", 0, 0)", ", 2, 0)"), commit: false)).State);                    // the sum would be 2 against 12
        try { await t2.CommitAsync(); Assert.Fail("the commit must be refused"); }
        catch (PostgresException ex) { Assert.Equal(Guard, ex.SqlState); }
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {STL.Table} l WHERE l.{STL.StocktakeId} = '{d.Id}' AND l.{STL.CountedBaseQuantity} IS DISTINCT FROM COALESCE((SELECT sum(c.{TC.CountedQuantity}) FROM {TC.Table} c WHERE c.{TC.StocktakeId} = l.{STL.StocktakeId} AND c.{TC.LineNo} = l.{STL.LineNo}), l.{STL.CountedBaseQuantity})"));
    }
}

/// <summary>
/// The pre-merge DRILL for migration 0063 and the before/after CATALOG COMPARISON (CT15): a POPULATED 0062 database (tracked lots received and part-issued, stock of an untracked item) upgrades with every existing object and row byte-identical
/// (the only additions are one table with its columns, constraints and indexes, two functions and three triggers; no existing function, trigger, constraint, index, column or privilege changes), the rerun is a no-op, the new counting works on the old data and
/// the previous build is refused.
/// </summary>
public class StocktakeTrackingCountMigrationDrillTests : StocktakeTrackingCountTestBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 62)];
    protected override CompanyDatabaseResolver ServiceResolver => Resolver;
    private static IReadOnlyList<MigrationScript> UpTo(int v) => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= v)];

    /// <summary>The runtime-access check of this build requires the table of the migration under test, so it exists as an EMPTY placeholder while the old data is written and is dropped again just before the migration.</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE TABLE {TC.Table} (placeholder integer)", conn);
        await create.ExecuteNonQueryAsync();
        foreach (var table in new[] { CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // Phase 3.14 S2b (migration 0064): the tables of a LATER migration stay empty placeholders in this drill
        {
            await using var cash = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await cash.ExecuteNonQueryAsync();
        }
    }

    private async Task<HashSet<string>> Lines(string sql) => [.. (await Sql<string?>(sql) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    private async Task<Dictionary<string, HashSet<string>>> Catalog() => new()
    {
        ["functions"] = await Lines("SELECT string_agg(p.proname || ':' || md5(p.prosrc) || ':' || p.prosecdef::text || ':' || p.provolatile::text || ':' || COALESCE(p.proacl::text, ''), E'\\n') FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace"),
        ["triggers"] = await Lines("SELECT string_agg(c.relname || ':' || t.tgname || ':' || t.tgenabled::text || ':' || pg_get_triggerdef(t.oid), E'\\n') FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid WHERE NOT t.tgisinternal AND c.relnamespace = 'public'::regnamespace"),
        ["constraints"] = await Lines("SELECT string_agg(c.relname || ':' || k.conname || ':' || pg_get_constraintdef(k.oid), E'\\n') FROM pg_constraint k JOIN pg_class c ON c.oid = k.conrelid WHERE c.relnamespace = 'public'::regnamespace"),
        ["indexes"] = await Lines("SELECT string_agg(tablename || ':' || indexname || ':' || indexdef, E'\\n') FROM pg_indexes WHERE schemaname = 'public'"),
        ["columns"] = await Lines("SELECT string_agg(table_name || ':' || column_name || ':' || ordinal_position || ':' || data_type || ':' || is_nullable || ':' || COALESCE(column_default, ''), E'\\n') FROM information_schema.columns WHERE table_schema = 'public'"),
        ["tables"] = await Lines("SELECT string_agg(table_name, E'\\n') FROM information_schema.tables WHERE table_schema = 'public'"),
        ["privileges"] = await Lines("SELECT string_agg(c.relname || ':' || COALESCE(c.relacl::text, ''), E'\\n') FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r'"),
    };

    private async Task<string[]> BaseTables() => (await Sql<string>($"SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '{SystemSchema.MigrationJournalTable}'")).Split(',');

    private async Task<string> Digest(string[] tables)
    {
        var parts = new List<string>();
        foreach (var t in tables) parts.Add(t + "=" + await Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"));
        return string.Join("|", parts);
    }

    [PostgresFact]
    public async Task CT15_a_populated_0062_database_upgrades_with_every_existing_object_and_row_unchanged_only_one_table_three_functions_and_four_triggers_added_the_rerun_a_noop_and_the_previous_build_refused()
    {
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        await Receive(Fifo, 10m, 100m);
        Assert.Equal(62L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_proc WHERE proname = '{TC.FnGuard}'"));
        await Sql($"DROP TABLE {TC.Table}");
        var before = await Catalog();
        var oldTables = await BaseTables();
        var digest = await Digest(oldTables);

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(63)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([63], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 63));         // the SAME list the resolver holds

        // CT15: nothing that existed is gone or different; the additions are exactly the new table (with its columns, constraints, indexes), two functions and three triggers
        var after = await Catalog();
        foreach (var kind in before.Keys) Assert.Empty(before[kind].Except(after[kind]));
        Assert.Equal([TC.Table], after["tables"].Except(before["tables"]));
        Assert.All(after["columns"].Except(before["columns"]), c => Assert.StartsWith(TC.Table + ":", c));
        Assert.All(after["indexes"].Except(before["indexes"]), c => Assert.StartsWith(TC.Table + ":", c));
        Assert.All(after["constraints"].Except(before["constraints"]), c => Assert.True(c.StartsWith(TC.Table + ":") || c.StartsWith($"{STL.Table}:{TC.TrLineCheck}:"), c));   // the one new deferred constraint trigger on the stocktake line table
        Assert.All(after["privileges"].Except(before["privileges"]), c => Assert.StartsWith(TC.Table + ":", c));
        Assert.Equal(new[] { TC.FnGuard, TC.FnCheck, TC.FnLineCheck }.Order(), after["functions"].Except(before["functions"]).Select(f => f.Split(':')[0]).Order());
        Assert.Equal(new[] { $"{TC.Table}|{TC.TrRow}", $"{TC.Table}|{TC.TrTruncate}", $"{TC.Table}|{TC.TrCheck}", $"{STL.Table}|{TC.TrLineCheck}" }.Order(), after["triggers"].Except(before["triggers"]).Select(a => a.Split(':')[0] + "|" + a.Split(':')[1]).Order());
        Assert.Equal(digest, await Digest(oldTables));                                                  // every old row is identical
        Assert.Equal(63L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(0L, await Rows());
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");

        // the old data keeps working and the new counting works on it: a lot count of the old stock is stored and the book per lot comes from the old ledger
        var counted = Ok(await Count(T(LotItem, null, "drill", L("A", 5m), L("B", 4m))));
        Assert.Equal(["A:5:6", "B:4:4"], counted.Lines.Single().Tracking!.Select(t => $"{t.LotCode}:{t.CountedQuantity:0.##########}:{t.BookQuantity:0.##########}"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(63)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0063) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(62)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(63L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo(62)).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}


/// <summary>End-to-end HTTP tests of the per-lot / per-serial counting on /api/v1/company/stocktakes (M2 of the review of PR 633): the existing POST and PUT accept the per-line <c>tracking</c> array and every response returns it.</summary>
public class StocktakeTrackingCountApiTests : StocktakeTrackingCountTestBase
{
    private const string Base = "/api/v1/company/stocktakes";

    [PostgresFact]
    public async Task Counting_per_lot_over_http_returns_the_tracking_rows_keeps_the_etag_rules_and_reports_every_refusal_with_its_field()
    {
        await StartApi();
        await PrepareTracked();
        await ReceiveLots(LotItem, "2026-03-10", ("A", 6, null), ("B", 4, null));
        var maker = await SignIn(Admin);
        var created = await Send(HttpMethod.Post, Base, new { warehouseId = W1.Id, countDate = CountDate, reference = "R1",
            lines = new[] { new { itemId = LotItem.Id, unitId = Pcs.Id, reason = "one missing", tracking = new object[] { new { lotCode = "a", countedQuantity = 5m }, new { lotCode = "B", countedQuantity = 4m }, new { lotCode = "new-1", manufacturingDate = "2026-01-01", countedQuantity = 0m } } } } }, maker);
        Assert.Equal((HttpStatusCode.Created, "\"1\""), (created.Status, Etag(created)));
        var line = created.Json.GetProperty("lines")[0];
        Assert.Equal((9m, 10m, -1m), (line.GetProperty("countedBaseQuantity").GetDecimal(), line.GetProperty("bookQuantity").GetDecimal(), line.GetProperty("variance").GetDecimal()));
        var rows = line.GetProperty("tracking").EnumerateArray().ToList();
        Assert.Equal(3, rows.Count);
        Assert.Equal(["A:5:6:-1:True:1", "B:4:4:0:True:2", "NEW-1:0:0:0:False:3"], rows.Select(r => $"{r.GetProperty("lotCode").GetString()}:{r.GetProperty("countedQuantity").GetDecimal():0.##}:{r.GetProperty("bookQuantity").GetDecimal():0.##}:{r.GetProperty("variance").GetDecimal():0.##}:{r.GetProperty("registered").GetBoolean()}:{r.GetProperty("rowNo").GetInt32()}"));
        Assert.Equal("2026-01-01", rows[2].GetProperty("manufacturingDate").GetString());
        Assert.Equal(JsonValueKind.Null, rows[2].GetProperty("serial").ValueKind);
        var id = created.Json.GetProperty("id").GetGuid();
        // GET returns the same rows; an UNTRACKED line returns an empty array
        var plain = await Send(HttpMethod.Post, Base, new { warehouseId = W1.Id, countDate = CountDate, lines = new[] { new { itemId = Fifo.Id, unitId = Pcs.Id } } }, maker);
        Assert.Equal(HttpStatusCode.Created, plain.Status);
        Assert.Equal(JsonValueKind.Array, plain.Json.GetProperty("lines")[0].GetProperty("tracking").ValueKind);
        Assert.Equal(0, plain.Json.GetProperty("lines")[0].GetProperty("tracking").GetArrayLength());
        var got = await Send(HttpMethod.Get, $"{Base}/{id}", cookie: maker);
        Assert.Equal(3, got.Json.GetProperty("lines")[0].GetProperty("tracking").GetArrayLength());
        // validation errors carry the field of the INPUT name
        async Task<(HttpStatusCode, string?, string?)> Refuse(object row, long rev)
        {
            var r = await Send(HttpMethod.Put, $"{Base}/{id}", new { warehouseId = W1.Id, countDate = CountDate, lines = new[] { new { itemId = LotItem.Id, unitId = Pcs.Id, tracking = new[] { row } } } }, maker, ifMatch: $"\"{rev}\"");
            var f = r.Json.TryGetProperty("fields", out var fs) && fs.GetArrayLength() > 0 ? fs[0] : default;
            return (r.Status, f.ValueKind == JsonValueKind.Object ? f.GetProperty("field").GetString() : null, f.ValueKind == JsonValueKind.Object ? f.GetProperty("code").GetString() : null);
        }
        Assert.Equal((HttpStatusCode.BadRequest, "lines[0].tracking[0]", "tracking_row_identification"), await Refuse(new { countedQuantity = 1m }, 1));
        Assert.Equal((HttpStatusCode.BadRequest, "lines[0].tracking[0].expiryDate", "tracking_not_allowed"), await Refuse(new { lotCode = "Z", expiryDate = "2027-01-01", countedQuantity = 1m }, 1));
        Assert.Equal((HttpStatusCode.BadRequest, "lines[0].tracking[0].manufacturingDate", "invalid_date"), await Refuse(new { lotCode = "Z", manufacturingDate = "x", countedQuantity = 1m }, 1));
        Assert.Equal((HttpStatusCode.BadRequest, "lines[0].tracking[0].countedQuantity", "invalid_quantity"), await Refuse(new { lotCode = "Z", countedQuantity = -1m }, 1));
        // If-Match unchanged: missing 428, stale 412, right one 200 with the next ETag
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Put, $"{Base}/{id}", new { warehouseId = W1.Id, countDate = CountDate, lines = Array.Empty<object>() }, maker)).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(HttpMethod.Put, $"{Base}/{id}", new { warehouseId = W1.Id, countDate = CountDate, lines = Array.Empty<object>() }, maker, ifMatch: "\"9\"")).Status);
        var ok = await Send(HttpMethod.Put, $"{Base}/{id}", new { warehouseId = W1.Id, countDate = CountDate, lines = new[] { new { itemId = LotItem.Id, unitId = Pcs.Id, reason = "x", tracking = new[] { new { lotCode = "A", countedQuantity = 6m } } } } }, maker, ifMatch: "\"1\"");
        Assert.Equal((HttpStatusCode.OK, "\"2\""), (ok.Status, Etag(ok)));
        // submit refuses the lot with stock that was not counted (B)
        var sub = await Send(HttpMethod.Post, $"{Base}/{id}/submit", null, maker, ifMatch: "\"2\"");
        Assert.Equal(HttpStatusCode.BadRequest, sub.Status);
        Assert.Contains(sub.Json.GetProperty("fields").EnumerateArray(), f => f.GetProperty("field").GetString() == "lines[0].tracking" && f.GetProperty("code").GetString() == "tracked_count_incomplete");
        // 403 without the permission: a viewer cannot create or update
        var (viewer, _) = await Member([PermissionCatalog.Codes.StocktakeView], ScopeKind.Warehouse, W1.Id);
        var denied = await Send(HttpMethod.Put, $"{Base}/{id}", new { warehouseId = W1.Id, countDate = CountDate, lines = Array.Empty<object>() }, await SignIn(viewer), ifMatch: "\"2\"");
        Assert.Equal(HttpStatusCode.Forbidden, denied.Status);
        // gate OFF: a tracked line is refused as before
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), false);
        var off = await Send(HttpMethod.Post, Base, new { warehouseId = W1.Id, countDate = CountDate, lines = new[] { new { itemId = LotItem.Id, unitId = Pcs.Id } } }, maker);
        Assert.Equal(HttpStatusCode.BadRequest, off.Status);
        Assert.Contains(off.Json.GetProperty("fields").EnumerateArray(), f => f.GetProperty("field").GetString() == "lines[0].itemId" && f.GetProperty("code").GetString() == "tracked_item_not_supported_yet");
    }
}
