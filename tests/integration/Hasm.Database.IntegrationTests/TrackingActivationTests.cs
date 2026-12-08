using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Costing;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingOff;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using ACK = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingQuantityOnlyAck;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S2f (plan S2f, section 3 rule 4, D-256 CQ-14/15, D-482; CT28, CT21, CT24): the audited, fail-closed ACTIVATION of tracked-item posting through the owner-run service (the gate writer is granted to no runtime role), against real
/// PostgreSQL (disposable cluster only). Activation is a code path only: nothing in these tests or in production code activates a company except the explicit call under test.
/// </summary>
public class TrackingActivationTests : TrackingReconciliationTestBase
{
    private TrackingActivationService Svc() => new(Options, new CompanyRegistry(Options.BuildSystemConnectionString(admin: true)), Audit, Clock);      // production wiring: no seam; tests that must reach the remaining logic record the OQ-3 acknowledgement first
    private async Task<TrackingActivationService> AckedSvc()
    {
        var svc = Svc();
        Assert.Equal(TrackingAcknowledgementOutcome.Recorded, await svc.AcknowledgeQuantityOnlyAsync(Company.Id, "Owner Representative", "serial tracking is quantity-only"));   // the explicit, audited company acknowledgement (OQ-3 (b), D-488)
        return svc;
    }
    private Task<bool> GateOn() => Sql<bool>($"SELECT {TG.Active} FROM {TG.Table} WHERE {TG.Id} = 1");
    private Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");

    private async Task<ConfigResult<ItemView>> FlagsOff(ItemView i) =>
        await Inv.UpdateItemAsync(Admin.Id, Company.Id, i.Id, await Sql<long>($"SELECT {I.Revision} FROM {I.Table} WHERE {I.Id} = '{i.Id}'"), new ItemInput(i.Code, null, i.Code, 1, Avg.GroupId, Pcs.Id, null, null, false, false, false, null, []));

    [PostgresFact]
    public async Task CT28_activation_is_refused_while_the_precheck_list_is_not_empty_then_works_once_the_flags_are_off_and_is_audited_and_idempotent()
    {
        await PrepareAdjustments();
        Assert.False(await GateOn());                                                                       // default OFF in a fresh company
        var svc = await AckedSvc();
        Assert.Empty((await svc.PreCheckAsync(Company.Id))!);
        var legacy = await Stocked(5m, lot: true);                                                          // tracked and holds stock, no tracking (CQ-15)
        var plain = await Stocked(3m);                                                                      // untracked stock never listed
        Assert.Equal([(legacy.Item.Id, W1.Id, 5m, 0m)], (await svc.PreCheckAsync(Company.Id))!.Select(l => (l.ItemId, l.WarehouseId, l.PositionQuantity, l.TrackedQuantity)));

        var r = await svc.ActivateAsync(Company.Id, "go live");
        Assert.Equal(TrackingActivationOutcome.RefusedPreCheck, r.Outcome);
        Assert.Single(r.Legacy);
        Assert.False(await GateOn());
        Assert.Equal(0L, await Sql<long>($"SELECT {TG.Revision} FROM {TG.Table}"));
        Assert.Equal((0L, 1L), (await Events(TrackingAuditEvents.GateActivated), await Events(TrackingAuditEvents.GateActivationRefused)));

        // the OFF path: flags OFF (allowed while no tracking balance exists) unfreezes the stock and empties the list
        Ok(await FlagsOff(legacy.Item));
        Assert.Empty((await svc.PreCheckAsync(Company.Id))!);
        await Cost.ReceiveAsync(Company.Id, Admin.Id, new CostingReceiptRequest(Key("r"), D1, null, [new CostingReceiptLine(legacy.Item.Id, W1.Id, 1m, 10m)]));

        var a = await svc.ActivateAsync(Company.Id, "go live");
        Assert.Equal((TrackingActivationOutcome.Activated, 1L), (a.Outcome, a.Revision));
        Assert.True(await GateOn());
        Assert.Equal((1L, 1L), (await Events(TrackingAuditEvents.GateActivated), await Events(TrackingAuditEvents.GateActivationRefused)));
        Assert.Contains("reason=go live", await Sql<string>($"SELECT {Audit_.Detail} FROM {Audit_.Table} WHERE {Audit_.EventType} = {TrackingAuditEvents.GateActivated}"));
        var again = await svc.ActivateAsync(Company.Id, "again");
        Assert.Equal((TrackingActivationOutcome.AlreadyActive, 1L), (again.Outcome, again.Revision));
        Assert.Equal(1L, await Events(TrackingAuditEvents.GateActivated));                                 // nothing new written
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {TG.Table}"));
    }

