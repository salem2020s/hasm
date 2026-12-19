using Npgsql;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;
using RQ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionRequest;
using RS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolution;
using RI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionItem;

namespace Hasm.Database.IntegrationTests;

/// <summary>Statement builders of the company migration 0078 tables (stock reservations and the Q-R7 resolution record); every value is a literal so a test reads as the SQL a hostile writer would send.</summary>
public abstract class ReservationSqlBase : ChainPgTestBase
{
    protected static string InsRes(Guid id, Guid item, Guid wh, Guid by, string qty = "5", string? key = null, string expires = "now() + interval '1 day'", int status = 0, int revision = 1, string created = "now()") =>
        $"INSERT INTO {SR.Table} ({SR.Id}, {SR.ItemId}, {SR.WarehouseId}, {SR.Quantity}, {SR.Status}, {SR.PurposeReference}, {SR.Reason}, {SR.IdempotencyKey}, {SR.RequestFingerprint}, {SR.CreatedBy}, {SR.CreatedAtUtc}, {SR.ExpiresAtUtc}, {SR.Revision}) " +
        $"VALUES ('{id}', '{item}', '{wh}', {qty}, {status}, NULL, 'hold', {(key is null ? "NULL" : $"'{key}'")}, {(key is null ? "NULL" : "'fp'")}, '{by}', {created}, {expires}, {revision})";

    protected static string InsReq(Guid id, Guid item, Guid wh, Guid by, string shortfall = "3", string reference = "'REV-1'", string at = "now()", string? stamp = null) =>
        $"INSERT INTO {RQ.Table} ({RQ.Id}, {RQ.ItemId}, {RQ.WarehouseId}, {RQ.ReversalReference}, {RQ.Shortfall}, {RQ.Reason}, {RQ.RequestedBy}, {RQ.RequestedAtUtc}{(stamp is null ? "" : ", " + RQ.WrittenInXact)}) " +
        $"VALUES ('{id}', '{item}', '{wh}', {reference}, {shortfall}, 'cover the shortfall', '{by}', {at}{(stamp is null ? "" : ", " + stamp)})";

    protected static string InsSel(Guid request, Guid reservation, long revision = 1) =>
        $"INSERT INTO {RI.Table} ({RI.RequestId}, {RI.ReservationId}, {RI.RevisionAtSelection}) VALUES ('{request}', '{reservation}', {revision})";

    protected static string InsAppr(Guid id, Guid request, Guid by, string at = "now()") =>
        $"INSERT INTO {RS.Table} ({RS.Id}, {RS.RequestId}, {RS.ApprovedBy}, {RS.ApprovedAtUtc}) VALUES ('{id}', '{request}', '{by}', {at})";

    /// <summary>The release UPDATE: kind 1 is an ordinary release, kind 2 a Q-R7 resolution release that names its approval.</summary>
    protected static string Release(Guid reservation, long newRevision, int kind = 1, Guid? resolution = null, string at = "now()") =>
        $"UPDATE {SR.Table} SET {SR.Status} = 1, {SR.ReleasedBy} = '{Guid.NewGuid()}', {SR.ReleasedAtUtc} = {at}, {SR.ReleaseKind} = {kind}, {SR.ReleaseReason} = 'done', " +
        $"{SR.ResolutionRef} = {(resolution is null ? "NULL" : $"'{resolution}'")}, {SR.Revision} = {newRevision} WHERE {SR.Id} = '{reservation}'";

    protected async Task<(Guid Item, Guid Wh1, Guid Wh2)> Fixture()
    {
        await PrepareInventory();
        return (await NewGoodsItem(), await NewWarehouse(), await NewWarehouse());
    }

    /// <summary>An active reservation committed in its own transaction.</summary>
    protected async Task<Guid> Reserve(Guid item, Guid wh, Guid? by = null)
    {
        var id = Guid.NewGuid();
        await Committed(InsRes(id, item, wh, by ?? Guid.NewGuid()));
        return id;
    }

    /// <summary>A request with its selected set (revision 1) committed in ONE transaction, as the application writes it.</summary>
    protected async Task<Guid> Request(Guid item, Guid wh, Guid by, params Guid[] reservations)
    {
        var id = Guid.NewGuid();
        await Committed([InsReq(id, item, wh, by), .. reservations.Select(r => InsSel(id, r))]);
        return id;
    }

    protected async Task<Guid> Approve(Guid request, Guid by)
    {
        var id = Guid.NewGuid();
        await Committed(InsAppr(id, request, by));
        return id;
    }
}

