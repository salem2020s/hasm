using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using AU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using CO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using H = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReassignment;
using HL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReassignmentLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using PAR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntryParent;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared set-up of the tracking reassignment suites (Phase 3.8C slice S4b, CQ-14 (a), D-485, company migration 0061): items with lots received through real postings, the three actors (creator, submitter, approver) and raw-SQL helpers. The fake clock stands at 2026-11-09.
/// </summary>
public abstract class TrackingReassignmentTestBase : StockPostingTestBase
{
    protected const string Guard = "P0001";
    protected ItemView LotItem = null!, ExpItem = null!, SerItem = null!;
    protected Hasm.Infrastructure.Identity.UserRecord U2 = null!, U3 = null!;
    protected TrackingReassignmentService Svc = null!;
    protected TrackingReassignmentManagementService Mgmt = null!;
    protected ExpiryCorrectionService Corr = null!;
    private int holders;

    protected virtual CompanyDatabaseResolver ServiceResolver => Resolver;

    protected async Task PrepareReassign(bool gateOn = true)
    {
        await PreparePosting();
        if (gateOn) await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        LotItem = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("RLOT", null, "RLOT", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        ExpItem = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("REXP", null, "REXP", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, true, null, [])));
        SerItem = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("RSER", null, "RSER", 1, Fifo.GroupId, Pcs.Id, null, null, false, true, false, null, [])));
        U2 = await NewUser("reassign2"); U3 = await NewUser("reassign3");
        var tx = new CompanyAuditedTransactions(ServiceResolver, Audit, Clock);
        Svc = new TrackingReassignmentService(ServiceResolver, tx, Clock);
        Mgmt = new TrackingReassignmentManagementService(Rbac, Svc);
        Corr = new ExpiryCorrectionService(ServiceResolver, tx, Clock);
    }

    protected static StockTrackingInput Lt(string code, decimal q, string? exp = null) => new(code, q, exp, null, null);
    protected StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);
    protected static DateOnly D(string s) => DateOnly.Parse(s);

    /// <summary>Receives the lots through a real receipt posting (cost 10 per piece).</summary>
    protected async Task Receive(ItemView item, string date, params (string Lot, decimal Qty, string? Exp)[] lots)
    {
        var total = lots.Sum(l => l.Qty);
        Ok(await Post(await Approved(Receipt(W1, date, TL_(item, total, [.. lots.Select(l => Lt(l.Lot, l.Qty, l.Exp))]))), Amounts(total * 10m)));
    }

    protected static TrackingReassignmentInput Input(ItemView item, string from, string to, decimal qty, string date = "2026-11-10", Guid? warehouse = null, string reason = "labelled with the wrong lot code") =>
        new(warehouse, D(date), "REF-1", reason, [new TrackingReassignmentLineInput(item.Id, from, to, qty)]);

    protected TrackingReassignmentInput In(ItemView item, string from, string to, decimal qty, string date = "2026-11-10", string reason = "labelled with the wrong lot code") => Input(item, from, to, qty, date, W1.Id, reason);

    protected async Task<TrackingReassignmentView> Draft(TrackingReassignmentInput input) => Ok(await Svc.CreateAsync(Admin.Id, Company.Id, input));
    protected async Task<TrackingReassignmentView> Submitted(TrackingReassignmentInput input)
    {
        var d = await Draft(input);
        return Ok(await Svc.SubmitAsync(U2.Id, Company.Id, d.Id, d.Revision));
    }

    protected Task<ConfigResult<TrackingReassignmentView>> Approve(TrackingReassignmentView s, Guid? by = null) => Svc.ApproveAsync(by ?? U3.Id, Company.Id, s.Id, s.Revision);

    protected async Task<TrackingReassignmentView> Posted(TrackingReassignmentInput input) => Ok(await Approve(await Submitted(input)));

    protected async Task<decimal> Bal(ItemView item, string lot, Guid? warehouse = null) =>
        await Sql<decimal?>($"SELECT b.{TB.Quantity} FROM {TB.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{TB.LotId} WHERE b.{TB.ItemId} = '{item.Id}' AND b.{TB.WarehouseId} = '{warehouse ?? W1.Id}' AND l.{LOT.LotCode} = '{lot}'") ?? 0m;

    /// <summary>A digest of everything cost and accounting: operations, entries, positions, stock postings and journals (a reassignment must leave all of it byte-identical, T5).</summary>
    protected async Task<string> CostDigest() => string.Join("|", await Task.WhenAll(new[] { CO.Table, CE.Table, CP.Table, SP.Table, JE.Table }.Select(t =>
        Sql<string>($"SELECT '{t}=' || COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));

    protected Task<long> Headers() => Sql<long>($"SELECT count(*) FROM {H.Table}");
    protected Task<long> Entries() => Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {PAR.ReassignmentId} IS NOT NULL");
    protected Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {AU.Table} WHERE {AU.EventType} = {type}");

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

    protected async Task<Guid> LotId(ItemView item, string code) => await Sql<Guid>($"SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.ItemId} = '{item.Id}' AND {LOT.LotCode} = '{code}'");

    /// <summary>An entry of the reassignment parent as raw SQL (every value chosen by the writer).</summary>
    protected static string RawEntry(Guid? reassignment, int? line, Guid? posting, int? postingLine, Guid item, Guid warehouse, Guid lot, int direction, decimal qty, string date = "2026-11-10", string created = "now()", string? overriding = null) =>
        $"INSERT INTO {TE.Table} ({PAR.ReassignmentId}, {PAR.ReassignmentLineNo}, {TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) {overriding} VALUES " +
        $"({Q(reassignment)}, {(line is null ? "NULL" : line.ToString())}, {Q(posting)}, {(postingLine is null ? "NULL" : postingLine.ToString())}, '{item}', '{warehouse}', '{lot}', {direction}, {qty}, DATE '{date}', {created})";

    protected static string Q(Guid? g) => g is null ? "NULL" : $"'{g}'";

    protected async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(params string[] permissions)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"reassignholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"reassignrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions.Distinct().Where(p => p != PermissionCatalog.Codes.ConfigView))   // the new role already holds ConfigView (CreateRoleAsync above): inserting it again violates the role-permission primary key
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, {SystemSchema.RoleAssignment.GrantedBy}, {SystemSchema.RoleAssignment.GrantedAtUtc}) VALUES (@i, @u, @c, @r, 0, NULL, @g, now())", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }
}

/// <summary>
/// Phase 3.8C slice S4b (plan S4b, CQ-14 (a); D-485 = OQ-7 option (a); company migration 0061; CT25, CT26, CT16, T5, T12, N1) against real PostgreSQL (disposable cluster only): a quantity-only document moves quantity between lots of one item and warehouse with NO cost entry and NO
/// journal; one numbered, independently approved, period-checked document; every reassignment nets to zero; an EXPIRED source lot is refused by its EFFECTIVE expiry; the database refuses forged entries; nothing works unless the per-company gate is ON.
/// </summary>
public class TrackingReassignmentTests : TrackingReassignmentTestBase
{
    [PostgresFact]
    public async Task CT25_an_approved_reassignment_moves_the_quantity_between_lots_with_no_cost_entry_no_journal_and_no_change_of_any_cost_figure_and_nets_to_zero_per_item_and_warehouse()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));
        var digest = await CostDigest();
        var counts = await Counts();

        var draft = await Draft(In(LotItem, "A", "B", 4));
        Assert.Equal((1, null, 1L), (draft.Status, draft.Number, draft.Revision));
        var submitted = Ok(await Svc.SubmitAsync(U2.Id, Company.Id, draft.Id, draft.Revision));
        Assert.Equal(2, submitted.Status);
        Assert.Equal((10m, 5m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));                                  // nothing moves before the decision
        var posted = Ok(await Approve(submitted));

        Assert.Equal((3, U3.Id, "TR-2026-000001"), (posted.Status, posted.DecidedBy, posted.Number));                  // numbered at approval (prefix TR, per fiscal year)
        Assert.Equal((6m, 9m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));
        Assert.Equal(digest, await CostDigest());                                                                       // T5: no cost operation, entry, position, posting or journal changed
        Assert.Equal(counts, await Counts());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Equal(2L, await Entries());
        var rows = await Sql<string>($"SELECT string_agg({TE.Direction}::text || ':' || {TE.BaseQuantity}::text || ':' || ({TE.PostingId} IS NULL)::text || ':' || ({TE.SerialId} IS NULL)::text, ',' ORDER BY {TE.Direction}) FROM {TE.Table} WHERE {PAR.ReassignmentId} = '{posted.Id}'");
        Assert.Equal("1:4.0000000000:true:true,2:4.0000000000:true:true", rows);
        Assert.Equal(0m, await Sql<decimal>($"SELECT COALESCE(SUM(CASE {TE.Direction} WHEN 1 THEN {TE.BaseQuantity} ELSE -{TE.BaseQuantity} END), 0) FROM {TE.Table} WHERE {PAR.ReassignmentId} = '{posted.Id}'"));   // nets to zero per item and warehouse
        Assert.Equal((1L, 1L, 1L, 0L, 0L), (await Events(TrackingReassignmentAuditEvents.Created), await Events(TrackingReassignmentAuditEvents.Submitted), await Events(TrackingReassignmentAuditEvents.Posted), await Events(TrackingReassignmentAuditEvents.Rejected), await Events(TrackingReassignmentAuditEvents.Cancelled)));
        var detail = await Sql<string>($"SELECT {AU.Detail} FROM {AU.Table} WHERE {AU.EventType} = {TrackingReassignmentAuditEvents.Posted}");
        Assert.Contains("TR-2026-000001", detail); Assert.Contains("no cost entry, no journal", detail);

        // the second document gets the next number; the lot can also be emptied by a later reassignment, back and forth
        var second = await Posted(In(LotItem, "B", "A", 9, "2026-11-11"));
        Assert.Equal("TR-2026-000002", second.Number);
        Assert.Equal((15m, 0m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));
        Assert.Equal(digest, await CostDigest());
        Assert.Equal(4L, await Entries());
        var read = await Svc.GetAsync(Company.Id, posted.Id);
        Assert.Equal(("A", "B", 4m), (read!.Lines.Single().FromLot, read.Lines.Single().ToLot, read.Lines.Single().Quantity));
        Assert.Equal(new[] { second.Id, posted.Id }.Order(), (await Svc.ListAsync(Company.Id)).Select(v => v.Id).Order());
    }

    [PostgresFact]
    public async Task Everything_stays_refused_while_the_per_company_gate_is_off_which_is_the_default_and_the_oq3_refusal_of_the_activation_is_unchanged()
    {
        await PrepareReassign(gateOn: false);
        Assert.False(await Sql<bool>($"SELECT {CompanySchema.TrackingGate.Active} FROM {CompanySchema.TrackingGate.Table}"));
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1)), ConfigStatus.Conflict, "reassignment_tracking_not_active");
        Fails(await Svc.SubmitAsync(Admin.Id, Company.Id, Guid.NewGuid(), 1), ConfigStatus.Conflict, "reassignment_tracking_not_active");
        Fails(await Svc.ApproveAsync(U3.Id, Company.Id, Guid.NewGuid(), 1), ConfigStatus.Conflict, "reassignment_tracking_not_active");
        Assert.Equal(0L, await Headers());
        // the owner switches the gate OFF again after a document exists: the pending document can no longer be approved (fail closed)
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        await Receive(LotItem, "2026-03-01", ("A", 3, null), ("B", 1, null));
        var s = await Submitted(In(LotItem, "A", "B", 1));
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), false);
        Fails(await Approve(s), ConfigStatus.Conflict, "reassignment_tracking_not_active");
        Assert.Equal(0L, await Entries());
        // the activation (S2f) still refuses until the company has recorded the OQ-3 acknowledgement (D-488): the refusal code is in force and no constant answers the question
        var activation = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "src", "backend", "Hasm.Infrastructure", "Inventory", "TrackingActivation.cs"));
        Assert.Contains("tracking_activation_awaits_quantity_only_acknowledgement", activation);
        Assert.DoesNotContain("Oq3Answered", activation);
    }

    [PostgresFact]
    public async Task CT26_approval_is_independent_of_creator_last_editor_and_submitter_in_the_service_and_in_the_database()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));
        // creator submits and tries to approve; the submitter (another person) cannot approve; the last editor cannot approve
        var d = await Draft(In(LotItem, "A", "B", 2));
        var edited = Ok(await Svc.UpdateAsync(U3.Id, Company.Id, d.Id, d.Revision, "REF-2", "corrected reason"));
        Assert.Equal((2L, U3.Id, "corrected reason"), (edited.Revision, edited.LastEditedBy, edited.Reason));
        var s = Ok(await Svc.SubmitAsync(U2.Id, Company.Id, edited.Id, edited.Revision));
        Assert.Equal((Admin.Id, U3.Id, U2.Id), (s.CreatedBy, s.LastEditedBy, s.SubmittedBy));
        foreach (var who in new[] { Admin.Id, U3.Id, U2.Id })
        {
            Fails(await Svc.ApproveAsync(who, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "self_approval_not_allowed");
            Fails(await Svc.RejectAsync(who, Company.Id, s.Id, s.Revision, "no"), ConfigStatus.Conflict, "self_approval_not_allowed");
        }
        Assert.Equal(0L, await Entries());
        // the DATABASE repeats the rule: the owner (all privileges) cannot post it as the creator, the last editor or the submitter either, and cannot post without the entries
        foreach (var who in new[] { Admin.Id, U3.Id, U2.Id })
        {
            var attempt = await Owner($"UPDATE {H.Table} SET {H.Status} = 3, {H.Number} = 'X-1', {H.FiscalYearId} = (SELECT {CompanySchema.FiscalYear.Id} FROM {CompanySchema.FiscalYear.Table} LIMIT 1), {H.DecidedBy} = '{who}', {H.DecidedAtUtc} = now() WHERE {H.Id} = '{s.Id}'");
            Assert.Equal(Guard, attempt.State);                                                                         // the guard stops it first (no entries)
            var check = await Owner($"ALTER TABLE {H.Table} DISABLE TRIGGER USER", $"UPDATE {H.Table} SET {H.Status} = 3, {H.Number} = 'X-1', {H.FiscalYearId} = (SELECT {CompanySchema.FiscalYear.Id} FROM {CompanySchema.FiscalYear.Table} LIMIT 1), {H.DecidedBy} = '{who}', {H.DecidedAtUtc} = now() WHERE {H.Id} = '{s.Id}'");
            Assert.Equal("23514", check.State);                                                                         // with every trigger off, the row check of the header alone still refuses the creator, last editor and submitter
        }
        var third = await NewUser("reassign4");
        var noEntries = await Owner($"UPDATE {H.Table} SET {H.Status} = 3, {H.Number} = 'X-1', {H.FiscalYearId} = (SELECT {CompanySchema.FiscalYear.Id} FROM {CompanySchema.FiscalYear.Table} LIMIT 1), {H.DecidedBy} = '{third.Id}', {H.DecidedAtUtc} = now() WHERE {H.Id} = '{s.Id}'");
        Assert.Equal((Guard, true), (noEntries.State, noEntries.Message!.Contains("exactly one out and one in entry per line")));
        // an independent person approves it
        var done = Ok(await Svc.ApproveAsync(third.Id, Company.Id, s.Id, s.Revision));
        Assert.Equal((3, third.Id), (done.Status, done.DecidedBy));
        // a posted document is final: no change, no deletion, no truncation, not even by the owner
        Assert.Equal(Guard, (await Owner($"UPDATE {H.Table} SET {H.Reason} = 'x' WHERE {H.Id} = '{s.Id}'")).State);
        Assert.Equal(Guard, (await Owner($"UPDATE {H.Table} SET {H.Status} = 5, {H.CancelledBy} = '{Admin.Id}', {H.CancelledAtUtc} = now(), {H.CancelReason} = 'x', {H.DecidedBy} = NULL, {H.DecidedAtUtc} = NULL, {H.Number} = NULL, {H.FiscalYearId} = NULL WHERE {H.Id} = '{s.Id}'")).State);
        Assert.Equal(Guard, (await Owner($"DELETE FROM {H.Table}")).State);
        Assert.Equal(Guard, (await Owner($"TRUNCATE {H.Table} CASCADE")).State);
        Fails(await Svc.CancelAsync(Admin.Id, Company.Id, s.Id, done.Revision, "oops"), ConfigStatus.Conflict, "invalid_status");
        Fails(await Svc.ApproveAsync(third.Id, Company.Id, s.Id, done.Revision), ConfigStatus.Conflict, "invalid_status");
    }

    [PostgresFact]
    public async Task Reject_cancel_edit_and_the_revision_fences_work_and_a_rejected_or_cancelled_document_never_moves_stock()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));
        var digest = await CostDigest();
        var s = await Submitted(In(LotItem, "A", "B", 2));
        Fails(await Svc.ApproveAsync(U3.Id, Company.Id, s.Id, null), ConfigStatus.PreconditionRequired, "precondition_required");
        Fails(await Svc.ApproveAsync(U3.Id, Company.Id, s.Id, s.Revision + 3), ConfigStatus.PreconditionFailed, "revision_conflict");
        Fails(await Svc.RejectAsync(U3.Id, Company.Id, s.Id, s.Revision, "  "), ConfigStatus.Invalid, "validation_failed");
        var rejected = Ok(await Svc.RejectAsync(U3.Id, Company.Id, s.Id, s.Revision, "wrong lot"));
        Assert.Equal((4, "wrong lot", U3.Id), (rejected.Status, rejected.DecisionNote, rejected.DecidedBy));
        Fails(await Approve(rejected), ConfigStatus.Conflict, "invalid_status");
        Fails(await Svc.CancelAsync(Admin.Id, Company.Id, rejected.Id, rejected.Revision, "x"), ConfigStatus.Conflict, "invalid_status");
        var d = await Draft(In(LotItem, "A", "B", 1));
        Fails(await Svc.SubmitAsync(U2.Id, Company.Id, Guid.NewGuid(), 1), ConfigStatus.NotFound, "reassignment_not_found");
        Fails(await Svc.CancelAsync(Admin.Id, Company.Id, d.Id, d.Revision, " "), ConfigStatus.Invalid, "validation_failed");
        var cancelled = Ok(await Svc.CancelAsync(Admin.Id, Company.Id, d.Id, d.Revision, "not needed"));
        Assert.Equal((5, "not needed"), (cancelled.Status, cancelled.CancelReason));
        Fails(await Svc.SubmitAsync(U2.Id, Company.Id, cancelled.Id, cancelled.Revision), ConfigStatus.Conflict, "invalid_status");
        var d2 = await Draft(In(LotItem, "A", "B", 1));
        var c2 = Ok(await Svc.SubmitAsync(U2.Id, Company.Id, d2.Id, d2.Revision));
        Assert.Equal(5, Ok(await Svc.CancelAsync(U3.Id, Company.Id, c2.Id, c2.Revision, "withdrawn")).Status);           // a submitted document can be cancelled
        Fails(await Svc.UpdateAsync(Admin.Id, Company.Id, c2.Id, c2.Revision, null, "late edit"), ConfigStatus.Conflict, "invalid_status");
        Assert.Equal((10m, 5m, 0L), (await Bal(LotItem, "A"), await Bal(LotItem, "B"), await Entries()));
        Assert.Equal(digest, await CostDigest());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {H.Table} WHERE {H.Number} IS NOT NULL"));
        // a rejected or cancelled document cannot be given entries by anybody (the guard wants SUBMITTED; the commit check wants POSTED)
        var lotA = await LotId(LotItem, "A"); var lotB = await LotId(LotItem, "B");
        Assert.Equal(Guard, (await Owner(RawEntry(rejected.Id, 1, null, null, LotItem.Id, W1.Id, lotA, 2, 2m))).State);
    }

    [PostgresFact]
    public async Task Validation_and_the_item_lot_warehouse_and_quantity_refusals_write_nothing()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-02", L(Fifo, Pcs, 5))), Amounts(50m)));
        var serialDoc = await Approved(Receipt(W1, "2026-03-03", TL_(SerItem, 1, new StockTrackingInput(null, null, null, null, "S-1"))));
        Ok(await Post(serialDoc, Amounts(10m)));
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, null), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, new TrackingReassignmentInput(W1.Id, null, null, null, [])), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1, reason: new string('x', 501))), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 0)), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1.00000000001m)), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1.5m)), ConfigStatus.Invalid, "validation_failed");               // the piece unit has no decimals
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, new TrackingReassignmentInput(W1.Id, D("2026-11-10"), null, "r", [])), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "A", 1)), ConfigStatus.Conflict, "reassignment_same_lot");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", " a ", 1)), ConfigStatus.Conflict, "reassignment_same_lot");           // codes are normalised first
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "NOPE", 1)), ConfigStatus.Conflict, "lot_not_found");                 // never invents a lot
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "NOPE", "B", 1)), ConfigStatus.Conflict, "lot_not_found");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(Fifo, "A", "B", 1)), ConfigStatus.Conflict, "reassignment_item_not_lot_tracked");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(SerItem, "A", "B", 1)), ConfigStatus.Conflict, "reassignment_item_serial_not_supported");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1) with { WarehouseId = Guid.NewGuid() }), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, new TrackingReassignmentInput(W1.Id, D("2026-11-10"), null, "r", [new TrackingReassignmentLineInput(Guid.NewGuid(), "A", "B", 1)])), ConfigStatus.Invalid, "validation_failed");
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, new TrackingReassignmentInput(W1.Id, D("2026-11-10"), null, "r", [.. Enumerable.Range(0, 101).Select(_ => new TrackingReassignmentLineInput(LotItem.Id, "A", "B", 1))])), ConfigStatus.Invalid, "validation_failed");
        Assert.Equal(0L, await Headers());
        // a lot of ANOTHER item cannot be named: the lots are looked up per item
        var other = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("RLOT2", null, "RLOT2", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        await Receive(other, "2026-03-04", ("Z", 2, null));
        var digest = await CostDigest();
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "Z", 1)), ConfigStatus.Conflict, "lot_not_found");
        // more than the lot holds: refused at approval, nothing is written, no number is consumed
        var big = await Submitted(In(LotItem, "B", "A", 6));
        var refused = await Approve(big);
        Fails(refused, ConfigStatus.Conflict, "lot_quantity_insufficient");
        Assert.Equal((10m, 5m, 0L), (await Bal(LotItem, "A"), await Bal(LotItem, "B"), await Entries()));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.NumberIssue.Table} WHERE {CompanySchema.NumberIssue.DocType} = 'tracking_reassignment'"));   // the rollback left no gap
        var ok = await Posted(In(LotItem, "B", "A", 5));
        Assert.Equal("TR-2026-000001", ok.Number);
        Assert.Equal((15m, 0m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));
        Fails(await Svc.ApproveAsync(U3.Id, Company.Id, big.Id, big.Revision), ConfigStatus.Conflict, "lot_quantity_insufficient");   // B is empty now
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.NumberIssue.Table} WHERE {CompanySchema.NumberIssue.DocType} = 'tracking_reassignment'"));
        Assert.Equal(digest, await CostDigest());
    }

    [PostgresFact]
    public async Task CT16_the_period_rule_open_only_soft_closed_final_closed_and_missing_are_refused_at_creation_at_approval_and_by_the_database()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-01-05", ("A", 10, null), ("B", 5, null));
        var pending = await Submitted(In(LotItem, "A", "B", 1, "2026-01-20"));                                      // open at the time
        var january = (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, 1, 1));
        Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, january.Id, january.Revision));
        Fails(await Approve(pending), ConfigStatus.Conflict, PostingPeriodCheck.SoftClosed);                        // the period closed after the document was submitted: refused at approval
        Assert.Equal(0L, await Entries());
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1, "2026-01-21")), ConfigStatus.Conflict, PostingPeriodCheck.SoftClosed);
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1, "2025-06-15")), ConfigStatus.Conflict, PostingPeriodCheck.NoPeriod);
        var february = (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, 2, 1));
        var soft = Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, february.Id, february.Revision));
        Ok(await Calendar.FinalCloseAsync(Admin.Id, Company.Id, february.Id, soft.Revision));
        Fails(await Svc.CreateAsync(Admin.Id, Company.Id, In(LotItem, "A", "B", 1, "2026-02-15")), ConfigStatus.Conflict, PostingPeriodCheck.FinalClosed);
        // the DATABASE refuses a header in a Soft Closed, Final Closed or missing period for every writer (migration 0034's guard on the new header table)
        string Header(string date) => $"INSERT INTO {H.Table} ({H.Id}, {H.Status}, {H.WarehouseId}, {H.DocumentDate}, {H.Reason}, {H.Revision}, {H.CreatedBy}, {H.CreatedAtUtc}, {H.LastEditedBy}, {H.LastEditedAtUtc}) VALUES ('{Guid.NewGuid()}', 1, '{W1.Id}', DATE '{date}', 'raw', 1, '{Admin.Id}', now(), '{Admin.Id}', now())";
        Assert.Equal((Guard, "the fiscal period is soft closed"), (await Owner(Header("2026-01-15"))));
        Assert.Equal((Guard, "the fiscal period is final closed"), (await Owner(Header("2026-02-15"))));
        Assert.Equal((Guard, "no fiscal period covers the posting date"), (await Owner(Header("2025-06-15"))));
        Assert.Null((await Owner(Header("2026-05-15"))).State);                                                      // an Open period passes
        // a document dated in an open period still works; the entry guard re-checks the period too (the entries of the pending document cannot be forged into a closed period)
        var lotA = await LotId(LotItem, "A"); var lotB = await LotId(LotItem, "B");
        Assert.Equal(Guard, (await Owner(RawEntry(pending.Id, 1, null, null, LotItem.Id, W1.Id, lotA, 2, 1m, "2026-01-20"))).State);
        Assert.Equal("TR-2026-000001", (await Posted(In(LotItem, "A", "B", 1, "2026-03-20"))).Number);
    }

    [PostgresFact]
    public async Task N1_a_reassignment_out_of_an_expired_lot_is_refused_by_the_effective_expiry_and_a_correction_changes_the_outcome_in_both_directions()
    {
        await PrepareReassign();
        await Receive(ExpItem, "2026-03-01", ("OLD", 10, "2026-11-12"), ("NEW", 3, "2027-12-31"), ("LATE", 4, "2027-12-31"));
        var digest = await CostDigest();
        // dated after the expiry date of OLD: expired (no override); the same date is fine out of a valid lot
        var expired = await Submitted(In(ExpItem, "OLD", "NEW", 1, "2026-11-15"));
        Fails(await Approve(expired), ConfigStatus.Conflict, "lot_expired");
        Assert.Equal((10m, 3m, 0L), (await Bal(ExpItem, "OLD"), await Bal(ExpItem, "NEW"), await Entries()));
        Assert.Equal("TR-2026-000001", (await Posted(In(ExpItem, "NEW", "OLD", 1, "2026-11-15"))).Number);              // INTO an expired lot is not the sidestep the rule is about (the quantity moves from valid stock)
        // before the expiry date it passes (the operative date is the later of the document date and the posting date, 2026-11-09)
        Assert.Equal("TR-2026-000002", (await Posted(In(ExpItem, "OLD", "NEW", 1, "2026-11-10"))).Number);
        // the effective expiry rules: a correction to a later date makes the expired source valid again, an earlier date makes a valid one expired
        var corr = Ok(await Corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(ExpItem.Id, "OLD", null, D("2027-06-01"), "label misread", D("2026-11-12"))));
        Assert.Equal(D("2027-06-01"), corr.NewExpiry);
        var again = (await Svc.GetAsync(Company.Id, expired.Id))!;
        Assert.Equal(2, again.Status);
        Assert.Equal(3, Ok(await Approve(again)).Status);                                                                // the SAME document now posts: OLD is valid by its effective expiry
        Ok(await Corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(ExpItem.Id, "LATE", null, D("2026-11-10"), "recalled", D("2027-12-31"))));
        var late = await Submitted(In(ExpItem, "LATE", "NEW", 1, "2026-11-10"));
        Fails(await Approve(late), ConfigStatus.Conflict, "lot_expired");                                                // on the corrected (earlier) date the lot is expired although its register date is far away
        Assert.Equal(4m, await Bal(ExpItem, "LATE"));
        // the DATABASE repeats N1: a raw OUT entry of the expired source lot of a submitted document is refused by the replaced guard (supplied timestamp or not)
        var lotLate = await LotId(ExpItem, "LATE");
        var raw = await Owner(RawEntry(late.Id, 1, null, null, ExpItem.Id, W1.Id, lotLate, 2, 1m, "2026-11-10", "TIMESTAMPTZ '2026-11-09 12:00:00+00'"));
        Assert.Equal((Guard, "lot_expired"), (raw.State, raw.Message));
        Assert.Equal(digest, await CostDigest());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task The_database_refuses_forged_entries_both_parents_no_parent_wrong_parents_foreign_values_a_lone_entry_and_every_change_of_an_entry()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));
        var posting = await Sql<Guid>($"SELECT {SP.Id} FROM {SP.Table} LIMIT 1");
        var lotA = await LotId(LotItem, "A"); var lotB = await LotId(LotItem, "B");
        var submitted = await Submitted(In(LotItem, "A", "B", 2));
        var other = await Posted(In(LotItem, "A", "B", 1, "2026-11-11"));
        var entriesBefore = await Entries();
        string E(Guid? re, int? ln, Guid? po, int? pl, Guid lot, int dir, decimal q, Guid? item = null, Guid? wh = null, string date = "2026-11-10") => RawEntry(re, ln, po, pl, item ?? LotItem.Id, wh ?? W1.Id, lot, dir, q, date);
        async Task Refused(string why, params string[] sql)
        {
            var r = await Owner(sql);
            Assert.True(r.State is Guard or "23514" or "23503" or "23505", $"{why}: {r}");
            Assert.Equal(entriesBefore, await Entries());
        }
        // both parents, no parent, one half of a parent
        await Refused("both parents", E(submitted.Id, 1, posting, 1, lotA, 2, 2m));
        await Refused("no parent", E(null, null, null, null, lotA, 2, 2m));
        await Refused("half a reassignment parent", E(submitted.Id, null, null, null, lotA, 2, 2m));
        await Refused("half a posting parent", E(null, null, posting, null, lotA, 2, 2m));
        await Refused("reassignment line number without a document", E(null, 1, posting, 1, lotA, 2, 2m));
        // forged parents
        await Refused("unknown document", E(Guid.NewGuid(), 1, null, null, lotA, 2, 2m));
        await Refused("unknown line", E(submitted.Id, 7, null, null, lotA, 2, 2m));
        await Refused("a POSTED document (no more entries)", E(other.Id, 1, null, null, lotA, 2, 1m, date: "2026-11-11"));
        // the values of a reassignment entry are the line's, nothing else
        await Refused("quantity", E(submitted.Id, 1, null, null, lotA, 2, 3m));
        await Refused("warehouse", E(submitted.Id, 1, null, null, lotA, 2, 2m, wh: W2.Id));
        await Refused("date", E(submitted.Id, 1, null, null, lotA, 2, 2m, date: "2026-11-12"));
        await Refused("item", E(submitted.Id, 1, null, null, lotA, 2, 2m, item: Fifo.Id));
        await Refused("OUT of the target lot", E(submitted.Id, 1, null, null, lotB, 2, 2m));
        await Refused("IN to the source lot", E(submitted.Id, 1, null, null, lotA, 1, 2m));
        // a serial in a reassignment entry
        var serialId = Guid.NewGuid();
        await Refused("serial", $"INSERT INTO {TE.Table} ({PAR.ReassignmentId}, {PAR.ReassignmentLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES ('{submitted.Id}', 1, '{LotItem.Id}', '{W1.Id}', '{serialId}', 2, 1, DATE '2026-11-10', now())");
        // the timestamp may not precede the submission
        await Refused("entry before the submission", RawEntry(submitted.Id, 1, null, null, LotItem.Id, W1.Id, lotA, 2, 2m, "2026-11-10", "TIMESTAMPTZ '2020-01-01 00:00:00+00'"));
        // the right values still do not make a lone entry (or a pair under a document that is not posted) survive the commit: the deferred check wants a POSTED document with one OUT and one IN per line
        var lone = await Owner(E(submitted.Id, 1, null, null, lotA, 2, 2m));
        Assert.Equal((Guard, true), (lone.State, lone.Message!.Contains("exists only for a posted reassignment")));
        var pair = await Owner(E(submitted.Id, 1, null, null, lotA, 2, 2m), E(submitted.Id, 1, null, null, lotB, 1, 2m), $"UPDATE {TB.Table} SET {TB.Quantity} = {TB.Quantity} - 2 WHERE {TB.ItemId} = '{LotItem.Id}' AND {TB.LotId} = '{lotA}'", $"UPDATE {TB.Table} SET {TB.Quantity} = {TB.Quantity} + 2 WHERE {TB.ItemId} = '{LotItem.Id}' AND {TB.LotId} = '{lotB}'");
        Assert.Equal((Guard, true), (pair.State, pair.Message!.Contains("exists only for a posted reassignment")));
        // a duplicate OUT for a line (a double count) and a posting of a document with half its entries
        var dup = await Owner(E(submitted.Id, 1, null, null, lotA, 2, 2m), E(submitted.Id, 1, null, null, lotA, 2, 2m));
        Assert.True(dup.State is "23505" or Guard, dup.ToString());
        var half = await Owner(E(submitted.Id, 1, null, null, lotA, 2, 2m), $"UPDATE {H.Table} SET {H.Status} = 3, {H.Number} = 'X-9', {H.FiscalYearId} = (SELECT {CompanySchema.FiscalYear.Id} FROM {CompanySchema.FiscalYear.Table} LIMIT 1), {H.DecidedBy} = '{Guid.NewGuid()}', {H.DecidedAtUtc} = now() WHERE {H.Id} = '{submitted.Id}'");
        Assert.Equal(Guard, half.State);
        // entries are append-only for everybody (the owner too)
        Assert.Equal(Guard, (await Owner($"UPDATE {TE.Table} SET {TE.BaseQuantity} = 1 WHERE {PAR.ReassignmentId} IS NOT NULL")).State);
        Assert.Equal(Guard, (await Owner($"DELETE FROM {TE.Table} WHERE {PAR.ReassignmentId} IS NOT NULL")).State);
        Assert.Equal(Guard, (await Owner($"UPDATE {TE.Table} SET {PAR.ReassignmentId} = '{submitted.Id}', {PAR.ReassignmentLineNo} = 1, {TE.PostingId} = NULL, {TE.PostingLineNo} = NULL WHERE {TE.PostingId} IS NOT NULL")).State);   // a posting entry cannot be re-parented
        // the lines are append-only and only while the document is a draft
        Assert.Equal(Guard, (await Owner($"UPDATE {HL.Table} SET {HL.BaseQuantity} = 99")).State);
        Assert.Equal(Guard, (await Owner($"DELETE FROM {HL.Table}")).State);
        Assert.Equal(Guard, (await Owner($"INSERT INTO {HL.Table} ({HL.ReassignmentId}, {HL.LineNo}, {HL.ItemId}, {HL.FromLotId}, {HL.ToLotId}, {HL.BaseQuantity}, {HL.CreatedAtUtc}) VALUES ('{submitted.Id}', 2, '{LotItem.Id}', '{lotA}', '{lotB}', 1, now())")).State);
        // the unchanged scope: the old parent still works through a real posting, and balances and entries agree
        Assert.Equal(entriesBefore, await Entries());
        Assert.Equal((9m, 6m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));
        Ok(await Post(await Approved(Issue(W1, "2026-11-10", TL_(LotItem, 1, Lt("B", 1))))));
        Assert.Equal((9m, 5m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Two_reassignments_racing_for_the_same_lot_cannot_both_move_more_than_it_holds_and_a_second_approval_of_one_document_is_a_conflict()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));
        var s1 = await Submitted(In(LotItem, "A", "B", 7));
        var s2 = await Submitted(In(LotItem, "A", "B", 7));
        var results = await Task.WhenAll(Approve(s1), Svc.ApproveAsync((await NewUser("reassign5")).Id, Company.Id, s2.Id, s2.Revision));
        Assert.Equal(1, results.Count(r => r.IsOk));
        var failed = results.Single(r => !r.IsOk);
        Assert.Equal((ConfigStatus.Conflict, "lot_quantity_insufficient"), (failed.Status, failed.Code));
        Assert.Equal((3m, 12m, 2L), (await Bal(LotItem, "A"), await Bal(LotItem, "B"), await Entries()));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // the same document approved twice at once: one wins, the other sees a stale revision or a status conflict, one number only
        var s3 = await Submitted(In(LotItem, "B", "A", 1, "2026-11-12"));
        var twin = await NewUser("reassign6");
        var both = await Task.WhenAll(Approve(s3), Svc.ApproveAsync(twin.Id, Company.Id, s3.Id, s3.Revision));
        Assert.Equal(1, both.Count(r => r.IsOk));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {H.Table} WHERE {H.Number} IS NOT NULL"));
    }

    [PostgresFact]
    public async Task The_four_permissions_gate_the_management_service_are_privileged_and_in_no_preset_role()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));
        var creator = await Holder(PermissionCatalog.Codes.StockReassignmentCreate, PermissionCatalog.Codes.StockReassignmentView);
        var submitter = await Holder(PermissionCatalog.Codes.StockReassignmentSubmit);
        var approver = await Holder(PermissionCatalog.Codes.StockReassignmentApprove, PermissionCatalog.Codes.StockReassignmentView);
        var nobody = await Holder();
        Fails(await Mgmt.CreateAsync(nobody.Id, Company.Id, In(LotItem, "A", "B", 1)), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.CreateAsync(submitter.Id, Company.Id, In(LotItem, "A", "B", 1)), ConfigStatus.Forbidden, "forbidden");
        var d = Ok(await Mgmt.CreateAsync(creator.Id, Company.Id, In(LotItem, "A", "B", 1)));
        Fails(await Mgmt.SubmitAsync(creator.Id, Company.Id, d.Id, d.Revision), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.UpdateAsync(approver.Id, Company.Id, d.Id, d.Revision, null, "x"), ConfigStatus.Forbidden, "forbidden");
        var s = Ok(await Mgmt.SubmitAsync(submitter.Id, Company.Id, d.Id, d.Revision));
        Fails(await Mgmt.ApproveAsync(approver.Id, Guid.NewGuid(), s.Id, s.Revision), ConfigStatus.Forbidden, "forbidden");               // another company: the grant is per company, so a holder in this company holds nothing there
        Fails(await Mgmt.GetAsync(approver.Id, Guid.NewGuid(), s.Id), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.ApproveAsync(creator.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.ApproveAsync(submitter.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.GetAsync(nobody.Id, Company.Id, s.Id), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.GetAsync(approver.Id, Company.Id, Guid.NewGuid()), ConfigStatus.NotFound, "reassignment_not_found");
        Fails(await Mgmt.ListAsync(nobody.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(3, Ok(await Mgmt.ApproveAsync(approver.Id, Company.Id, s.Id, s.Revision)).Status);
        Assert.Single(Ok(await Mgmt.ListAsync(approver.Id, Company.Id)));
        // the Company Administrator preset and every preset hold none of the four codes; each is classified privileged; the catalog names exactly these four actions
        string[] codes = [PermissionCatalog.Codes.StockReassignmentView, PermissionCatalog.Codes.StockReassignmentCreate, PermissionCatalog.Codes.StockReassignmentSubmit, PermissionCatalog.Codes.StockReassignmentApprove];
        Assert.All(codes, c =>
        {
            Assert.DoesNotContain(PresetHolders.Before0050, p => p.Value.Permissions.Contains(c));
            PresetHolders.AssertHeldOnlyAsTheMatrixSays(c);   // system 0050: the matrix holders (preparer and approver separated)
            Assert.True(PrivilegedAccess.IsPrivilegedPermission(c));
            Assert.True(PermissionCatalog.Default.TryGet(c, out _));
        });
        Assert.Equal(codes.Order(), PermissionCatalog.Default.All.Where(p => p.Code.StartsWith("company.stockreassignment.", StringComparison.Ordinal)).Select(p => p.Code).Order());
    }
}

/// <summary>
/// The reassignment as the REAL per-company runtime role (role-capable disposable cluster only; CT9-style): the exact table and column privileges, the whole document flow through the role, the guards answer the role's own raw statements (forged parents, forged values, a
/// hand-made posting in every wrong shape, an expired source lot, a serial), the role cannot disable, drop, replace or alter anything, and the role's choice of identity ids (OVERRIDING SYSTEM VALUE) changes nothing because no rule reads them.
/// </summary>
public class TrackingReassignmentRuntimeRoleTests : TrackingReassignmentTestBase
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

    private static string RawEntryId(Guid reassignment, int line, Guid item, Guid warehouse, Guid lot, int direction, decimal qty, long id, string date = "2026-11-10") =>
        $"INSERT INTO {TE.Table} ({TE.Id}, {PAR.ReassignmentId}, {PAR.ReassignmentLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) OVERRIDING SYSTEM VALUE VALUES " +
        $"({id}, '{reassignment}', {line}, '{item}', '{warehouse}', '{lot}', {direction}, {qty}, DATE '{date}', now())";

    private string Balance(Guid item, Guid lot, decimal delta) => $"UPDATE {TB.Table} SET {TB.Quantity} = {TB.Quantity} + ({delta}), {TB.UpdatedAtUtc} = now() WHERE {TB.ItemId} = '{item}' AND {TB.WarehouseId} = '{W1.Id}' AND {TB.LotId} = '{lot}'";
    private string Post3(Guid doc, Guid by, string number) =>
        $"UPDATE {H.Table} SET {H.Status} = 3, {H.Number} = '{number}', {H.FiscalYearId} = (SELECT {CompanySchema.FiscalYear.Id} FROM {CompanySchema.FiscalYear.Table} LIMIT 1), {H.DecidedBy} = '{by}', {H.DecidedAtUtc} = now() WHERE {H.Id} = '{doc}'";

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_flow_works_the_privileges_are_exact_and_every_forgery_bypass_and_change_of_the_guard_is_refused()
    {
        await PrepareReassign();
        await Receive(LotItem, "2026-03-01", ("A", 30, null), ("B", 10, null));
        await Receive(ExpItem, "2026-03-01", ("OLD", 5, "2026-11-12"), ("NEW", 5, "2027-12-31"));
        var (cs, role) = await GrantAndConnect();
        await using var rt = new NpgsqlConnection(cs.ConnectionString);
        await rt.OpenAsync();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        string Privileges(string table) => $"SELECT COALESCE(string_agg(privilege_type, ',' ORDER BY privilege_type), '') FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}')";
        string Columns(string table) => $"SELECT COALESCE(string_agg(attname, ',' ORDER BY attname), '') FROM pg_attribute WHERE attrelid = '{table}'::regclass AND attnum > 0 AND NOT attisdropped AND has_column_privilege('{role}', attrelid, attnum, 'UPDATE')";
        Assert.Equal("INSERT,SELECT", await Sql<string>(Privileges(H.Table)));
        Assert.Equal("INSERT,SELECT", await Sql<string>(Privileges(HL.Table)));
        Assert.Equal("INSERT,SELECT", await Sql<string>(Privileges(TE.Table)));
        Assert.Equal(string.Join(",", CompanyRuntimePrivileges.ColumnUpdates.Single(c => c.Table == H.Table).Columns.Order(StringComparer.Ordinal)), await Sql<string>(Columns(H.Table)));
        Assert.Equal("", await Sql<string>(Columns(HL.Table)));
        Assert.Equal("", await Sql<string>(Columns(TE.Table)));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{H.Table}'::regclass)) WHERE grantee = 0"));   // nothing for PUBLIC

        // the whole flow THROUGH the role (the service holds no privilege the role does not hold); the cost position lock, the balance writes, the entries and the header transitions all work
        var tx = new CompanyAuditedTransactions(RealResolver(), Audit, Clock);
        Svc = new TrackingReassignmentService(RealResolver(), tx, Clock);
        Corr = new ExpiryCorrectionService(RealResolver(), tx, Clock);
        var digest = await CostDigest();
        var posted = await Posted(In(LotItem, "A", "B", 5));
        Assert.Equal(("TR-2026-000001", 3), (posted.Number, posted.Status));
        Assert.Equal((25m, 15m, 2L), (await Bal(LotItem, "A"), await Bal(LotItem, "B"), await Entries()));
        Assert.Equal(digest, await CostDigest());
        var spare = await Draft(In(LotItem, "A", "B", 1));
        Assert.Equal(5, Ok(await Svc.CancelAsync(U3.Id, Company.Id, spare.Id, spare.Revision, "withdrawn")).Status);   // a draft can be cancelled through the role
        var role2 = await Posted(In(ExpItem, "NEW", "OLD", 1, "2026-11-15"));
        Fails(await Approve(await Submitted(In(ExpItem, "OLD", "NEW", 1, "2026-11-15"))), ConfigStatus.Conflict, "lot_expired");   // N1 through the role

        // privileges and bypasses
        Assert.Equal("42501", (await Run(rt, $"UPDATE {TE.Table} SET {TE.BaseQuantity} = 1")).State);
        Assert.Equal("42501", (await Run(rt, $"DELETE FROM {TE.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"TRUNCATE {TE.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"UPDATE {HL.Table} SET {HL.BaseQuantity} = 1")).State);
        Assert.Equal("42501", (await Run(rt, $"DELETE FROM {HL.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"TRUNCATE {HL.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"DELETE FROM {H.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"TRUNCATE {H.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"UPDATE {H.Table} SET {H.WarehouseId} = '{W2.Id}'")).State);                        // not a transition column
        Assert.Equal("42501", (await Run(rt, $"UPDATE {H.Table} SET {H.DocumentDate} = DATE '2026-11-11'")).State);
        Assert.Equal("42501", (await Run(rt, $"UPDATE {H.Table} SET {H.CreatedBy} = '{U3.Id}'")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {TE.Table} DISABLE TRIGGER {TE.TrRow}")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {TE.Table} DISABLE TRIGGER USER")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {H.Table} DISABLE TRIGGER {H.TrRow}")).State);
        Assert.Equal("42501", (await Run(rt, $"DROP TRIGGER {TE.TrRow} ON {TE.Table}")).State);
        Assert.Equal("42501", (await Run(rt, $"DROP FUNCTION {TE.FnGuard}() CASCADE")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {TE.Table} DROP CONSTRAINT {PAR.CkParent}")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {TE.Table} ALTER COLUMN {TE.PostingId} SET NOT NULL")).State);
        Assert.Equal("42501", (await Run(rt, $"ALTER TABLE {TE.Table} ALTER COLUMN {TE.PostingLineNo} SET NOT NULL")).State);
        Assert.Equal("42501", (await Run(rt, $"CREATE OR REPLACE FUNCTION {TE.FnGuard}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$")).State);   // cannot replace the guard
        Assert.Equal("42501", (await Run(rt, $"ALTER FUNCTION {TE.FnGuard}() RENAME TO f_x")).State);
        Assert.Equal("42501", (await Run(rt, "SET session_replication_role = replica")).State);

        // forged entries as the role: each shape reaches a guard or a check
        var lotA = await LotId(LotItem, "A"); var lotB = await LotId(LotItem, "B"); var lotOld = await LotId(ExpItem, "OLD");
        var posting = await Sql<Guid>($"SELECT {SP.Id} FROM {SP.Table} LIMIT 1");
        var sub = await Submitted(In(LotItem, "A", "B", 4));
        var before = await Entries();
        async Task Refused(string why, params string[] sql) { var r = await Run(rt, sql); Assert.True(r.State is Guard or "23514" or "23503" or "23505", $"{why}: {r}"); Assert.Equal(before, await Entries()); }
        await Refused("both parents", RawEntry(sub.Id, 1, posting, 1, LotItem.Id, W1.Id, lotA, 2, 4m));
        await Refused("no parent", RawEntry(null, null, null, null, LotItem.Id, W1.Id, lotA, 2, 4m));
        await Refused("a document that is posted", RawEntry(posted.Id, 1, null, null, LotItem.Id, W1.Id, lotA, 2, 5m));
        await Refused("unknown document", RawEntry(Guid.NewGuid(), 1, null, null, LotItem.Id, W1.Id, lotA, 2, 4m));
        await Refused("foreign quantity", RawEntry(sub.Id, 1, null, null, LotItem.Id, W1.Id, lotA, 2, 40m));
        await Refused("foreign warehouse", RawEntry(sub.Id, 1, null, null, LotItem.Id, W2.Id, lotA, 2, 4m));
        await Refused("foreign lot", RawEntry(sub.Id, 1, null, null, LotItem.Id, W1.Id, lotOld, 2, 4m));
        await Refused("serial", $"INSERT INTO {TE.Table} ({PAR.ReassignmentId}, {PAR.ReassignmentLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES ('{sub.Id}', 1, '{LotItem.Id}', '{W1.Id}', '{Guid.NewGuid()}', 2, 4, DATE '2026-11-10', now())");
        var lateSub = await Submitted(In(ExpItem, "OLD", "NEW", 1, "2026-11-10"));                                                // valid at 2026-11-10
        await Ok2(Corr.CorrectAsync(Admin.Id, Company.Id, new ExpiryCorrectionInput(ExpItem.Id, "OLD", null, D("2026-11-10"), "recall", D("2026-11-12"))));   // now expired at the document date
        await Refused("OUT of an expired lot", RawEntryId(lateSub.Id, 1, ExpItem.Id, W1.Id, lotOld, 2, 1m, 77), Balance(ExpItem.Id, lotOld, -1));

        // the hand-made posting in every wrong shape: only the exact, complete shape commits (the ids the role chooses with OVERRIDING SYSTEM VALUE play no part)
        string Out(long id) => RawEntryId(sub.Id, 1, LotItem.Id, W1.Id, lotA, 2, 4m, id);
        string In_(long id) => RawEntryId(sub.Id, 1, LotItem.Id, W1.Id, lotB, 1, 4m, id);
        var third = await NewUser("reassign9");
        Assert.Equal(Guard, (await Run(rt, Out(9000000000000000000L), In_(8000000000000000001L), Balance(LotItem.Id, lotA, -4), Balance(LotItem.Id, lotB, 5), Post3(sub.Id, third.Id, "RAW-1"))).State);   // the balance does not equal the entries
        Assert.Equal(Guard, (await Run(rt, Out(9000000000000000000L), In_(8000000000000000001L), Balance(LotItem.Id, lotA, -4), Balance(LotItem.Id, lotB, 4))).State);                                    // the document is never posted: a lone pair does not commit
        Assert.Equal(Guard, (await Run(rt, Out(7000000000000000002L), Balance(LotItem.Id, lotA, -4), Post3(sub.Id, third.Id, "RAW-1"))).State);                                                        // only the OUT entry: not a complete line
        Assert.Equal("23514", (await Run(rt, Out(7000000000000000003L), In_(7000000000000000004L), Balance(LotItem.Id, lotA, -4), Balance(LotItem.Id, lotB, 4), Post3(sub.Id, Admin.Id, "RAW-1"))).State);                // posted by the creator
        Assert.Equal("23514", (await Run(rt, Out(7000000000000000003L), In_(7000000000000000004L), Balance(LotItem.Id, lotA, -4), Balance(LotItem.Id, lotB, 4), Post3(sub.Id, U2.Id, "RAW-1"))).State);                   // posted by the submitter
        Assert.Equal(before, await Entries());
        Assert.Equal((25m, 15m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));
        Assert.Null((await Run(rt, Out(9000000000000000000L), In_(8000000000000000001L), Balance(LotItem.Id, lotA, -4), Balance(LotItem.Id, lotB, 4), Post3(sub.Id, third.Id, "RAW-1"))).State);   // the one correct shape
        Assert.Equal((21m, 19m, before + 2), (await Bal(LotItem, "A"), await Bal(LotItem, "B"), await Entries()));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Equal(0m, await Sql<decimal>($"SELECT COALESCE(SUM(CASE {TE.Direction} WHEN 1 THEN {TE.BaseQuantity} ELSE -{TE.BaseQuantity} END), 0) FROM {TE.Table} WHERE {PAR.ReassignmentId} IS NOT NULL AND {TE.ItemId} = '{LotItem.Id}'"));
        Assert.Equal(digest, await CostDigest());
        // and a posted document is final for the role as well
        Assert.Equal(Guard, (await Run(rt, $"UPDATE {H.Table} SET {H.Reason} = 'x' WHERE {H.Id} = '{sub.Id}'")).State);
        Assert.Equal(Guard, (await Run(rt, RawEntryId(sub.Id, 1, LotItem.Id, W1.Id, lotA, 2, 4m, 7000000000000000005L))).State);
        Assert.Equal(3, role2.Status);
    }

    private static async Task Ok2<T>(Task<ConfigResult<T>> t) => Assert.True((await t).IsOk);
}

/// <summary>
/// The pre-merge DRILL for migration 0061 and the before/after CATALOG COMPARISON (CT15) of the two owner-approved safeguard changes (D-485): a POPULATED 0060 database (a tracked lot received and part-issued: entries with a posting parent, a balance) upgrades with every old row unchanged
/// (the entry rows compared on their old columns), every existing function, trigger, constraint, index and privilege identical EXCEPT the two nullable parent columns and the ONE replaced entry guard function, the additions exactly the planned objects, the old posting parent still works, the new
/// parent works on the old data, the rerun a no-op and the previous build refused.
/// </summary>
public class TrackingReassignmentMigrationDrillTests : TrackingReassignmentTestBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 60)];
    private static IReadOnlyList<MigrationScript> UpTo(int v) => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= v)];
    private static readonly string[] NewTables = [H.Table, HL.Table];

    /// <summary>The runtime-access check of this build requires the tables of the migration under test, so they exist as EMPTY placeholders while the old data is written and are dropped again just before the migration (nothing writes to them).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in NewTables)
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await create.ExecuteNonQueryAsync();
        }
        await using var later = new NpgsqlCommand($"CREATE TABLE {CompanySchema.StocktakeTrackingCount.Table} (placeholder integer)", conn);   // Phase 3.8C S4a (migration 0063): the table of a LATER migration stays an empty placeholder (this drill migrates to 0061 only)
        await later.ExecuteNonQueryAsync();
        foreach (var table in new[] { CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // Phase 3.14 S2b (migration 0064): the tables of a LATER migration stay empty placeholders in this pre-0061 drill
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
        string[] oldEntryColumns = [TE.Id, TE.PostingId, TE.PostingLineNo, TE.ItemId, TE.WarehouseId, TE.LotId, TE.SerialId, TE.SerialSeq, TE.Direction, TE.BaseQuantity, TE.EffectiveDate, TE.CreatedAtUtc];
        foreach (var t in tables)
        {
            var row = t == TE.Table ? $"ROW({string.Join(", ", oldEntryColumns.Select(c => "r." + c))})" : "r";   // the entry table gains two columns: its OLD columns are compared
            parts.Add(t + "=" + await Sql<string>($"SELECT COALESCE(md5(string_agg({row}::text, ',' ORDER BY {row}::text)), '-') FROM {t} r"));
        }
        return string.Join("|", parts);
    }

    [PostgresFact]
    public async Task CT15_a_populated_0060_database_upgrades_with_only_the_two_nullable_parent_columns_and_the_one_replaced_entry_guard_changed_the_old_parent_still_works_and_the_previous_build_is_refused()
    {
        await PreparePosting();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        var item = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("DLOT", null, "DLOT", 1, Fifo.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        await Receive(item, "2026-03-01", ("A", 8, null), ("B", 2, null));
        Ok(await Post(await Approved(Issue(W1, "2026-03-10", TL_(item, 1, Lt("A", 1))))));
        Assert.Equal(60L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{H.Table}' AND column_name = 'placeholder'"));   // really the pre-0061 schema
        foreach (var table in NewTables) Assert.Null((await Owner($"DROP TABLE {table}")).State);
        Assert.Equal("NO", await Sql<string>($"SELECT is_nullable FROM information_schema.columns WHERE table_name = '{TE.Table}' AND column_name = '{TE.PostingId}'"));
        var before = await Catalog();
        var oldTables = await BaseTables();
        var digest = await Digest(oldTables);
        var entryRows = await Sql<long>($"SELECT count(*) FROM {TE.Table}");
        Assert.True(entryRows >= 3);
        var oldGuard = await Sql<string>($"SELECT md5(prosrc) FROM pg_proc WHERE proname = '{TE.FnGuard}'");

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(61)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([61], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 61));         // the SAME list the resolver holds

        // CT15: nothing that existed is gone or different except the exact, owner-approved changes
        var after = await Catalog();
        string Name(string line) => line.Split(':')[0];
        // functions: the ONE replaced function (its old text disappears), plus the new ones
        Assert.Equal([TE.FnGuard], before["functions"].Except(after["functions"]).Select(Name).ToList());
        Assert.NotEqual(oldGuard, await Sql<string>($"SELECT md5(prosrc) FROM pg_proc WHERE proname = '{TE.FnGuard}'"));
        Assert.Equal(new[] { TE.FnGuard, H.FnGuard, HL.FnGuard, PAR.FnCheck }.Order(), after["functions"].Except(before["functions"]).Select(Name).Order());
        Assert.Equal(before["functions"].Count + 3, after["functions"].Count);
        // triggers: none changed or removed; the additions are exactly the planned ones
        Assert.Empty(before["triggers"].Except(after["triggers"]));
        Assert.Equal(new[] { $"{H.Table}|{H.TrRow}", $"{H.Table}|{H.TrTruncate}", $"{HL.Table}|{HL.TrRow}", $"{HL.Table}|{HL.TrTruncate}", $"{TE.Table}|{PAR.TrCheck}" }.Order(),
            after["triggers"].Except(before["triggers"]).Select(a => a.Split(':')[0] + "|" + a.Split(':')[1]).Order());
        // constraints: none removed (on a server that records NOT NULL as constraints only those two are allowed to go); additions on the new tables or the two new constraints of the entry table
        Assert.All(before["constraints"].Except(after["constraints"]), c => { Assert.StartsWith(TE.Table + ":", c); Assert.Contains("NOT NULL", c); });
        Assert.All(after["constraints"].Except(before["constraints"]), c => Assert.True(NewTables.Any(t => c.StartsWith(t + ":")) || c.StartsWith($"{TE.Table}:{PAR.FkReassignmentLine}:") || c.StartsWith($"{TE.Table}:{PAR.CkParent}:") || c.StartsWith($"{TE.Table}:{PAR.TrCheck}:") || c.Contains("NOT NULL"), c));   // (a constraint trigger is listed as a constraint)
        // indexes: only additions (the new tables and the one unique index on the entry table)
        Assert.Empty(before["indexes"].Except(after["indexes"]));
        Assert.All(after["indexes"].Except(before["indexes"]), c => Assert.True(NewTables.Any(t => c.StartsWith(t + ":")) || c.StartsWith($"{TE.Table}:{PAR.UqReassignmentDirection}:"), c));
        // columns: the two parent columns become nullable (their old lines disappear, nothing else of an existing column changes), the new columns are the two on the entry table and those of the new tables
        Assert.Equal(new[] { $"{TE.Table}:{TE.PostingId}", $"{TE.Table}:{TE.PostingLineNo}" }.Order(), before["columns"].Except(after["columns"]).Select(c => Name(c) + ":" + c.Split(':')[1]).Order());
        Assert.All(before["columns"].Except(after["columns"]), c => Assert.Contains(":NO:", c));
        Assert.All(after["columns"].Except(before["columns"]), c => Assert.True(NewTables.Any(t => c.StartsWith(t + ":")) || c.StartsWith($"{TE.Table}:{TE.PostingId}:") || c.StartsWith($"{TE.Table}:{TE.PostingLineNo}:")
            || c.StartsWith($"{TE.Table}:{PAR.ReassignmentId}:") || c.StartsWith($"{TE.Table}:{PAR.ReassignmentLineNo}:"), c));
        Assert.Equal("YES", await Sql<string>($"SELECT is_nullable FROM information_schema.columns WHERE table_name = '{TE.Table}' AND column_name = '{TE.PostingId}'"));
        Assert.Equal("YES", await Sql<string>($"SELECT is_nullable FROM information_schema.columns WHERE table_name = '{TE.Table}' AND column_name = '{TE.PostingLineNo}'"));
        Assert.Equal(new[] { H.Table, HL.Table }.Order(), after["tables"].Except(before["tables"]).Order());
        Assert.Empty(before["privileges"].Except(after["privileges"]).Where(p => !p.StartsWith(TE.Table + ":")));                          // no existing table lost or gained a privilege (the entry table's ACL line is unchanged too; the check above only names it for a server that rewrites it)
        Assert.Equal(digest, await Digest(oldTables));                                                                                      // every old row is identical (the entry rows on their old columns)
        Assert.Equal(entryRows, await Sql<long>($"SELECT count(*) FROM {TE.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {PAR.ReassignmentId} IS NOT NULL"));                       // the new columns are empty
        Assert.Equal((0L, 0L), (await Rows(H.Table), await Rows(HL.Table)));
        Assert.Equal(61L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");

        // the old parent keeps working through the replaced guard (a real tracked issue and receipt), and the new parent works on the OLD lots
        Ok(await Post(await Approved(Issue(W1, "2026-03-11", TL_(item, 1, Lt("A", 1))))));
        await Receive(item, "2026-03-12", ("C", 3, null));
        var u2 = await NewUser("drill2"); var u3 = await NewUser("drill3");
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var svc = new TrackingReassignmentService(Resolver, tx, Clock);
        var d = Ok(await svc.CreateAsync(Admin.Id, Company.Id, new TrackingReassignmentInput(W1.Id, D("2026-11-10"), null, "drill", [new TrackingReassignmentLineInput(item.Id, "A", "B", 3)])));
        var s = Ok(await svc.SubmitAsync(u2.Id, Company.Id, d.Id, d.Revision));
        Assert.Equal(3, Ok(await svc.ApproveAsync(u3.Id, Company.Id, s.Id, s.Revision)).Status);
        Assert.Equal((3m, 5m, 3m), (await Bal(item, "A"), await Bal(item, "B"), await Bal(item, "C")));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(61)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0061) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(60)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(61L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo(60)).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}
