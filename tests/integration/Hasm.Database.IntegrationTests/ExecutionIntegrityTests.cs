using System.Data;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using LS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialLineSource;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SPR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPostingReversal;
using TR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialTypeRole;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the 3.13-S3g classes (company migration 0045, "execution integrity", guards G0 to G6). No application code writes a role, a type role or a line source yet, so the TEST fixtures give a document its role by
/// DIRECT SQL: the role-immutability trigger is switched off for that one UPDATE inside ONE transaction (DDL is transactional in PostgreSQL, so a killed process rolls everything back and the guard can never be left off;
/// TEST-ONLY, on the disposable test database). Documents are approved with role 0 and given their role afterwards (an executing document cannot be approved without its event, G5), except where the approval itself is under test.
/// Events, links and line sources are written by direct SQL as the owner. Disposable cluster only.
/// </summary>
public abstract class ExecutionTestBase : CommercialDirectTestBase
{
    protected const string Guard = "P0001", Check = "23514", Unique = "23505";
    private int seq;

    protected async Task Prepare0045(bool effect = false) => await PrepareDirect(accounting: effect, flag: effect, stocked: effect ? 100m : 0m);

    protected async Task SetRole(Guid doc, int role)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        async Task Run(string sql) { await using var c = new NpgsqlCommand(sql, conn, tx); await c.ExecuteNonQueryAsync(); }
        await Run($"ALTER TABLE {CD.Table} DISABLE TRIGGER {Role.TrImmutable}");
        await Run($"ALTER TABLE {CD.Table} DISABLE TRIGGER {CD.TrRow}");   // the 0028 guard demands a revision step on every update; the revision is left alone so the service calls that follow keep their expected revision
        await Run($"UPDATE {CD.Table} SET {Role.PhysicalRole} = {role} WHERE {CD.Id} = '{doc}'");
        await Run("SET CONSTRAINTS ALL IMMEDIATE");
        await Run($"ALTER TABLE {CD.Table} ENABLE TRIGGER {CD.TrRow}");
        await Run($"ALTER TABLE {CD.Table} ENABLE TRIGGER {Role.TrImmutable}");
        await tx.CommitAsync();
    }

    private CommercialDocumentInput Input(string type, int mode, (Guid Item, Guid Unit, decimal Qty)[] lines) =>
        new(type, Branch, Party, "jod", Day, mode, null, $"s3g-key-{Interlocked.Increment(ref seq):00000}", [.. lines.Select(l => new CommercialLineInput(l.Item, l.Unit, l.Qty, W1))]);

    /// <summary>An approved document (approved with role 0, then given its role), mode 1 direct or 2 separate.</summary>
    protected async Task<CommercialDocumentView> Approved(int mode, int role, params (Guid Item, Guid Unit, decimal Qty)[] lines)
    {
        if (lines.Length == 0) lines = [(Item, Unit, 10m)];
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Input(CommercialTestType.Name, mode, lines)));
        var s = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision));
        var a = Ok(await Approve(s));
        if (role != 0) await SetRole(a.Id, role);
        return a;
    }

    /// <summary>A SUBMITTED document that already carries its role (the approval itself is then under test: G5 is judged at its commit).</summary>
    protected async Task<CommercialDocumentView> SubmittedWithRole(int mode, int role, params (Guid Item, Guid Unit, decimal Qty)[] lines)
    {
        if (lines.Length == 0) lines = [(Item, Unit, 10m)];
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Input(CommercialTestType.Name, mode, lines)));
        await SetRole(d.Id, role);
        return Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision));
    }

    /// <summary>True when the approval committed; a refusal of the commit-time guard (an exception or a failed result) is false.</summary>
    protected async Task<bool> TryApprove(CommercialDocumentView d)
    {
        try { return (await Docs.ApproveAsync(Approver.Id, Company.Id, d.Id, d.Revision)).IsOk; } catch (Exception) { return false; }
    }

    protected Task<Guid> LineId(Guid doc, int lineNo) => Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{doc}' AND {CL.LineNo} = {lineNo}");
    protected Task<Guid> StockDoc() => Sql<Guid>($"INSERT INTO {SD.Table} ({SD.DocType}, {SD.Status}, {SD.BranchId}, {SD.SourceWarehouseId}, {SD.DocumentDate}, {SD.CreatedBy}, {SD.CreatedAtUtc}, {SD.UpdatedAtUtc}) VALUES (2, 1, '{Branch}', '{W1}', '2026-06-15', '{Admin.Id}', now(), now()) RETURNING {SD.Id}");

    protected string EventSql(Guid id, Guid doc, int mode, int kind, Guid? stock, int lineCount, int ordinal = 1) =>
        $"INSERT INTO {PE.Table} ({PE.Id}, {PE.DocumentId}, {PE.Ordinal}, {PE.Kind}, {PE.Mode}, {PE.EventKey}, {PE.StockDocumentId}, {PE.LineCount}, {PE.CreatedBy}, {PE.CreatedAtUtc}) " +
        $"VALUES ('{id}', '{doc}', {ordinal}, {kind}, {mode}, 'commdoc:{doc:D}:physical:{ordinal}', {(stock is null ? "NULL" : $"'{stock}'")}, {lineCount}, '{Admin.Id}', now())";

    protected static string EventLineSql(Guid eventId, int lineNo, Guid docLine, string qty) =>
        $"INSERT INTO {PEL.Table} ({PEL.EventId}, {PEL.LineNo}, {PEL.DocumentLineId}, {PEL.Quantity}) VALUES ('{eventId}', {lineNo}, '{docLine}', {qty})";

    /// <summary>The whole-line outbound event of an approved document, committed (every line, its whole quantity).</summary>
    protected async Task Execute(CommercialDocumentView doc)
    {
        var lines = await SqlList<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{doc.Id}' ORDER BY {CL.LineNo}");
        var id = Guid.NewGuid();
        var sqls = new List<string> { EventSql(id, doc.Id, (int)doc.Mode, 1, await StockDoc(), lines.Count) };
        for (var i = 0; i < lines.Count; i++)
            sqls.Add(EventLineSql(id, i + 1, lines[i], (await Sql<decimal>($"SELECT {CL.Quantity} FROM {CL.Table} WHERE {CL.Id} = '{lines[i]}'")).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal((null, ""), await TxAt(IsolationLevel.ReadCommitted, [.. sqls]));
    }

    protected string LinkSql(Guid fromDoc, Guid fromLine, Guid toDoc, Guid toLine, int kind, string qty) =>
        $"INSERT INTO {DL.Table} ({DL.Id}, {DL.FromDocumentId}, {DL.FromLineId}, {DL.ToDocumentId}, {DL.ToLineId}, {DL.Kind}, {DL.Quantity}, {DL.IdempotencyKey}, {DL.PayloadHash}, {DL.CreatedBy}, {DL.CreatedAtUtc}) " +
        $"VALUES (gen_random_uuid(), '{fromDoc}', '{fromLine}', '{toDoc}', '{toLine}', {kind}, {qty}, 'lk-{Interlocked.Increment(ref seq):000000}-{Guid.NewGuid():N}', '{new string('a', 64)}', '{Admin.Id}', now())";

    protected async Task<(string? State, string Message)> Link(CommercialDocumentView from, CommercialDocumentView to, int kind, string qty, IsolationLevel level = IsolationLevel.ReadCommitted) =>
        await TxAt(level, LinkSql(from.Id, await LineId(from.Id, 1), to.Id, await LineId(to.Id, 1), kind, qty));

    protected async Task<(string? State, string Message)> TxAt(IsolationLevel level, params string[] sqls)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(level);
        try
        {
            foreach (var sql in sqls) { await using var cmd = new NpgsqlCommand(sql, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return (null, "");
        }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    protected Task<(string? State, string Message)> Tx(params string[] sqls) => TxAt(IsolationLevel.ReadCommitted, sqls);
}

/// <summary>
/// Phase 3.13 slice S3g (company migration 0045): the DATABASE guards G0 to G6 of the execution invariant by DIRECT SQL as the owner (nobody can bypass them): the role of a document and of its type, the pre-approval line
/// sources, the same-goods, no-two-executors, order-cap and invoicing-bound link guards, the whole-line single event line, the commit-time completeness of an approval and the refusal to reverse a commercial stock posting.
/// Production is inert: no service writes any of this yet. Disposable cluster only.
/// </summary>
public class ExecutionIntegritySchemaTests : ExecutionTestBase
{
    [PostgresFact]
    public async Task A_service_created_document_has_role_0_and_writes_no_type_role_no_line_source_nothing_at_all()
    {
        await Prepare0045();
        var doc = await Approved(1, 0);
        Assert.Equal((short)0, await Sql<short>($"SELECT {Role.PhysicalRole} FROM {CD.Table} WHERE {CD.Id} = '{doc.Id}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {TR.Table}"));   // a document of role 0 writes no type role: the migration leaves no trace until a role is assigned (activation condition of D-274)
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {Role.PhysicalRole} <> 0"));
    }

    [PostgresFact]
    public async Task The_role_is_immutable_role_2_needs_the_separate_mode_and_a_document_carries_the_role_of_its_type()
    {
        await Prepare0045();
        var doc = await Approved(1, 0);
        // immutable, even for the owner
        var change = await Tx($"UPDATE {CD.Table} SET {Role.PhysicalRole} = 1 WHERE {CD.Id} = '{doc.Id}'");
        Assert.Equal(Guard, change.State);
        Assert.Contains("never changes", change.Message);
        // role 2 only in the separate mode (CHECK)
        Assert.Equal(Check, (await Tx(InsertDoc("zz_role_a", mode: 1, role: 2))).State);
        // the first document of a type fixes its role; a document of another role of the same type is refused, the same role is accepted
        Assert.Equal((null, ""), await Tx(InsertDoc("zz_role_a", mode: 2, role: 2)));
        var other = await Tx(InsertDoc("zz_role_a", mode: 1, role: 1));
        Assert.Equal(Guard, other.State);
        Assert.Contains("role of its type", other.Message);
        Assert.Equal((null, ""), await Tx(InsertDoc("zz_role_a", mode: 2, role: 2)));
        Assert.Equal((short)2, await Sql<short>($"SELECT {TR.Role} FROM {TR.Table} WHERE {TR.DocType} = 'zz_role_a'"));
        // once a type has a role, a document of role 0 is refused too; a type that never had a role takes role 0 documents without a trace (and may get its first role later)
        Assert.Equal(Guard, (await Tx(InsertDoc("zz_role_a", mode: 1, role: 0))).State);
        Assert.Equal((null, ""), await Tx(InsertDoc("zz_role_c", mode: 1, role: 0)));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {TR.Table} WHERE {TR.DocType} = 'zz_role_c'"));
        Assert.Equal((null, ""), await Tx(InsertDoc("zz_role_c", mode: 2, role: 2)));
        Assert.Equal((short)2, await Sql<short>($"SELECT {TR.Role} FROM {TR.Table} WHERE {TR.DocType} = 'zz_role_c'"));
        // a role outside 0..3 is refused
        Assert.Equal(Check, (await Tx(InsertDoc("zz_role_b", mode: 1, role: 4))).State);
    }

    private string InsertDoc(string type, int mode, int role) =>
        $"INSERT INTO {CD.Table} ({CD.Id}, {CD.DocType}, {CD.BranchId}, {CD.PartyId}, {CD.Currency}, {CD.DocumentDate}, {CD.Mode}, {CD.Status}, {CD.IdempotencyKey}, {CD.PayloadHash}, {CD.Revision}, {CD.CreatedBy}, {CD.CreatedAtUtc}, {CD.UpdatedAtUtc}, {Role.PhysicalRole}) " +
        $"VALUES (gen_random_uuid(), '{type}', '{Branch}', '{Party}', 'JOD', '2026-06-15', {mode}, 1, 'ins-{Guid.NewGuid():N}', '{new string('b', 64)}', 1, '{Admin.Id}', now(), now(), {role})";

    [PostgresFact]
    public async Task The_type_role_table_is_append_only_even_for_the_owner()
    {
        await Prepare0045();
        Assert.Equal((null, ""), await Tx($"INSERT INTO {TR.Table} ({TR.DocType}, {TR.Role}) VALUES ('{CommercialTestType.Name}', 1)"));
        Assert.Equal(Guard, (await Tx($"UPDATE {TR.Table} SET {TR.Role} = 0")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {TR.Table}")).State);
        Assert.Equal(Guard, (await Tx($"TRUNCATE {TR.Table}")).State);
        Assert.Equal(Check, (await Tx($"INSERT INTO {TR.Table} ({TR.DocType}, {TR.Role}) VALUES ('zz_t', 7)")).State);
        Assert.Equal(Unique, (await Tx($"INSERT INTO {TR.Table} ({TR.DocType}, {TR.Role}) VALUES ('{CommercialTestType.Name}', 1)")).State);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {TR.Table}"));
    }

    [PostgresFact]
    public async Task A_line_source_is_written_and_removed_only_while_its_target_is_a_draft_never_changed_never_truncated()
    {
        await Prepare0045();
        var order = await Approved(1, 0);
        var orderLine = await LineId(order.Id, 1);
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 1, null, "s3g-draft-0001", [new CommercialLineInput(Item, Unit, 4m, W1)])));
        string Insert(Guid target, int lineNo, int kind, string qty) =>
            $"INSERT INTO {LS.Table} ({LS.TargetDocumentId}, {LS.TargetLineNo}, {LS.SourceLineId}, {LS.Kind}, {LS.Quantity}, {LS.CreatedBy}, {LS.CreatedAtUtc}) VALUES ('{target}', {lineNo}, '{orderLine}', {kind}, {qty}, '{Admin.Id}', now())";

        Assert.Equal((null, ""), await Tx(Insert(draft.Id, 1, 1, "4")));
        Assert.Equal(Unique, (await Tx(Insert(draft.Id, 1, 1, "1"))).State);                  // one row per (target, line number, source line, kind)
        Assert.Equal((null, ""), await Tx(Insert(draft.Id, 1, 2, "1")));                      // another kind is another row
        Assert.Equal(Check, (await Tx(Insert(draft.Id, 1, 4, "1"))).State);                   // kinds 1, 2 and 3 only
        Assert.Equal(Check, (await Tx(Insert(draft.Id, 2, 1, "0"))).State);
        Assert.Equal(Check, (await Tx(Insert(draft.Id, 2, 1, "0.00000000001"))).State);       // more than 10 decimals rounds to zero: refused
        Assert.Equal(Check, (await Tx(Insert(draft.Id, 0, 1, "1"))).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {LS.Table} SET {LS.Quantity} = 1")).State);    // never changed
        Assert.Equal(Guard, (await Tx($"TRUNCATE {LS.Table}")).State);                        // never truncated
        // the draft replacement exception: removal while the target is a draft
        Assert.Equal((null, ""), await Tx($"DELETE FROM {LS.Table} WHERE {LS.TargetDocumentId} = '{draft.Id}' AND {LS.Kind} = 2"));
        // a source never names an approved target, and nothing is added or removed once the target is submitted
        Assert.Equal(Guard, (await Tx(Insert(order.Id, 1, 1, "1"))).State);
        var submitted = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, draft.Id, draft.Revision));
        Assert.Equal(Guard, (await Tx(Insert(submitted.Id, 2, 1, "1"))).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {LS.Table} WHERE {LS.TargetDocumentId} = '{submitted.Id}'")).State);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
        // not a link and not a reservation: no link row exists and the order's derived quantities are untouched
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {DL.Table}"));
    }

    [PostgresFact]
    public async Task G0_a_link_joins_lines_of_the_same_item_and_unit_a_pair_of_role_0_documents_is_not_judged()
    {
        await Prepare0045();
        var (item2, unit2) = await NewItemAndUnit("EXE2");
        var order = await Approved(1, 0);
        var other = await Approved(1, 0, (item2, unit2, 10m));
        // inert: two documents without a role are linked exactly as before the migration (even across items)
        Assert.Equal((null, ""), await Link(order, other, 1, "1"));
        var delivery = await Approved(2, 2);
        var foreign = await Approved(2, 2, (item2, unit2, 10m));
        var cross = await Link(order, foreign, 1, "1");
        Assert.Equal(Guard, cross.State);
        Assert.Contains("same item and the same unit", cross.Message);
        Assert.Equal(Guard, (await Link(order, delivery, 3, "1")).State);                     // kind 3 is judged by G2 as well; the same-goods rule applies to it
        Assert.Equal((null, ""), await Link(order, delivery, 1, "1"));                        // the same item and unit: accepted
    }

    [PostgresFact]
    public async Task G0_the_same_item_in_a_different_unit_is_refused_by_the_database()
    {
        await Prepare0045();
        var unit2 = Ok(await CInv.CreateUnitAsync(Admin.Id, Company.Id, new UnitInput("BOX-X", "علبة", "Box", 0))).Id;
        var order = await Approved(1, 0);
        // a draft of the SAME item whose line unit is set to another unit by direct SQL (drafts are replaceable; the services validate the item's units, the database must not rely on that)
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 2, null, "s3g-unit-0001", [new CommercialLineInput(Item, Unit, 10m, W1)])));
        Assert.Equal((null, ""), await Tx($"UPDATE {CL.Table} SET {CL.UnitId} = '{unit2}' WHERE {CL.DocumentId} = '{d.Id}'"));
        Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, Prices[Item].List, new PriceEntryInput(Item, null, unit2, 0m, 10m, null)));   // the submit prices the line in its (altered) unit
        var s = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision));
        var delivery = Ok(await Approve(s));
        await SetRole(delivery.Id, 2);
        var r = await Link(order, delivery, 1, "1");
        Assert.Equal(Guard, r.State);
        Assert.Contains("same item and the same unit", r.Message);
    }

    [PostgresFact]
    public async Task G2_no_link_between_executing_documents_amendments_never_touch_them_and_a_separate_invoice_is_covered_by_executing_sources_only()
    {
        await Prepare0045();
        var order = await Approved(1, 0);
        var delivery = await Approved(2, 2);
        var direct = await Approved(1, 1);
        var separateInvoice = await Approved(2, 1);
        await Execute(delivery);
        await Execute(direct);
        // two executing documents: refused for kinds 1 and 2
        Assert.Contains("two executing", (await Link(delivery, direct, 1, "1")).Message);
        Assert.Contains("two executing", (await Link(direct, delivery, 2, "1")).Message);
        // an amendment never touches an executing document
        Assert.Contains("amendment", (await Link(order, delivery, 4, "1")).Message);
        Assert.Contains("amendment", (await Link(delivery, order, 4, "1")).Message);
        // a separate-mode invoice: the order cannot be its source (the order relation is derived through the deliveries), the delivery can
        Assert.Contains("executing source only", (await Link(order, separateInvoice, 2, "1")).Message);
        Assert.Equal((null, ""), await Link(delivery, separateInvoice, 2, "1"));
        // returns: the source must be an executing line and the target a return document (role 3)
        var returnDoc = await Approved(1, 3);
        Assert.Contains("return", (await Link(order, returnDoc, 3, "1")).Message);
        Assert.Contains("return", (await Link(delivery, direct, 3, "1")).Message);
        Assert.Equal((null, ""), await Link(delivery, returnDoc, 3, "1"));
    }

    [PostgresFact]
    public async Task G3_an_order_line_cannot_be_executed_beyond_its_quantity_minus_its_short_closed_quantity_across_deliveries_and_direct_invoices()
    {
        await Prepare0045();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var delivery = await Approved(2, 2, (Item, Unit, 10m));
        var invoice = await Approved(1, 1, (Item, Unit, 10m));
        var second = await Approved(2, 2, (Item, Unit, 10m));
        Assert.Equal((null, ""), await Link(order, delivery, 1, "5"));
        Ok(await Links.ShortCloseAsync(Admin.Id, Company.Id, order.Id, order.Revision, new ShortCloseInput("not needed", [new ShortCloseLineInput(1, 3m)], "sc-key-000001")));   // a short close needs a partly fulfilled order
        Assert.Equal((null, ""), await Link(order, invoice, 2, "2"));                         // 7 = 10 - 3 short closed: at the limit
        var over = await Link(order, second, 1, "0.0000000001");
        Assert.Equal(Guard, over.State);
        Assert.Contains("never exceed its quantity minus", over.Message);
        // a role 0 target is not an execution: not counted, not judged (inert)
        var plain = await Approved(1, 0, (Item, Unit, 10m));
        Assert.Equal((null, ""), await Link(order, plain, 1, "1"));
    }

    [PostgresFact]
    public async Task G4_invoicing_from_an_executing_line_is_bounded_by_the_executed_quantity_less_returns_and_a_return_after_invoicing_stays_allowed()
    {
        await Prepare0045();
        var delivery = await Approved(2, 2, (Item, Unit, 10m));
        var invoice = await Approved(2, 1, (Item, Unit, 10m));
        var invoice2 = await Approved(2, 1, (Item, Unit, 10m));
        var returnDoc = await Approved(1, 3, (Item, Unit, 10m));
        var returnDoc2 = await Approved(1, 3, (Item, Unit, 10m));
        // nothing executed yet: nothing may be invoiced
        Assert.Contains("never exceeds the executed", (await Link(delivery, invoice, 2, "1")).Message);
        await Execute(delivery);
        Assert.Equal((null, ""), await Link(delivery, invoice, 2, "6"));
        Assert.Equal((null, ""), await Link(delivery, returnDoc, 3, "3"));                    // 6 invoiced + 3 returned
        Assert.Contains("never exceeds the executed", (await Link(delivery, invoice2, 2, "2")).Message);   // 6 + 2 + 3 > 10
        Assert.Equal((null, ""), await Link(delivery, invoice2, 2, "1"));                     // 6 + 1 + 3 = 10
        // I6 is an insert-time rule of the INVOICE link: a return after the goods were fully invoiced is not fired by it
        Assert.Equal((null, ""), await Link(delivery, returnDoc2, 3, "2"));
    }

    [PostgresFact]
    public async Task The_link_and_event_line_guards_refuse_any_isolation_level_other_than_READ_COMMITTED_for_executing_documents_a_role_0_event_line_is_unchanged()
    {
        await Prepare0045();
        var order = await Approved(1, 0);
        var delivery = await Approved(2, 2);
        // a link is refused at every other level (the 0039 guard of the link table says so first for every pair; ours adds it for the executing pair)
        Assert.Equal(Guard, (await Link(order, delivery, 1, "1", IsolationLevel.RepeatableRead)).State);
        Assert.Equal(Guard, (await Link(order, delivery, 1, "1", IsolationLevel.Serializable)).State);
        // an executing event line: refused at REPEATABLE READ with this migration's own message; a role 0 document is judged by nothing new
        var e = Guid.NewGuid();
        var refused = await TxAt(IsolationLevel.RepeatableRead, EventSql(e, delivery.Id, 2, 1, await StockDoc(), 1), EventLineSql(e, 1, await LineId(delivery.Id, 1), "10"));
        Assert.Equal(Guard, refused.State);
        Assert.Contains("READ COMMITTED", refused.Message);
        var plain = await Approved(1, 0);
        var p = Guid.NewGuid();
        Assert.Equal((null, ""), await TxAt(IsolationLevel.RepeatableRead, EventSql(p, plain.Id, 1, 1, await StockDoc(), 1), EventLineSql(p, 1, await LineId(plain.Id, 1), "3")));
        Assert.Equal((null, ""), await Link(order, delivery, 1, "1"));
    }

    [PostgresFact]
    public async Task G1_an_executing_event_line_carries_the_whole_line_quantity_and_a_line_has_one_such_event_line_returns_and_role_0_are_unchanged()
    {
        await Prepare0045();
        var delivery = await Approved(2, 2, (Item, Unit, 10m));
        var line = await LineId(delivery.Id, 1);
        var e1 = Guid.NewGuid();
        var partial = await Tx(EventSql(e1, delivery.Id, 2, 1, await StockDoc(), 1), EventLineSql(e1, 1, line, "2.5"));
        Assert.Equal(Guard, partial.State);
        Assert.Contains("whole quantity", partial.Message);
        await Execute(delivery);
        // a second executing event line for the same document line (another event) is refused
        var e2 = Guid.NewGuid();
        var second = await Tx(EventSql(e2, delivery.Id, 2, 1, await StockDoc(), 1, ordinal: 2), EventLineSql(e2, 1, line, "10"));
        Assert.Equal(Guard, second.State);
        Assert.Contains("at most one", second.Message);
        // a return event line (kind 3) is not an executing line: any quantity, and role 0 documents keep their pre-S3g behaviour
        var returnDoc = await Approved(1, 3, (Item, Unit, 10m));
        var r = Guid.NewGuid();
        Assert.Equal((null, ""), await Tx(EventSql(r, returnDoc.Id, 1, 3, null, 1), EventLineSql(r, 1, await LineId(returnDoc.Id, 1), "2.5")));
        var plain = await Approved(1, 0, (Item, Unit, 10m));
        var p = Guid.NewGuid();
        Assert.Equal((null, ""), await Tx(EventSql(p, plain.Id, 1, 1, await StockDoc(), 1), EventLineSql(p, 1, await LineId(plain.Id, 1), "2.5")));
    }

    [PostgresFact]
    public async Task I2_a_separate_mode_invoice_has_no_physical_event()
    {
        await Prepare0045();
        var invoice = await Approved(2, 1, (Item, Unit, 10m));
        var e = Guid.NewGuid();
        var r = await Tx(EventSql(e, invoice.Id, 2, 1, await StockDoc(), 1), EventLineSql(e, 1, await LineId(invoice.Id, 1), "10"));
        Assert.Equal(Guard, r.State);
        Assert.Contains("separate-mode invoice has no physical event", r.Message);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PE.Table}"));
    }

    [PostgresFact]
    public async Task G5_an_executing_document_approved_without_its_event_never_commits_and_a_flagged_document_with_its_effect_does()
    {
        await Prepare0045(effect: false);
        // no effect registered: an executing direct document (role 1) and a delivery (role 2) cannot commit their approval
        var direct = await SubmittedWithRole(1, 1);
        Assert.False(await TryApprove(direct));
        Assert.Equal((short)2, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{direct.Id}'"));
        var delivery = await SubmittedWithRole(2, 2);
        Assert.False(await TryApprove(delivery));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3"));
        // a document without a role (and a return) is approved as before
        var plain = await SubmittedWithRole(1, 0);
        Ok(await Docs.ApproveAsync(Approver.Id, Company.Id, plain.Id, plain.Revision));
    }

    [PostgresFact]
    public async Task G5_the_real_direct_outbound_effect_satisfies_the_commit_check_of_a_role_1_document_with_its_whole_line_event()
    {
        await Prepare0045(effect: true);
        var doc = await SubmittedWithRole(1, 1, (Item, Unit, 4m));
        var approved = Ok(await Docs.ApproveAsync(Approver.Id, Company.Id, doc.Id, doc.Revision));
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {PE.Table} WHERE {PE.DocumentId} = '{doc.Id}'"));
        Assert.Equal(4m, await Sql<decimal>($"SELECT {PEL.Quantity} FROM {PEL.Table}"));
    }

    [PostgresFact]
    public async Task G5_a_separate_mode_invoice_must_be_covered_for_every_stock_line_service_lines_need_no_cover_and_a_role_0_invoice_is_unchanged()
    {
        await Prepare0045();
        var (service, serviceUnit) = await NewServiceItem();
        var uncovered = await SubmittedWithRole(2, 1, (Item, Unit, 10m));
        Assert.False(await TryApprove(uncovered));                                                      // delivery-first (OQ-1): no cover, no approval, even without any link statement
        Assert.Equal((short)2, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{uncovered.Id}'"));
        var services = await SubmittedWithRole(2, 1, (service, serviceUnit, 3m));
        Ok(await Docs.ApproveAsync(Approver.Id, Company.Id, services.Id, services.Revision));
        var plain = await SubmittedWithRole(2, 0, (Item, Unit, 10m));
        Ok(await Docs.ApproveAsync(Approver.Id, Company.Id, plain.Id, plain.Revision));
    }

    /// <summary>A TEST effect that writes ONE kind-2 link into the invoice being approved, inside the approval transaction (the shape the S3h entry point will have): the covering link of a separate-mode invoice.</summary>
    private sealed class CoveringLinkEffect(Guid invoice, string linkSql) : ICommercialPhysicalEffect
    {
        public string DocType => CommercialTestType.Name;
        public async Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default)
        {
            if (document.Id != invoice) return PhysicalEffectResult.None;
            await using var cmd = new NpgsqlCommand(linkSql, work.Connection, work.Transaction);
            await cmd.ExecuteNonQueryAsync(ct);
            return PhysicalEffectResult.None;
        }
    }

    [PostgresFact]
    public async Task G5_a_separate_mode_invoice_with_goods_lines_commits_when_links_from_an_executing_delivery_cover_its_whole_quantity_and_not_when_they_cover_part()
    {
        await Prepare0045();
        var delivery = await Approved(2, 2, (Item, Unit, 10m));
        await Execute(delivery);
        var deliveryLine = await LineId(delivery.Id, 1);
        async Task<(CommercialDocumentView Invoice, Guid Line)> Invoice()
        {
            var i = await SubmittedWithRole(2, 1, (Item, Unit, 10m));
            return (i, await LineId(i.Id, 1));
        }
        var (full, fullLine) = await Invoice();
        var (partial, partialLine) = await Invoice();
        // partial cover (6 of 10): the approval does not commit
        ComposeDirect([new CoveringLinkEffect(partial.Id, LinkSql(delivery.Id, deliveryLine, partial.Id, partialLine, 2, "6"))]);
        Assert.False(await TryApprove(partial));
        Assert.Equal((short)2, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{partial.Id}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {DL.Table}"));
        // whole cover (10 of 10), the link written inside the approving transaction: it commits
        ComposeDirect([new CoveringLinkEffect(full.Id, LinkSql(delivery.Id, deliveryLine, full.Id, fullLine, 2, "10"))]);
        Assert.True(await TryApprove(full));
        Assert.Equal((short)3, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{full.Id}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.ToDocumentId} = '{full.Id}'"));
    }

    [PostgresFact]
    public async Task G6_a_stock_posting_named_by_a_physical_event_is_not_reversed_as_a_stock_document_any_other_posting_still_is()
    {
        await Prepare0045(effect: true);
        var doc = Ok(await Approve(await Submitted(lines: [(Item, Unit, 2m, W1)])));
        var stockId = await Sql<Guid>($"SELECT {PE.StockDocumentId} FROM {PE.Table} WHERE {PE.DocumentId} = '{doc.Id}'");
        string Insert(Guid posting) => $"INSERT INTO {SPR.Table} ({SPR.PostingId}, {SPR.CostOperationId}, {SPR.JournalAction}, {SPR.EffectiveDate}, {SPR.ReversedAtUtc}, {SPR.ReversedBy}, {SPR.Reason}) VALUES ('{posting}', gen_random_uuid(), 1, '2026-06-15', now(), '{Admin.Id}', 'test')";
        var postingId = await Sql<Guid>($"SELECT {CompanySchema.StockPosting.Id} FROM {CompanySchema.StockPosting.Table} WHERE {CompanySchema.StockPosting.DocumentId} = '{stockId}'");
        var r = await Tx(Insert(postingId));
        Assert.Equal(Guard, r.State);
        Assert.Contains("owned by a commercial document", r.Message);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SPR.Table}"));
        // the service path: refused before or by the database, and nothing is written (the exact refusal is pinned below)
        string? refusal = null;
        try { var result = await Posting.ReverseAsync(Admin.Id, Company.Id, stockId, new StockReverseInput("2026-06-16", "mistake")); if (result.IsOk) refusal = "reversed"; }
        catch (PostgresException ex) { refusal = ex.MessageText; }
        Assert.NotEqual("reversed", refusal);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SPR.Table}"));
        Assert.True(await Sql<long>($"SELECT count(*) FROM {CompanySchema.StockPosting.Table} WHERE {CompanySchema.StockPosting.Id} = '{postingId}'") == 1);
    }
}

