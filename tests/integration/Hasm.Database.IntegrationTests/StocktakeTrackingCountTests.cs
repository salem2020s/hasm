using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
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
        Assert.Equal(("NEW-1", null, 0m, 2m, "2026-01-01"), (row.LotCode, row.LotId, row.BookQuantity, row.Variance, row.ManufacturedOn));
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
        Assert.Equal(["S-1:1:1", "S-2:0:1", "S-3:1:1", "S-9:1:0"], line.Tracking!.OrderBy(t => t.SerialNo).Select(t => $"{t.SerialNo}:{t.CountedQuantity:0.##########}:{t.BookQuantity:0.##########}"));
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
        // submitted: neither insert nor delete
        var sub = Ok(await Takes.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        Assert.Equal(Guard, (await Owner($"DELETE FROM {TC.Table} WHERE {TC.StocktakeId} = '{sub.Id}'")).State);
        Assert.Equal(Guard, (await Owner(Row(sub.Id, 1, 9, LotItem.Id, $"{TC.LotCode}", "'Q'", 0, 0))).State);
        Assert.Equal(3L, await Rows());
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
        Assert.Equal(4L, await Rows());
    }
}
