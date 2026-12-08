using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using AU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using XC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemExpiryCorrection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S3b (plan section 6; D-256 CQ-5 and CQ-17; D-483; company migration 0059; CT30, CT20, CT15) against real PostgreSQL (disposable cluster only): the ONE allowed change of an expiry date is a privileged, reasoned, audited correction
/// that is a new append-only row (the lot and serial registers never change); every expiry decision reads the effective date, so a correction that makes stock valid again then permits its dispatch and one that makes stock expired refuses it; the
/// permission is in no preset; contradictory attributes on a receipt are still refused. The fake clock stands at 2026-11-09.
/// </summary>
public class ExpiryCorrectionTests : StockPostingTestBase
{
    private ItemView LotExp = null!, SerExp = null!;
    private ExpiryCorrectionService Corr = null!;
    private ExpiryCorrectionManagementService CorrMgmt = null!;
    private int holders;

    private async Task Prepare()
    {
        await PreparePosting();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        LotExp = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("XLOT", null, "XLOT", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, true, null, [])));
        SerExp = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("XSER", null, "XSER", 1, Fifo.GroupId, Pcs.Id, null, null, false, true, true, null, [])));
        Corr = new ExpiryCorrectionService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        CorrMgmt = new ExpiryCorrectionManagementService(Rbac, Corr);
    }

    private static StockTrackingInput Lt(string code, decimal q, string? exp, string? mfg = null) => new(code, q, exp, mfg, null);
    private static StockTrackingInput Sr(string serial, string? exp) => new(null, null, exp, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);
    private static DateOnly D(string s) => DateOnly.Parse(s);
    private Task<long> Corrections() => Rows(XC.Table);
    private Task<long> Events() => Sql<long>($"SELECT count(*) FROM {AU.Table} WHERE {AU.EventType} = {ExpiryCorrectionAuditEvents.Corrected}");
    private async Task<string> Registers() => await Sql<string>($"SELECT md5(coalesce((SELECT string_agg(l::text, ',' ORDER BY l::text) FROM {LOT.Table} l), '') || '|' || coalesce((SELECT string_agg(s::text, ',' ORDER BY s::text) FROM {SER.Table} s), ''))");

    /// <summary>A member of the company who holds ONLY the correction permission (company-wide), granted by direct SQL on the disposable system database: no ordinary route can grant it, no preset holds it.</summary>
    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(params string[] permissions)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"expiryholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"expiryrole{n}", [PermissionCatalog.Codes.ConfigView]);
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

    private Task<Hasm.Infrastructure.Identity.UserRecord> Corrector() => Holder(PermissionCatalog.Codes.StockExpiryCorrect);

    private async Task<(string? State, string? Message)> Owner(params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    private async Task<(Guid Lot, Guid Serial)> Ids(string lot = "OLD", string serial = "S-1") => (
        await Sql<Guid>($"SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.LotCode} = '{lot}'"),
        await Sql<Guid>($"SELECT {SER.Id} FROM {SER.Table} WHERE {SER.SerialNo} = '{serial}'"));

    [PostgresFact]
    public async Task CT30_a_correction_that_makes_an_expired_lot_valid_again_is_audited_with_old_and_new_date_and_then_permits_dispatch_while_the_register_never_changes()
    {
        await Prepare();
        var who = await Corrector();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 10, Lt("OLD", 10, "2026-11-12")))), Amounts(100m)));
        Fails(await Post(await Approved(Issue(W1, "2026-11-15", TL_(LotExp, 1, Lt("OLD", 1, null))))), ConfigStatus.Conflict, "lot_expired");
        var register = await Registers();

        var done = Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, " old ", null, D("2027-06-01"), "  supplier label misread  ", D("2026-11-12"))));
        Assert.Equal((D("2026-11-12"), D("2027-06-01"), "supplier label misread", who.Id, "OLD", 1L), (done.OldExpiry, done.NewExpiry, done.Reason, done.CorrectedBy, done.LotCode, await Corrections()));
        Assert.Equal(1L, await Events());
        var detail = await Sql<string>($"SELECT {AU.Detail} FROM {AU.Table} WHERE {AU.EventType} = {ExpiryCorrectionAuditEvents.Corrected}");
        Assert.Contains("old=2026-11-12", detail); Assert.Contains("new=2027-06-01", detail); Assert.Contains("reason=supplier label misread", detail); Assert.Contains("lot=OLD", detail);
        Assert.Equal(register, await Registers());                                                                   // the append-only registers are byte-identical

        Ok(await Post(await Approved(Issue(W1, "2026-11-15", TL_(LotExp, 1, Lt("OLD", 1, null))))));                // the corrected, valid lot now leaves
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-11-15", TL_(LotExp, 1, Lt("OLD", 1, null))))));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        var history = Ok(await CorrMgmt.ListAsync(who.Id, Company.Id, LotExp.Id, "OLD", null));
        Assert.Equal([(D("2026-11-12"), D("2027-06-01"))], history.Select(h => (h.OldExpiry, h.NewExpiry)));
    }

    [PostgresFact]
    public async Task A_correction_to_an_earlier_date_makes_valid_stock_expired_and_a_second_correction_chains_from_the_effective_date()
    {
        await Prepare();
        var who = await Corrector();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 10, Lt("NEW", 10, "2027-06-01")))), Amounts(100m)));
        Ok(await Post(await Approved(Issue(W1, "2026-11-10", TL_(LotExp, 1, Lt("NEW", 1, null))))));
        Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "NEW", null, D("2026-11-10"), "found spoiled", null)));
        Fails(await Post(await Approved(Issue(W1, "2026-11-10", TL_(LotExp, 1, Lt("NEW", 1, null))))), ConfigStatus.Conflict, "lot_expired");
        Fails(await Post(await Approved(Transfer(W1, W2, "2026-11-10", TL_(LotExp, 1, Lt("NEW", 1, null))))), ConfigStatus.Conflict, "lot_expired");
        var second = Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "NEW", null, D("2027-01-01"), "re-tested, fit for use", D("2026-11-10"))));
        Assert.Equal(D("2026-11-10"), second.OldExpiry);                                                              // the old date of the chain is the EFFECTIVE one, not the register date
        Ok(await Post(await Approved(Issue(W1, "2026-11-20", TL_(LotExp, 1, Lt("NEW", 1, null))))));
        Assert.Equal(2L, await Corrections());
        Assert.Equal(2L, await Events());
    }

    [PostgresFact]
    public async Task CT11_for_serials_a_correction_permits_the_dispatch_of_an_expired_serial_and_the_other_serial_is_unaffected()
    {
        await Prepare();
        var who = await Corrector();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(SerExp, 2, Sr("S-1", "2026-12-01"), Sr("S-2", "2026-12-01")))), Amounts(200m)));
        Fails(await Post(await Approved(Issue(W1, "2026-12-01", TL_(SerExp, 1, Sr("S-1", null))))), ConfigStatus.Conflict, "serial_expired");
        var done = Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(SerExp.Id, null, "s-1", D("2027-03-01"), "wrong year on the label", null)));
        Assert.Equal(("S-1", D("2026-12-01"), D("2027-03-01")), (done.Serial, done.OldExpiry, done.NewExpiry));
        Fails(await Post(await Approved(Issue(W1, "2026-12-01", TL_(SerExp, 1, Sr("S-2", null))))), ConfigStatus.Conflict, "serial_expired");
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-12-01", TL_(SerExp, 1, Sr("S-1", null))))));
        Ok(await Post(await Approved(Issue(W2, "2026-12-02", TL_(SerExp, 1, Sr("S-1", null))))));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task CQ17_a_receipt_that_names_an_existing_lot_may_state_the_register_date_or_the_effective_date_any_other_date_is_still_refused_and_nothing_is_silently_replaced()
    {
        await Prepare();
        var who = await Corrector();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 5, Lt("OLD", 5, "2026-12-01")))), Amounts(50m)));
        Fails(await Post(await Approved(Receipt(W1, "2026-03-02", TL_(LotExp, 1, Lt("OLD", 1, "2027-01-01")))), Amounts(10m)), ConfigStatus.Conflict, "lot_attribute_mismatch");   // contradictory before any correction
        Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "OLD", null, D("2027-01-01"), "label error", null)));
        var registers = await Registers();
        Fails(await Post(await Approved(Receipt(W1, "2026-03-03", TL_(LotExp, 1, Lt("OLD", 1, "2027-02-02")))), Amounts(10m)), ConfigStatus.Conflict, "lot_attribute_mismatch");   // any other date stays a contradiction
        Fails(await Post(await Approved(Receipt(W1, "2026-03-03", TL_(LotExp, 1, Lt("OLD", 1, "2026-12-02")))), Amounts(10m)), ConfigStatus.Conflict, "lot_attribute_mismatch");
        Ok(await Post(await Approved(Receipt(W1, "2026-03-04", TL_(LotExp, 1, Lt("OLD", 1, "2026-12-01")))), Amounts(10m)));                                                         // the register date is not a contradiction
        Ok(await Post(await Approved(Receipt(W1, "2026-03-05", TL_(LotExp, 2, Lt("OLD", 2, "2027-01-01")))), Amounts(20m)));                                                         // nor is the effective date
        Assert.Equal(registers, await Registers());
        Assert.Equal(8m, await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table}"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task D483_an_expiry_only_batch_keeps_its_code_the_original_date_may_be_received_again_after_a_correction_even_when_it_has_expired_and_the_corrected_batch_dispatches()
    {
        await Prepare();
        var who = await Corrector();
        var batch = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("XBATCH", null, "XBATCH", 1, Fifo.GroupId, Pcs.Id, null, null, false, false, true, null, [])));
        StockTrackingInput Day(decimal q, string exp) => new(null, q, exp, null, null);
        Ok(await Post(await Approved(Receipt(W1, "2026-11-01", TL_(batch, 3, Day(3, "2026-11-12")))), Amounts(30m)));
        Clock.Advance(TimeSpan.FromDays(5));                                                                           // 2026-11-14: the original date has passed
        Fails(await Post(await Approved(Issue(W1, "2026-11-14", TL_(batch, 1, Day(1, "2026-11-12"))))), ConfigStatus.Conflict, "lot_expired");
        Fails(await Post(await Approved(Receipt(W1, "2026-11-14", TL_(batch, 1, Day(1, "2026-11-12")))), Amounts(10m)), ConfigStatus.Conflict, "receipt_expired");   // uncorrected: refused
        Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(batch.Id, "2026-11-12", null, D("2027-01-01"), "wrong day on the delivery note", null)));
        Ok(await Post(await Approved(Receipt(W1, "2026-11-14", TL_(batch, 1, Day(1, "2026-11-12")))), Amounts(10m)));   // the original date is the batch code: accepted, judged by the effective date
        Ok(await Post(await Approved(Issue(W1, "2026-11-14", TL_(batch, 2, Day(2, "2026-11-12"))))));
        Assert.Equal(2m, await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table}"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Every_refusal_is_a_stable_code_and_writes_nothing_neither_a_row_nor_an_audit_event()
    {
        await Prepare();
        var who = await Corrector();
        var lotOnly = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("LONLY", null, "LONLY", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 8, Lt("A", 5, "2026-12-01", "2026-06-01"), Lt("B", 3, "2027-06-01")), TL_(lotOnly, 4, Lt("LO", 4, null)), TL_(SerExp, 1, Sr("S-1", "2026-12-01")))), Amounts(80m, 40m, 10m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-02", TL_(LotExp, 1, Lt("C", 1, "2027-06-01")))), Amounts(10m)));
        ExpiryCorrectionInput In(Guid? item, string? lot, string? serial, string? date, string? reason, string? expected = null) =>
            new(item, lot, serial, date is null ? null : D(date), reason, expected is null ? null : D(expected));
        async Task<ConfigResult<ExpiryCorrectionView>> Try(ExpiryCorrectionInput i) => await CorrMgmt.CorrectAsync(who.Id, Company.Id, i);

        Fails(await Try(In(LotExp.Id, "A", null, "2027-01-01", null)), ConfigStatus.Invalid, "validation_failed");
        Fails(await Try(In(LotExp.Id, "A", null, "2027-01-01", "   ")), ConfigStatus.Invalid, "validation_failed");
        Fails(await Try(In(LotExp.Id, "A", null, "2027-01-01", new string('x', 501))), ConfigStatus.Invalid, "validation_failed");
        Fails(await Try(In(LotExp.Id, "A", null, "2027-01-01", "bad\u0007reason")), ConfigStatus.Invalid, "validation_failed");
        Fails(await Try(In(LotExp.Id, "A", "S-1", "2027-01-01", "r")), ConfigStatus.Invalid, "validation_failed");     // both
        Fails(await Try(In(LotExp.Id, null, null, "2027-01-01", "r")), ConfigStatus.Invalid, "validation_failed");     // neither
        Fails(await Try(In(LotExp.Id, "A", null, null, "r")), ConfigStatus.Invalid, "validation_failed");
        Fails(await Try(In(null, "A", null, "2027-01-01", "r")), ConfigStatus.Invalid, "validation_failed");
        Fails(await Try(In(Guid.NewGuid(), "A", null, "2027-01-01", "r")), ConfigStatus.NotFound, "item_not_found");
        Fails(await Try(In(LotExp.Id, "NOPE", null, "2027-01-01", "r")), ConfigStatus.NotFound, "lot_not_found");
        Fails(await Try(In(SerExp.Id, null, "NOPE", "2027-01-01", "r")), ConfigStatus.NotFound, "serial_not_found");
        Fails(await Try(In(lotOnly.Id, "LO", null, "2027-01-01", "r")), ConfigStatus.Conflict, "expiry_correction_item_not_expiry");
        Fails(await Try(In(LotExp.Id, "A", null, "2026-12-01", "r")), ConfigStatus.Conflict, "expiry_correction_unchanged");
        Fails(await Try(In(LotExp.Id, "A", null, "2027-01-01", "r", "2026-12-02")), ConfigStatus.Conflict, "expiry_correction_stale");
        Fails(await Try(In(LotExp.Id, "A", null, "2026-05-31", "r")), ConfigStatus.Conflict, "expiry_correction_before_manufacture");
        Ok(await Try(In(LotExp.Id, "C", null, "2026-05-31", "r")));                                                       // a lot without a manufacturing date has no lower bound
        Assert.Equal((1L, 1L), (await Corrections(), await Events()));                                                  // only that last, valid correction of lot C (no manufacturing date) exists
        Assert.Equal(D("2026-12-01"), await Sql<DateOnly>($"SELECT {LOT.ExpiresOn} FROM {LOT.Table} WHERE {LOT.LotCode} = 'A'"));
        Assert.Equal(D("2026-12-01"), await Sql<DateOnly>($"SELECT {SER.ExpiresOn} FROM {SER.Table} WHERE {SER.SerialNo} = 'S-1'"));
    }

    [PostgresFact]
    public async Task CT20_the_permission_is_in_no_preset_the_administrator_and_other_members_are_refused_and_a_holder_of_only_a_neighbouring_permission_too_and_nothing_is_written()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 5, Lt("OLD", 5, "2026-11-12")))), Amounts(50m)));
        var input = new ExpiryCorrectionInput(LotExp.Id, "OLD", null, D("2027-06-01"), "r", null);
        Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains(PermissionCatalog.Codes.StockExpiryCorrect));
        Fails(await CorrMgmt.CorrectAsync(Admin.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");                                       // the Company Administrator preset does not hold it
        var other = await Holder(PermissionCatalog.Codes.StockDocsPost, PermissionCatalog.Codes.StockDocsApprove, PermissionCatalog.Codes.InventorySettingsConfigure, PermissionCatalog.Codes.ItemsUpdate);
        Fails(await CorrMgmt.CorrectAsync(other.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");
        Fails(await CorrMgmt.ListAsync(other.Id, Company.Id, LotExp.Id, null, null), ConfigStatus.Forbidden, "forbidden");
        Fails(await CorrMgmt.ListAsync(Admin.Id, Company.Id, LotExp.Id, null, null), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal((0L, 0L), (await Corrections(), await Events()));
        var holder = await Corrector();
        Ok(await CorrMgmt.CorrectAsync(holder.Id, Company.Id, input));
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.StockExpiryCorrect));
        Assert.True(PermissionCatalog.Default.TryGet(PermissionCatalog.Codes.StockExpiryCorrect, out var p));
        Assert.Equal((ScopeKind.Company, PermissionAction.Correct), (p!.Resource.Scope, p.Action));
        // the company-wide permission cannot be granted through the ordinary role route to the administrator either
        var refused = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, "expiry corrector", [PermissionCatalog.Codes.StockExpiryCorrect]);
        Assert.False(refused.IsOk);
    }

    [PostgresFact]
    public async Task PostgreSQL_refuses_every_other_writer_update_delete_truncate_stale_or_contradictory_rows_and_the_lot_register_stays_append_only()
    {
        await Prepare();
        var who = await Corrector();
        var lotOnly = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("LONLY", null, "LONLY", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 5, Lt("OLD", 5, "2026-12-01", "2026-06-01")), TL_(SerExp, 1, Sr("S-1", "2026-12-01")), TL_(lotOnly, 2, Lt("LO", 2, null)))), Amounts(50m, 10m, 20m)));
        var ids = await Ids();
        var lotOnlyLot = await Sql<Guid>($"SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.LotCode} = 'LO'");
        Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "OLD", null, D("2027-01-01"), "r", null)));

        string Insert(Guid item, string? lot, string? serial, string old, string @new, string reason) =>
            $"INSERT INTO {XC.Table} ({XC.Id}, {XC.ItemId}, {XC.LotId}, {XC.SerialId}, {XC.OldExpiresOn}, {XC.NewExpiresOn}, {XC.Reason}, {XC.CorrectedBy}, {XC.CreatedAtUtc}) VALUES ('{Guid.NewGuid()}', '{item}', {lot ?? "NULL"}, {serial ?? "NULL"}, '{old}', '{@new}', '{reason}', '{Guid.NewGuid()}', now())";
        string L_(Guid g) => $"'{g}'";

        Assert.Equal((null, null), await Owner(Insert(LotExp.Id, L_(ids.Lot), null, "2027-01-01", "2027-02-01", "chained")));                            // a valid raw chain step is accepted (the guard judges, not the caller)
        Assert.Contains("append-only", (await Owner($"UPDATE {XC.Table} SET {XC.Reason} = 'edited'")).Message);
        Assert.Contains("append-only", (await Owner($"DELETE FROM {XC.Table}")).Message);
        Assert.Contains("never emptied", (await Owner($"TRUNCATE {XC.Table}")).Message);
        Assert.Contains("append-only", (await Owner($"UPDATE {LOT.Table} SET {LOT.ExpiresOn} = '2030-01-01'")).Message);                                // the lot register stays append-only (S1b)
        Assert.Contains("expiry_correction_stale", (await Owner(Insert(LotExp.Id, L_(ids.Lot), null, "2026-12-01", "2027-03-01", "uses the register date"))).Message);
        Assert.Contains("expiry_correction_stale", (await Owner(Insert(LotExp.Id, L_(ids.Lot), null, "2026-12-15", "2027-03-01", "invented old date"))).Message);
        Assert.Contains("expiry_correction_item_not_expiry", (await Owner(Insert(lotOnly.Id, L_(lotOnlyLot), null, "2027-01-01", "2027-03-01", "x"))).Message);
        Assert.Contains("expiry_correction_target_mismatch", (await Owner(Insert(SerExp.Id, L_(ids.Lot), null, "2026-12-01", "2027-03-01", "x"))).Message);
        Assert.Contains("expiry_correction_before_manufacture", (await Owner(Insert(LotExp.Id, L_(ids.Lot), null, "2027-02-01", "2026-05-01", "x"))).Message);
        Assert.Equal("23514", (await Owner(Insert(LotExp.Id, L_(ids.Lot), null, "2027-02-01", "2027-02-01", "same"))).State);                            // old equals new
        Assert.Equal("23514", (await Owner(Insert(LotExp.Id, L_(ids.Lot), null, "2027-02-01", "2027-03-01", ""))).State);                                // empty reason
        Assert.Equal("23514", (await Owner(Insert(LotExp.Id, L_(ids.Lot), null, "2027-02-01", "2027-03-01", " padded "))).State);                        // not trimmed
        Assert.Equal("23514", (await Owner(Insert(LotExp.Id, L_(ids.Lot), L_(ids.Serial), "2027-02-01", "2027-03-01", "both"))).State);
        Assert.Contains("expiry_correction_target_mismatch", (await Owner(Insert(LotExp.Id, null, null, "2027-02-01", "2027-03-01", "neither"))).Message);
        Assert.Contains("expiry_correction_item_not_expiry", (await Owner(Insert(Guid.NewGuid(), L_(ids.Lot), null, "2027-02-01", "2027-03-01", "x"))).Message);   // unknown item
        Assert.Contains("expiry_correction_target_mismatch", (await Owner(Insert(LotExp.Id, L_(Guid.NewGuid()), null, "2027-02-01", "2027-03-01", "x"))).Message);   // unknown lot
        Assert.Equal(2L, await Corrections());
    }

    [PostgresFact]
    public async Task M1_a_supplied_sequence_number_is_overwritten_so_the_order_cannot_be_forged_and_later_corrections_still_resolve()
    {
        await Prepare();
        var who = await Corrector();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 5, Lt("OLD", 5, "2026-12-01")))), Amounts(50m)));
        var ids = (Lot: await Sql<Guid>($"SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.LotCode} = 'OLD'"), Serial: Guid.Empty);
        string Raw(string old, string @new, string extra) =>
            $"INSERT INTO {XC.Table} ({XC.Id}, {XC.Seq}, {XC.ItemId}, {XC.LotId}, {XC.SerialId}, {XC.OldExpiresOn}, {XC.NewExpiresOn}, {XC.Reason}, {XC.CorrectedBy}, {XC.CreatedAtUtc}) {extra} VALUES ('{Guid.NewGuid()}', 999999, '{LotExp.Id}', '{ids.Lot}', NULL, '{old}', '{@new}', 'forged order', '{Guid.NewGuid()}', now())";
        Assert.Equal((null, null), await Owner(Raw("2026-12-01", "2027-01-01", "OVERRIDING SYSTEM VALUE")));                    // the writer tries to choose the order
        Assert.Equal(1L, await Sql<long>($"SELECT {XC.Seq} FROM {XC.Table}"));                                                  // the guard assigned it
        var next = Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "OLD", null, D("2027-03-01"), "audited correction after the raw row", D("2027-01-01"))));
        Assert.Equal((D("2027-01-01"), 2L), (next.OldExpiry, next.Seq));
        Assert.Equal([1L, 2L], await Seqs());
        Assert.Equal(D("2027-03-01"), Assert.Single(Ok(await CorrMgmt.ListAsync(who.Id, Company.Id, LotExp.Id, "OLD", null)), h => h.Seq == 2).NewExpiry);
        Ok(await Post(await Approved(Receipt(W1, "2026-03-02", TL_(LotExp, 1, Lt("OLD", 1, "2027-03-01")))), Amounts(10m)));       // the effective date is now the audited one
        Fails(await Post(await Approved(Receipt(W1, "2026-03-03", TL_(LotExp, 1, Lt("OLD", 1, "2027-01-01")))), Amounts(10m)), ConfigStatus.Conflict, "lot_attribute_mismatch");
    }

    private async Task<List<long>> Seqs()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT {XC.Seq} FROM {XC.Table} ORDER BY {XC.Seq}", conn);
        var list = new List<long>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(r.GetInt64(0));
        return list;
    }

    [PostgresFact]
    public async Task Two_overlapping_corrections_of_the_same_lot_are_serialised_by_the_chain_index_the_overlap_is_forced_and_the_late_one_is_stale()
    {
        await Prepare();
        var who = await Corrector();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 5, Lt("OLD", 5, "2026-12-01")))), Amounts(50m)));
        var ids = (Lot: await Sql<Guid>($"SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.LotCode} = 'OLD'"), Serial: Guid.Empty);
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var first = new NpgsqlCommand($"INSERT INTO {XC.Table} ({XC.Id}, {XC.ItemId}, {XC.LotId}, {XC.OldExpiresOn}, {XC.NewExpiresOn}, {XC.Reason}, {XC.CorrectedBy}, {XC.CreatedAtUtc}) VALUES ('{Guid.NewGuid()}', '{LotExp.Id}', '{ids.Lot}', '2026-12-01', '2027-01-01', 'first, uncommitted', '{Guid.NewGuid()}', now())", conn, tx))
            await first.ExecuteNonQueryAsync();
        var late = CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "OLD", null, D("2027-02-01"), "second", null));   // reads the committed date and blocks on the chain index at its INSERT
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await Sql<long>("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'") == 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "the second correction never blocked on the first");
            Assert.False(late.IsCompleted, "the second correction finished although the first is uncommitted");
            await Task.Delay(50);
        }
        await tx.CommitAsync();
        var lost = await late;
        Assert.Equal((ConfigStatus.Conflict, "expiry_correction_stale"), (lost.Status, lost.Code));
        Assert.Equal((1L, 0L), (await Corrections(), await Events()));
    }

    [PostgresFact]
    public async Task A_reason_of_the_maximum_length_commits_with_the_correction_and_its_audit_detail_is_truncated_never_refused()
    {
        await Prepare();
        var who = await Corrector();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotExp, 5, Lt("OLD", 5, "2026-12-01")))), Amounts(50m)));
        Ok(await CorrMgmt.CorrectAsync(who.Id, Company.Id, new ExpiryCorrectionInput(LotExp.Id, "OLD", null, D("2027-01-01"), new string('r', 500), null)));
        Assert.Equal((1L, 1L), (await Corrections(), await Events()));
        Assert.True((await Sql<string>($"SELECT {AU.Detail} FROM {AU.Table} WHERE {AU.EventType} = {ExpiryCorrectionAuditEvents.Corrected}")).Length <= AuditEventData.MaxDetailLength);
        Assert.Equal(500, await Sql<int>($"SELECT char_length({XC.Reason}) FROM {XC.Table}"));
    }

    [Fact]
    public void The_audit_code_is_unique_among_the_inventory_audit_codes_and_outside_the_neighbouring_blocks()
    {
        short[] others = [TrackingAuditEvents.GateActivated, TrackingAuditEvents.GateActivationRefused, NegativeStockAuditEvents.SettingsSaved, NegativeStockAuditEvents.ObligationsReversed, StockPostingAuditEvents.Posted, StockPostingAuditEvents.Reversed, StockAdjustmentAuditEvents.Generated];
        Assert.Equal(1192, ExpiryCorrectionAuditEvents.Corrected);
        Assert.DoesNotContain(ExpiryCorrectionAuditEvents.Corrected, others);
    }
}