/// <summary>
/// Phase 3.13 slice S3g: the concurrency the design specifies for the new guards, with real parallel connections as the owner: the first documents of one type (the primary key of the type role table serialises them),
/// the last remaining quantity of an order line claimed by deliveries and direct invoices at once (the real race of the S3d plan) and two events for one document line. Disposable cluster only.
/// </summary>
public class ExecutionIntegrityConcurrencyTests : ExecutionTestBase
{
    [PostgresFact]
    public async Task Sixteen_concurrent_first_documents_of_one_type_with_different_roles_leave_exactly_one_role_for_the_type()
    {
        await Prepare0045();
        await Approved(1, 0);
        string Insert(int i, int role) =>
            $"INSERT INTO {CD.Table} ({CD.Id}, {CD.DocType}, {CD.BranchId}, {CD.PartyId}, {CD.Currency}, {CD.DocumentDate}, {CD.Mode}, {CD.Status}, {CD.IdempotencyKey}, {CD.PayloadHash}, {CD.Revision}, {CD.CreatedBy}, {CD.CreatedAtUtc}, {CD.UpdatedAtUtc}, {Role.PhysicalRole}) " +
            $"VALUES (gen_random_uuid(), 'zz_race', '{Branch}', '{Party}', 'JOD', '2026-06-15', 2, 1, 'race-{i}-{Guid.NewGuid():N}', '{new string('c', 64)}', 1, '{Admin.Id}', now(), now(), {role})";
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(i => Task.Run(() => Tx(Insert(i, i % 2 == 0 ? 2 : 1)))));
        var roles = await SqlList<short>($"SELECT DISTINCT {Role.PhysicalRole} FROM {CD.Table} WHERE {CD.DocType} = 'zz_race'");
        Assert.Single(roles);
        Assert.Equal(await Sql<short>($"SELECT {TR.Role} FROM {TR.Table} WHERE {TR.DocType} = 'zz_race'"), roles[0]);
        Assert.Equal(results.Count(r => r.State is null), await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.DocType} = 'zz_race'"));
        Assert.All(results.Where(r => r.State is not null), r => Assert.Equal(Guard, r.State));
        Assert.True(results.Any(r => r.State is null));
    }

    [PostgresFact]
    public async Task Deliveries_and_direct_invoices_racing_for_the_last_unit_of_one_order_line_create_exactly_one_execution()
    {
        await Prepare0045();
        var order = await Approved(1, 0, (Item, Unit, 1m));
        var orderLine = await LineId(order.Id, 1);
        var targets = new List<(CommercialDocumentView Doc, int Kind)>();
        for (var i = 0; i < 4; i++) targets.Add((await Approved(2, 2, (Item, Unit, 1m)), 1));
        for (var i = 0; i < 4; i++) targets.Add((await Approved(1, 1, (Item, Unit, 1m)), 2));
        var sqls = new List<string>();
        foreach (var (doc, kind) in targets) sqls.Add(LinkSql(order.Id, orderLine, doc.Id, await LineId(doc.Id, 1), kind, "1"));
        var results = await Task.WhenAll(sqls.Select(s => Task.Run(() => Tx(s))));
        Assert.Equal(1, results.Count(r => r.State is null));
        Assert.All(results.Where(r => r.State is not null), r => { Assert.Equal(Guard, r.State); Assert.Contains("never exceed its quantity minus", r.Message); });
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {DL.Table}"));
    }

    [PostgresFact]
    public async Task Two_concurrent_events_for_one_document_line_commit_exactly_one_executing_event_line()
    {
        await Prepare0045();
        var delivery = await Approved(2, 2, (Item, Unit, 5m));
        var line = await LineId(delivery.Id, 1);
        var attempts = new List<string[]>();
        for (var ordinal = 1; ordinal <= 2; ordinal++)
        {
            var id = Guid.NewGuid();
            attempts.Add([EventSql(id, delivery.Id, 2, 1, await StockDoc(), 1, ordinal), EventLineSql(id, 1, line, "5")]);
        }
        var results = await Task.WhenAll(attempts.Select(a => Task.Run(() => Tx(a))));
        Assert.Equal(1, results.Count(r => r.State is null));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {PEL.Table}"));
        Assert.All(results.Where(r => r.State is not null), r => Assert.Contains("at most one", r.Message));
    }
}