    [PostgresFact]
    public async Task Activation_is_refused_when_the_reconciliation_reports_a_discrepancy_and_for_an_unknown_company()
    {
        await PrepareAdjustments();
        var t = await StockedLot(4m);
        // the state the flag-OFF trigger prevents (a restore with triggers off): the item is untracked but holds a lot balance
        await Sql($"ALTER TABLE {I.Table} DISABLE TRIGGER {TO.TrGuard}");
        await Sql($"UPDATE {I.Table} SET {I.IsLot} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{t.Item.Id}'");
        await Sql($"ALTER TABLE {I.Table} ENABLE TRIGGER {TO.TrGuard}");
        var svc = await AckedSvc();
        var r = await svc.ActivateAsync(Company.Id, "go live");
        Assert.Equal(TrackingActivationOutcome.RefusedReconciliation, r.Outcome);
        Assert.Equal(["untracked_item_with_tracking_balance"], r.Discrepancies.Select(d => d.Check));
        Assert.False(await GateOn());
        Assert.Equal(1L, await Events(TrackingAuditEvents.GateActivationRefused));
        Assert.Equal(TrackingActivationOutcome.CompanyUnavailable, (await svc.ActivateAsync(Guid.NewGuid(), "x")).Outcome);
        Assert.Null(await svc.PreCheckAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.ActivateAsync(Company.Id, "  "));
    }

    [PostgresFact]
    public async Task Activation_is_refused_and_audited_until_the_company_acknowledges_quantity_only_tracking_even_when_the_precheck_list_and_the_reconciliation_are_clean_then_it_is_allowed()
    {
        await PrepareAdjustments();
        var svc = Svc();                                                                                    // production wiring: no seam
        Assert.Empty((await svc.PreCheckAsync(Company.Id))!);                                              // the pre-check stays available
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Null(await svc.GetAcknowledgementAsync(Company.Id));
        var r = await svc.ActivateAsync(Company.Id, "go live");
        Assert.Equal(TrackingActivationOutcome.RefusedNotAcknowledged, r.Outcome);
        Assert.False(await GateOn());
        Assert.Equal(0L, await Sql<long>($"SELECT {TG.Revision} FROM {TG.Table}"));
        Assert.Equal((0L, 1L), (await Events(TrackingAuditEvents.GateActivated), await Events(TrackingAuditEvents.GateActivationRefused)));
        Assert.Contains(TrackingActivationCodes.QuantityOnlyNotAcknowledged, await Sql<string>($"SELECT {Audit_.Detail} FROM {Audit_.Table} WHERE {Audit_.EventType} = {TrackingAuditEvents.GateActivationRefused}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {ACK.Table}"));                           // a refusal records nothing

        // the acknowledgement alone does not activate anything (and records no cost effect); activation stays a separate, explicit act
        Assert.Equal(TrackingAcknowledgementOutcome.Recorded, await svc.AcknowledgeQuantityOnlyAsync(Company.Id, "Owner Representative", "serial tracking is quantity-only"));
        Assert.False(await GateOn());
        var a = await svc.ActivateAsync(Company.Id, "go live");                                             // only in this disposable test database
        Assert.Equal((TrackingActivationOutcome.Activated, 1L), (a.Outcome, a.Revision));
        Assert.True(await GateOn());
    }

    [PostgresFact]
    public async Task A_freshly_provisioned_company_has_the_gate_off_and_unrevised_nothing_seeds_it_on()
    {
        await PrepareAdjustments();
        Assert.False(await GateOn());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {TG.Table} WHERE {TG.Revision} = 0 AND {TG.ChangedAtUtc} IS NULL"));
    }

