using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Receivables;
using Npgsql;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval;
using AR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherVoid;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.17 slice R3, allocation records WITHOUT posting (company migration of tools/schema/company-0070-allocation-records.cjs; NOT AUTHORIZED, branch only). Disposable cluster only.
/// FIDELITY NOTE: the cash VOUCHERS are FABRICATED (a voucher row and its approval row inserted as the owner with the voucher, approval and void guards of migrations 0040 and 0064 and the foreign keys to the cash account, fiscal year and
/// journal entry disabled): the real approval path sits behind the D-214 gate and a cash-account chain this class does not need. The real approval and void paths are covered by CashVoucherPostingTests; what is under test here is the
/// allocation layer that reads the approval total and the void row. Commercial documents are real (the real submit and approval services).
/// </summary>
public class AllocationRecordTests : CommercialTestBase
{
    private Guid branch, party, party2, item, unit, approver, approver2;
    private AllocationService Alloc = null!;
    private int voucherSeq;

    private AllocationService Service(IAllocatableDocumentTypes? types = null) => new(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock),
        types ?? new AllocatableDocumentTypes(new Dictionary<string, AllocationDirection> { [CommercialTestType.Name] = AllocationDirection.Receivable, [CommercialTestType.Other] = AllocationDirection.Payable }));

    private async Task Setup()
    {
        await Prepare();
        branch = await NewBranchId("DB1"); party = await NewCustomerId("C1"); party2 = await NewCustomerId("C2"); (item, unit) = await NewItemAndUnit("AL1"); approver = await NewApprover(); approver2 = await NewApprover();
        // fabricated vouchers: see the class remark
        await Sql($@"ALTER TABLE {CV.Table} DROP CONSTRAINT {CV.FkCashAccount};
            ALTER TABLE {CV.Table} DISABLE TRIGGER {CV.TrRow}; ALTER TABLE {CV.Table} DISABLE TRIGGER {CV.TrHistory};
            ALTER TABLE {AP.Table} DROP CONSTRAINT {AP.FkYear}; ALTER TABLE {AP.Table} DROP CONSTRAINT {AP.FkEntry};
            ALTER TABLE {AP.Table} DISABLE TRIGGER {AP.TrRow}; ALTER TABLE {CV.Table} DISABLE TRIGGER {AP.TrFinal};
            ALTER TABLE {VD.Table} DROP CONSTRAINT {VD.FkReversal};
            ALTER TABLE {VD.Table} DISABLE TRIGGER {VD.TrRow}; ALTER TABLE {VD.Table} DISABLE TRIGGER {VD.TrCoherent};");
        Alloc = Service();
    }

    private async Task<Guid> Voucher(short kind, Guid? partyId, decimal total, string currency = "JOD", bool approved = true)
    {
        var id = Guid.NewGuid(); var n = ++voucherSeq;
        await Sql($@"INSERT INTO {CV.Table} ({CV.Id}, {CV.Kind}, {CV.CashAccountId}, {CV.BranchId}, {CV.Currency}, {CV.VoucherDate}, {CV.PartyId}, {CV.Status}, {CV.LinesRevision}, {CV.IdempotencyKey}, {CV.PayloadHash}, {CV.UpdatedBy}, {CV.Revision}, {CV.CreatedBy}, {CV.CreatedAtUtc}, {CV.UpdatedAtUtc})
            VALUES ('{id}', {kind}, gen_random_uuid(), '{branch}', '{currency}', DATE '2026-06-15', {(partyId is { } p ? $"'{p}'" : "NULL")}, 2, 1, 'fake-voucher-{n:D6}', repeat('a', 64), '{Admin.Id}', 1, '{Admin.Id}', now(), now())");
        if (approved)
            await Sql($@"INSERT INTO {AP.Table} ({AP.VoucherId}, {AP.VoucherRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Total})
                VALUES ('{id}', 1, '{approver}', now(), 'FAKE-{n:D6}', gen_random_uuid(), gen_random_uuid(), {total.ToString(System.Globalization.CultureInfo.InvariantCulture)})");
        return id;
    }

    private Task<CommercialDocumentView> Invoice(string key, decimal qty, Guid? forParty = null) => NewApproved(branch, forParty ?? party, key, approver, CommercialTestType.Name, (item, unit, qty));

    private static AllocationInput ToDoc(Guid voucher, Guid doc, decimal amount, string key) => new(AllocationDirection.Receivable, AllocationSourceKind.CashVoucher, voucher, doc, amount, key);

    private async Task<AllocationRecordView> Requested(Guid voucher, Guid doc, decimal amount, string key, Guid? by = null)
    {
        var r = await Alloc.RequestAsync(by ?? Admin.Id, Company.Id, ToDoc(voucher, doc, amount, key));
        return Ok(r);
    }

    private static string Code<T>(ConfigResult<T> r) { Assert.False(r.IsOk, "expected a refusal"); return r.Code + (r.Fields is { Count: > 0 } f ? ":" + f[0].Code : ""); }

    /// <summary>SQLSTATE and the leading code of the message of the failure of the statements in one owner transaction ("ok" when they commit).</summary>
    private async Task<string> Err(params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return "ok";
        }
        catch (PostgresException ex) { return ex.SqlState + "|" + ex.MessageText.Split(':', 2)[0]; }
    }

    private static string Raw(string id, short kind, short dir, Guid voucher, Guid target, Guid partyId, string ccy, string amount, string actor, string? refId = null, string? reason = null, string? key = "raw-key-0001", short sourceKind = 1) =>
        $@"INSERT INTO {AR.Table} ({AR.Id}, {AR.Kind}, {AR.Direction}, {AR.SourceKind}, {AR.VoucherId}, {AR.SourceDocumentId}, {AR.TargetDocumentId}, {AR.PartyId}, {AR.Currency}, {AR.Amount}, {AR.RefId}, {AR.Reason}, {AR.IdempotencyKey}, {AR.PayloadHash}, {AR.ActorId}, {AR.CreatedAtUtc})
           VALUES ('{id}', {kind}, {dir}, {sourceKind}, '{voucher}', NULL, '{target}', '{partyId}', '{ccy}', {amount}, {(refId is null ? "NULL" : $"'{refId}'")}, {(reason is null ? "NULL" : $"'{reason}'")}, {(kind == 1 ? $"'{key}'" : "NULL")}, {(kind == 1 ? "repeat('b', 64)" : "NULL")}, '{actor}', now())";

    private Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {AR.Table}");
    private Task<decimal> ActiveSumForVoucher(Guid v) => Sql<decimal>($"SELECT coalesce(sum(a.{AR.Amount}), 0) FROM {AR.Table} a WHERE a.{AR.VoucherId} = '{v}' AND a.{AR.Kind} = 2 AND NOT EXISTS (SELECT 1 FROM {AR.Table} u WHERE u.{AR.RefId} = a.{AR.Id})");
    private Task<decimal> ActiveSumForTarget(Guid d) => Sql<decimal>($"SELECT coalesce(sum(a.{AR.Amount}), 0) FROM {AR.Table} a WHERE a.{AR.TargetDocumentId} = '{d}' AND a.{AR.Kind} = 2 AND NOT EXISTS (SELECT 1 FROM {AR.Table} u WHERE u.{AR.RefId} = a.{AR.Id})");

    // ================================================================================================================ the cycle, derived state, no posting, audit, open items

    [PostgresFact]
    public async Task Request_approval_and_unallocation_record_without_any_posting_with_derived_state_audit_and_idempotent_retries()
    {
        await Setup();
        var voucher = await Voucher(1, party, 150m);
        var inv1 = await Invoice("alloc-doc-0001", 10m); var inv2 = await Invoice("alloc-doc-0002", 6m);
        var gross1 = inv1.TotalGross!.Value; var gross2 = inv2.TotalGross!.Value;
        Assert.True(gross1 > 0 && gross2 > 0);
        var journals = await Sql<long>($"SELECT count(*) FROM {JE.Table}");
        var docRev = await Sql<string>($"SELECT string_agg({CD.Id}::text || ':' || {CD.Revision} || ':' || {CD.Status}, ',' ORDER BY {CD.Id}) FROM {CD.Table}");
        var vRev = await Sql<string>($"SELECT string_agg({CV.Id}::text || ':' || {CV.Revision} || ':' || {CV.Status}, ',' ORDER BY {CV.Id}) FROM {CV.Table}");

        var req = await Requested(voucher, inv1.Id, 60m, "alloc-req-00001");
        Assert.Equal(1, req.Kind); Assert.Equal(party, req.PartyId); Assert.Equal("JOD", req.Currency); Assert.False(req.Replayed);
        Assert.Equal(AllocationState.Requested, await Alloc.StateAsync(Company.Id, req.Id));
        Assert.Equal(0m, await ActiveSumForTarget(inv1.Id));                                                          // a request reserves nothing
        // retry with the same key and payload returns the original; another payload with the same key is refused
        var again = Ok(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv1.Id, 60m, "alloc-req-00001")));
        Assert.True(again.Replayed); Assert.Equal(req.Id, again.Id);
        Assert.Equal("idempotency_key_reused", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv1.Id, 61m, "alloc-req-00001"))));
        Assert.Equal(1L, await Rows());

        // the requester cannot approve; an independent user can
        Assert.Equal("allocation_approver_not_independent", Code(await Alloc.ApproveAsync(Admin.Id, Company.Id, req.Id)));
        var app = Ok(await Alloc.ApproveAsync(approver, Company.Id, req.Id));
        Assert.Equal(2, app.Kind); Assert.Equal(req.Id, app.RefId); Assert.Equal(60m, app.Amount);
        Assert.Equal(AllocationState.Active, await Alloc.StateAsync(Company.Id, app.Id));
        Assert.Equal(AllocationState.Active, await Alloc.StateAsync(Company.Id, req.Id));
        Assert.Equal(60m, await ActiveSumForVoucher(voucher)); Assert.Equal(60m, await ActiveSumForTarget(inv1.Id));
        var replay = Ok(await Alloc.ApproveAsync(approver2, Company.Id, req.Id));
        Assert.True(replay.Replayed); Assert.Equal(app.Id, replay.Id);
        Assert.Equal(2L, await Rows());

        // the open-item reader (R1) subtracts the active allocation
        var reader = new OpenItemReader(Resolver, new AllocationOpenItemAllocations(Resolver));
        var items = await reader.ListAsync(Company.Id, [CommercialTestType.Name]);
        Assert.Equal(60m, items.Single(i => i.DocumentId == inv1.Id).Allocated); Assert.Equal(0m, items.Single(i => i.DocumentId == inv2.Id).Allocated);
        Assert.Equal(gross1 - 60m, items.Single(i => i.DocumentId == inv1.Id).OpenAmount);

        // un-allocation: reason required, new row, state derived, history never edited
        Assert.Equal("required", (await Alloc.UnallocateAsync(Admin.Id, Company.Id, app.Id, "  ")).Fields![0].Code);
        var un = Ok(await Alloc.UnallocateAsync(approver2, Company.Id, app.Id, "customer disputed the invoice"));
        Assert.Equal(3, un.Kind); Assert.Equal(app.Id, un.RefId); Assert.Equal("customer disputed the invoice", un.Reason);
        Assert.Equal(AllocationState.Unallocated, await Alloc.StateAsync(Company.Id, app.Id));
        Assert.Equal(AllocationState.Unallocated, await Alloc.StateAsync(Company.Id, req.Id));
        Assert.Equal(0m, await ActiveSumForVoucher(voucher)); Assert.Equal(0m, (await reader.ListAsync(Company.Id, [CommercialTestType.Name])).Single(i => i.DocumentId == inv1.Id).Allocated);
        Assert.True(Ok(await Alloc.UnallocateAsync(Admin.Id, Company.Id, app.Id, "again")).Replayed);
        Assert.Equal("allocation_not_found", Code(await Alloc.UnallocateAsync(Admin.Id, Company.Id, req.Id, "a request is not an allocation")));
        Assert.Equal(3L, await Rows());                                                                                // nothing was updated or deleted; replays wrote nothing

        // the capacity is free again and can be used for the other document, and the service lists the active ones
        var r2 = await Requested(voucher, inv2.Id, gross2, "alloc-req-00002"); var a2 = Ok(await Alloc.ApproveAsync(approver, Company.Id, r2.Id));
        Assert.Equal([a2.Id], (await Alloc.ActiveForDocumentAsync(Company.Id, inv2.Id)).Select(x => x.Id));
        Assert.Empty(await Alloc.ActiveForDocumentAsync(Company.Id, inv1.Id));

        // NO POSTING: no journal entry, no voucher or document change; the audit stream carries exactly the events
        Assert.Equal(journals, await Sql<long>($"SELECT count(*) FROM {JE.Table}"));
        Assert.Equal(docRev, await Sql<string>($"SELECT string_agg({CD.Id}::text || ':' || {CD.Revision} || ':' || {CD.Status}, ',' ORDER BY {CD.Id}) FROM {CD.Table}"));
        Assert.Equal(vRev, await Sql<string>($"SELECT string_agg({CV.Id}::text || ':' || {CV.Revision} || ':' || {CV.Status}, ',' ORDER BY {CV.Id}) FROM {CV.Table}"));
        Assert.Equal(2L, await Events(AllocationAuditEvents.Requested)); Assert.Equal(2L, await Events(AllocationAuditEvents.Approved)); Assert.Equal(1L, await Events(AllocationAuditEvents.Unallocated));
    }

    // ================================================================================================================ refusals (service and PostgreSQL), nothing partial

    [PostgresFact]
    public async Task Over_allocation_party_direction_currency_and_state_mismatches_are_refused_and_leave_nothing_behind()
    {
        await Setup();
        var voucher = await Voucher(1, party, 100m);
        var inv = await Invoice("alloc-doc-0101", 10m); var gross = inv.TotalGross!.Value;
        var other = await Invoice("alloc-doc-0102", 3m, party2);
        var draft = await NewDraft(branch, party, item, unit, "alloc-doc-0103");
        var before = await Rows(); var eventsBefore = await Events(AllocationAuditEvents.Requested) + await Events(AllocationAuditEvents.Approved);
        // validation
        Assert.Equal("validation_failed:must_be_positive", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 0m, "alloc-req-01001"))));
        Assert.Equal("validation_failed:must_be_positive", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, -5m, "alloc-req-01002"))));
        Assert.Equal("validation_failed:invalid", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 5m, "short"))));
        Assert.Equal("validation_failed:too_many_decimals", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 1.2345m, "alloc-req-01003"))));   // JOD has 3 minor units
        // sources and targets that are not approved or do not exist
        Assert.Equal("validation_failed:allocation_document_not_found", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, draft.Id, 5m, "alloc-req-01004"))));
        Assert.Equal("validation_failed:allocation_source_not_found", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(Guid.NewGuid(), inv.Id, 5m, "alloc-req-01005"))));
        var unapproved = await Voucher(1, party, 100m, approved: false);
        Assert.Equal("allocation_source_not_approved", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(unapproved, inv.Id, 5m, "alloc-req-01006"))));
        // party, direction, currency
        Assert.Equal("allocation_party_mismatch", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, other.Id, 5m, "alloc-req-01007"))));
        var noParty = await Voucher(1, null, 100m);
        Assert.Equal("allocation_voucher_party_missing", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(noParty, inv.Id, 5m, "alloc-req-01008"))));
        var payment = await Voucher(2, party, 100m);
        Assert.Equal("allocation_direction_mismatch", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(payment, inv.Id, 5m, "alloc-req-01009"))));      // a payment voucher against a receivable
        Assert.Equal("allocation_direction_mismatch", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, new(AllocationDirection.Payable, AllocationSourceKind.CashVoucher, payment, inv.Id, 5m, "alloc-req-01010"))));   // the document type is a receivable
        var usd = await Voucher(1, party, 100m, "USD");
        Assert.Equal("allocation_currency_mismatch", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(usd, inv.Id, 5m, "alloc-req-01011"))));            // cross-currency refused until 3.18
        // an unclassified document type is not allocatable (production composes none)
        Assert.Equal("validation_failed:allocation_document_type_not_allocatable", Code(await Service(NoAllocatableDocumentTypes.Instance).RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 5m, "alloc-req-01012"))));
        // above the open amount of the source and of the target, also on the approval after the open amount was used up by someone else
        Assert.Equal("allocation_exceeds_open_amount", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 100.001m, "alloc-req-01013"))));
        Assert.Equal("allocation_exceeds_open_amount", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(await Voucher(1, party, gross + 50m), inv.Id, gross + 0.001m, "alloc-req-01014"))));
        Assert.Equal(before, await Rows());
        Assert.Equal(eventsBefore, await Events(AllocationAuditEvents.Requested) + await Events(AllocationAuditEvents.Approved));     // a refused request leaves no row and no audit event

        // two requests that together exceed the open amount: both may exist, only the first approval wins, the second is refused and writes nothing
        var r1 = await Requested(voucher, inv.Id, 60m, "alloc-req-01015"); var r2 = await Requested(voucher, inv.Id, 60m, "alloc-req-01016");
        Ok(await Alloc.ApproveAsync(approver, Company.Id, r1.Id));
        var rows = await Rows(); var approvedEvents = await Events(AllocationAuditEvents.Approved);
        Assert.Equal("allocation_exceeds_open_amount", Code(await Alloc.ApproveAsync(approver, Company.Id, r2.Id)));
        Assert.Equal(rows, await Rows()); Assert.Equal(approvedEvents, await Events(AllocationAuditEvents.Approved));
        Assert.Equal(60m, await ActiveSumForVoucher(voucher));
        Assert.Equal("allocation_request_not_found", Code(await Alloc.ApproveAsync(approver, Company.Id, Guid.NewGuid())));
    }

    [PostgresFact]
    public async Task PostgreSQL_enforces_every_rule_for_a_direct_writer_and_the_table_is_append_only()
    {
        await Setup();
        var voucher = await Voucher(1, party, 100m);
        var inv = await Invoice("alloc-doc-0201", 10m);
        var other = await Invoice("alloc-doc-0202", 3m, party2);
        var admin = Admin.Id.ToString(); var apr = approver.ToString();
        Guid Id() => Guid.NewGuid();
        // a direct request is checked like the service's (advisory) and a direct approval under the locks
        Assert.Equal("P0001|allocation_party_mismatch", await Err(Raw($"{Id()}", 1, 1, voucher, other.Id, party, "JOD", "5", admin)));
        Assert.Equal("P0001|allocation_currency_mismatch", await Err(Raw($"{Id()}", 1, 1, voucher, inv.Id, party, "USD", "5", admin)));
        Assert.Equal("P0001|allocation_direction_mismatch", await Err(Raw($"{Id()}", 1, 2, voucher, inv.Id, party, "JOD", "5", admin)));
        Assert.Equal("P0001|allocation_exceeds_open_amount", await Err(Raw($"{Id()}", 1, 1, voucher, inv.Id, party, "JOD", "100.5", admin)));
        Assert.Equal("23514", (await Err(Raw($"{Id()}", 1, 1, voucher, inv.Id, party, "JOD", "0", admin))).Split('|')[0]);          // CHECK: amount positive
        Assert.Equal("P0001|allocation_source_not_approved", await Err(Raw($"{Id()}", 1, 1, Guid.NewGuid(), inv.Id, party, "JOD", "5", admin)));   // unknown voucher (the guard answers before the foreign key)
        // a valid request, then the approval rules
        var req = Id();
        Assert.Equal("ok", await Err(Raw($"{req}", 1, 1, voucher, inv.Id, party, "JOD", "40", admin)));
        Assert.Equal("P0001|allocation_approver_not_independent", await Err(Raw($"{Id()}", 2, 1, voucher, inv.Id, party, "JOD", "40", admin, refId: req.ToString())));
        Assert.Equal("P0001|allocation_reference_mismatch", await Err(Raw($"{Id()}", 2, 1, voucher, inv.Id, party, "JOD", "41", apr, refId: req.ToString())));              // an approval repeats the request exactly
        Assert.Equal("P0001|allocation_reference_invalid", await Err(Raw($"{Id()}", 3, 1, voucher, inv.Id, party, "JOD", "40", apr, refId: req.ToString(), reason: "x")));      // an un-allocation answers an approval, not a request
        Assert.Equal("P0001|allocation_isolation_refused", await Err("SET TRANSACTION ISOLATION LEVEL REPEATABLE READ", Raw($"{Id()}", 2, 1, voucher, inv.Id, party, "JOD", "40", apr, refId: req.ToString())));
        var approval = Id();
        Assert.Equal("ok", await Err(Raw($"{approval}", 2, 1, voucher, inv.Id, party, "JOD", "40", apr, refId: req.ToString())));
        Assert.Equal("23505", (await Err(Raw($"{Id()}", 2, 1, voucher, inv.Id, party, "JOD", "40", apr, refId: req.ToString()))).Split('|')[0]);                                    // one approval per request
        Assert.Equal("23514", (await Err(Raw($"{Id()}", 3, 1, voucher, inv.Id, party, "JOD", "40", apr, refId: approval.ToString(), reason: " "))).Split('|')[0]);                     // a reason is required
        // append-only
        Assert.Equal("P0001|allocation records are append-only", await Err($"UPDATE {AR.Table} SET {AR.Reason} = 'x' WHERE {AR.Id} = '{approval}'"));
        Assert.Equal("P0001|allocation records are append-only", await Err($"DELETE FROM {AR.Table} WHERE {AR.Id} = '{approval}'"));
        Assert.Equal("P0001|allocation records are append-only", await Err($"TRUNCATE {AR.Table}"));
        // the REAL least-privileged runtime role: SELECT and INSERT only on the table (UPDATE, DELETE, TRUNCATE denied by privilege), and the guards work with the privileges it has (row locks on the voucher and the documents, SELECT on the approval and void tables)
        await using (var conn = await AsRuntime())
        {
            foreach (var sql in new[] { $"UPDATE {AR.Table} SET {AR.Reason} = 'x'", $"DELETE FROM {AR.Table}", $"TRUNCATE {AR.Table}" })
            {
                await using var cmd = new NpgsqlCommand(sql, conn);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
                Assert.True(ex.SqlState == "42501", sql + " -> " + ex.SqlState + " " + ex.MessageText);
            }
            var rtReq = Id(); var rtApp = Id();
            Assert.Null(await TryRt(conn, Raw($"{rtReq}", 1, 1, voucher, inv.Id, party, "JOD", "10", admin, key: "rt-key-00001"),
                Raw($"{rtApp}", 2, 1, voucher, inv.Id, party, "JOD", "10", apr, refId: rtReq.ToString()),
                Raw($"{Id()}", 3, 1, voucher, inv.Id, party, "JOD", "10", admin, refId: rtApp.ToString(), reason: "runtime role check")));
            Assert.Equal("allocation_exceeds_open_amount: more than the open amount of the source", await TryRt(conn, Raw($"{Id()}", 1, 1, voucher, inv.Id, party, "JOD", "100.5", admin, key: "rt-key-00002")));
        }
        Assert.Equal(5L, await Rows());
    }

    private async Task<NpgsqlConnection> AsRuntime()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<string?> TryRt(NpgsqlConnection conn, params string[] sql)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var x in sql) { await using var cmd = new NpgsqlCommand(x, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return null; }
        catch (PostgresException ex) { return ex.MessageText; }
    }


    // ================================================================================================================ a voucher or document with an active allocation cannot be voided, cancelled or reopened

    [PostgresFact]
    public async Task A_voucher_with_an_active_allocation_cannot_be_voided_and_a_voided_one_cannot_be_allocated_and_the_document_cannot_be_reopened()
    {
        await Setup();
        var voucher = await Voucher(1, party, 100m);
        var inv = await Invoice("alloc-doc-0301", 10m);
        var r = await Requested(voucher, inv.Id, 30m, "alloc-req-03001"); var a = Ok(await Alloc.ApproveAsync(approver, Company.Id, r.Id));
        var voidSql = $"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}, {VD.ReversalEntryId}) VALUES ('{voucher}', 1, 'void it', '{Admin.Id}', now(), NULL)";
        Assert.Equal("P0001|allocation_voucher_has_active_allocations", await Err(voidSql));
        // the document: a reopen (back to draft) and a cancel are refused while the allocation is active
        var reopen = Docs.UpdateAsync(Admin.Id, Company.Id, inv.Id, inv.Revision, new CommercialDocumentInput(CommercialTestType.Name, branch, party, "jod", Day.AddDays(1), 1, null, "alloc-doc-0301", [new CommercialLineInput(item, unit, 11m, null)]));
        try { await reopen; } catch (Exception) { }
        Assert.Equal((short)3, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{inv.Id}'"));
        try { await Docs.CancelAsync(Admin.Id, Company.Id, inv.Id, null, "cancel"); } catch (Exception) { }
        Assert.Equal((short)3, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{inv.Id}'"));
        Assert.Equal("P0001|allocation_document_has_active_allocations", await Err($"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{inv.Id}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {AR.Table} a WHERE a.{AR.Kind} = 2 AND NOT EXISTS (SELECT 1 FROM {AR.Table} u WHERE u.{AR.RefId} = a.{AR.Id})"));
        // un-allocating first lets the void happen; the voided voucher can no longer be allocated
        Ok(await Alloc.UnallocateAsync(Admin.Id, Company.Id, a.Id, "voucher is being voided"));
        Assert.Equal("ok", await Err(voidSql));
        Assert.Equal("allocation_source_voided", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 5m, "alloc-req-03002"))));
        // a request written BEFORE the void is refused at approval under the lock
        var voucher2 = await Voucher(1, party, 100m); var pending = await Requested(voucher2, inv.Id, 10m, "alloc-req-03003");
        Assert.Equal("ok", await Err($"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}, {VD.ReversalEntryId}) VALUES ('{voucher2}', 1, 'void', '{Admin.Id}', now(), NULL)"));
        Assert.Equal("allocation_source_voided", Code(await Alloc.ApproveAsync(approver, Company.Id, pending.Id)));
    }

    // ================================================================================================================ concurrency

    [PostgresFact]
    public async Task Concurrent_approvals_of_one_voucher_or_one_document_serialize_and_never_exceed_the_open_amount_without_deadlock()
    {
        await Setup();
        var voucher = await Voucher(1, party, 100m);
        var inv = await Invoice("alloc-doc-0401", 40m); var big = inv.TotalGross!.Value;
        // eight requests of 30 against a voucher of 100: exactly three approvals fit
        var reqs = new List<AllocationRecordView>();
        for (var n = 0; n < 8; n++) reqs.Add(await Requested(voucher, inv.Id, 30m, $"alloc-req-040{n:D2}"));
        var results = await Task.WhenAll(reqs.Select(q => Alloc.ApproveAsync(approver, Company.Id, q.Id)));
        Assert.Equal(3, results.Count(x => x.IsOk));
        Assert.All(results.Where(x => !x.IsOk), x => Assert.Equal("allocation_exceeds_open_amount", x.Code));
        Assert.Equal(90m, await ActiveSumForVoucher(voucher));

        // two vouchers against one document: the document limit holds (document total `big`; two vouchers each request 60% of it)
        var v1 = await Voucher(1, party, big); var v2 = await Voucher(1, party, big);
        var inv2 = await Invoice("alloc-doc-0402", 10m); var g2 = inv2.TotalGross!.Value; var part = Math.Round(g2 * 0.6m, 3);
        var q1 = await Requested(v1, inv2.Id, part, "alloc-req-04101"); var q2 = await Requested(v2, inv2.Id, part, "alloc-req-04102");
        var two = await Task.WhenAll(Alloc.ApproveAsync(approver, Company.Id, q1.Id), Alloc.ApproveAsync(approver, Company.Id, q2.Id));
        Assert.Equal(1, two.Count(x => x.IsOk)); Assert.Equal(part, await ActiveSumForTarget(inv2.Id));

        // crossing order: v3 to two documents and v4 to the first of them, all at once (the fixed lock order: voucher, then documents by id): no deadlock, every limit holds
        var v3 = await Voucher(1, party, 1000m); var v4 = await Voucher(1, party, 1000m);
        var d1 = await Invoice("alloc-doc-0403", 5m); var d2 = await Invoice("alloc-doc-0404", 5m);
        var cross = new List<AllocationRecordView>();
        for (var n = 0; n < 4; n++)
        {
            cross.Add(await Requested(v3, d1.Id, 10m, $"alloc-req-04201{n}")); cross.Add(await Requested(v3, d2.Id, 10m, $"alloc-req-04202{n}"));
            cross.Add(await Requested(v4, d1.Id, 10m, $"alloc-req-04203{n}")); cross.Add(await Requested(v4, d2.Id, 10m, $"alloc-req-04204{n}"));
        }
        var all = await Task.WhenAll(cross.Select(q => Alloc.ApproveAsync(approver, Company.Id, q.Id)));
        Assert.All(all.Where(x => !x.IsOk), x => Assert.Equal("allocation_exceeds_open_amount", x.Code));       // the only legitimate refusal; a deadlock or lock failure would be concurrent_change
        Assert.True(await ActiveSumForTarget(d1.Id) <= d1.TotalGross!.Value); Assert.True(await ActiveSumForTarget(d2.Id) <= d2.TotalGross!.Value);
        Assert.Equal(d1.TotalGross!.Value, await ActiveSumForTarget(d1.Id));                                       // 8 x 10 requested against 50: the document is filled exactly
        Assert.True(await ActiveSumForVoucher(v3) <= 1000m && await ActiveSumForVoucher(v4) <= 1000m);

        // approval racing un-allocation of the same voucher's allocation: each outcome keeps the sums right
        var rA = await Requested(voucher, inv.Id, 5m, "alloc-req-04301");   // voucher has 10 left of 100
        var rB = await Requested(voucher, inv.Id, 8m, "alloc-req-04302");
        var first = Ok(await Alloc.ApproveAsync(approver, Company.Id, rA.Id));
        var raced = await Task.WhenAll(Alloc.ApproveAsync(approver, Company.Id, rB.Id), Alloc.UnallocateAsync(Admin.Id, Company.Id, first.Id, "race"));
        Assert.True(await ActiveSumForVoucher(voucher) <= 100m); Assert.All(raced.Where(x => !x.IsOk), x => Assert.Equal("allocation_exceeds_open_amount", x.Code));
    }

    [PostgresFact]
    public async Task A_concurrent_reopen_of_the_document_and_an_approval_never_leave_an_active_allocation_on_a_document_that_is_not_approved()
    {
        await Setup();
        for (var round = 0; round < 3; round++)
        {
            var voucher = await Voucher(1, party, 100m);
            var inv = await Invoice($"alloc-doc-05{round:D2}", 10m);
            var req = await Requested(voucher, inv.Id, 5m, $"alloc-req-050{round:D2}");
            var input = new CommercialDocumentInput(CommercialTestType.Name, branch, party, "jod", Day.AddDays(1), 1, null, $"alloc-doc-05{round:D2}", [new CommercialLineInput(item, unit, 12m, null)]);
            var a = Alloc.ApproveAsync(approver, Company.Id, req.Id);
            var b = Task.Run(async () => { try { return await Docs.UpdateAsync(Admin.Id, Company.Id, inv.Id, inv.Revision, input); } catch (Exception) { return null; } });
            await Task.WhenAll(a, b);
            var active = await ActiveSumForTarget(inv.Id); var status = await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{inv.Id}'");
            Assert.True(active == 0m || status == 3, $"round {round}: active {active} on a document with status {status}");   // either order is acceptable, an active allocation on a reopened document is not
        }
    }

    // ================================================================================================================ rollback and company isolation

    [PostgresFact]
    public async Task A_failing_transaction_leaves_no_allocation_row_and_another_company_never_sees_or_uses_these_records()
    {
        await Setup();
        var voucher = await Voucher(1, party, 100m); var inv = await Invoice("alloc-doc-0601", 10m);
        // a whole transaction with a valid request, a valid approval and then a failing statement rolls back as one
        var req = Guid.NewGuid();
        Assert.NotEqual("ok", await Err(Raw($"{req}", 1, 1, voucher, inv.Id, party, "JOD", "10", Admin.Id.ToString()),
            Raw($"{Guid.NewGuid()}", 2, 1, voucher, inv.Id, party, "JOD", "10", approver.ToString(), refId: req.ToString()), "SELECT 1/0"));
        Assert.Equal(0L, await Rows());
        // a request refused by the guard inside the service transaction leaves neither a row nor an audit event (the audit is appended after the insert in the same transaction)
        Assert.Equal("allocation_exceeds_open_amount", Code(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 100.5m, "alloc-req-06001"))));
        Assert.Equal(0L, await Rows()); Assert.Equal(0L, await Events(AllocationAuditEvents.Requested));
        Ok(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 10m, "alloc-req-06002")));

        // a second REAL company: its own database, its own (empty) table; it cannot name company A's voucher or document
        var b = await ReadyCompany();
        var resolverB = SinglePrincipalResolver(b);
        var allocB = new AllocationService(resolverB, new CompanyAuditedTransactions(resolverB, Audit, Clock), new AllocatableDocumentTypes(new Dictionary<string, AllocationDirection> { [CommercialTestType.Name] = AllocationDirection.Receivable }));
        var refused = await allocB.RequestAsync(Admin.Id, b.Id, ToDoc(voucher, inv.Id, 5m, "alloc-req-06003"));
        Assert.Equal("validation_failed:allocation_source_not_found", Code(refused));
        Assert.Equal(0L, await Count(b, AR.Table)); Assert.Equal(1L, await Rows());
        Assert.Null(await allocB.GetAsync(b.Id, req));
        Assert.Empty(await allocB.ActiveForDocumentAsync(b.Id, inv.Id));
    }
}
