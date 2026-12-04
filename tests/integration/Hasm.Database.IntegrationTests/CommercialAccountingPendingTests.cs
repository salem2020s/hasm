using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using VL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 slice S4b (D-327, no migration, nothing posts): the DERIVED pending state of the commercial accounting track, its reason codes, the pending close probe and the S4-R1 section built on the same query. Real company database on the disposable
/// cluster. The mapping is approved through the real S4a service; the journal under the event key is created through the real journal service; tampering uses direct SQL as the owner with the user triggers switched off for one statement,
/// then restores the row. Invoice type = role 1 (direct mode executes), delivery type = role 2, order = role 0.
/// </summary>
public class CommercialAccountingPendingTests : ExecutionGatesBase
{
    private CommercialAccountingService Svc = null!;
    private Guid Revenue, Receivable, Unbilled;
    private Hasm.Infrastructure.Identity.UserRecord? poster;
    private readonly List<(string Table, string Set, string Where)> pending = [];

    private async Task Prepare()
    {
        await Setup2();
        Svc = new CommercialAccountingService(Resolver, AuditedTx, Reg2(), Clock);
        var chart = new ChartOfAccountsService(Resolver, AuditedTx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Guid Make(string code, string type) { var r = chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult(); Assert.True(r.IsOk, r.Code); return r.Value!.Id; }
        Revenue = Make("4101", "revenue"); Receivable = Make("1201", "asset"); Unbilled = Make("1202", "asset");
    }

    /// <summary>Invoice-based (1) or delivery-based (2) net line WITHOUT tax recognition (the only tax policy S4a accepts); delivery-based needs the unbilled-receivable account.</summary>
    private MappingLineInput Line(string type, int trigger) => new(type, trigger, 0, 2, Revenue, Receivable, trigger == 2 ? Unbilled : null, null, null, null);

    private async Task<MappingVersionView> Approve(params MappingLineInput[] lines)
    {
        var draft = Ok(await Svc.CreateDraftAsync(Admin.Id, Company.Id, new MappingDraftInput("s4b", lines)));
        var submitted = Ok(await Svc.SubmitAsync(Admin.Id, Company.Id, draft.Id, draft.Revision));
        return Ok(await Svc.ApproveAsync(Approver.Id, Company.Id, submitted.Id, submitted.Revision));
    }

    private async Task<IReadOnlyList<ReconciliationFinding>> Findings()
    {
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync();
        var r = await CommercialAccountingPending.ReportAsync(conn, tx, Reg2(), default);
        await tx.RollbackAsync();
        return r;
    }

    private async Task<string[]> Nonzero() => [.. (await Findings()).Where(f => f.Count > 0).Select(f => $"{f.Check}={f.Count}")];

    private async Task<bool> Probe(DateOnly start, DateOnly end)
    {
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync();
        var blocked = await new CommercialAccountingPendingCloseProbe(Reg2()).HasBlockersAsync(Company.Id, new FiscalPeriodView(Guid.NewGuid(), Guid.NewGuid(), 6, start, end, FiscalPeriodState.Open, null, 1), conn, tx, default);
        await tx.RollbackAsync();
        return blocked;
    }

    private async Task Tamper(string table, string set, string where, string restoreSet)
    {
        await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; UPDATE {table} SET {set} WHERE {where}; ALTER TABLE {table} ENABLE TRIGGER USER");
        pending.Add((table, restoreSet, where));
    }

    private async Task Restore()
    {
        foreach (var (table, set, where) in pending) await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; UPDATE {table} SET {set} WHERE {where}; ALTER TABLE {table} ENABLE TRIGGER USER");
        pending.Clear();
    }

    private async Task<string> Row(string table, string idColumn, Guid id, string column) => (await Sql<string>($"SELECT {column}::text FROM {table} WHERE {idColumn} = '{id}'"))!;

    /// <summary>The automatic journal under the event key of the document (a balanced entry between two chart accounts); it stays a draft until posted.</summary>
    private async Task<Guid> KeyJournal(Guid document, string eventName = CommercialAccountingEventKey.Revenue)
    {
        var line = (Guid account, bool debit) => new JournalLineInput(account, null, "jod", debit ? 5m : null, debit ? null : 5m, Branch, null, null, null);
        var entry = new JournalInput(Day, "s4b", Branch, [line(Receivable, true), line(Revenue, false)], null);
        var id = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(CommercialAccountingEventKey.Of(document, eventName), entry), false)).Header.Id;
        if (eventName == CommercialAccountingEventKey.Reconciliation) await PlantRecordHeader(document, id);
        return id;
    }

    /// <summary>S4d-6d: a reconciliation-key journal is the event's journal only through the record header that names it (the approval writes both together; a journal without a header is the stray finding accounting_journal_without_record). These S4b fixtures test the derivation, not the writer, so the outcome 1 header (no lines: the S4b derivation reads the header) is planted by direct SQL with the user triggers of the record table off.</summary>
    private async Task PlantRecordHeader(Guid document, Guid journal)
    {
        var attempt = await Sql<int>($"SELECT COALESCE(max({RR.Attempt}), 0) + 1 FROM {RR.Table} WHERE {RR.DocumentId} = '{document}' AND {RR.EventKind} = 2");
        var version = await Sql<Guid>($"SELECT {Ver.Id} FROM {Ver.Table} ORDER BY {Ver.Version} DESC LIMIT 1");
        await Sql($"ALTER TABLE {RR.Table} DISABLE TRIGGER USER; INSERT INTO {RR.Table} ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt}, {RR.EventKey}, {RR.Outcome}, {RR.ZeroReason}, {RR.Mode}, {RR.Presentation}, {RR.MappingVersionId}, {RR.ReceivableAccountId}, {RR.UnbilledAccountId}, {RR.JournalEntryId}, {RR.CreatedBy}, {RR.RecordedAtUtc}) " +
                  $"VALUES ('{document}', 2, {attempt}, '{CommercialAccountingEventKey.Of(document, CommercialAccountingEventKey.Reconciliation)}', 1, NULL, 2, 2, '{version}', '{Receivable}', NULL, '{journal}', '{Admin.Id}', now()); ALTER TABLE {RR.Table} ENABLE TRIGGER USER");
    }

    private async Task Post(Guid journal)
    {
        poster ??= (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, journal))!;
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, journal, d.Header.Revision));
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, journal, submitted.Header.Revision, false)).Header.Status);
    }

    private async Task<string> Footprint2() => string.Join("|", await Footprint(), await Sql<long>($"SELECT count(*) FROM {JE.Table}"));

    [PostgresFact]
    public async Task The_pending_state_follows_the_effective_mapping_its_triggers_and_the_document_status_and_the_report_writes_nothing()
    {
        await Prepare();
        Assert.Equal(CommercialAccountingPendingReasons.All, (await Findings()).Select(f => f.Check));
        Assert.Empty(await Nonzero());   // nothing approved: nothing pending
        var invoice = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        var delivery = await ApprovedOf(DeliveryType, 2, Item, Unit, 3m);
        await ApprovedOrder(1m);                                        // role 0: never an accounting event
        var draft = await Submitted(InvoiceType, 1, 1m);               // submitted, not approved: no event yet
        Assert.NotEqual(Guid.Empty, draft.Id);
        // no approved mapping: nothing may be guessed, both executing documents are pending (design row 7)
        var before = await Footprint2();
        Assert.Equal(["accounting_configuration_missing=2"], await Nonzero());
        var missing = (await Findings()).Single(f => f.Check == CommercialAccountingPendingReasons.ConfigurationMissing);
        Assert.Equal(new[] { invoice.Id, delivery.Id }.Order(), missing.Sample);
        Assert.Equal(before, await Footprint2());   // not one document, journal, number, audit or stock row was written

        // V1: invoice-based revenue for the invoice, delivery-based for the delivery: the DIRECT invoice requires its revenue event; the separate delivery is paired with an invoice type of the other trigger (asymmetric, S4d-6b pairing), so it is unresolved
        Assert.Equal(1, (await Approve(Line(InvoiceType, 1), Line(DeliveryType, 2))).Version);
        Assert.Equal(["accounting_effect_missing=1", "accounting_trigger_unresolved=1"], (await Nonzero()).Order());
        // V2 is the EFFECTIVE version (the highest): it maps the invoice only, so the delivery has no line
        Assert.Equal(2, (await Approve(Line(InvoiceType, 1))).Version);
        Assert.Equal(["accounting_configuration_missing=1", "accounting_effect_missing=1"], (await Nonzero()).Order());
        Assert.Equal([delivery.Id], (await Findings()).Single(f => f.Check == CommercialAccountingPendingReasons.ConfigurationMissing).Sample);
        // V3: the triggers do not match the role (revenue at delivery approval for the invoice type, at invoice approval for the delivery type): the approval of the document is NOT the declared trigger: FAIL CLOSED, both documents are pending (review M1 of PR 366)
        Assert.Equal(3, (await Approve(Line(InvoiceType, 2), Line(DeliveryType, 1))).Version);
        Assert.Equal(["accounting_trigger_unresolved=2"], await Nonzero());
        Assert.Equal(new[] { invoice.Id, delivery.Id }.Order(), (await Findings()).Single(f => f.Check == CommercialAccountingPendingReasons.TriggerUnresolved).Sample);
        // tampering with the STORED trigger of the effective version (triggers off, then restored) changes the derived state and the restore returns it
        try
        {
            await Tamper(VL.Table, $"{VL.RevenueTrigger} = 1, {VL.UnbilledReceivableAccountId} = NULL", $"{VL.DocType} = '{InvoiceType}' AND {VL.VersionId} = (SELECT {Ver.Id} FROM {Ver.Table} ORDER BY {Ver.Version} DESC LIMIT 1)", $"{VL.RevenueTrigger} = 2, {VL.UnbilledReceivableAccountId} = '{Unbilled}'");
            Assert.Equal(["accounting_effect_missing=1", "accounting_trigger_unresolved=1"], (await Nonzero()).Order());
        }
        finally { await Restore(); }
        Assert.Equal(["accounting_trigger_unresolved=2"], await Nonzero());
        // V4: a DIRECT-mode invoice (role 1, no delivery at all) of a type declared delivery-based: its revenue event is required nowhere, so it is pending, while the delivery of its own delivery-based line is simply missing its effect
        Assert.Equal(CommercialMode.Direct, invoice.Mode);
        Assert.Equal(4, (await Approve(Line(InvoiceType, 2), Line(DeliveryType, 2))).Version);
        Assert.Equal(["accounting_effect_missing=1", "accounting_trigger_unresolved=1"], (await Nonzero()).Order());
        Assert.Equal([invoice.Id], (await Findings()).Single(f => f.Check == CommercialAccountingPendingReasons.TriggerUnresolved).Sample);
        // an approved document that is later cancelled or rejected (status tampered, triggers off, then restored) is no event: it leaves the list
        foreach (var status in new[] { 5, 4 })
        {
            try
            {
                await Tamper(CD.Table, $"{CD.Status} = {status}", $"{CD.Id} = '{invoice.Id}'", $"{CD.Status} = 3");
                Assert.Equal(["accounting_effect_missing=1"], await Nonzero());
            }
            finally { await Restore(); }
            Assert.Equal(["accounting_effect_missing=1", "accounting_trigger_unresolved=1"], (await Nonzero()).Order());
        }
    }

    [PostgresFact]
    public async Task The_journal_under_the_event_key_decides_posted_pending_or_failed_and_a_tampered_journal_is_reported_then_restored()
    {
        await Prepare();
        var invoice = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER USER; UPDATE {CD.Table} SET {CD.Mode} = 2 WHERE {CD.Id} = '{invoice.Id}'; ALTER TABLE {CD.Table} ENABLE TRIGGER USER");   // a separate-mode invoice of a symmetric (2,2) pair: it requires the RECONCILIATION event (S4d-6b); an approved separate invoice without sources is not creatable through the service
        var delivery = await ApprovedOf(DeliveryType, 2, Item, Unit, 3m);
        await Approve(Line(InvoiceType, 2), Line(DeliveryType, 2));
        Assert.Equal(["accounting_effect_missing=2"], await Nonzero());
        // a journal under ANOTHER key (the stock posting journals of the two approvals are drafts too) is never the event's journal
        var journal = await KeyJournal(invoice.Id, CommercialAccountingEventKey.Reconciliation);
        Assert.Equal(["accounting_effect_missing=1", "accounting_effect_pending=1"], (await Nonzero()).Order());   // a draft journal: not posted, never labelled posted (D-216)
        var before = await Footprint2();
        Assert.Equal([invoice.Id], (await Findings()).Single(f => f.Check == CommercialAccountingPendingReasons.EffectPending).Sample);
        Assert.Equal(before, await Footprint2());
        await Post(journal);
        Assert.Equal(["accounting_effect_missing=1"], await Nonzero());   // posted: the event is done and the invoice leaves the list
        Assert.Equal([delivery.Id], (await Findings()).Single(f => f.Check == CommercialAccountingPendingReasons.EffectMissing).Sample);

        var where = $"{JE.Id} = '{journal}'";
        var restore = $"{JE.Status} = 4, {JE.Number} = '{await Row(JE.Table, JE.Id, journal, JE.Number)}', {JE.PostedBy} = '{await Row(JE.Table, JE.Id, journal, JE.PostedBy)}', " +
            $"{JE.PostedAt} = '{await Row(JE.Table, JE.Id, journal, JE.PostedAt)}', {JE.Period} = '{await Row(JE.Table, JE.Id, journal, JE.Period)}'";
        string Unposted(int status) => $"{JE.Status} = {status}, {JE.Number} = NULL, {JE.PostedBy} = NULL, {JE.PostedAt} = NULL, {JE.Period} = NULL";
        async Task Case(string set, string restoreSet, params string[] expected)
        {
            try
            {
                await Tamper(JE.Table, set, where, restoreSet);
                Assert.Equal(expected.Order(), (await Nonzero()).Order());
            }
            finally { await Restore(); }
            Assert.Equal(["accounting_effect_missing=1"], await Nonzero());
        }
        foreach (var status in new[] { 1, 2, 3 }) await Case(Unposted(status), restore, "accounting_effect_missing=1", "accounting_effect_pending=1");
        await Case($"{JE.Status} = 5", $"{JE.Status} = 4", "accounting_effect_missing=1", "accounting_effect_failed=1");   // reversed (posted fields kept)
        await Case(Unposted(6), restore, "accounting_effect_missing=1", "accounting_effect_failed=1");                   // cancelled
        // the same journal tampered to cancelled, then a NEW live journal under the same key (a cancelled one never blocks the key): the live one decides.
        // (the cancelled journal is deliberately NOT restored: two non-cancelled journals under one key are refused by the unique source key, so the end state is the real one)
        await Sql($"ALTER TABLE {JE.Table} DISABLE TRIGGER USER; UPDATE {JE.Table} SET {Unposted(6)} WHERE {where}; ALTER TABLE {JE.Table} ENABLE TRIGGER USER");
        var second = await KeyJournal(invoice.Id, CommercialAccountingEventKey.Reconciliation);
        Assert.NotEqual(journal, second);
        Assert.Equal(["accounting_effect_missing=1", "accounting_effect_pending=1"], (await Nonzero()).Order());
        await Post(second);
        Assert.Equal(["accounting_effect_missing=1"], await Nonzero());   // posted beside a cancelled one: done
    }

    [PostgresFact]
    public async Task The_period_decides_closed_or_missing_and_the_close_probe_blocks_a_period_by_document_date_with_the_same_items_as_the_report()
    {
        await Prepare();
        var invoice = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER USER; UPDATE {CD.Table} SET {CD.Mode} = 2 WHERE {CD.Id} = '{invoice.Id}'; ALTER TABLE {CD.Table} ENABLE TRIGGER USER");   // separate-mode invoice of a (2,2) pair: the reconciliation event
        var delivery = await ApprovedOf(DeliveryType, 2, Item, Unit, 3m);
        var start = await Sql<DateOnly>($"SELECT {FP.StartDate} FROM {FP.Table} WHERE DATE '{Day:yyyy-MM-dd}' BETWEEN {FP.StartDate} AND {FP.EndDate}");
        var end = await Sql<DateOnly>($"SELECT {FP.EndDate} FROM {FP.Table} WHERE DATE '{Day:yyyy-MM-dd}' BETWEEN {FP.StartDate} AND {FP.EndDate}");
        Assert.True(start <= Day && Day <= end);
        // no approved mapping: every document is pending, so the period holding their date cannot close; another period can
        Assert.True(await Probe(start, end));
        Assert.False(await Probe(end.AddDays(1), end.AddDays(31)));
        Assert.False(await Probe(start.AddDays(-31), start.AddDays(-1)));
        await Approve(Line(InvoiceType, 2), Line(DeliveryType, 2));
        Assert.Equal(["accounting_effect_missing=2"], await Nonzero());
        Assert.True(await Probe(start, end));   // any reason blocks, not only a missing mapping
        // the boundaries: a document dated on the first day or on the last day is inside, the day outside is not
        var inv = $"{CD.Id} = '{invoice.Id}'"; var del = $"{CD.Id} = '{delivery.Id}'";
        try
        {
            await Tamper(CD.Table, $"{CD.DocumentDate} = DATE '{start:yyyy-MM-dd}'", inv, $"{CD.DocumentDate} = DATE '{Day:yyyy-MM-dd}'");
            await Tamper(CD.Table, $"{CD.DocumentDate} = DATE '{end:yyyy-MM-dd}'", del, $"{CD.DocumentDate} = DATE '{Day:yyyy-MM-dd}'");
            Assert.True(await Probe(start, end));
            Assert.True(await Probe(start, start));
            Assert.True(await Probe(end, end));
            Assert.False(await Probe(start.AddDays(1), end.AddDays(-1)));
            Assert.False(await Probe(start.AddDays(-31), start.AddDays(-1)));
            Assert.False(await Probe(end.AddDays(1), end.AddDays(31)));
        }
        finally { await Restore(); }
        // the period of the documents is Final Closed (never posted into): their events can never be effected there
        var period = $"{FP.StartDate} <= DATE '{Day:yyyy-MM-dd}' AND {FP.EndDate} >= DATE '{Day:yyyy-MM-dd}'";
        try
        {
            await Tamper(FP.Table, $"{FP.Status} = 3, {FP.FinalClosedBy} = '{Admin.Id}', {FP.StatusChangedAtUtc} = now(), {FP.StatusChangedBy} = '{Admin.Id}'", period, $"{FP.Status} = 1, {FP.FinalClosedBy} = NULL");
            Assert.Equal(["accounting_period_closed=2"], await Nonzero());
        }
        finally { await Restore(); }
        Assert.Equal(["accounting_effect_missing=2"], await Nonzero());
        // a Soft Closed period is not Final Closed: the event can still be effected by an authorized poster
        try
        {
            await Tamper(FP.Table, $"{FP.Status} = 2, {FP.StatusChangedAtUtc} = now(), {FP.StatusChangedBy} = '{Admin.Id}'", period, $"{FP.Status} = 1");
            Assert.Equal(["accounting_effect_missing=2"], await Nonzero());
        }
        finally { await Restore(); }
        // a document date inside no fiscal period
        try
        {
            await Tamper(CD.Table, $"{CD.DocumentDate} = DATE '2031-01-15'", del, $"{CD.DocumentDate} = DATE '{Day:yyyy-MM-dd}'");
            Assert.Equal(["accounting_effect_missing=1", "accounting_period_missing=1"], (await Nonzero()).Order());
        }
        finally { await Restore(); }
        // end to end through the REAL close: the period cannot be soft closed while an item is pending (the new required domain, a non-empty registry), and can once everything is posted
        var periodId = await Sql<Guid>($"SELECT {FP.Id} FROM {FP.Table} WHERE {FP.StartDate} = DATE '{start:yyyy-MM-dd}'");
        var revision = await Sql<long>($"SELECT {FP.Revision} FROM {FP.Table} WHERE {FP.Id} = '{periodId}'");
        var guard = new PeriodCloseGuard([.. PeriodCloseGuard.RequiredDomains.Where(d => d != CommercialAccountingPendingCloseProbe.DomainName).Select(d => (IPeriodCloseProbe)new BlockingProbe(d, false)), new CommercialAccountingPendingCloseProbe(Reg2())]);
        Assert.Empty(guard.UnimplementedDomains);
        var calendar = new FiscalCalendarService(Resolver, AuditedTx, guard, new FinancialHistoryGuard(), Clock);
        Assert.Equal((ConfigStatus.Conflict, "period_close_blocked"), (await calendar.SoftCloseAsync(Admin.Id, Company.Id, periodId, revision) is var refused ? (refused.Status, refused.Code) : default));
        // the posted journal makes the invoice leave the list, the delivery still blocks until its own event is posted
        await Post(await KeyJournal(invoice.Id, CommercialAccountingEventKey.Reconciliation));
        Assert.True(await Probe(start, end));
        await Post(await KeyJournal(delivery.Id));
        Assert.Empty(await Nonzero());
        Assert.False(await Probe(start, end));   // every required event is posted: the period can close
        Assert.Equal(FiscalPeriodState.SoftClosed, Ok(await calendar.SoftCloseAsync(Admin.Id, Company.Id, periodId, revision)).State);
    }

    /// <summary>
    /// S4d-6b parity (design L3, invariant I7): the S4b derivation equals the carrier table. The expectation is a HAND-WRITTEN mapping from the carrier outcome of the REVENUE event to the S4b reason (ThisDocument: the revenue key is required; UnbilledReconciliation: the reconciliation key is required;
    /// every Unresolved reason, including the codes S4b never uses, is accounting_trigger_unresolved, except accounting_configuration_missing, which is kept); the tax outcome is not compared. The carrier inputs are computed here independently of the production pairing code (paired type by hand per registry variant).
    /// Full cross product: mapping lines of the invoice type and of the delivery type (absent, 1, 2) x stored mode of each document (1, 2) x the registry pairing (none, one, two candidates). The key is distinguished by journals: only drafts under the revenue key exist, then only drafts under the reconciliation key.
    /// </summary>
    [PostgresFact]
    public async Task S4b_equals_the_carrier_table_over_the_full_cross_product_of_role_mode_trigger_paired_trigger_and_pairing_comparing_only_the_revenue_outcome()
    {
        await Prepare();
        var invoice = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        var delivery = await ApprovedOf(DeliveryType, 2, Item, Unit, 3m);
        const string Invoice2 = "s4b_invoice_two", Delivery2 = "s4b_delivery_two";
        ICommercialDocumentTypeRegistry Registry(string pairing)
        {
            var pairs = new List<(string, string, CommercialLinkKind)>();
            if (pairing != "none") pairs.Add((DeliveryType, InvoiceType, CommercialLinkKind.Invoices));
            if (pairing == "two") { pairs.Add((DeliveryType, Invoice2, CommercialLinkKind.Invoices)); pairs.Add((Delivery2, InvoiceType, CommercialLinkKind.Invoices)); }
            return new CommercialDocumentTypeRegistry([DeliveryType, InvoiceType, Invoice2, Delivery2], pairs, null,
                [(DeliveryType, PhysicalRole.ExecutesAlways), (InvoiceType, PhysicalRole.ExecutesInDirectMode), (Invoice2, PhysicalRole.ExecutesInDirectMode), (Delivery2, PhysicalRole.ExecutesAlways)]);
        }
        async Task<Dictionary<Guid, string>> ReasonsOf(ICommercialDocumentTypeRegistry registry)
        {
            await using var conn = await Resolver.OpenAsync(Company.Id);
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
            await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync();
            var findings = await CommercialAccountingPending.ReportAsync(conn, tx, registry, default);
            await tx.RollbackAsync();
            var map = new Dictionary<Guid, string>();
            foreach (var f in findings) foreach (var id in f.Sample) map[id] = f.Check;
            return map;
        }
        async Task SetMode(Guid id, int mode) => await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER USER; UPDATE {CD.Table} SET {CD.Mode} = {mode} WHERE {CD.Id} = '{id}'; ALTER TABLE {CD.Table} ENABLE TRIGGER USER");

        // HAND-WRITTEN mapping (never the production code): the carrier outcome -> the S4b reason, given the one event key that has a live (draft) journal
        string deadKey = "";   // the key whose only journals are Cancelled (the existing rule: a dead journal is effect_failed)
        string Required(string required, string liveKey) => required == liveKey ? CommercialAccountingPendingReasons.EffectPending : required == deadKey ? CommercialAccountingPendingReasons.EffectFailed : CommercialAccountingPendingReasons.EffectMissing;
        string Expected(CarrierResolution r, string liveKey) => r.Revenue.Kind switch
        {
            CarrierKind.ThisDocument => Required(CommercialAccountingEventKey.Revenue, liveKey),
            CarrierKind.UnbilledReconciliation => Required(CommercialAccountingEventKey.Reconciliation, liveKey),
            CarrierKind.Unresolved => r.Revenue.Reason == CommercialAccountingPendingReasons.ConfigurationMissing ? CommercialAccountingPendingReasons.ConfigurationMissing : CommercialAccountingPendingReasons.TriggerUnresolved,
            _ => throw new InvalidOperationException("the revenue outcome is never NoEvent")
        };
        // the pairing of each document type by hand, per registry variant: none -> no pair; one -> the other executing type; two -> ambiguous, treated as no pair
        string? PairOf(string pairing, string type) => pairing == "one" ? (type == InvoiceType ? DeliveryType : InvoiceType) : null;

        var live = new List<Guid>();
        var combos = new (int? Invoice, int? Delivery)[] { (null, 1), (null, 2), (1, null), (2, null), (1, 1), (1, 2), (2, 1), (2, 2) };   // (invoice trigger, delivery trigger)
        var checks = 0;
        async Task CrossProduct(int? invoiceTrigger, int? deliveryTrigger, string liveKey)
        {
            CarrierLine? Line(int? t) => t is { } v ? new CarrierLine(v, RecognitionTriggers.NoTaxRecognition) : null;
            var lines = new Dictionary<string, CarrierLine?> { [InvoiceType] = Line(invoiceTrigger), [DeliveryType] = Line(deliveryTrigger) };
            foreach (var pairing in new[] { "none", "one", "two" })
            {
                var registry = Registry(pairing);
                foreach (var invoiceMode in new[] { 1, 2 })
                foreach (var deliveryMode in new[] { 2 })   // a delivery in direct mode cannot exist: the database refuses it (check constraint), so that carrier cell (role_mode_unsupported) is unreachable from stored data
                {
                    await SetMode(invoice.Id, invoiceMode); await SetMode(delivery.Id, deliveryMode);
                    var got = await ReasonsOf(registry);
                    foreach (var (doc, type, role, mode) in new[] { (invoice, InvoiceType, CarrierDocumentRole.Invoice, invoiceMode), (delivery, DeliveryType, CarrierDocumentRole.Delivery, deliveryMode) })
                    {
                        var pairedType = PairOf(pairing, type);
                        var carrier = CommercialEventCarrier.Resolve(lines[type], pairedType is null ? null : lines[pairedType], role, mode == 1 ? CarrierFlowMode.Direct : CarrierFlowMode.Separate);
                        var label = $"{type} lines=({invoiceTrigger},{deliveryTrigger}) pairing={pairing} modes=({invoiceMode},{deliveryMode}) liveKey={liveKey}";
                        Assert.True(got.TryGetValue(doc.Id, out var reason), "no reason for " + label);
                        Assert.Equal(Expected(carrier, liveKey), reason);
                        checks++;
                    }
                }
            }
        }
        async Task Journals(string key)
        {
            foreach (var j in live) await Sql($"ALTER TABLE {JE.Table} DISABLE TRIGGER USER; UPDATE {JE.Table} SET {JE.Status} = 6 WHERE {JE.Id} = '{j}'; ALTER TABLE {JE.Table} ENABLE TRIGGER USER");   // cancelled: frees the key
            live.Clear();
            live.Add(await KeyJournal(invoice.Id, key)); live.Add(await KeyJournal(delivery.Id, key));
        }

        // no approved version: nothing is mapped (the first cell of the product)
        await CrossProduct(null, null, CommercialAccountingEventKey.Revenue);
        foreach (var key in new[] { CommercialAccountingEventKey.Revenue, CommercialAccountingEventKey.Reconciliation })
        {
            await Journals(key);
            deadKey = key == CommercialAccountingEventKey.Reconciliation ? CommercialAccountingEventKey.Revenue : "";
            foreach (var (inv, del) in combos)
            {
                await Approve([.. new[] { inv is { } a ? Line(InvoiceType, a) : null, del is { } b ? Line(DeliveryType, b) : null }.OfType<MappingLineInput>()]);
                await CrossProduct(inv, del, key);
            }
        }
        Assert.Equal((1 + 2 * 8) * 3 * 2 * 2, checks);   // every cell of the product was compared
    }
}