    [Fact]
    public void CT24_the_activation_types_and_the_admin_surface_carry_no_reserved_quantity()
    {
        var names = typeof(TrackingLegacyStock).GetProperties().Concat(typeof(TrackingActivationResult).GetProperties()).Select(p => p.Name);
        Assert.DoesNotContain(names, n => n.Contains("reserv", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// CT21 (design 11, plan S2f): a 150-step DETERMINISTIC random scenario through the real services after the gate was switched on by the audited activation (not by the test helper): receipts, issues, transfers (lots and serials, two cost methods),
/// reversals (refused ones change nothing), stocktakes of an untracked item and ordinary postings. After EVERY step T1 (tracked quantity equals the cost position per item and warehouse) and the whole <c>ReconcileAsync</c> hold.
/// </summary>
public class TrackingScenarioTests : TrackingReconciliationTestBase
{
    private const string Day = "2026-03-11";

    private async Task<StockPostingView> PostOk(StockDocumentInput doc, StockPostInput? amounts = null) => Ok(await Post(await Approved(doc), amounts));

    private async Task<List<(string Code, Guid Wh, decimal Qty)>> LotBalances(ItemView item)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand($"SELECT l.{LOT.LotCode}, b.{TB.WarehouseId}, b.{TB.Quantity} FROM {TB.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{TB.LotId} WHERE b.{TB.ItemId} = '{item.Id}' AND b.{TB.Quantity} > 0 ", conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<(string, Guid, decimal)>();
        while (await r.ReadAsync()) list.Add((r.GetString(0), r.GetGuid(1), r.GetDecimal(2)));
        return [.. list.OrderBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2 == W1.Id ? 0 : 1)];   // a stable key: the warehouse GUIDs differ per run
    }

    private async Task<List<(string Serial, Guid Wh)>> SerialsInStock(ItemView item)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand($"SELECT {SER.SerialNo}, {SER.WarehouseId} FROM {SER.Table} WHERE {SER.ItemId} = '{item.Id}' AND {SER.State} = 1 ", conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<(string, Guid)>();
        while (await r.ReadAsync()) list.Add((r.GetString(0), r.GetGuid(1)));
        return [.. list.OrderBy(x => x.Item1, StringComparer.Ordinal)];
    }

    [PostgresFact]
    public async Task CT21_a_150_step_deterministic_random_scenario_keeps_the_tracked_quantity_equal_to_the_position_and_the_reconciliation_clean_at_every_step()
    {
        await PrepareAdjustments();
        var svc = new TrackingActivationService(Options, new CompanyRegistry(Options.BuildSystemConnectionString(admin: true)), Audit, Clock);
        Assert.Equal(TrackingAcknowledgementOutcome.Recorded, await svc.AcknowledgeQuantityOnlyAsync(Company.Id, "Owner Representative", "CT21"));
        Assert.Equal(TrackingActivationOutcome.Activated, (await svc.ActivateAsync(Company.Id, "CT21")).Outcome);
        Task<ItemView> Make(string code, Guid group, bool lot, bool serial) => Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, group, Pcs.Id, null, null, lot, serial, false, null, [])).ContinueWith(t => Ok(t.Result));
        var lotF = await Make("RLF", Fifo.GroupId, true, false);
        var lotA = await Make("RLA", Avg.GroupId, true, false);
        var ser = await Make("RSR", Fifo.GroupId, false, true);
        var approver = (await Member([PermissionCatalog.Codes.StocktakeView, PermissionCatalog.Codes.StocktakeApprove], ScopeKind.Company, null)).User;
        var whs = new[] { W1, W2 };
        StockLineInput Line(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);
        var posted = new List<StockPostingView>();
        var reversed = new HashSet<Guid>();
        var rnd = new Random(20261208);
        var serialNo = 0; var lotNo = 0; var counts = new Dictionary<string, int>();
        void Hit(string k) => counts[k] = counts.GetValueOrDefault(k) + 1;

        for (var step = 1; step <= 150; step++)
        {
            switch (rnd.Next(9))
            {
                case 0: case 1:                                                                             // receipt of a lot (new or existing code)
                {
                    var item = rnd.Next(2) == 0 ? lotF : lotA; var wh = whs[rnd.Next(2)];
                    var existing = (await LotBalances(item)).Select(b => b.Code).Distinct().ToList();
                    var code = existing.Count > 0 && rnd.Next(2) == 0 ? existing[rnd.Next(existing.Count)] : "L" + (++lotNo);
                    var q = rnd.Next(1, 6);
                    var p = await Post(await Approved(Receipt(wh, Day, Line(item, q, new StockTrackingInput(code, q, null, null, null)))), Amounts(q * 10m));
                    if (p.Status == ConfigStatus.Ok) { posted.Add(p.Value!); Hit("receipt"); }
                    else { Hit("receipt_refused"); Assert.Equal(ConfigStatus.Conflict, p.Status); }
                    break;
                }
                case 2:                                                                                     // receipt of serials
                {
                    var wh = whs[rnd.Next(2)]; var n = rnd.Next(1, 4);
                    var rows = Enumerable.Range(0, n).Select(_ => new StockTrackingInput(null, null, null, null, "SN" + (++serialNo))).ToArray();
                    posted.Add(await PostOk(Receipt(wh, Day, Line(ser, n, rows)), Amounts(n * 20m))); Hit("serial_receipt");
                    break;
                }
                case 3:                                                                                     // issue from lots
                {
                    var item = rnd.Next(2) == 0 ? lotF : lotA; var bal = await LotBalances(item);
                    if (bal.Count == 0) break;
                    var b = bal[rnd.Next(bal.Count)]; var q = Math.Min(b.Qty, rnd.Next(1, 4));
                    posted.Add(await PostOk(Issue(whs.Single(w => w.Id == b.Wh), Day, Line(item, q, new StockTrackingInput(b.Code, q, null, null, null))))); Hit("issue");
                    break;
                }
                case 4:                                                                                     // issue of a serial
                {
                    var s = await SerialsInStock(ser);
                    if (s.Count == 0) break;
                    var x = s[rnd.Next(s.Count)];
                    posted.Add(await PostOk(Issue(whs.Single(w => w.Id == x.Wh), Day, Line(ser, 1, new StockTrackingInput(null, null, null, null, x.Serial))))); Hit("serial_issue");
                    break;
                }
                case 5:                                                                                     // transfer of a lot or a serial (same identity moves)
                {
                    if (rnd.Next(2) == 0)
                    {
                        var item = rnd.Next(2) == 0 ? lotF : lotA; var bal = await LotBalances(item);
                        if (bal.Count == 0) break;
                        var b = bal[rnd.Next(bal.Count)]; var q = Math.Min(b.Qty, rnd.Next(1, 3)); var to = whs.Single(w => w.Id != b.Wh);
                        posted.Add(await PostOk(Transfer(whs.Single(w => w.Id == b.Wh), to, Day, Line(item, q, new StockTrackingInput(b.Code, q, null, null, null))))); Hit("transfer");
                    }
                    else
                    {
                        var s = await SerialsInStock(ser);
                        if (s.Count == 0) break;
                        var x = s[rnd.Next(s.Count)];
                        posted.Add(await PostOk(Transfer(whs.Single(w => w.Id == x.Wh), whs.Single(w => w.Id != x.Wh), Day, Line(ser, 1, new StockTrackingInput(null, null, null, null, x.Serial))))); Hit("serial_transfer");
                    }
                    break;
                }
                case 6:                                                                                     // reversal of a random posting (a refusal must change nothing)
                {
                    var open = posted.Where(p => !reversed.Contains(p.Id)).ToList();
                    if (open.Count == 0) break;
                    var p = open[rnd.Next(open.Count)];
                    var before = (await Rows(CompanySchema.ItemTrackingEntry.Table), await Sql<decimal>($"SELECT coalesce(sum({CompanySchema.CostPosition.Quantity}),0) FROM {CompanySchema.CostPosition.Table}"));
                    var r = await Posting.ReverseAsync(Admin.Id, Company.Id, p.DocumentId, new StockReverseInput(Day, "scenario"));
                    if (r.Status == ConfigStatus.Ok) { reversed.Add(p.Id); Hit("reversal"); }
                    else
                    {
                        Assert.Equal(ConfigStatus.Conflict, r.Status);
                        Assert.Equal(before, (await Rows(CompanySchema.ItemTrackingEntry.Table), await Sql<decimal>($"SELECT coalesce(sum({CompanySchema.CostPosition.Quantity}),0) FROM {CompanySchema.CostPosition.Table}")));
                        Hit("reversal_refused");
                    }
                    break;
                }
                case 7:                                                                                     // stocktake and adjustment of an UNtracked item (tracked stocktakes are slice S4)
                {
                    var book = (await Cost.GetPositionAsync(Company.Id, Avg2.Id, W1.Id))?.Quantity ?? 0m; var counted = Math.Max(0, book + rnd.Next(-2, 4));
                    if (counted == book) break;
                    var d = Ok(await Takes.CreateAsync(Admin.Id, Company.Id, new StocktakeInput(W1.Id, Day, "COUNT", null, [new StocktakeLineInput(Avg2.Id, Pcs.Id, counted, "counted")])));
                    var s = Ok(await Takes.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
                    var st = Ok(await Takes.ApproveAsync(approver.Id, Company.Id, d.Id, s.Revision));
                    var a = Ok(await Adj.GenerateAsync(Admin.Id, Company.Id, st.Id, st.Revision));
                    var surplus = a.Lines.Where(l => l.Direction == 1).Select(l => (l.LineNo, l.Quantity * 10m)).ToArray();
                    Ok(await Adj.PostAsync(Admin.Id, Company.Id, a.Id, surplus.Length == 0 ? null : Values(surplus))); Hit("stocktake");
                    break;
                }
                default:                                                                                    // ordinary posting of untracked items
                    await Receive(Avg2, rnd.Next(1, 4), 10m, date: new DateOnly(2026, 3, 11)); Hit("untracked"); break;
            }
            Assert.Empty(await Cost.ReconcileAsync(Company.Id));                                              // includes tracking_equals_position (T1)
        }
        // the scenario really exercised the paths it names
        foreach (var k in new[] { "receipt", "serial_receipt", "issue", "serial_issue", "transfer", "serial_transfer", "reversal", "stocktake", "untracked" })
            Assert.True(counts.GetValueOrDefault(k) > 0, $"scenario never ran '{k}': {string.Join(", ", counts)}");
    }
}
