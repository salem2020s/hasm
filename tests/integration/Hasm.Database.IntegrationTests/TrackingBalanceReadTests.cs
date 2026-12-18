using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using AU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using TS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingSettings;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S3a, second part (plan S3a and OQ-6; D-483 effective expiry; D-486; company migration 0060) against real PostgreSQL (disposable cluster only): the DERIVED, never stored expiry states (valid, expiring soon within the
/// company window, expired) computed from the EFFECTIVE expiry; the balance-by-lot/serial read with that state (correct after receipt, issue, transfer and reversal); the company window setting (default 30, optimistic, audited, display only);
/// the view and configure permissions (privileged, in no preset, company-scoped). The fake clock stands at 2026-11-09 12:00 UTC.
/// </summary>
public class TrackingBalanceReadTests : StockPostingTestBase
{
    private ItemView LotExp = null!, SerExp = null!, LotPlain = null!;
    private ExpiryCorrectionService Corr = null!;
    private TrackingSettingsService Settings = null!;
    private TrackingBalanceService Balances = null!;
    private TrackingBalanceManagementService Mgmt = null!;
    private int holders;

    private async Task Prepare()
    {
        await PreparePosting();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        async Task<ItemView> Make(string code, bool lot, bool serial, bool expiry) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Fifo.GroupId, Pcs.Id, null, null, lot, serial, expiry, null, [])));
        LotExp = await Make("XLOT", true, false, true);
        SerExp = await Make("XSER", false, true, true);
        LotPlain = await Make("PLOT", true, false, false);
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Corr = new ExpiryCorrectionService(Resolver, tx, Clock);
        Settings = new TrackingSettingsService(Resolver, tx, Clock);
        Balances = new TrackingBalanceService(Resolver, Clock);
        Mgmt = new TrackingBalanceManagementService(Rbac, Balances, Settings);
    }

    private static StockTrackingInput Lt(string code, decimal q, string? exp) => new(code, q, exp, null, null);
    private static StockTrackingInput Sr(string serial, string? exp) => new(null, null, exp, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);
    private static DateOnly D(string s) => DateOnly.Parse(s);
    private static string Day(StockPostingView p, int plus = 0) => DateOnly.ParseExact(p.EffectiveDate, "yyyy-MM-dd").AddDays(plus).ToString("yyyy-MM-dd");
    private Task<ConfigResult<StockPostingView>> Reverse(StockPostingView p, int plusDays = 0) => Posting.ReverseAsync(Admin.Id, Company.Id, p.DocumentId, new StockReverseInput(Day(p, plusDays), "wrong"));
    private Task<long> Events() => Sql<long>($"SELECT count(*) FROM {AU.Table} WHERE {AU.EventType} = {TrackingSettingsAuditEvents.ExpiringSoonWindowChanged}");

    private async Task<TrackingBalancePage> List(TrackingBalanceQuery? q = null, Guid? company = null) => Ok(await Balances.ListAsync(company ?? Company.Id, q));
    private async Task<Dictionary<string, string>> States(TrackingBalanceQuery? q = null) => (await List(q)).Items.ToDictionary(r => r.LotCode ?? r.Serial!, r => r.State);

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(params string[] permissions)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"trackholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"trackrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, {SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, 0, NULL, NULL, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    private async Task<(string? State, string? Message)> Owner(params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    private async Task ReceiveBoundaryLots()
    {
        // today is 2026-11-09, the default window 30 days: A 1 day, B exactly 30 days, C 31 days, P has no expiry flag
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 9, Lt("A", 3, "2026-11-10"), Lt("B", 3, "2026-12-09"), Lt("C", 3, "2026-12-10")))), Amounts(90m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotPlain, 2, Lt("P", 2, null)))), Amounts(20m)));
    }

    [PostgresFact]
    public async Task The_states_are_valid_expiring_soon_or_expired_with_the_boundaries_exactly_on_the_expiry_date_and_on_the_last_day_of_the_window()
    {
        await Prepare();
        await ReceiveBoundaryLots();
        Assert.Equal(new Dictionary<string, string> { ["A"] = "expiring_soon", ["B"] = "expiring_soon", ["C"] = "valid", ["P"] = "valid" }, await States());   // 1 and exactly 30 days: soon; 31 days: valid
        var page = await List();
        Assert.Equal((30, D("2026-11-09")), (page.ExpiringSoonDays, page.OperativeDate));
        Assert.Equal([1, 30, 31], page.Items.Where(r => r.ExpiresOn is not null).OrderBy(r => r.ExpiresOn).Select(r => r.DaysToExpiry!.Value));
        Assert.Null(page.Items.Single(r => r.LotCode == "P").ExpiresOn);

        // the expiry date itself is already expired (CQ-3: on or after); the day before is not
        Assert.Equal(new Dictionary<string, string> { ["A"] = "expired", ["B"] = "expiring_soon", ["C"] = "expiring_soon", ["P"] = "valid" }, await States(new(AsOf: D("2026-11-10"))));
        Assert.Equal("expiring_soon", (await States(new(AsOf: D("2026-11-09"))))["A"]);
        Assert.Equal(new Dictionary<string, string> { ["A"] = "expired", ["B"] = "expired", ["C"] = "expiring_soon", ["P"] = "valid" }, await States(new(AsOf: D("2026-12-09"))));
        Assert.Equal("expired", (await States(new(AsOf: D("2026-12-10"))))["C"]);
        // a date in the past never makes it look better than today (the operative date is the later of the two)
        Assert.Equal("expiring_soon", (await States(new(AsOf: D("2020-01-01"))))["A"]);
        Assert.Equal(D("2026-11-09"), (await List(new(AsOf: D("2020-01-01")))).OperativeDate);

        // the state filter returns exactly the rows of that state and the total matches
        var soon = await List(new(State: "expiring_soon"));
        Assert.Equal(2L, soon.Total);
        Assert.Equal(["A", "B"], soon.Items.Select(r => r.LotCode!).Order());
        Assert.Equal(["C", "P"], (await List(new(State: "valid"))).Items.Select(r => r.LotCode!).Order());
        Assert.Equal(0L, (await List(new(State: "expired"))).Total);
        Assert.Equal(["A"], (await List(new(State: "expired", AsOf: D("2026-11-10")))).Items.Select(r => r.LotCode!));

        // the real clock moving past the date: today equal to the expiry date is expired
        Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal("expired", (await States())["A"]);
    }

    [PostgresFact]
    public async Task The_window_is_a_company_setting_with_a_default_of_30_days_and_zero_switches_the_soon_state_off()
    {
        await Prepare();
        await ReceiveBoundaryLots();
        var cur = await Settings.GetAsync(Company.Id);
        Assert.Equal((30, 0L, true, null), (cur.ExpiringSoonDays, cur.Revision, cur.IsDefault, cur.UpdatedAtUtc));

        var narrow = Ok(await Settings.SetAsync(Admin.Id, Company.Id, 0, 7));
        Assert.Equal((7, 1L, false, Admin.Id), (narrow.ExpiringSoonDays, narrow.Revision, narrow.IsDefault, narrow.UpdatedBy));
        Assert.Equal(new Dictionary<string, string> { ["A"] = "expiring_soon", ["B"] = "valid", ["C"] = "valid", ["P"] = "valid" }, await States());
        Ok(await Settings.SetAsync(Admin.Id, Company.Id, 1, 0));
        Assert.Equal(["valid", "valid", "valid", "valid"], (await States()).Values);                                  // 0 = no soon state; expired is unaffected by the window
        Assert.Equal("expired", (await States(new(AsOf: D("2026-11-10"))))["A"]);
        Ok(await Settings.SetAsync(Admin.Id, Company.Id, 2, 365));
        Assert.Equal(("expiring_soon", "expiring_soon", "expiring_soon"), ((await States())["A"], (await States())["B"], (await States())["C"]));
        Assert.Equal(3L, await Events());
        var detail = await Sql<string>($"SELECT {AU.Detail} FROM {AU.Table} WHERE {AU.EventType} = {TrackingSettingsAuditEvents.ExpiringSoonWindowChanged} ORDER BY {AU.Seq} LIMIT 1");
        Assert.Equal("expiring soon window 30 -> 7 days r1", detail);

        // the window affects display only: no posting or refusal reads it (a lot that is soon to expire can still be issued, an expired one still cannot)
        Ok(await Post(await Approved(Issue(W1, "2026-11-09", TL_(LotExp, 1, Lt("A", 1, null))))));
        Fails(await Post(await Approved(Issue(W1, "2026-11-10", TL_(LotExp, 1, Lt("A", 1, null))))), ConfigStatus.Conflict, "lot_expired");
    }

    [PostgresFact]
    public async Task A_setting_change_is_optimistic_audited_validated_and_a_repeat_changes_nothing()
    {
        await Prepare();
        Fails(await Settings.SetAsync(Admin.Id, Company.Id, null, 10), ConfigStatus.PreconditionRequired, "precondition_required");
        Fails(await Settings.SetAsync(Admin.Id, Company.Id, 5, 10), ConfigStatus.PreconditionFailed, "revision_conflict");
        Assert.Equal(ConfigStatus.Invalid, (await Settings.SetAsync(Admin.Id, Company.Id, 0, null)).Status);
        var low = await Settings.SetAsync(Admin.Id, Company.Id, 0, -1);
        var high = await Settings.SetAsync(Admin.Id, Company.Id, 0, 366);
        Assert.All(new[] { low, high }, r => Assert.Contains(r.Fields!, f => f.Field == "expiringSoonDays" && f.Code == "out_of_range"));
        Assert.Equal((0L, 0L), (await Sql<long>($"SELECT {TS.Revision} FROM {TS.Table}"), await Events()));
        Ok(await Settings.SetAsync(Admin.Id, Company.Id, 0, 10));
        var same = Ok(await Settings.SetAsync(Admin.Id, Company.Id, 1, 10));                                           // unchanged: no revision bump, no audit event
        Assert.Equal((10, 1L), (same.ExpiringSoonDays, same.Revision));
        Assert.Equal(1L, await Events());
        Fails(await Settings.SetAsync(Admin.Id, Company.Id, 0, 20), ConfigStatus.PreconditionFailed, "revision_conflict");   // a stale view is refused
        Assert.Equal(10, (await Settings.GetAsync(Company.Id)).ExpiringSoonDays);
    }

    [PostgresFact]
    public async Task The_state_reads_the_effective_expiry_after_a_correction_for_lots_and_serials_and_shows_the_register_date_separately()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 4, Lt("OLD", 4, "2026-11-20")), TL_(SerExp, 2, Sr("S-1", "2026-11-20"), Sr("S-2", "2026-11-20")))), Amounts(40m, 20m)));
        var before = (await List()).Items;
        Assert.All(before, r => Assert.Equal(("expiring_soon", false, D("2026-11-20"), D("2026-11-20")), (r.State, r.ExpiryCorrected, r.ExpiresOn, r.RegisteredExpiresOn)));

        Ok(await Corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "OLD", null, D("2027-06-01"), "label misread", null)));    // later: valid
        Ok(await Corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(SerExp.Id, null, "S-1", D("2026-11-09"), "spoiled", null)));        // today: expired
        var lot = (await List(new(Kind: "lot"))).Items.Single();
        Assert.Equal(("valid", true, D("2027-06-01"), D("2026-11-20")), (lot.State, lot.ExpiryCorrected, lot.ExpiresOn, lot.RegisteredExpiresOn));
        var serials = (await List(new(Kind: "serial"))).Items.ToDictionary(r => r.Serial!);
        Assert.Equal(("expired", true, D("2026-11-09"), D("2026-11-20"), 0), (serials["S-1"].State, serials["S-1"].ExpiryCorrected, serials["S-1"].ExpiresOn, serials["S-1"].RegisteredExpiresOn, serials["S-1"].DaysToExpiry));
        Assert.Equal(("expiring_soon", false), (serials["S-2"].State, serials["S-2"].ExpiryCorrected));                 // the other serial is untouched
        Assert.Equal(["S-1"], (await List(new(State: "expired"))).Items.Select(r => r.Serial!));

        Ok(await Corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(SerExp.Id, null, "S-1", D("2027-01-01"), "re-tested", null)));       // chained: the latest correction wins
        Assert.Equal(("valid", D("2027-01-01")), ((await List(new(Kind: "serial"))).Items.Single(r => r.Serial == "S-1").State, (await List(new(Kind: "serial"))).Items.Single(r => r.Serial == "S-1").ExpiresOn));

        // PR 624 L-3 (documented contract): the flag means "effective differs from the register date", so a chain that returns to the register date reads false again, with the same effective date
        Ok(await Corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(SerExp.Id, null, "S-1", D("2026-11-20"), "back to the label", null)));
        var back = (await List(new(Kind: "serial"))).Items.Single(r => r.Serial == "S-1");
        Assert.Equal((false, D("2026-11-20"), D("2026-11-20")), (back.ExpiryCorrected, back.ExpiresOn, back.RegisteredExpiresOn));
    }

    [PostgresFact]
    public async Task Balances_per_lot_and_serial_are_correct_after_receipt_issue_transfer_and_reversal()
    {
        await Prepare();
        var receipt = Ok(await Post(await Approved(Receipt(W1, "2026-11-01", TL_(LotExp, 10, Lt("L1", 6, "2027-01-01"), Lt("L2", 4, "2027-02-01")), TL_(SerExp, 3, Sr("S-1", "2027-03-01"), Sr("S-2", "2027-03-01"), Sr("S-3", "2027-03-01")))), Amounts(100m, 30m)));
        async Task<string> Snapshot() => string.Join("|", (await List()).Items.Select(r => $"{r.Kind}:{r.LotCode ?? r.Serial}@{r.WarehouseCode}={r.Quantity:0.####}"));
        string w1 = (await List()).Items.First().WarehouseCode;
        Assert.Equal($"lot:L1@{w1}=6|lot:L2@{w1}=4|serial:S-1@{w1}=1|serial:S-2@{w1}=1|serial:S-3@{w1}=1", await Snapshot());

        var issue = Ok(await Post(await Approved(Issue(W1, "2026-11-02", TL_(LotExp, 4, Lt("L1", 4, null)), TL_(SerExp, 1, Sr("S-1", null))))));
        Assert.Equal($"lot:L1@{w1}=2|lot:L2@{w1}=4|serial:S-2@{w1}=1|serial:S-3@{w1}=1", await Snapshot());                 // an issued serial leaves the list
        var xfer = Ok(await Post(await Approved(Transfer(W1, W2, "2026-11-03", TL_(LotExp, 3, Lt("L2", 3, null)), TL_(SerExp, 1, Sr("S-2", null))))));
        var all = (await List()).Items;
        Assert.Equal(("L2", 3m), (all.Single(r => r.LotCode == "L2" && r.WarehouseId == W2.Id).LotCode, all.Single(r => r.LotCode == "L2" && r.WarehouseId == W2.Id).Quantity));
        Assert.Equal(1m, all.Single(r => r.LotCode == "L2" && r.WarehouseId == W1.Id).Quantity);
        Assert.Equal(W2.Id, all.Single(r => r.Serial == "S-2").WarehouseId);
        Assert.Equal(W1.Id, all.Single(r => r.Serial == "S-3").WarehouseId);
        Assert.Equal(1L, (await List(new(WarehouseId: W2.Id, Kind: "serial"))).Total);

        Ok(await Reverse(xfer, 1));
        Ok(await Reverse(issue, 3));
        Assert.Equal($"lot:L1@{w1}=6|lot:L2@{w1}=4|serial:S-1@{w1}=1|serial:S-2@{w1}=1|serial:S-3@{w1}=1", await Snapshot());   // back to the receipt
        Ok(await Reverse(receipt, 5));
        Assert.Empty((await List()).Items);                                                                              // nothing left: zero lots and returned serials are not listed
        Assert.Equal(0L, (await List(new(ItemId: LotExp.Id))).Total);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Paging_ordering_and_filters_by_item_and_warehouse_and_the_invalid_filters_are_refused()
    {
        await Prepare();
        await ReceiveBoundaryLots();
        var first = await List(new(Take: 2));
        var second = await List(new(Skip: 2, Take: 2));
        Assert.Equal((4L, 2, 2), (first.Total, first.Items.Count, second.Items.Count));
        Assert.Equal(new[] { "A", "B", "C", "P" }, first.Items.Concat(second.Items).Select(r => r.LotCode!).Order());
        Assert.Equal(["PLOT"], (await List(new(ItemId: LotPlain.Id))).Items.Select(r => r.ItemCode).Distinct());
        Assert.Equal(0L, (await List(new(WarehouseId: W2.Id))).Total);
        Assert.Equal(0L, (await List(new(ItemId: SerExp.Id))).Total);
        foreach (var bad in new TrackingBalanceQuery[] { new(Kind: "x"), new(State: "x"), new(Skip: -1), new(Take: 0), new(Take: 201) })
            Assert.Equal(ConfigStatus.Invalid, (await Balances.ListAsync(Company.Id, bad)).Status);
    }

    [PostgresFact]
    public async Task The_read_is_company_scoped_another_company_sees_none_of_the_rows_and_the_setting_is_its_own()
    {
        await Prepare();
        await ReceiveBoundaryLots();
        Ok(await Settings.SetAsync(Admin.Id, Company.Id, 0, 5));
        var other = await ReadyCompany();
        SinglePrincipalResolver(other);
        Assert.Equal((0L, 30), ((await List(null, other.Id)).Total, (await List(null, other.Id)).ExpiringSoonDays));
        Assert.Equal((30, 0L), ((await Settings.GetAsync(other.Id)).ExpiringSoonDays, (await Settings.GetAsync(other.Id)).Revision));
        Assert.Equal(4L, (await List()).Total);
        Assert.Equal(5, (await List()).ExpiringSoonDays);
    }

    [PostgresFact]
    public async Task Permissions_view_and_configure_are_separate_company_scoped_privileged_and_in_no_preset_so_even_the_administrator_is_refused()
    {
        await Prepare();
        await ReceiveBoundaryLots();
        var viewer = await Holder(PermissionCatalog.Codes.StockTrackingView);
        var configurer = await Holder(PermissionCatalog.Codes.StockTrackingConfigure);
        var nobody = await Holder();
        Assert.Equal(4L, Ok(await Mgmt.ListAsync(viewer.Id, Company.Id, null)).Total);
        Assert.Equal(30, Ok(await Mgmt.GetSettingsAsync(viewer.Id, Company.Id)).ExpiringSoonDays);
        Fails(await Mgmt.SetSettingsAsync(viewer.Id, Company.Id, 0, 10), ConfigStatus.Forbidden, "forbidden");           // view never configures
        Fails(await Mgmt.ListAsync(configurer.Id, Company.Id, null), ConfigStatus.Forbidden, "forbidden");               // configure never reads the balances
        Fails(await Mgmt.GetSettingsAsync(configurer.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(10, Ok(await Mgmt.SetSettingsAsync(configurer.Id, Company.Id, 0, 10)).ExpiringSoonDays);
        Fails(await Mgmt.ListAsync(nobody.Id, Company.Id, null), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.ListAsync(Admin.Id, Company.Id, null), ConfigStatus.Forbidden, "forbidden");                    // the Company Administrator preset is not widened
        Fails(await Mgmt.SetSettingsAsync(Admin.Id, Company.Id, 1, 11), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.ListAsync(viewer.Id, Guid.NewGuid(), null), ConfigStatus.Forbidden, "forbidden");               // no grant in any other company
        Assert.Equal(10, (await Settings.GetAsync(Company.Id)).ExpiringSoonDays);
        foreach (var code in new[] { PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockTrackingConfigure })
        {
            Assert.DoesNotContain(PresetHolders.Before0050, d => d.Value.Permissions.Contains(code));
            PresetHolders.AssertHeldOnlyAsTheMatrixSays(code);   // system 0050: inventory-controller
            Assert.True(PrivilegedAccess.IsPrivilegedPermission(code));
            Assert.True(PermissionCatalog.Default.TryGet(code, out var p));
            Assert.Equal(ScopeKind.Company, p!.Resource.Scope);
        }
        var refused = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, "tracking viewer", [PermissionCatalog.Codes.StockTrackingView]);
        Assert.False(refused.IsOk);                                                                                      // no ordinary route grants a privileged code
    }

    [PostgresFact]
    public async Task The_settings_row_is_permanent_and_changes_only_as_a_counted_dated_attributed_revision_for_every_writer()
    {
        await Prepare();
        Assert.Equal((1L, 30, 0L), (await Sql<long>($"SELECT count(*) FROM {TS.Table}"), await Sql<int>($"SELECT {TS.ExpiringSoonDays} FROM {TS.Table}"), await Sql<long>($"SELECT {TS.Revision} FROM {TS.Table}")));
        Assert.Contains("permanent", (await Owner($"INSERT INTO {TS.Table} ({TS.Id}, {TS.ExpiringSoonDays}) VALUES (2, 5)")).Message ?? "") ;
        Assert.NotEqual((null, null), await Owner($"INSERT INTO {TS.Table} ({TS.Id}, {TS.ExpiringSoonDays}) VALUES (1, 5)"));
        Assert.Contains("permanent", (await Owner($"DELETE FROM {TS.Table}")).Message ?? "");
        Assert.Contains("never emptied", (await Owner($"TRUNCATE {TS.Table}")).Message ?? "");
        Assert.Contains("counted, dated and attributed", (await Owner($"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = 5")).Message ?? "");                                   // no revision bump
        Assert.Contains("counted, dated and attributed", (await Owner($"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = 5, {TS.Revision} = 5, {TS.UpdatedAtUtc} = now(), {TS.UpdatedBy} = '{Guid.NewGuid()}'")).Message ?? "");   // not +1
        Assert.Contains("counted, dated and attributed", (await Owner($"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = 5, {TS.Revision} = 1")).Message ?? "");                // undated, unattributed
        Assert.Equal("23514", (await Owner($"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = 366, {TS.Revision} = 1, {TS.UpdatedAtUtc} = now(), {TS.UpdatedBy} = '{Guid.NewGuid()}'")).State);   // the check constraint
        Assert.Equal("23514", (await Owner($"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = -1, {TS.Revision} = 1, {TS.UpdatedAtUtc} = now(), {TS.UpdatedBy} = '{Guid.NewGuid()}'")).State);
        Assert.Equal(30, await Sql<int>($"SELECT {TS.ExpiringSoonDays} FROM {TS.Table}"));
    }

    [Fact]
    public void The_audit_code_is_unique_among_the_inventory_audit_codes_and_outside_the_neighbouring_blocks()
    {
        short[] others = [TrackingAuditEvents.GateActivated, TrackingAuditEvents.GateActivationRefused, ExpiryCorrectionAuditEvents.Corrected, NegativeStockAuditEvents.SettingsSaved, NegativeStockAuditEvents.ObligationsReversed, StockPostingAuditEvents.Posted, StockPostingAuditEvents.Reversed, StockAdjustmentAuditEvents.Generated, MinStockAuditEvents.Set, MinStockAuditEvents.Cleared];
        Assert.Equal(1193, TrackingSettingsAuditEvents.ExpiringSoonWindowChanged);
        Assert.DoesNotContain(TrackingSettingsAuditEvents.ExpiringSoonWindowChanged, others);
    }

    [Theory]
    [InlineData("2026-11-09", "2026-11-09", 30, "expired")]
    [InlineData("2026-11-10", "2026-11-09", 30, "expiring_soon")]
    [InlineData("2026-12-09", "2026-11-09", 30, "expiring_soon")]
    [InlineData("2026-12-10", "2026-11-09", 30, "valid")]
    [InlineData("2026-11-10", "2026-11-09", 0, "valid")]
    [InlineData("2026-11-08", "2026-11-09", 0, "expired")]
    [InlineData("2026-11-10", "2026-11-09", 1, "expiring_soon")]
    public void The_derived_state_rule_at_its_boundaries(string expires, string operative, int window, string expected) =>
        Assert.Equal(expected, TrackingExpiryStates.Name(TrackingExpiry.StateOf(D(expires), D(operative), window)));

    [Fact]
    public void No_expiry_date_is_always_valid() => Assert.Equal("valid", TrackingExpiryStates.Name(TrackingExpiry.StateOf(null, D("2026-11-09"), 365)));
}

/// <summary>The settings table as the REAL per-company runtime role (role-capable disposable cluster only): SELECT and UPDATE, never INSERT, DELETE or TRUNCATE; the guard also judges the role's UPDATE.</summary>
public class TrackingSettingsRuntimeRoleTests : CompanyRuntimeTestBase
{
    protected override bool RolesRequired => true;
    private CompanyRuntimeProvisioner Provisioner() => new(Configured(useRoleAdmin: true), Registry);

    private async Task<NpgsqlConnection> AsRuntime(CompanyRecord c)
    {
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(c.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(c.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<(string? State, string? Message)> Commit(NpgsqlConnection conn, params string[] statements)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.Message); }
    }

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_settings_row_can_be_read_and_changed_only_as_a_revision_and_never_inserted_deleted_truncated_or_unguarded()
    {
        await StartCompanies();
        var c = await ReadyCompany();
        await Provisioner().GrantAsync(c.Id);
        await using var rt = await AsRuntime(c);
        var role = CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal((null, null), await Commit(rt, $"SELECT {TS.ExpiringSoonDays} FROM {TS.Table}"));
        Assert.Equal("P0001", (await Commit(rt, $"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = 9")).State);              // the guard refuses a change that is not a revision
        Assert.Equal((null, null), await Commit(rt, $"UPDATE {TS.Table} SET {TS.ExpiringSoonDays} = 9, {TS.Revision} = {TS.Revision} + 1, {TS.UpdatedAtUtc} = now(), {TS.UpdatedBy} = '{Guid.NewGuid()}'"));
        Assert.Equal("42501", (await Commit(rt, $"INSERT INTO {TS.Table} ({TS.Id}, {TS.ExpiringSoonDays}) VALUES (2, 5)")).State);
        Assert.Equal("42501", (await Commit(rt, $"DELETE FROM {TS.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"TRUNCATE {TS.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"ALTER TABLE {TS.Table} DISABLE TRIGGER {TS.TrRow}")).State);
        Assert.Equal("42501", (await Commit(rt, $"DROP TRIGGER {TS.TrRow} ON {TS.Table}")).State);
        Assert.Equal("42501", (await Commit(rt, $"ALTER TABLE {TS.Table} DISABLE TRIGGER USER")).State);
    }
}
