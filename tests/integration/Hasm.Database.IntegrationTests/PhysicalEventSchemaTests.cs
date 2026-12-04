using System.Data;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using Cost = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using Wh = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Database.IntegrationTests;

/// <summary>The fixtures and raw SQL of the physical-event schema tests (company migration 0044): approved documents of either mode, stock documents and costing operations to reference, and direct statements.</summary>
public abstract class PhysicalEventTestBase : CommercialTestBase
{
    protected Guid Branch, Party, Approver, Item, Unit, Item2, Unit2, Warehouse;

    protected async Task Basics()
    {
        await Prepare();
        Branch = await NewBranchId("BA"); Party = await NewCustomerId("C1"); Approver = await NewApprover();
        (Item, Unit) = await NewItemAndUnit("PE1"); (Item2, Unit2) = await NewItemAndUnit("PE2");
        Warehouse = await Sql<Guid>($"INSERT INTO {Wh.Table} ({Wh.Code}, {Wh.BranchId}, {Wh.NameEn}, {Wh.IsActive}, {Wh.ActivationEpoch}, {Wh.Revision}, {Wh.CreatedAtUtc}, {Wh.UpdatedAtUtc}) VALUES ('PEW', '{Branch}', 'x', true, 1, 1, now(), now()) RETURNING {Wh.Id}");
    }

    /// <summary>An approved document of the given mode (1 direct, 2 separate) with two lines.</summary>
    protected async Task<CommercialDocumentView> Approved(string key, int mode)
    {
        var input = new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, mode, null, key, [new CommercialLineInput(Item, Unit, 10m, null), new CommercialLineInput(Item2, Unit2, 5m, null)]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        return Ok(await Docs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
    }

    protected Task<Guid> LineId(Guid doc, int lineNo) => Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{doc}' AND {CL.LineNo} = {lineNo}");

    /// <summary>A draft issue stock document (the reference of an event: the event table stores the id only).</summary>
    protected Task<Guid> StockDoc() => Sql<Guid>($"INSERT INTO {SD.Table} ({SD.DocType}, {SD.Status}, {SD.BranchId}, {SD.SourceWarehouseId}, {SD.DocumentDate}, {SD.CreatedBy}, {SD.CreatedAtUtc}, {SD.UpdatedAtUtc}) VALUES (2, 1, '{Branch}', '{Warehouse}', '2026-06-15', '{Admin.Id}', now(), now()) RETURNING {SD.Id}");

    /// <summary>A costing operation to reference. The engine refuses an operation without entries at commit (a deferred guard of company 0020); this fixture needs only the operation row, so the guard is switched off for the
    /// insert (TEST-ONLY, on the disposable test database). DISABLE TRIGGER, the insert and ENABLE TRIGGER run in ONE transaction: DDL is transactional in PostgreSQL, so a killed process rolls the whole transaction back and the
    /// guard can never be left off; the guard is enabled again at the commit (review L1 of PR 258).</summary>
    protected async Task<Guid> CostOp()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        string trigger;
        await using (var q = new NpgsqlCommand($"SELECT t.tgname FROM pg_trigger t WHERE t.tgrelid = '{Cost.Table}'::regclass AND t.tgfoid = 'f_6df04d67'::regproc AND NOT t.tgisinternal", conn, tx)) trigger = (string)(await q.ExecuteScalarAsync())!;
        await using (var c = new NpgsqlCommand($"ALTER TABLE {Cost.Table} DISABLE TRIGGER {trigger}", conn, tx)) await c.ExecuteNonQueryAsync();
        Guid id;
        await using (var c = new NpgsqlCommand($"INSERT INTO {Cost.Table} ({Cost.Key}, {Cost.Kind}, {Cost.RequestHash}, {Cost.EffectiveDate}, {Cost.CreatedBy}, {Cost.CreatedAtUtc}) VALUES ('pe-op-{Guid.NewGuid():N}', 1, '{new string('a', 64)}', '2026-06-15', '{Admin.Id}', now()) RETURNING {Cost.Id}", conn, tx))
            id = (Guid)(await c.ExecuteScalarAsync())!;
        // the other deferred triggers of the table queued their events at the insert; PostgreSQL refuses ALTER TABLE with pending events, so they run now (they accept the row; only the disabled guard is skipped)
        await using (var c = new NpgsqlCommand("SET CONSTRAINTS ALL IMMEDIATE", conn, tx)) await c.ExecuteNonQueryAsync();
        await using (var c = new NpgsqlCommand($"ALTER TABLE {Cost.Table} ENABLE TRIGGER {trigger}", conn, tx)) await c.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return id;
    }