/// <summary>
/// Phase 3.13 slice S3g through the REAL per-company runtime role (role-capable disposable cluster only): the grants of the two new tables, the guards reading everything they need without a missing grant (links of an executing
/// pair, an event line, a line source and its draft-replacement removal) and the refusals that must stay the database's own rules, never a missing privilege.
/// </summary>
public class ExecutionIntegrityRuntimeRoleTests : ExecutionTestBase
{
    protected override bool RolesRequired => true;

    private async Task<NpgsqlConnection> AsRuntime()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_uses_the_new_guards_without_a_missing_grant_and_cannot_change_roles_type_roles_or_line_sources()
    {
        await Prepare0045();
        var order = await Approved(1, 0);
        var delivery = await Approved(2, 2);
        await using var rt = await AsRuntime();
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));

        // the link of an executing pair through the role: G0, G2 and G3 read the documents, lines, links, short closes and events (no 42501), and the link commits
        Assert.Null(await Try(rt, LinkSql(order.Id, await LineId(order.Id, 1), delivery.Id, await LineId(delivery.Id, 1), 1, "1")));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {DL.Table}"));
        // an event line of the executing delivery: G1 reads and locks the document line; a partial quantity is the database's refusal, not a privilege failure
        var e = Guid.NewGuid();
        PostgresException? refusedPartial = null;
        await using (var tx = await rt.BeginTransactionAsync())
        {
            foreach (var sql in new[] { EventSql(e, delivery.Id, 2, 1, await StockDoc(), 1), EventLineSql(e, 1, await LineId(delivery.Id, 1), "4") })
            {
                await using var cmd = new NpgsqlCommand(sql, rt, tx);
                try { await cmd.ExecuteNonQueryAsync(); }
                catch (PostgresException ex) { refusedPartial = ex; break; }
            }
            await tx.RollbackAsync();
        }
        Assert.NotNull(refusedPartial);                                                       // the partial event line MUST be refused, by the database's rule and never by a privilege
        Assert.Equal(Guard, refusedPartial!.SqlState);
        Assert.Contains("whole quantity", refusedPartial.MessageText);
        // a line source in a draft and its draft-replacement removal; no change, no truncation, and the type role table is insert-only
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 1, null, "s3g-rt-draft-1", [new CommercialLineInput(Item, Unit, 2m, W1)])));
        var insert = $"INSERT INTO {LS.Table} ({LS.TargetDocumentId}, {LS.TargetLineNo}, {LS.SourceLineId}, {LS.Kind}, {LS.Quantity}, {LS.CreatedBy}, {LS.CreatedAtUtc}) VALUES ('{draft.Id}', 1, '{await LineId(order.Id, 1)}', 1, 2, '{Admin.Id}', now())";
        Assert.Null(await Try(rt, insert));
        Assert.Equal("42501", await Try(rt, $"UPDATE {LS.Table} SET {LS.Quantity} = 1"));
        Assert.Equal("42501", await Try(rt, $"TRUNCATE {LS.Table}"));
        Assert.Null(await Try(rt, $"DELETE FROM {LS.Table} WHERE {LS.TargetDocumentId} = '{draft.Id}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
        Assert.Equal("42501", await Try(rt, $"UPDATE {TR.Table} SET {TR.Role} = 1"));
        Assert.Equal("42501", await Try(rt, $"DELETE FROM {TR.Table}"));
        Assert.Equal("42501", await Try(rt, $"TRUNCATE {TR.Table}"));
        // a role change through the role is refused by the database's own rule, never silently accepted
        Assert.Equal(Guard, await Try(rt, $"UPDATE {CD.Table} SET {Role.PhysicalRole} = 1 WHERE {CD.Id} = '{order.Id}'"));
    }
}