/// <summary>Company migration 0078 (stock reservations, Q-R7 resolution record; D-662) as the OWNER: the guard functions, constraints and insert-only tables, with one mutant (a trigger or constraint removed) per key guard.</summary>
public class Chain0078ReservationTests : ReservationSqlBase
{
    [PostgresFact]
    public async Task R79_01_a_reservation_starts_active_at_revision_one_for_an_active_untracked_goods_item_and_refuses_the_rest()
    {
        var (item, wh, _) = await Fixture();
        var user = Guid.NewGuid();
        await Committed(InsRes(Guid.NewGuid(), item, wh, user));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SR.Table}"));
        await Refused(Guard, "starts active", InsRes(Guid.NewGuid(), item, wh, user, status: 1));
        await Refused(Guard, "starts active", InsRes(Guid.NewGuid(), item, wh, user, revision: 2));
        await Refused(Guard, "already expired", InsRes(Guid.NewGuid(), item, wh, user, expires: "now() - interval '1 second'"));
        await Refused(Check, null, InsRes(Guid.NewGuid(), item, wh, user, expires: "now() + interval '31 days'"));   // the 30-day maximum
        await Refused(Check, null, InsRes(Guid.NewGuid(), item, wh, user, qty: "0"));
        var service = await NewGoodsItem(type: 2);
        await Refused(Guard, "active goods item", InsRes(Guid.NewGuid(), service, wh, user));
        await Refused(Guard, "active goods item", InsRes(Guid.NewGuid(), Guid.NewGuid(), wh, user));   // no such item
        foreach (var (lot, serial, expiry) in new[] { (true, false, false), (false, true, false), (false, false, true) })
            await Refused(Guard, "tracked items", InsRes(Guid.NewGuid(), await NewGoodsItem(lot: lot, serial: serial, expiry: expiry), wh, user));   // Q-R3
        await Refused(Guard, "not in the future", InsRes(Guid.NewGuid(), item, wh, user, created: "now() + interval '1 hour'", expires: "now() + interval '2 hours'"));
        var inactiveItem = await NewGoodsItem();
        await Sql($"UPDATE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.Table} SET {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.IsActive} = false, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.Revision} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.Revision} + 1 WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.Id} = '{inactiveItem}'");
        await Refused(Guard, "active goods item", InsRes(Guid.NewGuid(), inactiveItem, wh, user));
        var inactiveWh = await NewWarehouse();
        await Sql($"UPDATE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse.Table} SET {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse.IsActive} = false, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse.Revision} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse.Revision} + 1, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse.ActivationEpoch} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse.ActivationEpoch} + 1 WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse.Id} = '{inactiveWh}'");
        await Refused(Guard, "active warehouse", InsRes(Guid.NewGuid(), item, inactiveWh, user));
        await Refused(Guard, "active warehouse", InsRes(Guid.NewGuid(), item, Guid.NewGuid(), user));   // no such warehouse
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SR.Table}"));
        // mutant: without the row guard the non-goods item is accepted
        await Off(SR.Table, SR.TrRow);
        await Committed(InsRes(Guid.NewGuid(), service, wh, user));
    }

    [PostgresFact]
    public async Task R79_02_the_idempotency_key_is_unique_per_creator_nullable_and_needs_a_fingerprint()
    {
        var (item, wh, _) = await Fixture();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await Committed(InsRes(Guid.NewGuid(), item, wh, a, key: "k1"));
        await Refused(Unique, null, InsRes(Guid.NewGuid(), item, wh, a, key: "k1"));
        await Committed(InsRes(Guid.NewGuid(), item, wh, b, key: "k1"));   // another creator may use the same key
        await Committed(InsRes(Guid.NewGuid(), item, wh, a), InsRes(Guid.NewGuid(), item, wh, a));   // NULL keys never collide
        await Refused(Check, null, InsRes(Guid.NewGuid(), item, wh, a, key: " k2"));   // a key with surrounding space
        await Refused(Check, null, InsRes(Guid.NewGuid(), item, wh, a, key: "k3").Replace(", 'fp',", ", NULL,"));   // a key without a fingerprint
        // mutant: the unique constraint removed accepts the duplicate
        await Sql($"ALTER TABLE {SR.Table} DROP CONSTRAINT {SR.UqIdempotency}");
        await Committed(InsRes(Guid.NewGuid(), item, wh, a, key: "k1"));
    }

    [PostgresFact]
    public async Task R79_03_a_reservation_changes_only_through_release_or_expiry_by_one_revision_and_is_never_deleted()
    {
        var (item, wh, _) = await Fixture();
        var r1 = await Reserve(item, wh);
        await Refused(Guard, "never change", $"UPDATE {SR.Table} SET {SR.Quantity} = 9, {SR.Revision} = 2 WHERE {SR.Id} = '{r1}'");
        await Refused(Guard, "advances by one", Release(r1, 3));
        await Refused(Guard, "never deleted", $"DELETE FROM {SR.Table} WHERE {SR.Id} = '{r1}'");
        await Refused(Guard, "reservations are never deleted", $"TRUNCATE {SR.Table} CASCADE");
        await Refused(Guard, "no automatic consumption", $"UPDATE {SR.Table} SET {SR.Status} = 3, {SR.Revision} = 2 WHERE {SR.Id} = '{r1}'");
        await Refused(Guard, "at or after its expiry", $"UPDATE {SR.Table} SET {SR.Status} = 2, {SR.ReleasedAtUtc} = now(), {SR.Revision} = 2 WHERE {SR.Id} = '{r1}'");
        await Refused(Guard, "not in the future", Release(r1, 2, at: "now() + interval '1 hour'"));
        await Refused(Guard, "resolution", Release(r1, 2, kind: 2));   // a resolution release needs its record
        await Refused(Check, null, Release(r1, 2, kind: 1, resolution: Guid.NewGuid()));   // an ordinary release names no record
        await Committed(Release(r1, 2));
        Assert.Equal((1, 2L), (await Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{r1}'"), await Sql<long>($"SELECT {SR.Revision} FROM {SR.Table} WHERE {SR.Id} = '{r1}'")));
        await Refused(Guard, "final", Release(r1, 3));   // a released reservation is final
        // expiry: derived at or after expires_at, written by the database clock
        var soon = Guid.NewGuid();
        await Committed(InsRes(soon, item, wh, Guid.NewGuid(), expires: "now() + interval '2 seconds'"));
        await Task.Delay(TimeSpan.FromSeconds(3));
        await Committed($"UPDATE {SR.Table} SET {SR.Status} = 2, {SR.ReleasedAtUtc} = now(), {SR.Revision} = 2 WHERE {SR.Id} = '{soon}'");
        Assert.Equal(2, await Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{soon}'"));
        // mutants: the delete trigger and the row trigger removed
        var r2 = await Reserve(item, wh);
        await Off(SR.Table, SR.TrDelete);
        await Committed($"DELETE FROM {SR.Table} WHERE {SR.Id} = '{r2}'");
        var r3 = await Reserve(item, wh);
        await Off(SR.Table, SR.TrRow);
        await Committed($"UPDATE {SR.Table} SET {SR.Quantity} = 9 WHERE {SR.Id} = '{r3}'");
    }

    [PostgresFact]
    public async Task R79_04_a_resolution_request_is_insert_only_with_database_time_and_a_non_forgeable_transaction_stamp()
    {
        var (item, wh, _) = await Fixture();
        var req = Guid.NewGuid();
        var by = Guid.NewGuid();
        await Committed(InsReq(req, item, wh, by));
        await Refused(Guard, "written once", $"UPDATE {RQ.Table} SET {RQ.Reason} = 'changed' WHERE {RQ.Id} = '{req}'");
        await Refused(Guard, "written once", $"DELETE FROM {RQ.Table} WHERE {RQ.Id} = '{req}'");
        await Refused(Guard, "resolution request is written once", $"TRUNCATE {RQ.Table} CASCADE");
        await Refused(Guard, "transaction stamp", InsReq(Guid.NewGuid(), item, wh, by, stamp: "1"));   // a forged stamp
        await Refused(Guard, "transaction time", InsReq(Guid.NewGuid(), item, wh, by, at: "now() - interval '1 minute'"));
        await Refused(Check, null, InsReq(Guid.NewGuid(), item, wh, by, shortfall: "0"));
        await Refused(Check, null, InsReq(Guid.NewGuid(), item, wh, by, reference: "' REV'"));
        var stamp = await Sql<long>($"SELECT {RQ.WrittenInXact} FROM {RQ.Table} WHERE {RQ.Id} = '{req}'");
        Assert.True(stamp > 0);
        // mutant: without the row trigger the request can be edited
        await Off(RQ.Table, RQ.TrRow);
        await Committed($"UPDATE {RQ.Table} SET {RQ.Reason} = 'changed' WHERE {RQ.Id} = '{req}'");
    }

    [PostgresFact]
    public async Task R79_05_the_selected_set_is_inserted_only_in_the_requests_own_transaction_for_active_reservations_of_its_position_and_is_then_frozen()
    {
        var (item, wh1, wh2) = await Fixture();
        var a = await Reserve(item, wh1);
        var b = await Reserve(item, wh1);
        var c = await Reserve(item, wh2);
        var d = await Reserve(item, wh1);
        var by = Guid.NewGuid();
        var req = await Request(item, wh1, by, a, b);
        await Refused(Guard, "frozen", InsSel(req, d));   // a later transaction cannot widen the set
        var r2 = Guid.NewGuid();
        await Refused(Guard, "resolution_stale", InsReq(r2, item, wh1, by), InsSel(r2, c));   // another position
        await Refused(Guard, "resolution_stale", InsReq(r2, item, wh1, by), InsSel(r2, d, revision: 2));   // not the current revision
        await Refused(Guard, "resolution_stale", InsReq(r2, item, wh1, by), InsSel(r2, Guid.NewGuid()));   // no such reservation
        await Committed(Release(d, 2));
        await Refused(Guard, "resolution_stale", InsReq(r2, item, wh1, by), InsSel(r2, d, revision: 2));   // no longer active
        await Refused(Guard, "never changed", $"UPDATE {RI.Table} SET {RI.RevisionAtSelection} = 2 WHERE {RI.RequestId} = '{req}'");
        await Refused(Guard, "never changed", $"DELETE FROM {RI.Table} WHERE {RI.RequestId} = '{req}'");
        await Refused(Guard, "selected reservations", $"TRUNCATE {RI.Table} CASCADE");
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {RI.Table}"));
        // mutant: without the row trigger a later transaction widens the frozen set
        var e = await Reserve(item, wh1);
        await Off(RI.Table, RI.TrRow);
        await Committed(InsSel(req, e));
    }

    [PostgresFact]
    public async Task R79_06_an_approval_needs_a_different_user_a_later_transaction_database_time_and_a_non_empty_unchanged_set_and_is_insert_only()
    {
        var (item, wh, _) = await Fixture();
        var u1 = Guid.NewGuid();
        var u2 = Guid.NewGuid();
        var a = await Reserve(item, wh);
        var req = await Request(item, wh, u1, a);
        await Refused(Guard, "maker-checker", InsAppr(Guid.NewGuid(), req, u1));   // requester equals approver
        await Refused(Guard, "transaction time", InsAppr(Guid.NewGuid(), req, u2, at: "now() - interval '1 minute'"));
        // the same transaction as the request: one actor cannot invent a requester
        var b = await Reserve(item, wh);
        var same = Guid.NewGuid();
        await Refused(Guard, "different transaction", InsReq(same, item, wh, u1), InsSel(same, b), InsAppr(Guid.NewGuid(), same, u2));
        // an empty set
        var empty = Guid.NewGuid();
        await Committed(InsReq(empty, item, wh, u1));
        await Refused(Guard, "at least one reservation", InsAppr(Guid.NewGuid(), empty, u2));
        // the approval, then once only and never changed
        var appr = await Approve(req, u2);
        await Refused(Unique, null, InsAppr(Guid.NewGuid(), req, u2));
        await Refused(Guard, "written once", $"UPDATE {RS.Table} SET {RS.ApprovedBy} = '{u1}' WHERE {RS.Id} = '{appr}'");
        await Refused(Guard, "written once", $"DELETE FROM {RS.Table} WHERE {RS.Id} = '{appr}'");
        await Refused(Guard, "resolution record", $"TRUNCATE {RS.Table} CASCADE");
        // stale: a selected reservation left the active state before the approval
        var c = await Reserve(item, wh);
        var stale = await Request(item, wh, u1, c);
        await Committed(Release(c, 2));
        await Refused(Guard, "resolution_stale", InsAppr(Guid.NewGuid(), stale, u2));
        // mutant: without the row trigger the same actor approves in the same transaction
        await Off(RS.Table, RS.TrRow);
        var d = await Reserve(item, wh);
        var again = Guid.NewGuid();
        await Committed(InsReq(again, item, wh, u1), InsSel(again, d), InsAppr(Guid.NewGuid(), again, u1));
    }

    [PostgresFact]
    public async Task R79_07_a_resolution_release_needs_the_approval_that_names_this_reservation_at_its_current_revision()
    {
        var (item, wh, _) = await Fixture();
        var u1 = Guid.NewGuid();
        var u2 = Guid.NewGuid();
        var a = await Reserve(item, wh);
        var b = await Reserve(item, wh);
        var appr = await Approve(await Request(item, wh, u1, a), u2);
        await Refused(Guard, "resolution_stale", Release(b, 2, kind: 2, resolution: appr));   // b is not in the approved set
        await Refused(Guard, "resolution_stale", Release(a, 2, kind: 2, resolution: Guid.NewGuid()));   // no such approval
        await Refused(Guard, "advances by one", Release(a, 3, kind: 2, resolution: appr));
        await Committed(Release(a, 2, kind: 2, resolution: appr));
        Assert.Equal((1, 2), (await Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{a}'"), await Sql<int>($"SELECT {SR.ReleaseKind}::int FROM {SR.Table} WHERE {SR.Id} = '{a}'")));
        // mutant: without the row trigger the unnamed reservation is released with the foreign approval
        await Off(SR.Table, SR.TrRow);
        await Committed(Release(b, 2, kind: 2, resolution: appr));
    }

    [PostgresFact]
    public async Task R79_08_the_structure_has_four_tables_with_insert_only_triggers_and_the_active_partial_index()
    {
        await PrepareInventory();
        Assert.Equal(4L, await Sql<long>($"SELECT count(*) FROM pg_class WHERE relkind = 'r' AND relname IN ('{SR.Table}', '{RQ.Table}', '{RS.Table}', '{RI.Table}')"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_indexes WHERE indexname = '{SR.IxActive}' AND indexdef LIKE '%WHERE%'"));
        foreach (var t in new[] { RQ.TrRow, RQ.TrTruncate, RS.TrRow, RS.TrTruncate, RI.TrRow, RI.TrTruncate, SR.TrRow, SR.TrDelete, SR.TrTruncate })
            Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname = '{t}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_proc WHERE proname IN ('{SR.FnGuard}', '{RQ.FnGuard}', '{RS.FnGuard}', '{RI.FnGuard}') AND (prosecdef OR proconfig IS NOT NULL)"));
    }
}

/// <summary>Company migration 0078 as the REAL per-company runtime role (role-capable cluster only): the privilege rows pinned by the patch, the release-column UPDATE only, and nothing else.</summary>
public class Chain0078ReservationRuntimeRoleTests : ReservationSqlBase
{
    protected override bool RolesRequired => true;

    [PostgresRoleFact]
    public async Task R79_R1_the_runtime_role_writes_the_full_flow_and_cannot_update_other_columns_or_delete_or_change_the_insert_only_tables()
    {
        var (item, wh, _) = await Fixture();
        await using var rt = await AsRuntime();
        await AssertGrants(rt);
        var u1 = Guid.NewGuid();
        var u2 = Guid.NewGuid();
        var a = Guid.NewGuid();
        var req = Guid.NewGuid();
        var appr = Guid.NewGuid();
        Assert.Equal((null, null), await RunOn(rt, InsRes(a, item, wh, u1)));
        Assert.Equal((null, null), await RunOn(rt, InsReq(req, item, wh, u1), InsSel(req, a)));
        Assert.Equal((null, null), await RunOn(rt, InsAppr(appr, req, u2)));
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {SR.Table} SET {SR.Quantity} = 9 WHERE {SR.Id} = '{a}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {SR.Table} SET {SR.ItemId} = '{Guid.NewGuid()}' WHERE {SR.Id} = '{a}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {SR.Table} SET {SR.ExpiresAtUtc} = now() + interval '2 days' WHERE {SR.Id} = '{a}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {SR.Table} WHERE {SR.Id} = '{a}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {RQ.Table} SET {RQ.Reason} = 'x' WHERE {RQ.Id} = '{req}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {RQ.Table} WHERE {RQ.Id} = '{req}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {RS.Table} SET {RS.ApprovedBy} = '{u1}' WHERE {RS.Id} = '{appr}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {RI.Table} SET {RI.RevisionAtSelection} = 2 WHERE {RI.RequestId} = '{req}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {RI.Table} WHERE {RI.RequestId} = '{req}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"TRUNCATE {SR.Table} CASCADE")).State);
        // the release columns are the only UPDATE the role holds, and the guard still decides
        Assert.Equal((null, null), await RunOn(rt, Release(a, 2, kind: 2, resolution: appr)));
        Assert.Equal(1, await Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{a}'"));
    }
}