    protected static string Key(Guid doc, int ordinal) => $"commdoc:{doc:D}:physical:{ordinal}";

    protected string Event(Guid id, Guid doc, int ordinal, int kind, int mode, Guid? stock, Guid? cost, int lineCount, string? key = null) =>
        $"INSERT INTO {PE.Table} ({PE.Id}, {PE.DocumentId}, {PE.Ordinal}, {PE.Kind}, {PE.Mode}, {PE.EventKey}, {PE.StockDocumentId}, {PE.CostOperationId}, {PE.LineCount}, {PE.CreatedBy}, {PE.CreatedAtUtc}) " +
        $"VALUES ('{id}', '{doc}', {ordinal}, {kind}, {mode}, '{key ?? Key(doc, ordinal)}', {(stock is null ? "NULL" : $"'{stock}'")}, {(cost is null ? "NULL" : $"'{cost}'")}, {lineCount}, '{Admin.Id}', now())";

    protected static string EventLine(Guid eventId, int lineNo, Guid docLine, string qty) =>
        $"INSERT INTO {PL.Table} ({PL.EventId}, {PL.LineNo}, {PL.DocumentLineId}, {PL.Quantity}) VALUES ('{eventId}', {lineNo}, '{docLine}', {qty})";

    /// <summary>Statements in ONE transaction as the owner (the deferred completeness check runs at the commit; its failure is reported here too). Returns the SQLSTATE and message of the first refusal, or null.</summary>
    protected async Task<(string? State, string Message)> Tx(params string[] sqls) => await TxAt(IsolationLevel.ReadCommitted, sqls);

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

    /// <summary>One complete event with one line of the first line of the document, committed; returns its id.</summary>
    protected async Task<Guid> Record(Guid doc, int ordinal, int kind, int mode, Guid? stock = null, Guid? cost = null)
    {
        var id = Guid.NewGuid();
        var r = await Tx(Event(id, doc, ordinal, kind, mode, stock, cost, 1), EventLine(id, 1, await LineId(doc, 1), "2.5"));
        Assert.Equal((null, ""), r);
        return id;
    }

    protected Task<long> Rows(string table) => Sql<long>($"SELECT count(*) FROM {table}");
}

/// <summary>
/// Phase 3.13 slice S3b (company migration 0044): the physical event tables and their guards, by DIRECT SQL as the owner (what the services of the later slices will have to satisfy anyway, and what nobody can bypass):
/// append-only rows, an event only for an approved document of its own mode, the key, ordinal, kind, quantity and completeness rules, and the document that has an event staying approved (D-051).
/// No service writes these tables in this slice. Disposable cluster only.
/// </summary>
public class PhysicalEventSchemaTests : PhysicalEventTestBase
{
    private const string Check = "23514", Unique = "23505", Guard = "P0001";