/// <summary>
/// Phase 3.13 slice S3g, MIGRATION ON EXISTING DATA (design 6.4, plan step 5, review L-2): a company database at migration 0044 that already holds approved documents, a link and a (partial) event is migrated to 0045: every
/// existing row keeps its meaning (role 0, derived quantities unchanged, no type role, nothing back-filled), the old behaviour of role 0 documents is unchanged, and the first NEW document of the same type with a role fixes the
/// type's role while the old rows stay role 0. Disposable cluster only.
/// </summary>
public class ExecutionIntegrityExistingDataTests : ExecutionTestBase
{
    /// <summary>Provisioning, migration or runtime-isolation suite: keeps the full product path (no template clone); see docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md section 8.</summary>
    protected override bool UseTemplateDatabases => false;
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 44)];   // lazy (read during base construction); widened after the migration
    /// <summary>The runtime-access check of this backend requires the two tables of the migration under test, so they exist EMPTY as placeholders while the old data is written; they are dropped again just before the migration (nothing writes to them).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in new[] { TR.Table, LS.Table, CompanySchema.PurchaseDocumentHeader.Table, CompanySchema.PurchaseDocumentLine.Table, CompanySchema.ItemMinStock.Table }.Concat(FlowModeTestTables.All).Concat(CommercialAccountingTestTables.All))   // the last seven belong to migrations 0046 to 0048, which the migrator applies after 0045
        {
            // S3h (D-303): the document service now reads the line sources of every document it loads, so THAT placeholder has the columns of the real table (still empty, no constraint, no trigger; dropped before the migration)
            var columns = table == LS.Table ? $"placeholder integer, {LS.Id} uuid, {LS.TargetDocumentId} uuid, {LS.TargetLineNo} integer, {LS.SourceLineId} uuid, {LS.Kind} smallint, {LS.Quantity} numeric, {LS.CreatedBy} uuid, {LS.CreatedAtUtc} timestamptz" : TrackingGateTestSupport.PlaceholderColumns(table);
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({columns})", conn);
            await create.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task Migrating_a_database_with_existing_documents_links_and_events_keeps_every_row_at_role_0_and_the_first_new_role_fixes_the_type()
    {
        await Prepare0045();
        Assert.Equal(0L, await Sql<long>("SELECT count(*) FROM information_schema.columns WHERE column_name = '" + Role.PhysicalRole + "'"));   // really the pre-0045 schema (the two placeholder tables are empty shells)
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var delivery = await Approved(2, 0, (Item, Unit, 10m));
        var invoice = await Approved(1, 0, (Item, Unit, 10m));
        Assert.Equal((null, ""), await Link(order, delivery, 1, "6"));
        Assert.Equal((null, ""), await Link(delivery, invoice, 2, "6"));
        // a partial event of a role-less document (accepted before 0045; stays untouched, no whole-line rule is applied to old rows)
        var e = Guid.NewGuid();
        Assert.Equal((null, ""), await Tx(EventSql(e, delivery.Id, 2, 1, await StockDoc(), 1), EventLineSql(e, 1, await LineId(delivery.Id, 1), "2.5")));
        var before = await Fingerprint();

        Assert.Equal((null, ""), await Tx([$"DROP TABLE {TR.Table}", $"DROP TABLE {LS.Table}", $"DROP TABLE {CompanySchema.PurchaseDocumentHeader.Table}", $"DROP TABLE {CompanySchema.PurchaseDocumentLine.Table}", $"DROP TABLE {CompanySchema.ItemMinStock.Table}", .. FlowModeTestTables.All.Concat(CommercialAccountingTestTables.All).Select(t => $"DROP TABLE {t}")]));
        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version is 45 or 46 or 47 or 48 or 49 or 50 or 51 or 52 or 53 or 54 or 55 or 56 or 57 or 58 or 59 or 60 or 61 or 62 or 63));   // the SAME list the resolver holds

        // everything that existed is unchanged and every document is role 0; nothing is back-filled
        Assert.Equal(before, await Fingerprint());
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {Role.PhysicalRole} = 0"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {Role.PhysicalRole} <> 0"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {TR.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {LS.Table}"));
        // the behaviour of role 0 documents is unchanged: more links within the old limits are accepted, the old over-fulfilment guard still refuses, a partial event line is still accepted
        Assert.Equal((null, ""), await Link(order, invoice, 2, "1"));
        Assert.Equal(Unique, (await Link(order, delivery, 1, "1")).State);   // the 0030 one-link-per-pair rule, not a new guard
        var e2 = Guid.NewGuid();
        var plain = await Approved(1, 0, (Item, Unit, 10m));
        Assert.Equal((null, ""), await Tx(EventSql(e2, plain.Id, 1, 1, await StockDoc(), 1), EventLineSql(e2, 1, await LineId(plain.Id, 1), "3")));
        // the first NEW document of the type with a role fixes the type's role; the old rows stay role 0 and are not executing; a role-0 document of the type is then refused
        string Insert(int mode, int role) =>
            $"INSERT INTO {CD.Table} ({CD.Id}, {CD.DocType}, {CD.BranchId}, {CD.PartyId}, {CD.Currency}, {CD.DocumentDate}, {CD.Mode}, {CD.Status}, {CD.IdempotencyKey}, {CD.PayloadHash}, {CD.Revision}, {CD.CreatedBy}, {CD.CreatedAtUtc}, {CD.UpdatedAtUtc}, {Role.PhysicalRole}) " +
            $"VALUES (gen_random_uuid(), '{CommercialTestType.Name}', '{Branch}', '{Party}', 'JOD', '2026-06-15', {mode}, 1, 'old-{Guid.NewGuid():N}', '{new string('d', 64)}', 1, '{Admin.Id}', now(), now(), {role})";
        Assert.Equal((null, ""), await Tx(Insert(2, 2)));
        Assert.Equal((short)2, await Sql<short>($"SELECT {TR.Role} FROM {TR.Table} WHERE {TR.DocType} = '{CommercialTestType.Name}'"));
        Assert.Equal(3L + 1L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {Role.PhysicalRole} = 0"));   // the three old rows and the document approved above
        Assert.Equal(Guard, (await Tx(Insert(1, 0))).State);
        Assert.Equal(Guard, (await Tx(Insert(1, 1))).State);
        // running the migrator again changes nothing
        Assert.Equal(CompanyMigrationStatus.UpToDate, Assert.Single(await new CompanyMigrator(Options, Registry).MigrateAsync(), o => o.CompanyId == Company.Id).Status);
    }

    /// <summary>The derived quantities and row counts the migration must not change.</summary>
    private async Task<string> Fingerprint() => string.Join("|",
        await Sql<long>($"SELECT count(*) FROM {CD.Table}"), await Sql<long>($"SELECT count(*) FROM {CL.Table}"), await Sql<long>($"SELECT count(*) FROM {DL.Table}"),
        await Sql<long>($"SELECT count(*) FROM {PE.Table}"), await Sql<long>($"SELECT count(*) FROM {PEL.Table}"),
        await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}) FILTER (WHERE {DL.Kind} = 1), 0) FROM {DL.Table}"), await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}) FILTER (WHERE {DL.Kind} = 2), 0) FROM {DL.Table}"),
        await Sql<decimal>($"SELECT COALESCE(sum({PEL.Quantity}), 0) FROM {PEL.Table}"), await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3"));
}