    [PostgresFact]
    public async Task Event_and_line_rows_are_append_only_update_delete_and_truncate_are_refused_even_for_the_owner()
    {
        await Basics();
        var doc = await Approved("pe-doc-00001", 1);
        var id = await Record(doc.Id, 1, 1, 1, await StockDoc(), await CostOp());
        Assert.Equal((1L, 1L), (await Rows(PE.Table), await Rows(PL.Table)));

        // never changed
        Assert.Equal(Guard, (await Tx($"UPDATE {PE.Table} SET {PE.Kind} = 2")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {PE.Table} SET {PE.CostOperationId} = NULL")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {PL.Table} SET {PL.Quantity} = 1")).State);
        // never removed
        Assert.Equal(Guard, (await Tx($"DELETE FROM {PE.Table}")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {PL.Table}")).State);
        // never truncated: the line table by itself, the event table only together with its line table (PostgreSQL refuses a lone truncate of a referenced table before any trigger)
        // S4d3-5e (0051): the line table is now ALSO referenced by the issue line record, so a lone truncate of it is refused by PostgreSQL before any trigger (like the event table); the whole set is refused by the guard
        Assert.Equal("0A000", (await Tx($"TRUNCATE {PL.Table}")).State);
        Assert.Equal("0A000", (await Tx($"TRUNCATE {PE.Table}")).State);
        Assert.Equal(Guard, (await Tx($"TRUNCATE {PE.Table}, {PL.Table}, {CompanySchema.IssueLineRecord.Table}, {CompanySchema.AccountingEventRecordLine.Table}, {CompanySchema.RevenueRecognitionRecordLine.Table}")).State);   // S4d-6c (0053): the recognition lines also reference the event line table   // S4d3-5g (0052): the attribution lines also reference the event line table
        Assert.Contains("append-only", (await Tx($"UPDATE {PE.Table} SET {PE.Kind} = 2")).Message);

        Assert.Equal((1L, 1L), (await Rows(PE.Table), await Rows(PL.Table)));
        Assert.Equal(id, await Sql<Guid>($"SELECT {PE.Id} FROM {PE.Table}"));
        Assert.Equal((short)1, await Sql<short>($"SELECT {PE.Kind} FROM {PE.Table}"));
    }

    [PostgresFact]
    public async Task An_event_is_recorded_only_for_an_approved_document_of_its_own_mode_a_direct_document_has_exactly_one_event()
    {
        await Basics();
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Doc(Branch, Party, Item, Unit, "pe-draft-0001")));
        var submitted = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Doc(Branch, Party, Item, Unit, "pe-subm-00001")));
        Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, submitted.Id, submitted.Revision));
        var cancelled = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Doc(Branch, Party, Item, Unit, "pe-canc-00001")));
        await Sql($"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{cancelled.Id}'");
        var direct = await Approved("pe-direct-0001", 1);
        var separate = await Approved("pe-separ-0001", 2);

        // a draft, a submitted, a cancelled and a missing document: refused, nothing written (the event is refused before its lines)
        foreach (var doc in new[] { draft.Id, submitted.Id, cancelled.Id, Guid.NewGuid() })
        {
            var r = await Tx(Event(Guid.NewGuid(), doc, 1, 3, 1, null, null, 1));
            Assert.Equal(Guard, r.State);
            Assert.Contains("approved document", r.Message);
        }
        // the mode of the event is the mode of its document, in both directions
        Assert.Contains("mode of its document", (await Tx(Event(Guid.NewGuid(), direct.Id, 1, 3, 2, null, null, 1))).Message);
        Assert.Contains("mode of its document", (await Tx(Event(Guid.NewGuid(), separate.Id, 1, 3, 1, null, null, 1))).Message);
        Assert.Equal((0L, 0L), (await Rows(PE.Table), await Rows(PL.Table)));

        // a direct document has one event (ordinal 1); a second ordinal is refused by the table, a repeated ordinal 1 by uniqueness
        await Record(direct.Id, 1, 1, 1, await StockDoc());
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), direct.Id, 2, 1, 1, await StockDoc(), null, 1))).State);
        Assert.Equal(Unique, (await Tx(Event(Guid.NewGuid(), direct.Id, 1, 1, 1, await StockDoc(), null, 1))).State);

        // a separate document has several events, of all four kinds; the return kinds need no stock document (the quantity side comes before the valuation); costing needs its stock document
        await Record(separate.Id, 1, 1, 2, await StockDoc(), await CostOp());
        await Record(separate.Id, 2, 2, 2, await StockDoc());
        await Record(separate.Id, 3, 3, 2);
        await Record(separate.Id, 4, 4, 2);
        Assert.Equal(new[] { 1, 2, 3, 4 }, (await SqlKinds(separate.Id)).Order());
        Assert.Equal(5L, await Rows(PE.Table));
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), separate.Id, 5, 1, 2, null, null, 1))).State);                    // outbound without a stock document
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), separate.Id, 5, 2, 2, null, null, 1))).State);                    // inbound without a stock document
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), separate.Id, 5, 3, 2, null, await CostOp(), 1))).State);          // a costing operation without a stock document
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), separate.Id, 5, 5, 2, await StockDoc(), null, 1))).State);        // there is no fifth kind
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), separate.Id, 5, 0, 2, await StockDoc(), null, 1))).State);
    }

    private async Task<int[]> SqlKinds(Guid doc)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT {PE.Kind} FROM {PE.Table} WHERE {PE.DocumentId} = '{doc}'", conn);
        var kinds = new List<int>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) kinds.Add(r.GetInt16(0));
        return [.. kinds];
    }

    [PostgresFact]
    public async Task The_event_key_is_unique_and_equals_its_document_and_ordinal_one_stock_document_and_one_costing_operation_per_event_and_lines_are_positive_and_complete_at_commit()
    {
        await Basics();
        var doc = await Approved("pe-sep-000001", 2);
        var other = await Approved("pe-sep-000002", 2);
        var l1 = await LineId(doc.Id, 1); var l2 = await LineId(doc.Id, 2); var otherLine = await LineId(other.Id, 1);
        var stock = await StockDoc(); var cost = await CostOp();
        var first = await Record(doc.Id, 1, 1, 2, stock, cost);

        // the key is the key of ITS document and ordinal (a mismatched, foreign or malformed key is refused), unique per company, and one ordinal exists once per document
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), doc.Id, 2, 3, 2, null, null, 1, Key(other.Id, 2)))).State);
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), doc.Id, 2, 3, 2, null, null, 1, Key(doc.Id, 1)))).State);
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), doc.Id, 2, 3, 2, null, null, 1, Key(doc.Id, 2).ToUpperInvariant()))).State);
        Assert.Equal(Unique, (await Tx(Event(Guid.NewGuid(), doc.Id, 1, 3, 2, null, null, 1))).State);                          // same ordinal and therefore same key
        var dup = await Tx(Event(Guid.NewGuid(), doc.Id, 1, 3, 2, null, null, 1));
        Assert.True(dup.Message.Contains(PE.UqEventKey) || dup.Message.Contains(PE.UqOrdinal), dup.Message);
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), doc.Id, 0, 3, 2, null, null, 1, Key(doc.Id, 0)))).State);            // ordinals start at 1
        Assert.Equal(Check, (await Tx(Event(Guid.NewGuid(), doc.Id, 2, 3, 2, null, null, 0))).State);                             // an event announces at least one line
        // one stock document and one costing operation belong to at most one event
        Assert.Equal(Unique, (await Tx(Event(Guid.NewGuid(), doc.Id, 2, 1, 2, stock, null, 1))).State);
        Assert.Equal(Unique, (await Tx(Event(Guid.NewGuid(), doc.Id, 2, 1, 2, await StockDoc(), cost, 1))).State);
        Assert.Equal(Unique, (await Tx(Event(Guid.NewGuid(), doc.Id, 2, 3, 2, null, null, 1), Event(Guid.NewGuid(), doc.Id, 2, 3, 2, null, null, 1))).State);   // the same key twice in one transaction
        Assert.Equal(1L, await Rows(PE.Table));

        // lines: a positive quantity, a line of the event's OWN document, a position within the announced count, one quantity per document line, completeness at commit
        var id = Guid.NewGuid();
        Assert.Equal(Check, (await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 2), EventLine(id, 1, l1, "0"))).State);
        Assert.Equal(Check, (await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 2), EventLine(id, 1, l1, "-1"))).State);
        Assert.Equal(Check, (await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 2), EventLine(id, 1, l1, "1000000000"))).State);
        Assert.Equal(Check, (await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 2), EventLine(id, 0, l1, "1"))).State);
        var foreign = await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 1), EventLine(id, 1, otherLine, "1"));
        Assert.Equal((Guard, true), (foreign.State, foreign.Message.Contains("document of its event")));
        var beyond = await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 1), EventLine(id, 2, l2, "1"));
        Assert.Equal((Guard, true), (beyond.State, beyond.Message.Contains("line count")));
        Assert.Equal(Unique, (await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 2), EventLine(id, 1, l1, "1"), EventLine(id, 2, l1, "1"))).State);   // the same document line twice
        var few = await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 2), EventLine(id, 1, l1, "1"));
        Assert.Equal((Guard, true), (few.State, few.Message.Contains("exactly the number of lines")));                                            // checked at COMMIT
        var none = await Tx(Event(id, doc.Id, 2, 3, 2, null, null, 1));
        Assert.Equal((Guard, true), (none.State, none.Message.Contains("exactly the number of lines")));
        Assert.Equal(Guard, (await Tx(EventLine(Guid.NewGuid(), 1, l1, "1"))).State);                                                          // a line of no event
        Assert.Equal((1L, 1L), (await Rows(PE.Table), await Rows(PL.Table)));

        // the set of lines of a committed event never grows: a later line is beyond the count or a repeated position
        Assert.Equal(Guard, (await Tx(EventLine(first, 2, l2, "1"))).State);
        Assert.Equal(Unique, (await Tx(EventLine(first, 1, l2, "1"))).State);
        // a complete event with two lines commits
        var two = Guid.NewGuid();
        Assert.Equal((null, ""), await Tx(Event(two, doc.Id, 2, 3, 2, null, null, 2), EventLine(two, 1, l1, "1"), EventLine(two, 2, l2, "0.0000000001")));
        Assert.Equal((2L, 3L), (await Rows(PE.Table), await Rows(PL.Table)));
    }

    [PostgresFact]
    public async Task A_document_that_has_an_event_cannot_be_cancelled_sent_back_to_draft_or_materially_edited_while_one_without_an_event_still_can()
    {
        await Basics();
        var withEvent = await Approved("pe-with-000001", 1);
        var without = await Approved("pe-without-0001", 1);
        await Record(withEvent.Id, 1, 1, 1, await StockDoc());

        // control: the same statements are legal for an approved document without an event (the 0029 status guard allows approved -> cancelled)
        Assert.Equal((null, ""), await Tx($"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{without.Id}'"));

        // with an event: cancellation (only this guard refuses it), sending back to draft, and every material field, are refused
        var cancel = await Tx($"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{withEvent.Id}'");
        Assert.Equal((Guard, true), (cancel.State, cancel.Message.Contains("physical event")));
        Assert.Equal(Guard, (await Tx($"UPDATE {CD.Table} SET {CD.Status} = 1, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{withEvent.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {CD.Table} SET {CD.Currency} = 'usd', {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{withEvent.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {CD.Table} SET {CD.DocumentDate} = '2026-06-16', {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{withEvent.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {CD.Table} SET {CD.Mode} = 2, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{withEvent.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {CD.Table} SET {CD.PartyId} = '{Guid.NewGuid()}', {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{withEvent.Id}'")).State);
        // its lines are immutable (outside draft, since 0028): quantity, replacement and removal
        Assert.Equal(Guard, (await Tx($"UPDATE {CL.Table} SET {CL.Quantity} = 11 WHERE {CL.DocumentId} = '{withEvent.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {CL.Table} WHERE {CL.DocumentId} = '{withEvent.Id}'")).State);
            Assert.Equal((short)CommercialStatus.Approved, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{withEvent.Id}'"));
        Assert.Equal(withEvent.Revision, await Sql<long>($"SELECT {CD.Revision} FROM {CD.Table} WHERE {CD.Id} = '{withEvent.Id}'"));
        // a note is not a material field
        Assert.Equal((null, ""), await Tx($"UPDATE {CD.Table} SET {CD.Note} = 'n', {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{withEvent.Id}'"));

        // the check reads the event table, race-free only at READ COMMITTED: another level is refused for a change of status (with or without an event); a read-only snapshot of other modules is unaffected
        var third = await Approved("pe-third-00001", 1);
        foreach (var level in new[] { IsolationLevel.RepeatableRead, IsolationLevel.Serializable })
        {
            var r = await TxAt(level, $"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{third.Id}'");
            Assert.Equal((Guard, true), (r.State, r.Message.Contains("READ COMMITTED")));
        }
        Assert.Equal((null, ""), await Tx($"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{third.Id}'"));
    }

    [PostgresFact]
    public async Task Nothing_in_the_application_writes_an_event_the_tables_stay_empty_through_the_whole_document_life_cycle_and_hold_no_cost_column()
    {
        await Basics();
        var before = await Rows(Audit_.Table);
        var direct = await Approved("pe-life-000001", 1);
        var separate = await Approved("pe-life-000002", 2);
        Assert.Equal((0L, 0L), (await Rows(PE.Table), await Rows(PL.Table)));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded}"));
        Assert.True(await Rows(Audit_.Table) > before);   // the document life cycle audits as before
        Assert.NotEqual(direct.Id, separate.Id);

        // the tables hold references and quantities only: no cost, price or amount column, and the guards are enabled on a fresh database
        var columns = await Sql<string>($"SELECT string_agg(c.data_type, ',' ORDER BY c.table_name, c.ordinal_position) FROM information_schema.columns c WHERE c.table_name IN ('{PE.Table}', '{PL.Table}') AND c.data_type NOT IN ('uuid', 'smallint', 'integer', 'character varying', 'timestamp with time zone')");
        Assert.Equal("numeric", columns);
        foreach (var (table, trigger) in new[] { (PE.Table, PE.TrRow), (PE.Table, PE.TrTruncate), (PE.Table, PE.TrComplete), (PL.Table, PL.TrRow), (PL.Table, PL.TrTruncate), (CD.Table, PE.TrDocGuard) })
            Assert.Equal("O", await Sql<string>($"SELECT t.tgenabled::text FROM pg_trigger t WHERE t.tgrelid = '{table}'::regclass AND t.tgname = '{trigger}'"));
    }
}

/// <summary>
/// The real per-company PostgreSQL role (role-capable disposable cluster only): the two physical event tables of company migration 0044 are usable through the RUNTIME ROLE itself: SELECT and INSERT, never UPDATE,
/// DELETE or TRUNCATE (append-only), the document guard reads the event table without a missing grant, and no grant is missing for the reads and writes of the wiring slices.
/// </summary>
public class PhysicalEventRuntimeRoleTests : PhysicalEventTestBase
{
    protected override bool RolesRequired => true;

    private async Task<NpgsqlConnection> AsRuntime(CompanyRecord c)
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(c.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(c.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(c.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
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
    public async Task The_runtime_role_can_read_and_insert_physical_events_but_never_update_delete_or_truncate_them()
    {
        await Basics();                                                                  // a real company with approved documents (the owner path), then the real runtime role on it
        var doc = await Approved("pe-rt-00001", 1);
        var c = Company;
        await using var rt = await AsRuntime(c);
        var role = CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));

        // SUCCESS (review L2 of PR 258): the runtime role itself inserts an event and its line in one transaction (the guard's FOR SHARE on the document and the deferred completeness check on the lines need no more than the
        // grants it holds), and reads both back. A return event (kind 3) needs no stock document or costing operation.
        var eventId = Guid.NewGuid();
        var lineId = await LineId(doc.Id, 1);
        await using (var tx = await rt.BeginTransactionAsync())
        {
            foreach (var sql in new[] { Event(eventId, doc.Id, 1, 3, 1, null, null, 1), EventLine(eventId, 1, lineId, "2.5") })
            { await using var cmd = new NpgsqlCommand(sql, rt, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
        }
        await using (var read = new NpgsqlCommand($"SELECT count(*) FROM {PE.Table} e JOIN {PL.Table} l ON l.{PL.EventId} = e.{PE.Id} WHERE e.{PE.Id} = '{eventId}' AND e.{PE.DocumentId} = '{doc.Id}'", rt))
            Assert.Equal(1L, (long)(await read.ExecuteScalarAsync())!);
        Assert.Equal(1L, await Rows(PE.Table));
        Assert.Equal(1L, await Rows(PL.Table));
        // the document now has an event: its guard, through the same role, refuses to cancel it (the document table grants are unchanged; the refusal is the database's own rule, never 42501)
        var cancel = await Try(rt, $"UPDATE {CD.Table} SET {CD.Status} = 5 WHERE {CD.Id} = '{doc.Id}'");
        Assert.NotNull(cancel);
        Assert.NotEqual("42501", cancel);

        // the reads of the later services: the events and lines of a document, the stock document and costing operation they name, and the existence check of the document guard: never 42501
        Assert.Null(await Try(rt, $"SELECT e.{PE.Id}, e.{PE.Ordinal}, e.{PE.Kind}, e.{PE.Mode}, e.{PE.EventKey}, e.{PE.StockDocumentId}, e.{PE.CostOperationId}, l.{PL.LineNo}, l.{PL.DocumentLineId}, l.{PL.Quantity} FROM {PE.Table} e JOIN {PL.Table} l ON l.{PL.EventId} = e.{PE.Id} WHERE e.{PE.DocumentId} = gen_random_uuid()"));
        Assert.Null(await Try(rt, $"SELECT EXISTS (SELECT 1 FROM {PE.Table} WHERE {PE.DocumentId} = gen_random_uuid())"));
        Assert.Null(await Try(rt, $"SELECT {PE.Id} FROM {PE.Table} WHERE {PE.EventKey} = 'commdoc:x:physical:1' OR {PE.StockDocumentId} = gen_random_uuid()"));

        // the INSERT privilege: an event of a document that does not exist is refused by the database's OWN rules (the guard), never by a missing grant; the same for a line of no event
        var refused = await Try(rt, $"INSERT INTO {PE.Table} ({PE.Id}, {PE.DocumentId}, {PE.Ordinal}, {PE.Kind}, {PE.Mode}, {PE.EventKey}, {PE.LineCount}, {PE.CreatedBy}, {PE.CreatedAtUtc}) " +
            $"VALUES (gen_random_uuid(), gen_random_uuid(), 1, 3, 1, 'k', 1, gen_random_uuid(), now())");
        Assert.NotNull(refused);
        Assert.NotEqual("42501", refused);
        var refusedLine = await Try(rt, $"INSERT INTO {PL.Table} ({PL.EventId}, {PL.LineNo}, {PL.DocumentLineId}, {PL.Quantity}) VALUES (gen_random_uuid(), 1, gen_random_uuid(), 1)");
        Assert.NotNull(refusedLine);
        Assert.NotEqual("42501", refusedLine);

        // append-only: no change, no removal, no truncation through the role either, in either table
        foreach (var table in new[] { PE.Table, PL.Table })
        {
            Assert.Equal("42501", await Try(rt, $"UPDATE {table} SET {(table == PE.Table ? PE.Kind : PL.Quantity)} = 1"));
            Assert.Equal("42501", await Try(rt, $"DELETE FROM {table}"));
            Assert.Equal("42501", await Try(rt, $"TRUNCATE {table}"));
        }
    }
}
