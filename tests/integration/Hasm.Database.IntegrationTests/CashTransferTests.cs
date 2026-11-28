using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Npgsql;
using Ac = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using CT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransfer;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.14 slice S3a: cash transfers WITHOUT any financial posting, over real HTTP and by direct SQL (the twin of <see cref="CashVoucherTestBase"/>, slice S2a). D-211 Q7 as decided: both accounts in ONE branch and in the base
/// currency, otherwise refused. There is no withdrawal: from submitted the only move is the cancellation. The API runs with the PRODUCTION usage probe of the cash account master. The permission codes are in no preset role,
/// so every member holds them through a role the test creates.
/// </summary>
public abstract class CashTransferTestBase : CashVoucherTestBase
{
    protected const string T = "/api/v1/company/cash-transfers";
    protected static readonly string[] Teller = [PermissionCatalog.Codes.CashTransfersView, PermissionCatalog.Codes.CashTransfersCreate, PermissionCatalog.Codes.CashTransfersUpdate, PermissionCatalog.Codes.CashTransfersSubmit, PermissionCatalog.Codes.CashTransfersCancel];

    protected static object Tb(Guid? from, Guid? to, string? key, decimal? amount = 10m, string date = "2026-03-10") => new { fromAccountId = from, toAccountId = to, transferDate = date, amount, idempotencyKey = key };

    protected async Task<ApiResponse> PostT(string cookie, object body, HttpStatusCode expected = HttpStatusCode.Created)
    {
        var r = await Send(HttpMethod.Post, T, body, cookie);
        Assert.True(expected == r.Status, $"{(int)r.Status} {r.Body}");
        return r;
    }
    protected Task<ApiResponse> ActT(string cookie, Guid id, string action, long revision, object? body = null) => Send(HttpMethod.Post, $"{T}/{id}/{action}", body ?? new { }, cookie, ifMatch: $"\"{revision}\"");
    protected Task<ApiResponse> PutT(string cookie, Guid id, long revision, object body) => Send(HttpMethod.Put, $"{T}/{id}", body, cookie, ifMatch: $"\"{revision}\"");
    protected Task<ApiResponse> ReadT(string cookie, Guid id) => Send(HttpMethod.Get, $"{T}/{id}", cookie: cookie);
    protected static bool NoRoute(ApiResponse r) => r.Status is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed;

    protected Task<short> TStatus(Guid id) => Sql<short>($"SELECT {CT.Status} FROM {CT.Table} WHERE {CT.Id} = '{id}'");
    protected Task<long> TRevision(Guid id) => Sql<long>($"SELECT {CT.Revision} FROM {CT.Table} WHERE {CT.Id} = '{id}'");

    // ---- direct SQL (the owner of the disposable database): what PostgreSQL itself accepts and refuses

    protected static string TransferSql(Guid id, Guid from, Guid to, Guid branch, Guid by, string key, short status = 1, long revision = 1, string currency = "JOD", string amount = "10", string? submittedBy = null, Guid? updatedBy = null) => TSql.TransferSql(id, from, to, branch, by, key, status, revision, currency, amount, submittedBy, updatedBy);
    protected static string TEventSql(Guid transfer, short kind, short? from, short to, long revision, string? reasonSql = null) => TSql.TEventSql(transfer, kind, from, to, revision, reasonSql);
    protected static string TMoveSql(Guid id, short status, string? submitter = null, string extra = "") => TSql.TMoveSql(id, status, submitter, extra);
}

/// <summary>The direct-SQL statements of the transfer tests, shared by the two test base classes (the isolation tests derive from the voucher isolation base).</summary>
internal static class TSql
{
    private static readonly string Hash = new('a', 64);
    public static string TransferSql(Guid id, Guid from, Guid to, Guid branch, Guid by, string key, short status = 1, long revision = 1, string currency = "JOD", string amount = "10", string? submittedBy = null, Guid? updatedBy = null) =>
        $"INSERT INTO {CT.Table} ({CT.Id}, {CT.FromAccountId}, {CT.ToAccountId}, {CT.BranchId}, {CT.Currency}, {CT.TransferDate}, {CT.Amount}, {CT.Status}, {CT.IdempotencyKey}, {CT.PayloadHash}, {CT.SubmittedBy}, {CT.UpdatedBy}, {CT.Revision}, {CT.CreatedBy}, {CT.CreatedAtUtc}, {CT.UpdatedAtUtc}) " +
        $"VALUES ('{id}', '{from}', '{to}', '{branch}', '{currency}', '2026-03-10', {amount}, {status}, '{key}', '{Hash}', {(submittedBy is null ? "NULL" : $"'{submittedBy}'")}, '{updatedBy ?? by}', {revision}, '{by}', now(), now())";
    public static string TEventSql(Guid transfer, short kind, short? from, short to, long revision, string? reasonSql = null) =>
        $"INSERT INTO {TE.Table} ({TE.Id}, {TE.TransferId}, {TE.Kind}, {TE.FromStatus}, {TE.ToStatus}, {TE.Revision}, {TE.ActorUserId}, {TE.Reason}, {TE.AtUtc}) VALUES (gen_random_uuid(), '{transfer}', {kind}, {(from is null ? "NULL" : from.ToString())}, {to}, {revision}, gen_random_uuid(), {reasonSql ?? (kind == 5 ? "'by direct SQL'" : "NULL")}, now())";
    public static string TMoveSql(Guid id, short status, string? submitter = null, string extra = "") =>
        $"UPDATE {CT.Table} SET {CT.Status} = {status}, {CT.SubmittedBy} = {(submitter is null ? "NULL" : $"'{submitter}'")}, {CT.Revision} = {CT.Revision} + 1{extra} WHERE {CT.Id} = '{id}'";
}

public class CashTransferLifecycleTests : CashTransferTestBase
{
    [PostgresFact]
    public async Task A_transfer_is_created_as_a_draft_in_the_common_branch_and_the_base_currency_with_one_event_and_one_audit_event()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var teller = await AsMember(Teller);
        var created = await PostT(teller, new { fromAccountId = a, toAccountId = b, transferDate = "2026-03-10", amount = 10.125m, reference = "  T-1 ", note = "to the bank", idempotencyKey = "transfer-0001" });
        Assert.Equal("\"1\"", Etag(created));
        var j = created.Json;
        Assert.Equal(("draft", "JOD", 1L, false, "T-1", 10.125m), (StatusOf(created), j.GetProperty("currency").GetString(), Rev(created), j.GetProperty("replayed").GetBoolean(), j.GetProperty("reference").GetString(), j.GetProperty("amount").GetDecimal()));
        Assert.Equal((a, b, main), (j.GetProperty("fromAccountId").GetGuid(), j.GetProperty("toAccountId").GetGuid(), j.GetProperty("branchId").GetGuid()));
        Assert.Equal(new short[] { 1 }, EventKinds(created));
        Assert.Equal(j.GetProperty("createdBy").GetGuid(), j.GetProperty("updatedBy").GetGuid());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, j.GetProperty("submittedBy").ValueKind);
        foreach (var absent in new[] { "officialNumber", "number", "approvedBy", "journalEntryId", "accountingState", "lines", "total", "exchangeRate" }) Assert.False(j.TryGetProperty(absent, out _), absent);
        Assert.Equal((1L, 1L, 1L), (await Rows(CT.Table), await Rows(TE.Table), await Events(CashTransferAuditEvents.Created)));

        var second = await PostT(teller, Tb(b, a, "transfer-0002", 3m));
        var read = await ReadT(teller, IdOf(created));
        Assert.Equal((HttpStatusCode.OK, "\"1\"", 10.125m), (read.Status, Etag(read), read.Json.GetProperty("amount").GetDecimal()));
        Assert.Equal(2, (await Send(HttpMethod.Get, T, cookie: teller)).Json.GetProperty("transfers").GetArrayLength());
        var byAccount = await Send(HttpMethod.Get, $"{T}?cashAccountId={a}&status=draft", cookie: teller);   // an account matches as source and as target
        Assert.Equal(2, byAccount.Json.GetProperty("transfers").GetArrayLength());
        Assert.Equal(0, (await Send(HttpMethod.Get, $"{T}?status=cancelled", cookie: teller)).Json.GetProperty("transfers").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{T}?status=approved", cookie: teller)).Status);   // not a state of this slice
        Assert.NotEqual(IdOf(created), IdOf(second));
    }

    [PostgresFact]
    public async Task Update_submit_and_cancel_follow_the_state_machine_a_submitted_transfer_never_returns_to_draft_and_every_step_is_one_revision_one_event_and_one_audit_event()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102"); var other = await Box("c3", main, "1103");
        var holder = await Holder(Teller); var cookie = await SignIn(holder);
        var id = IdOf(await PostT(cookie, Tb(a, b, "state-key-0001")));
        object edit = new { transferDate = "2026-03-12", amount = 20.5m, reference = "R", note = "edited" };

        Assert.Equal("cash_account_immutable", FieldCode(await PutT(cookie, id, 1, new { fromAccountId = b, toAccountId = a, transferDate = "2026-03-12", amount = 1m }), "fromAccountId"));   // the accounts of a transfer never change
        Assert.Equal("cash_account_immutable", FieldCode(await PutT(cookie, id, 1, new { toAccountId = other, transferDate = "2026-03-12", amount = 1m }), "toAccountId"));
        var edited = await PutT(cookie, id, 1, new { fromAccountId = a, toAccountId = b, transferDate = "2026-03-12", amount = 20.5m, reference = "R", note = "edited" });
        Assert.Equal((HttpStatusCode.OK, 2L, 20.5m), (edited.Status, Rev(edited), edited.Json.GetProperty("amount").GetDecimal()));
        Assert.Equal(new short[] { 1, 2 }, EventKinds(edited));
        Assert.True(NoRoute(await ActT(cookie, id, "withdraw", 2)));                                               // no withdrawal exists
        Assert.Equal((HttpStatusCode.PreconditionRequired, "precondition_required"), Refusal(await Send(HttpMethod.Post, $"{T}/{id}/submit", new { }, cookie)));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await ActT(cookie, id, "submit", 7)).Status);
        var submitted = await ActT(cookie, id, "submit", 2);
        Assert.Equal((HttpStatusCode.OK, "submitted", 3L, holder.Id), (submitted.Status, StatusOf(submitted), Rev(submitted), submitted.Json.GetProperty("submittedBy").GetGuid()));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_not_draft"), Refusal(await PutT(cookie, id, 3, edit)));   // a submitted transfer is not edited
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_not_draft"), Refusal(await ActT(cookie, id, "submit", 3)));

        // a submitted transfer never returns to draft: no route, and PostgreSQL refuses the transition by itself
        const string Illegal = "illegal cash transfer status transition";
        Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(id, 1)));
        Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(id, 1, holder.Id.ToString())));
        Assert.Equal(Illegal, await SqlErrorAsync($"{TMoveSql(id, 1)}; {TEventSql(id, 4, 2, 1, 4)}"));
        Assert.Equal(((short)2, 3L, holder.Id), (await TStatus(id), await TRevision(id), await Sql<Guid>($"SELECT {CT.SubmittedBy} FROM {CT.Table} WHERE {CT.Id} = '{id}'")));   // the submitter of record is never cleared

        Assert.Equal("reason_required", FieldCode(await ActT(cookie, id, "cancel", 3), "reason"));
        Assert.Equal("reason_required", FieldCode(await ActT(cookie, id, "cancel", 3, new { reason = "  " }), "reason"));
        var cancelled = await ActT(cookie, id, "cancel", 3, new { reason = "entered twice" });
        Assert.Equal((HttpStatusCode.OK, "cancelled", 4L, holder.Id), (cancelled.Status, StatusOf(cancelled), Rev(cancelled), cancelled.Json.GetProperty("submittedBy").GetGuid()));
        Assert.Equal(new short[] { 1, 2, 3, 5 }, EventKinds(cancelled));
        Assert.Equal("entered twice", cancelled.Json.GetProperty("events")[3].GetProperty("reason").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_not_draft"), Refusal(await PutT(cookie, id, 4, edit)));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_not_draft"), Refusal(await ActT(cookie, id, "submit", 4)));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_not_cancellable"), Refusal(await ActT(cookie, id, "cancel", 4, new { reason = "again" })));
        Assert.Equal((4L, (short)5, 4L), (await TRevision(id), await TStatus(id), await Rows(TE.Table, $"{TE.TransferId} = '{id}'")));
        Assert.Equal((1L, 1L, 1L, 1L), (await Events(CashTransferAuditEvents.Created), await Events(CashTransferAuditEvents.Updated), await Events(CashTransferAuditEvents.Submitted), await Events(CashTransferAuditEvents.Cancelled)));
        Assert.Equal(0L, await Rows(TE.Table, $"{TE.Kind} = 4"));
        // a draft is cancelled directly too
        var draft = IdOf(await PostT(cookie, Tb(a, b, "state-key-0002")));
        Assert.Equal("cancelled", StatusOf(await ActT(cookie, draft, "cancel", 1, new { reason = "not needed" })));
    }

    [PostgresFact]
    public async Task There_is_no_withdrawal_approval_rejection_numbering_posting_reversal_or_delete_route()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var cookie = await AsMember(Teller);
        var id = IdOf(await PostT(cookie, Tb(a, b, "noroute-key-01")));
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, id, "submit", 1)).Status);
        foreach (var later in new[] { "withdraw", "withdrawal", "return", "reopen", "approve", "reject", "decision", "post", "posting", "reverse", "reversal", "number", "journal", "void" })
            Assert.True(NoRoute(await ActT(cookie, id, later, 2, new { reason = "x" })), later);
        Assert.True(NoRoute(await Send(HttpMethod.Delete, $"{T}/{id}", cookie: cookie, ifMatch: "\"2\"")));
        Assert.Equal(((short)2, 2L), (await TStatus(id), await TRevision(id)));
    }
}

public class CashTransferValidationTests : CashTransferTestBase
{
    [PostgresFact]
    public async Task The_body_of_a_transfer_is_validated_and_nothing_is_written_for_a_refused_one()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var cookie = await AsMember(Teller);
        async Task<ApiResponse> Bad(object body) => await PostT(cookie, body, HttpStatusCode.BadRequest);
        Assert.Equal("required", FieldCode(await Bad(new { toAccountId = b, transferDate = "2026-03-10", amount = 1m, idempotencyKey = "valid-key-0001" }), "fromAccountId"));
        Assert.Equal("required", FieldCode(await Bad(new { fromAccountId = a, transferDate = "2026-03-10", amount = 1m, idempotencyKey = "valid-key-0001" }), "toAccountId"));
        Assert.Equal("same_account", FieldCode(await Bad(Tb(a, a, "valid-key-0002")), "toAccountId"));   // a transfer to the same account moves nothing
        Assert.Equal("required", FieldCode(await Bad(new { fromAccountId = a, toAccountId = b, amount = 1m, idempotencyKey = "valid-key-0003" }), "transferDate"));
        Assert.Equal("out_of_range", FieldCode(await Bad(Tb(a, b, "valid-key-0004", date: "1999-12-31")), "transferDate"));
        Assert.Equal("required", FieldCode(await Bad(new { fromAccountId = a, toAccountId = b, transferDate = "2026-03-10", idempotencyKey = "valid-key-0005" }), "amount"));
        foreach (var amount in new[] { 0m, -1m, CashVoucherRules.MaxAmount + 1m }) Assert.Equal("out_of_range", FieldCode(await Bad(Tb(a, b, "valid-key-0006", amount)), "amount"));
        Assert.Equal("too_many_decimals", FieldCode(await Bad(Tb(a, b, "valid-key-0007", 1.0005m)), "amount"));   // the base currency JOD has three minor units
        Assert.Equal("idempotency_key_invalid", FieldCode(await Bad(Tb(a, b, "short")), "idempotencyKey"));
        Assert.Equal("idempotency_key_invalid", FieldCode(await Bad(Tb(a, b, null)), "idempotencyKey"));
        Assert.Equal("reference_invalid", FieldCode(await Bad(new { fromAccountId = a, toAccountId = b, transferDate = "2026-03-10", amount = 1m, reference = new string('r', 101), idempotencyKey = "valid-key-0008" }), "reference"));
        Assert.Equal("note_invalid", FieldCode(await Bad(new { fromAccountId = a, toAccountId = b, transferDate = "2026-03-10", amount = 1m, note = "a\nb", idempotencyKey = "valid-key-0009" }), "note"));
        Assert.Equal(0L, await Rows(CT.Table));
        // an edit is validated the same way, and a refused edit changes nothing
        var id = IdOf(await PostT(cookie, Tb(a, b, "valid-key-0010")));
        Assert.Equal("out_of_range", FieldCode(await PutT(cookie, id, 1, new { transferDate = "2026-03-10", amount = 0m }), "amount"));
        Assert.Equal("too_many_decimals", FieldCode(await PutT(cookie, id, 1, new { transferDate = "2026-03-10", amount = 1.0001m }), "amount"));
        Assert.Equal((1L, 1L), (await TRevision(id), await Rows(TE.Table)));
    }

    [PostgresFact]
    public async Task Both_accounts_must_exist_be_active_and_share_one_branch_anything_else_is_refused_by_the_service_and_by_PostgreSQL()
    {
        await StartV();
        var main = await MainBranch(); var b2 = (await Make("B2")).Id;
        var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102"); var idle = await Box("c3", main, "1103"); var foreign = await Box("c4", b2, "1104");
        var cookie = await AsMember(Teller);
        Assert.Equal("cash_account_not_found", FieldCode(await PostT(cookie, Tb(Guid.NewGuid(), b, "account-key-01"), HttpStatusCode.BadRequest), "fromAccountId"));
        Assert.Equal("cash_account_not_found", FieldCode(await PostT(cookie, Tb(a, Guid.NewGuid(), "account-key-02"), HttpStatusCode.BadRequest), "toAccountId"));
        // D-211 Q7: another branch is refused, whichever side it is on (this caller holds every branch)
        Assert.Equal("branch_mismatch", FieldCode(await PostT(cookie, Tb(a, foreign, "account-key-03"), HttpStatusCode.BadRequest), "toAccountId"));
        Assert.Equal("branch_mismatch", FieldCode(await PostT(cookie, Tb(foreign, a, "account-key-04"), HttpStatusCode.BadRequest), "toAccountId"));
        // an inactive account takes no new transfer, on either side
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, $"{Base}/{idle}/deactivate", new { }, await AccountManager(), ifMatch: "\"1\"")).Status);
        Assert.Equal("cash_account_inactive", FieldCode(await PostT(cookie, Tb(idle, a, "account-key-05"), HttpStatusCode.BadRequest), "fromAccountId"));
        Assert.Equal("cash_account_inactive", FieldCode(await PostT(cookie, Tb(a, idle, "account-key-06"), HttpStatusCode.BadRequest), "toAccountId"));
        Assert.Equal(0L, await Rows(CT.Table));
        Assert.Equal(HttpStatusCode.Created, (await PostT(cookie, Tb(a, b, "account-key-07"))).Status);
        Assert.Equal(1L, await Rows(CT.Table));
        // PostgreSQL refuses the same by itself: the same account, an unknown or inactive account, another branch, another currency than the base currency
        var by = Guid.NewGuid();
        Assert.Equal("cash_transfer_same_account", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, a, main, by, "sql-key-0001")));
        Assert.Equal("cash_transfer_account_inactive", await SqlErrorAsync(TransferSql(Guid.NewGuid(), idle, a, main, by, "sql-key-0002")));
        Assert.Equal("cash_transfer_account_inactive", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, idle, main, by, "sql-key-0003")));
        Assert.Equal("cash_transfer_branch_mismatch", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, foreign, main, by, "sql-key-0004")));
        Assert.Equal("cash_transfer_branch_mismatch", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, b, b2, by, "sql-key-0005")));
        Assert.Equal("cash_transfer_branch_mismatch", await SqlErrorAsync(TransferSql(Guid.NewGuid(), foreign, a, b2, by, "sql-key-0006")));
        Assert.Equal("cash_transfer_currency_not_base", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, b, main, by, "sql-key-0007", currency: "USD")));
        Assert.Equal("cash_transfer_account_not_found", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, Guid.NewGuid(), main, by, "sql-key-0008")));
        Assert.Equal("cash_transfer_account_not_found", await SqlErrorAsync(TransferSql(Guid.NewGuid(), Guid.NewGuid(), b, main, by, "sql-key-0009")));
        Assert.Equal(1L, await Rows(CT.Table));
        // submission checks both accounts again: a second transfer, then the target is deactivated by direct SQL (no document refers to... it does: the guard refuses it), so use an account no document names
        var draft = IdOf(await PostT(cookie, Tb(a, b, "account-key-08", 2m)));
        Assert.Equal("cash_account_has_open_documents", await SqlErrorAsync($"UPDATE {Ca.Table} SET {Ca.IsActive} = false, {Ca.Revision} = {Ca.Revision} + 1 WHERE {Ca.Id} = '{b}'"));
        Assert.Equal("submitted", StatusOf(await ActT(cookie, draft, "submit", 1)));
    }

    [PostgresFact]
    public async Task A_transfer_is_neither_written_edited_nor_submitted_in_an_inactive_branch_and_can_still_be_cancelled()
    {
        await StartV();
        var b2 = await Make("B2"); var a = await Box("c2", b2.Id, "1102"); var b = await Box("c3", b2.Id, "1103");
        var cookie = await AsMember(Teller);
        var draft = IdOf(await PostT(cookie, Tb(a, b, "branch-off-0001")));
        var waiting = IdOf(await PostT(cookie, Tb(a, b, "branch-off-0002", 2m)));
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, waiting, "submit", 1)).Status);
        Assert.True((await Domain.DeactivateAsync(Admin.Id, Company.Id, b2.Id, b2.Revision)).IsOk);

        Assert.Equal("branch_inactive", FieldCode(await PostT(cookie, Tb(a, b, "branch-off-0003"), HttpStatusCode.BadRequest), "fromAccountId"));
        Assert.Equal("branch_inactive", FieldCode(await PutT(cookie, draft, 1, new { transferDate = "2026-03-11", amount = 5m }), "fromAccountId"));
        Assert.Equal("branch_inactive", FieldCode(await ActT(cookie, draft, "submit", 1), "fromAccountId"));
        Assert.Equal((2L, 2L, (short)1, 1L), (await Rows(CT.Table), await Rows(TE.Table), await TStatus(draft), await TRevision(draft)));   // no refused request wrote anything
        Assert.Equal(HttpStatusCode.OK, (await ReadT(cookie, draft)).Status);
        Assert.Equal("cancelled", StatusOf(await ActT(cookie, draft, "cancel", 1, new { reason = "branch closed" })));
        Assert.Equal("cancelled", StatusOf(await ActT(cookie, waiting, "cancel", 2, new { reason = "branch closed" })));
    }

    /// <summary>A transfer of S3a is not financial history (nothing is approved or posted), so it does not lock the base currency; PostgreSQL and the service refuse to WRITE, EDIT or SUBMIT a transfer once the accounts are no longer in the base currency (Q7: base currency only). The draft stays readable and can be cancelled.</summary>
    [PostgresFact]
    public async Task After_a_change_of_the_base_currency_an_earlier_draft_is_neither_edited_nor_submitted_and_can_still_be_cancelled()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var cookie = await AsMember(Teller);
        var draft = IdOf(await PostT(cookie, Tb(a, b, "base-change-001", 1.125m)));
        var second = IdOf(await PostT(cookie, Tb(b, a, "base-change-002", 2m)));
        await Sql($"UPDATE {Cc.Table} SET {Cc.IsBase} = false, {Cc.Revision} = {Cc.Revision} + 1 WHERE {Cc.Code} = 'JOD'; INSERT INTO {Cc.Table} ({Cc.Code}, {Cc.IsBase}, {Cc.Enabled}, {Cc.Revision}, {Cc.UpdatedAtUtc}) VALUES ('USD', true, true, 1, now())");

        Assert.Equal("cash_account_currency_not_base", FieldCode(await PutT(cookie, draft, 1, new { transferDate = "2026-03-11", amount = 5m }), "fromAccountId"));
        Assert.Equal("cash_account_currency_not_base", FieldCode(await ActT(cookie, draft, "submit", 1), "fromAccountId"));
        Assert.Equal("cash_account_currency_not_base", FieldCode(await PostT(cookie, Tb(a, b, "base-change-003"), HttpStatusCode.BadRequest), "fromAccountId"));
        var by = Guid.NewGuid();
        Assert.Equal("cash_transfer_currency_not_base", await SqlErrorAsync($"{TMoveSql(draft, 2, by.ToString())}; {TEventSql(draft, 3, 1, 2, 2)}"));
        Assert.Equal("cash_transfer_currency_not_base", await SqlErrorAsync($"UPDATE {CT.Table} SET {CT.Note} = 'x', {CT.Revision} = {CT.Revision} + 1 WHERE {CT.Id} = '{draft}'; {TEventSql(draft, 2, 1, 1, 2)}"));
        Assert.Equal("cash_transfer_currency_not_base", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, b, main, by, "base-sql-0001")));
        Assert.Equal("cash_transfer_currency_not_base", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, b, main, by, "base-sql-0002", currency: "USD")));
        Assert.Equal((2L, (short)1, 1L), (await Rows(CT.Table), await TStatus(draft), await TRevision(draft)));
        var read = await ReadT(cookie, draft);
        Assert.Equal((HttpStatusCode.OK, "JOD", "draft", 1.125m), (read.Status, read.Json.GetProperty("currency").GetString(), StatusOf(read), read.Json.GetProperty("amount").GetDecimal()));
        Assert.Equal("cancelled", StatusOf(await ActT(cookie, draft, "cancel", 1, new { reason = "base currency changed" })));
        Assert.Equal("", await SqlErrorAsync($"{TMoveSql(second, 5)}; {TEventSql(second, 5, 1, 5, 2)}"));
        await Sql($"UPDATE {Cc.Table} SET {Cc.IsBase} = false, {Cc.Revision} = {Cc.Revision} + 1 WHERE {Cc.Code} = 'USD'; UPDATE {Cc.Table} SET {Cc.IsBase} = true, {Cc.Revision} = {Cc.Revision} + 1 WHERE {Cc.Code} = 'JOD'");
        Assert.Equal(HttpStatusCode.Created, (await PostT(cookie, Tb(a, b, "base-change-004"))).Status);
    }
}

public class CashTransferIdempotencyTests : CashTransferTestBase
{
    [PostgresFact]
    public async Task A_repeated_key_returns_the_original_transfer_another_payload_is_refused_and_a_retry_never_duplicates()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var cookie = await AsMember(Teller);
        var body = Tb(a, b, "retry-key-0001", 10m);
        var first = await PostT(cookie, body);
        var again = await PostT(cookie, body, HttpStatusCode.OK);
        Assert.Equal((IdOf(first), true, "\"1\""), (IdOf(again), again.Json.GetProperty("replayed").GetBoolean(), Etag(again)));
        Assert.Equal("idempotency_key_reused", (await PostT(cookie, Tb(a, b, "retry-key-0001", 10.5m), HttpStatusCode.Conflict)).Error);
        Assert.Equal("idempotency_key_reused", (await PostT(cookie, Tb(b, a, "retry-key-0001", 10m), HttpStatusCode.Conflict)).Error);   // the direction is part of the payload
        Assert.Equal((1L, 1L, 1L), (await Rows(CT.Table), await Rows(TE.Table), await Events(CashTransferAuditEvents.Created)));
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, IdOf(first), "submit", 1)).Status);
        var later = await PostT(cookie, body, HttpStatusCode.OK);
        Assert.Equal(("submitted", 2L, true), (StatusOf(later), Rev(later), later.Json.GetProperty("replayed").GetBoolean()));
        Assert.Equal((1L, 2L), (await Rows(CT.Table), await Rows(TE.Table)));
        var other = await AsMember(Teller);
        Assert.NotEqual(IdOf(first), IdOf(await PostT(other, body)));   // the key belongs to its creator
        Assert.Equal(2L, await Rows(CT.Table));
        Assert.Contains("duplicate key", await SqlErrorAsync(TransferSql(Guid.NewGuid(), a, b, main, await Sql<Guid>($"SELECT {CT.CreatedBy} FROM {CT.Table} WHERE {CT.Id} = '{IdOf(first)}'"), "retry-key-0001")));
    }

    [PostgresFact]
    public async Task Parallel_creates_with_one_key_produce_exactly_one_transfer()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var cookie = await AsMember(Teller);
        var body = Tb(a, b, "parallel-key-01", 10m);
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Send(HttpMethod.Post, T, body, cookie))));
        Assert.All(answers, r => Assert.True(r.Status is HttpStatusCode.Created or HttpStatusCode.OK, $"{(int)r.Status} {r.Body}"));
        Assert.Equal(1, answers.Count(r => r.Status == HttpStatusCode.Created));
        Assert.Single(answers.Select(IdOf).Distinct());
        Assert.All(answers.Where(r => r.Status == HttpStatusCode.OK), r => Assert.True(r.Json.GetProperty("replayed").GetBoolean()));
        Assert.Equal((1L, 1L, 1L), (await Rows(CT.Table), await Rows(TE.Table), await Events(CashTransferAuditEvents.Created)));
        var mixed = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(() => Send(HttpMethod.Post, T, Tb(a, b, "parallel-key-02", i + 1m), cookie))));
        Assert.Equal(1, mixed.Count(r => r.Status == HttpStatusCode.Created));
        Assert.All(mixed.Where(r => r.Status != HttpStatusCode.Created), r => Assert.Equal((HttpStatusCode.Conflict, "idempotency_key_reused"), Refusal(r)));
        Assert.Equal(2L, await Rows(CT.Table));
    }
}

public class CashTransferConcurrencyTests : CashTransferTestBase
{
    private async Task<(string Cookie, Guid A, Guid B)> Fixture()
    {
        await StartV();
        var main = await MainBranch();
        return (await AsMember(Teller), await Box("c1", main, "1101"), await Box("c2", main, "1102"));
    }

    private static void OneWinner(ApiResponse[] answers, params string[] refusals)
    {
        Assert.Equal(1, answers.Count(r => r.Status == HttpStatusCode.OK));
        Assert.All(answers.Where(r => r.Status != HttpStatusCode.OK), r => Assert.Contains($"{(int)r.Status}:{r.Error}", refusals));
    }

    [PostgresFact]
    public async Task Parallel_submits_of_one_revision_submit_once_and_parallel_cancellations_cancel_once_with_no_way_back_to_draft()
    {
        var (cookie, a, b) = await Fixture();
        var id = IdOf(await PostT(cookie, Tb(a, b, "race-submit-01")));
        OneWinner(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => ActT(cookie, id, "submit", 1)))), "412:revision_conflict");
        Assert.Equal(((short)2, 2L, 2L, 1L), (await TStatus(id), await TRevision(id), await Rows(TE.Table, $"{TE.TransferId} = '{id}'"), await Events(CashTransferAuditEvents.Submitted)));
        // cancellations race each other and requests for a withdrawal, which has no route: exactly one cancellation wins and nothing else is written
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => i % 2 == 0 ? ActT(cookie, id, "withdraw", 2) : ActT(cookie, id, "cancel", 2, new { reason = $"race {i}" }))));
        Assert.All(answers.Where((_, i) => i % 2 == 0), r => Assert.True(NoRoute(r), $"{(int)r.Status} {r.Body}"));
        OneWinner([.. answers.Where((_, i) => i % 2 == 1)], "412:revision_conflict");
        Assert.Equal(((short)5, 3L, 3L, 1L), (await TStatus(id), await TRevision(id), await Rows(TE.Table, $"{TE.TransferId} = '{id}'"), await Events(CashTransferAuditEvents.Cancelled)));
    }

    [PostgresFact]
    public async Task An_edit_racing_a_submit_or_a_cancel_is_decided_once_and_a_submitted_transfer_keeps_the_submitted_amount()
    {
        var (cookie, a, b) = await Fixture();
        var id = IdOf(await PostT(cookie, Tb(a, b, "race-edit-0001", 10m)));
        object Edit(int i) => new { transferDate = "2026-03-10", amount = 20m + i };
        var answers = await Task.WhenAll(Enumerable.Range(0, 9).Select(i => Task.Run(() => (i % 3) switch { 0 => PutT(cookie, id, 1, Edit(i)), 1 => ActT(cookie, id, "submit", 1), _ => ActT(cookie, id, "cancel", 1, new { reason = "race" }) })));
        OneWinner(answers, "412:revision_conflict");
        Assert.Equal((2L, 2L), (await TRevision(id), await Rows(TE.Table, $"{TE.TransferId} = '{id}'")));
        var winner = answers.Single(r => r.Status == HttpStatusCode.OK);
        Assert.Equal(winner.Json.GetProperty("amount").GetDecimal(), await Sql<decimal>($"SELECT {CT.Amount} FROM {CT.Table} WHERE {CT.Id} = '{id}'"));
    }
}

public class CashTransferAccessTests : CashTransferTestBase
{
    [PostgresFact]
    public async Task A_branch_scoped_user_sees_and_changes_only_the_transfers_of_that_branch_and_needs_the_branch_of_both_accounts()
    {
        await StartV();
        var a = await MainBranch(); var b = (await Make("B2")).Id;
        var a1 = await Box("ca1", a, "1101"); var a2 = await Box("ca2", a, "1102"); var b1 = await Box("cb1", b, "1103"); var b2 = await Box("cb2", b, "1104");
        var wide = await AsMember(Teller);
        var inA = IdOf(await PostT(wide, Tb(a1, a2, "branch-key-a001")));
        var inB = IdOf(await PostT(wide, Tb(b1, b2, "branch-key-b001")));

        var cookie = await AsMember(Teller, ScopeKind.Branch, a);
        var list = await Send(HttpMethod.Get, T, cookie: cookie);
        Assert.Equal([inA], list.Json.GetProperty("transfers").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToArray());
        Assert.Equal(0, (await Send(HttpMethod.Get, $"{T}?branchId={b}", cookie: cookie)).Json.GetProperty("transfers").GetArrayLength());   // a filter never widens the scope
        Assert.Equal(HttpStatusCode.OK, (await ReadT(cookie, inA)).Status);
        var other = await ReadT(cookie, inB); var unknown = await ReadT(cookie, Guid.NewGuid());
        Assert.Equal((HttpStatusCode.NotFound, "cash_transfer_not_found"), Refusal(other));
        Assert.Equal(Refusal(other), Refusal(unknown));                                                        // no probing of other branches
        Assert.Equal(Refusal(unknown), Refusal(await PutT(cookie, inB, 1, new { transferDate = "2026-03-10", amount = 9m })));
        foreach (var action in new[] { "submit", "cancel" }) Assert.Equal(Refusal(unknown), Refusal(await ActT(cookie, inB, action, 1, new { reason = "x" })));
        Assert.Equal((1L, (short)1), (await TRevision(inB), await TStatus(inB)));
        // an account of a branch the caller does not hold answers exactly like an unknown account, on either side and before the two branches are compared (nothing reveals where it is)
        var foreignTo = await PostT(cookie, Tb(a1, b1, "branch-key-b002"), HttpStatusCode.BadRequest);
        var missingTo = await PostT(cookie, Tb(a1, Guid.NewGuid(), "branch-key-b003"), HttpStatusCode.BadRequest);
        Assert.Equal("cash_account_not_found", FieldCode(foreignTo, "toAccountId"));
        Assert.Equal(foreignTo.Body, missingTo.Body);
        var foreignFrom = await PostT(cookie, Tb(b1, a1, "branch-key-b004"), HttpStatusCode.BadRequest);
        var missingFrom = await PostT(cookie, Tb(Guid.NewGuid(), a1, "branch-key-b005"), HttpStatusCode.BadRequest);
        Assert.Equal("cash_account_not_found", FieldCode(foreignFrom, "fromAccountId"));
        Assert.Equal(foreignFrom.Body, missingFrom.Body);
        Assert.Equal(2L, await Rows(CT.Table));
        // the same grant works on its own branch; a caller who holds BOTH branches may not move money across them (Q7), and a caller who holds one branch cannot use an account of the other
        Assert.Equal(HttpStatusCode.OK, (await PutT(cookie, inA, 1, new { transferDate = "2026-03-10", amount = 9m })).Status);
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, inA, "submit", 2)).Status);
        Assert.Equal(HttpStatusCode.Created, (await PostT(cookie, Tb(a2, a1, "branch-key-a002"))).Status);
        Assert.Equal("branch_mismatch", FieldCode(await PostT(wide, Tb(a1, b1, "branch-key-w001"), HttpStatusCode.BadRequest), "toAccountId"));
    }

    [PostgresFact]
    public async Task The_permissions_are_separate_and_a_member_without_one_is_forbidden_before_anything_is_looked_up()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var all = await AsMember(Teller);
        var id = IdOf(await PostT(all, Tb(a, b, "perm-key-00001")));
        object edit = new { transferDate = "2026-03-10", amount = 2m };
        var create = Tb(a, b, "perm-key-00002");
        const string View = PermissionCatalog.Codes.CashTransfersView;

        async Task Forbidden(string cookie, bool get = false, bool post = false, bool put = false, bool submit = false, bool cancel = false)
        {
            if (get) { Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, T, cookie: cookie)).Status); Assert.Equal(HttpStatusCode.Forbidden, (await ReadT(cookie, id)).Status); Assert.Equal(HttpStatusCode.Forbidden, (await ReadT(cookie, Guid.NewGuid())).Status); }
            if (post) Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Post, T, create, cookie)));
            if (put) { Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await PutT(cookie, id, 1, edit))); Assert.Equal(HttpStatusCode.Forbidden, (await PutT(cookie, Guid.NewGuid(), 1, edit)).Status); }
            if (submit) Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await ActT(cookie, id, "submit", 1)));
            if (cancel) Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await ActT(cookie, id, "cancel", 1, new { reason = "x" })));
        }
        await Forbidden(await AsMember([PermissionCatalog.Codes.WarehousesView]), get: true, post: true, put: true, submit: true, cancel: true);
        await Forbidden(await AsMember(Manage), get: true, post: true, put: true, submit: true, cancel: true);    // managing cash ACCOUNTS grants nothing on transfers
        await Forbidden(await AsMember(Clerk), get: true, post: true, put: true, submit: true, cancel: true);     // nor do the VOUCHER permissions
        await Forbidden(await AsMember([View]), post: true, put: true, submit: true, cancel: true);
        await Forbidden(await AsMember([View, PermissionCatalog.Codes.CashTransfersCreate]), put: true, submit: true, cancel: true);
        await Forbidden(await AsMember([View, PermissionCatalog.Codes.CashTransfersUpdate]), post: true, submit: true, cancel: true);
        await Forbidden(await AsMember([View, PermissionCatalog.Codes.CashTransfersSubmit]), post: true, put: true, cancel: true);
        await Forbidden(await AsMember([View, PermissionCatalog.Codes.CashTransfersCancel]), post: true, put: true, submit: true);
        Assert.Equal((1L, 1L, (short)1), (await Rows(CT.Table), await TRevision(id), await TStatus(id)));

        Assert.Equal(HttpStatusCode.Created, (await Send(HttpMethod.Post, T, create, await AsMember([PermissionCatalog.Codes.CashTransfersCreate]))).Status);   // create needs no view
        Assert.Equal(HttpStatusCode.OK, (await PutT(await AsMember([View, PermissionCatalog.Codes.CashTransfersUpdate]), id, 1, edit)).Status);
        var submitter = await AsMember([View, PermissionCatalog.Codes.CashTransfersSubmit]);
        Assert.Equal(HttpStatusCode.OK, (await ActT(submitter, id, "submit", 2)).Status);
        Assert.True(NoRoute(await ActT(submitter, id, "withdraw", 3)));
        Assert.Equal(HttpStatusCode.OK, (await ActT(await AsMember([View, PermissionCatalog.Codes.CashTransfersCancel]), id, "cancel", 3, new { reason = "x" })).Status);
    }

    [PostgresFact]
    public async Task A_replayed_create_answers_only_the_identifiers_to_a_caller_who_may_not_view_the_transfer()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var creator = await AsMember([PermissionCatalog.Codes.CashTransfersCreate]);
        var body = new { fromAccountId = a, toAccountId = b, transferDate = "2026-03-10", amount = 12m, reference = "secret", note = "private", idempotencyKey = "redact-key-001" };
        var first = await PostT(creator, body);
        var replay = await PostT(creator, body, HttpStatusCode.OK);
        Assert.Equal((IdOf(first), true, 0m, 0), (IdOf(replay), replay.Json.GetProperty("replayed").GetBoolean(), replay.Json.GetProperty("amount").GetDecimal(), replay.Json.GetProperty("events").GetArrayLength()));
        foreach (var hidden in new[] { "reference", "note", "submittedBy" }) Assert.Equal(System.Text.Json.JsonValueKind.Null, replay.Json.GetProperty(hidden).ValueKind);
        Assert.DoesNotContain("secret", replay.Body); Assert.DoesNotContain("private", replay.Body);
    }

    [PostgresFact]
    public async Task Another_company_never_sees_the_transfers_and_nothing_is_visible_without_a_selected_company()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var holder = await Holder(Teller);
        var id = IdOf(await PostT(await SignIn(holder), Tb(a, b, "company-key-01")));
        var foreign = await ReadyCompany();
        var resolver = SinglePrincipalResolver(foreign);
        var service = new CashTransferService(resolver, new CompanyAuditedTransactions(resolver, Audit, Clock), Clock);
        Assert.Empty(await service.ListAsync(foreign.Id, new CashTransferFilter()));
        Assert.Null(await service.GetAsync(foreign.Id, id));
        var submit = await service.SubmitAsync(holder.Id, foreign.Id, id, 1);
        Assert.Equal((ConfigStatus.NotFound, "cash_transfer_not_found"), (submit.Status, submit.Code));
        var cross = await service.CreateAsync(holder.Id, foreign.Id, new CashTransferInput(a, b, new DateOnly(2026, 3, 10), 1m, null, null, "company-key-02"));
        Assert.False(cross.IsOk);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CT.Table}", foreign));
        var none = await SignIn(await Holder(Teller), selectCompany: false);
        Assert.Equal((HttpStatusCode.Conflict, "company_not_selected"), Refusal(await Send(HttpMethod.Get, T, cookie: none)));
        Assert.Equal((HttpStatusCode.Conflict, "company_not_selected"), Refusal(await Send(HttpMethod.Post, T, Tb(a, b, "company-key-03"), none)));
        Assert.Equal(1L, await Rows(CT.Table));
    }
}

/// <summary>What PostgreSQL itself refuses, by direct SQL as the owner of the disposable database (the application is not involved): the state machine, the immutability, the append-only history and the freeze of the cash accounts.</summary>
public class CashTransferGuardTests : CashTransferTestBase
{
    private Guid main, boxA, boxB, by;

    private async Task<Guid> Draft(string key)
    {
        var id = Guid.NewGuid();
        Assert.Equal("", await SqlErrorAsync($"{TransferSql(id, boxA, boxB, main, by, key)}; {TEventSql(id, 1, null, 1, 1)}"));
        return id;
    }
    private async Task<Guid> Submitted(string key)
    {
        var id = await Draft(key);
        Assert.Equal("", await SqlErrorAsync($"{TMoveSql(id, 2, by.ToString())}; {TEventSql(id, 3, 1, 2, 2)}"));
        return id;
    }
    private async Task Setup()
    {
        await StartV();
        main = await MainBranch(); boxA = await Box("c1", main, "1101"); boxB = await Box("c2", main, "1102"); by = Guid.NewGuid();
    }

    [PostgresFact]
    public async Task PostgreSQL_admits_only_the_transitions_of_the_slice_and_refuses_approval_rejection_and_every_other_state()
    {
        await Setup();
        var draft = await Draft("guard-key-0001"); var submitted = await Submitted("guard-key-0002");
        var cancelled = await Draft("guard-key-0003");
        Assert.Equal("", await SqlErrorAsync($"{TMoveSql(cancelled, 5)}; {TEventSql(cancelled, 5, 1, 5, 2)}"));
        const string Illegal = "illegal cash transfer status transition";
        foreach (var later in new short[] { 3, 4, 6, 7, 8, 9, 10 })   // approved, rejected and anything a later slice may add
        {
            Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(draft, later)));
            Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(submitted, later, by.ToString())));
            Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(cancelled, later)));
        }
        Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(submitted, 2, by.ToString())));                      // not submitted twice
        Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(submitted, 1)));                                     // submitted -> draft (a withdrawal) is not in the approved state machine
        Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(submitted, 1, by.ToString())));
        foreach (var (kind, from, to) in new (short, short?, short)[] { (4, 2, 1), (2, 1, 1), (2, 2, 1), (1, null, 1) }) Assert.Equal(Illegal, await SqlErrorAsync($"{TMoveSql(submitted, 1)}; {TEventSql(submitted, kind, from, to, 3)}"));
        foreach (var back in new short[] { 1, 2, 5 }) Assert.Equal(Illegal, await SqlErrorAsync(TMoveSql(cancelled, back, back == 2 ? by.ToString() : null)));   // cancelled is final
        // the insert: a transfer starts as a draft at revision 1, without a submitter, edited by its creator
        Assert.Equal("a cash transfer is created as a draft", await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "guard-key-0010", status: 2, submittedBy: by.ToString())));
        Assert.Equal("a cash transfer is created as a draft", await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "guard-key-0011", status: 3)));
        Assert.Equal("a cash transfer is created at revision 1", await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "guard-key-0012", revision: 2)));
        Assert.Equal("a draft has no submitter", await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "guard-key-0013", submittedBy: by.ToString())));
        Assert.Equal("the creator is the first editor of a cash transfer", await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "guard-key-0014", updatedBy: Guid.NewGuid())));
        Assert.Contains("violates check constraint", await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "guard-key-0015", amount: "0")));
        Assert.Contains("violates check constraint", await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "guard-key-0016", amount: "-1")));
        // the revision advances by exactly one; the submitter rules
        Assert.Equal("revision must advance by one", await SqlErrorAsync($"UPDATE {CT.Table} SET {CT.Status} = 2, {CT.SubmittedBy} = '{by}' WHERE {CT.Id} = '{draft}'"));
        Assert.Equal("revision must advance by one", await SqlErrorAsync($"UPDATE {CT.Table} SET {CT.Status} = 2, {CT.SubmittedBy} = '{by}', {CT.Revision} = {CT.Revision} + 2 WHERE {CT.Id} = '{draft}'"));
        Assert.Equal("a submitted cash transfer names its submitter", await SqlErrorAsync(TMoveSql(draft, 2)));
        Assert.Equal("a draft has no submitter", await SqlErrorAsync($"UPDATE {CT.Table} SET {CT.SubmittedBy} = '{by}', {CT.Note} = 'x', {CT.Revision} = {CT.Revision} + 1 WHERE {CT.Id} = '{draft}'"));
        Assert.Equal("cancellation keeps the submitter record", await SqlErrorAsync(TMoveSql(submitted, 5)));
        // a status change edits nothing; a submitted transfer is not edited at all
        foreach (var edit in new[] { $", {CT.TransferDate} = '2026-04-01'", $", {CT.Amount} = 5", $", {CT.Reference} = 'x'", $", {CT.Note} = 'x'", $", {CT.UpdatedBy} = gen_random_uuid()" })
            Assert.Equal("a status change does not edit the cash transfer", await SqlErrorAsync(TMoveSql(draft, 2, by.ToString(), edit)));
        Assert.Equal(Illegal, await SqlErrorAsync($"UPDATE {CT.Table} SET {CT.Note} = 'x', {CT.Revision} = {CT.Revision} + 1 WHERE {CT.Id} = '{submitted}'"));
        Assert.Equal(((short)1, 1L, (short)2, 2L, (short)5, 2L), (await TStatus(draft), await TRevision(draft), await TStatus(submitted), await TRevision(submitted), await TStatus(cancelled), await TRevision(cancelled)));
    }

    [PostgresFact]
    public async Task The_identity_of_a_transfer_is_immutable_and_transfers_and_events_are_never_removed_or_rewritten()
    {
        await Setup();
        var other = await Box("c3", main, "1103"); var b2 = (await Make("B2")).Id;
        var id = await Draft("identity-key-01");
        foreach (var change in new[] { $"{CT.Id} = gen_random_uuid()", $"{CT.FromAccountId} = '{other}'", $"{CT.ToAccountId} = '{other}'", $"{CT.BranchId} = '{b2}'", $"{CT.Currency} = 'USD'", $"{CT.CreatedBy} = gen_random_uuid()",
                     $"{CT.CreatedAtUtc} = now() - interval '1 day'", $"{CT.IdempotencyKey} = 'another-key-01'", $"{CT.PayloadHash} = '{new string('b', 64)}'" })
            Assert.Equal("the identity of a cash transfer is immutable", await SqlErrorAsync($"UPDATE {CT.Table} SET {change}, {CT.Revision} = {CT.Revision} + 1 WHERE {CT.Id} = '{id}'"));
        Assert.Equal("cash transfers are never removed", await SqlErrorAsync($"DELETE FROM {CT.Table} WHERE {CT.Id} = '{id}'"));
        Assert.Contains(await SqlErrorAsync($"TRUNCATE {CT.Table} CASCADE"), new[] { "cash transfers are never removed", "cash transfer events are append-only" });
        Assert.NotEqual("", await SqlErrorAsync($"TRUNCATE {CT.Table}"));
        foreach (var statement in new[] { $"UPDATE {TE.Table} SET {TE.Reason} = 'rewritten'", $"UPDATE {TE.Table} SET {TE.ActorUserId} = gen_random_uuid()", $"DELETE FROM {TE.Table}", $"TRUNCATE {TE.Table}" })
            Assert.Equal("cash transfer events are append-only", await SqlErrorAsync(statement));
        Assert.Equal((1L, 1L, 10m), (await Rows(CT.Table), await Rows(TE.Table), await Sql<decimal>($"SELECT {CT.Amount} FROM {CT.Table}")));
    }

    [PostgresFact]
    public async Task The_history_is_complete_cannot_be_forged_and_a_cancellation_carries_its_reason_and_starts_where_the_previous_event_ended()
    {
        await Setup();
        var draft = await Draft("event-key-0001"); var submitted = await Submitted("event-key-0002");
        const string NoEvent = "every revision of a cash transfer has its history event";
        Assert.Equal(NoEvent, await SqlErrorAsync(TransferSql(Guid.NewGuid(), boxA, boxB, main, by, "event-key-0003")));
        Assert.Equal(NoEvent, await SqlErrorAsync(TMoveSql(draft, 2, by.ToString())));
        Assert.Equal(NoEvent, await SqlErrorAsync(TMoveSql(submitted, 5, by.ToString())));
        const string Current = "a cash transfer event must carry the current revision and status of its transfer";
        Assert.Equal(Current, await SqlErrorAsync(TEventSql(draft, 3, 1, 2, 2)));                               // a future submit
        Assert.Equal(Current, await SqlErrorAsync(TEventSql(submitted, 5, 2, 5, 3)));                           // a cancellation that did not happen
        Assert.Equal(Current, await SqlErrorAsync(TEventSql(Guid.NewGuid(), 1, null, 1, 1)));                   // no such transfer
        Assert.Contains("duplicate key", await SqlErrorAsync(TEventSql(submitted, 3, 1, 2, 2)));
        Assert.Equal("the first event of a cash transfer is its creation", await SqlErrorAsync(TEventSql(draft, 2, 1, 1, 1)));
        foreach (var (kind, from, to) in new (short, short?, short)[] { (6, 2, 3), (7, 2, 4), (8, 3, 3), (9, 3, 5), (3, 2, 2), (5, 5, 5), (1, 1, 1), (4, 1, 1), (4, 2, 1), (2, 2, 1) })
            Assert.Equal("unknown cash transfer event", await SqlErrorAsync(TEventSql(submitted, kind, from, to, 2)));
        const string NoReason = "a cancellation event carries its reason";
        foreach (var reason in new[] { "NULL", "''", "'   '", "E'\\t \\n'" })
        {
            Assert.Equal(NoReason, await SqlErrorAsync($"{TMoveSql(draft, 5)}; {TEventSql(draft, 5, 1, 5, 2, reason)}"));
            Assert.Equal(NoReason, await SqlErrorAsync($"{TMoveSql(submitted, 5, by.ToString())}; {TEventSql(submitted, 5, 2, 5, 3, reason)}"));
        }
        const string WrongStart = "a cash transfer event starts at the status its transfer had before the change";
        Assert.Equal(WrongStart, await SqlErrorAsync($"{TMoveSql(submitted, 5, by.ToString())}; {TEventSql(submitted, 5, 1, 5, 3)}"));
        Assert.Equal(WrongStart, await SqlErrorAsync($"{TMoveSql(draft, 5)}; {TEventSql(draft, 5, 2, 5, 2)}"));
        Assert.Equal(Current, await SqlErrorAsync($"{TMoveSql(draft, 2, by.ToString())}; {TEventSql(draft, 2, 1, 1, 2)}"));   // a submission is not recorded as an edit
        // a proper edit by SQL, then the true cancellations
        Assert.Equal("", await SqlErrorAsync($"UPDATE {CT.Table} SET {CT.Note} = 'edited', {CT.Revision} = {CT.Revision} + 1 WHERE {CT.Id} = '{draft}'; {TEventSql(draft, 2, 1, 1, 2)}"));
        Assert.Equal("", await SqlErrorAsync($"{TMoveSql(submitted, 5, by.ToString())}; {TEventSql(submitted, 5, 2, 5, 3, "'duplicate of T-9'")}"));
        Assert.Equal("", await SqlErrorAsync($"{TMoveSql(draft, 5)}; {TEventSql(draft, 5, 1, 5, 3, "'not needed'")}"));
        Assert.Equal(("duplicate of T-9", "not needed"), (await Sql<string>($"SELECT {TE.Reason} FROM {TE.Table} WHERE {TE.TransferId} = '{submitted}' AND {TE.Kind} = 5"), await Sql<string>($"SELECT {TE.Reason} FROM {TE.Table} WHERE {TE.TransferId} = '{draft}' AND {TE.Kind} = 5")));
    }

    [PostgresFact]
    public async Task A_cash_account_is_frozen_once_a_transfer_names_it_as_source_or_target_and_is_not_deactivated_while_one_of_its_transfers_is_open()
    {
        await Setup();
        var b2 = (await Make("B2")).Id; var freeGl = await Gl("1109"); var freeGl2 = await Gl("1108");
        var manager = await AccountManager(); var teller = await AsMember(Teller);
        var glA = await Sql<Guid>($"SELECT {Ca.AccountId} FROM {Ca.Table} WHERE {Ca.Id} = '{boxA}'");
        var glB = await Sql<Guid>($"SELECT {Ca.AccountId} FROM {Ca.Table} WHERE {Ca.Id} = '{boxB}'");
        object Account(string code, Guid branch, Guid gl, string en = "Cash") => new { kind = "cashbox", code, nameAr = "الصندوق", nameEn = en, branchId = branch, accountId = gl };
        // before any transfer: the binding may still change (and is changed back)
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"{Base}/{boxB}", Account("C2", main, freeGl2), manager, ifMatch: "\"1\"")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"{Base}/{boxB}", Account("C2", main, glB), manager, ifMatch: "\"2\"")).Status);

        var first = IdOf(await PostT(teller, Tb(boxA, boxB, "freeze-key-0001")));
        var second = IdOf(await PostT(teller, Tb(boxB, boxA, "freeze-key-0002")));
        Assert.Equal(HttpStatusCode.OK, (await ActT(teller, second, "submit", 1)).Status);
        // the TARGET of a transfer is frozen exactly like its source
        foreach (var (box, code, gl, rev) in new[] { (boxA, "C1", glA, 1), (boxB, "C2", glB, 3) })
        {
            var other = box == boxA ? freeGl : freeGl2;
            Assert.Equal((HttpStatusCode.Conflict, "binding_frozen"), Refusal(await Send(HttpMethod.Put, $"{Base}/{box}", Account(code, main, other), manager, ifMatch: $"\"{rev}\"")));
            Assert.Equal((HttpStatusCode.Conflict, "binding_frozen"), Refusal(await Send(HttpMethod.Put, $"{Base}/{box}", Account(code, b2, gl), manager, ifMatch: $"\"{rev}\"")));
            Assert.Equal((HttpStatusCode.Conflict, "cash_account_has_open_documents"), Refusal(await Send(HttpMethod.Post, $"{Base}/{box}/deactivate", new { }, manager, ifMatch: $"\"{rev}\"")));
        }
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"{Base}/{boxB}", Account("C2", main, glB, "Renamed"), manager, ifMatch: "\"3\"")).Status);   // what is not the binding still changes
        string Change(Guid box, string set) => $"UPDATE {Ca.Table} SET {set}, {Ca.Revision} = {Ca.Revision} + 1 WHERE {Ca.Id} = '{box}'";
        foreach (var box in new[] { boxA, boxB })
        {
            Assert.Equal("cash_account_binding_frozen", await SqlErrorAsync(Change(box, $"{Ca.AccountId} = '{freeGl}'")));
            Assert.Equal("cash_account_binding_frozen", await SqlErrorAsync(Change(box, $"{Ca.BranchId} = '{b2}'")));
            Assert.Equal("cash_account_has_open_documents", await SqlErrorAsync(Change(box, $"{Ca.IsActive} = false")));
        }
        // one open transfer is enough; once every transfer is cancelled the accounts may be deactivated, and the binding stays frozen for good
        Assert.Equal(HttpStatusCode.OK, (await ActT(teller, first, "cancel", 1, new { reason = "x" })).Status);
        Assert.Equal((HttpStatusCode.Conflict, "cash_account_has_open_documents"), Refusal(await Send(HttpMethod.Post, $"{Base}/{boxA}/deactivate", new { }, manager, ifMatch: "\"1\"")));
        Assert.Equal(HttpStatusCode.OK, (await ActT(teller, second, "cancel", 2, new { reason = "x" })).Status);
        Assert.Equal("cash_account_binding_frozen", await SqlErrorAsync(Change(boxA, $"{Ca.AccountId} = '{freeGl}'")));
        Assert.Equal("cash_account_binding_frozen", await SqlErrorAsync(Change(boxB, $"{Ca.BranchId} = '{b2}'")));
        Assert.Equal((HttpStatusCode.Conflict, "binding_frozen"), Refusal(await Send(HttpMethod.Put, $"{Base}/{boxA}", Account("C1", main, freeGl, "Renamed"), manager, ifMatch: "\"1\"")));
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, $"{Base}/{boxA}/deactivate", new { }, manager, ifMatch: "\"1\"")).Status);
        Assert.Equal("cash_account_inactive", FieldCode(await PostT(teller, Tb(boxA, boxB, "freeze-key-0003"), HttpStatusCode.BadRequest), "fromAccountId"));
        Assert.Equal((glA, main, false), (await Sql<Guid>($"SELECT {Ca.AccountId} FROM {Ca.Table} WHERE {Ca.Id} = '{boxA}'"), await Sql<Guid>($"SELECT {Ca.BranchId} FROM {Ca.Table} WHERE {Ca.Id} = '{boxA}'"), await Sql<bool>($"SELECT {Ca.IsActive} FROM {Ca.Table} WHERE {Ca.Id} = '{boxA}'")));
    }
}

/// <summary>D-214: the whole life of a transfer in this slice leaves NO row in any journal, ledger, numbering or other table: only the two transfer tables and the business audit stream change.</summary>
public class CashTransferFootprintTests : CashTransferTestBase
{
    private const string Counts =
        "SELECT COALESCE(string_agg(c.oid::regclass::text || '=' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %s', c.oid::regclass), false, true, '')))[1]::text, ';' ORDER BY c.oid::regclass::text), '') " +
        "FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE c.relkind IN ('r', 'p') AND s.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')";
    private const string Fingerprints =
        "SELECT COALESCE(string_agg(c.oid::regclass::text || '=' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*)::text || '':'' || COALESCE(md5(string_agg(md5(x::text), '''' ORDER BY md5(x::text))), ''-'') AS n FROM %s x', c.oid::regclass), false, true, '')))[1]::text, ';' ORDER BY c.oid::regclass::text), '') " +
        "FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE c.relkind IN ('r', 'p') AND s.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')";

    private static Dictionary<string, long> Parse(string counts) => counts.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=')).ToDictionary(p => p[0].Split('.')[^1].Trim('"'), p => long.Parse(p[1]));
    private async Task<Dictionary<string, long>> CompanyCounts() => Parse(await Sql<string>(Counts));
    private async Task<Dictionary<string, long>> SystemCounts()
    {
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand(Counts, conn);
        return Parse((string)(await q.ExecuteScalarAsync())!);
    }
    private static Dictionary<string, long> Changed(Dictionary<string, long> before, Dictionary<string, long> after) =>
        after.Where(kv => before.GetValueOrDefault(kv.Key, -1) != kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value - before.GetValueOrDefault(kv.Key));
    private async Task<Dictionary<string, string>> CompanyContent() =>
        (await Sql<string>(Fingerprints)).Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=')).ToDictionary(p => p[0].Split('.')[^1].Trim('"'), p => p[1]);

    [PostgresFact]
    public async Task The_whole_life_of_a_transfer_writes_only_transfer_rows_and_audit_events_and_no_journal_ledger_balance_or_number_row()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var cookie = await AsMember(Teller);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, T, cookie: cookie)).Status);
        var company = await CompanyCounts(); var system = await SystemCounts(); var content = await CompanyContent();
        Assert.True(company.Count > 60, $"only {company.Count} company tables were counted");
        Assert.Equal(company.Keys.Order(), content.Keys.Order());
        string[] ledger = [CompanySchema.JournalEntry.Table, CompanySchema.JournalLine.Table, CompanySchema.JournalAllocation.Table, CompanySchema.JournalEvent.Table, CompanySchema.NumberIssue.Table, CompanySchema.NumberCounter.Table, CompanySchema.NumberingRule.Table];
        Assert.All(ledger, t => Assert.True(company.ContainsKey(t), t));
        string[] own = [CT.Table, TE.Table, CompanySchema.BusinessAudit.Table];

        // t1: created, edited, submitted and left submitted; t2: created, replayed, submitted and cancelled; t3: a draft cancelled; refused requests in between
        var t1 = IdOf(await PostT(cookie, new { fromAccountId = a, toAccountId = b, transferDate = "2026-03-10", amount = 100m, reference = "T-1", idempotencyKey = "footprint-key-1" }));
        Assert.Equal(HttpStatusCode.OK, (await PutT(cookie, t1, 1, new { transferDate = "2026-03-11", amount = 120m })).Status);
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, t1, "submit", 2)).Status);
        var body2 = Tb(b, a, "footprint-key-2", 40m);
        var t2 = IdOf(await PostT(cookie, body2));
        Assert.Equal(t2, IdOf(await PostT(cookie, body2, HttpStatusCode.OK)));
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, t2, "submit", 1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, t2, "cancel", 2, new { reason = "wrong amount" })).Status);
        var t3 = IdOf(await PostT(cookie, Tb(a, b, "footprint-key-3")));
        Assert.Equal(HttpStatusCode.OK, (await ActT(cookie, t3, "cancel", 1, new { reason = "not needed" })).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await ActT(cookie, t1, "cancel", 1, new { reason = "stale" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, T, Tb(a, b, "footprint-key-4", 0m), cookie)).Status);

        var changed = Changed(company, await CompanyCounts());
        // 3 transfers; events 3 + 3 + 2; one audit event per history event
        Assert.Equal(new Dictionary<string, long> { [CT.Table] = 3, [TE.Table] = 8, [CompanySchema.BusinessAudit.Table] = 8 }.OrderBy(kv => kv.Key), changed.OrderBy(kv => kv.Key));
        var after = await CompanyCounts();
        Assert.All(ledger, t => Assert.Equal(company[t], after[t]));
        Assert.Equal((0L, 0L), (after[CompanySchema.JournalEntry.Table], after[CompanySchema.NumberIssue.Table]));
        Assert.Empty(Changed(system, await SystemCounts()));
        // the two cash account rows are untouched (no balance, no counter, no revision change): a transfer moves no money
        Assert.Equal((1L, 1L), (await Sql<long>($"SELECT {Ca.Revision} FROM {Ca.Table} WHERE {Ca.Id} = '{a}'"), await Sql<long>($"SELECT {Ca.Revision} FROM {Ca.Table} WHERE {Ca.Id} = '{b}'")));
        var contentAfter = await CompanyContent();
        Assert.All(ledger, t => Assert.Equal(content[t], contentAfter[t]));
        Assert.Empty(contentAfter.Where(kv => !own.Contains(kv.Key) && content.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => kv.Key));
        Assert.All(own, t => Assert.NotEqual(content[t], contentAfter[t]));
    }
}

/// <summary>The lesson of review M1 of PR 247, applied from the start: the guard that company migration 0041 puts on the cash account row decides on what it reads of the transfer table, which is race-free only at READ COMMITTED. Any other level is refused first.</summary>
public abstract class CashTransferIsolationTestBase : CashVoucherIsolationTestBase
{
    private int tseq;

    private async Task<(bool Active, Guid Gl, Guid Branch, long Revision)> State(Guid box) => (await Sql<bool>($"SELECT {Ca.IsActive} FROM {Ca.Table} WHERE {Ca.Id} = '{box}'"),
        await Sql<Guid>($"SELECT {Ca.AccountId} FROM {Ca.Table} WHERE {Ca.Id} = '{box}'"), await Sql<Guid>($"SELECT {Ca.BranchId} FROM {Ca.Table} WHERE {Ca.Id} = '{box}'"), await Sql<long>($"SELECT {Ca.Revision} FROM {Ca.Table} WHERE {Ca.Id} = '{box}'"));

    /// <summary>
    /// The interleaving of the review of PR 247, for transfers: a transaction takes its snapshot, a complete draft transfer between two accounts commits beside it, then the transaction deactivates, re-binds or moves one of the two (the
    /// SOURCE or the TARGET). Refused at every level other than READ COMMITTED, with or without a concurrent writer; decided by the rules of the account at READ COMMITTED. The other direction (a transfer written from a snapshot that
    /// predates a committed deactivation) holds at every level by the row lock, and is pinned too.
    /// </summary>
    protected async Task AccountChangesAreRefusedAboveReadCommitted(string cs)
    {
        var main = await MainBranch(); var b2 = (await Make("B2")).Id; var by = Guid.NewGuid();
        async Task<(Guid A, Guid B, Guid OwnGl, Guid FreeGl)> NewPair()
        {
            var n = Interlocked.Increment(ref tseq);
            var a = await Box($"ta{n}", main, $"15{n:00}"); var b = await Box($"tb{n}", main, $"16{n:00}");
            return (a, b, await Sql<Guid>($"SELECT {Ca.AccountId} FROM {Ca.Table} WHERE {Ca.Id} = '{a}'"), await Gl($"17{n:00}"));
        }
        string Transfer(Guid a, Guid b, out Guid id) { id = Guid.NewGuid(); return $"{TSql.TransferSql(id, a, b, main, by, $"iso-tkey-{Interlocked.Increment(ref tseq):00000}")}; {TSql.TEventSql(id, 1, null, 1, 1)}"; }
        string[] Changes(Guid freeGl) => [$"{Ca.IsActive} = false", $"{Ca.AccountId} = '{freeGl}'", $"{Ca.BranchId} = '{b2}'", $"{Ca.NameEn} = 'Renamed'"];

        foreach (var level in new[] { "REPEATABLE READ", "SERIALIZABLE" })
        {
            for (var change = 0; change < 4; change++)
                foreach (var target in new[] { false, true })
                {
                    var p = await NewPair(); var box = target ? p.B : p.A;
                    Assert.Equal(("P0001", LevelRefusal), await At(cs, level, Change(box, Changes(p.FreeGl)[change]), Transfer(p.A, p.B, out var t)));
                    Assert.Equal((true, box == p.A ? p.OwnGl : await Sql<Guid>($"SELECT {Ca.AccountId} FROM {Ca.Table} WHERE {Ca.Id} = '{p.B}'"), main, 1L), await State(box));
                    Assert.Equal(1L, await Rows(CT.Table, $"{CT.Id} = '{t}' AND {CT.Status} = 1"));
                }
            var idle = await NewPair();
            foreach (var set in Changes(idle.FreeGl)) Assert.Equal(("P0001", LevelRefusal), await At(cs, level, Change(idle.A, set)));
            Assert.Equal((true, idle.OwnGl, main, 1L), await State(idle.A));
        }
        var u = await NewPair();
        Assert.Equal(("P0001", LevelRefusal), await At(cs, "READ UNCOMMITTED", Change(u.A, $"{Ca.NameEn} = 'Renamed'")));

        // READ COMMITTED (the level of the application): the same interleaving is decided by the rules, on the source and on the target
        var r1 = await NewPair();
        Assert.Equal(("P0001", "cash_account_has_open_documents"), await At(cs, "READ COMMITTED", Change(r1.B, $"{Ca.IsActive} = false"), Transfer(r1.A, r1.B, out _)));
        var r2 = await NewPair();
        Assert.Equal(("P0001", "cash_account_binding_frozen"), await At(cs, "READ COMMITTED", Change(r2.B, $"{Ca.AccountId} = '{r2.FreeGl}'"), Transfer(r2.A, r2.B, out _)));
        var r3 = await NewPair();
        Assert.Equal(("P0001", "cash_account_binding_frozen"), await At(cs, "READ COMMITTED", Change(r3.A, $"{Ca.BranchId} = '{b2}'"), Transfer(r3.A, r3.B, out _)));
        Assert.Equal((true, r1.OwnGl, main, 1L), await State(r1.A));
        Assert.Equal((true, r3.OwnGl, main, 1L), await State(r3.A));
        Assert.Equal((null, ""), await At(cs, "READ COMMITTED", Change(r3.B, $"{Ca.NameEn} = 'Renamed'"), Transfer(r3.A, r3.B, out _)));   // what is not frozen changes beside a committed transfer
        var free = await NewPair();
        Assert.Equal((null, ""), await At(cs, "READ COMMITTED", Change(free.A, $"{Ca.AccountId} = '{free.FreeGl}'")));
        Assert.Equal((null, ""), await At(cs, "READ COMMITTED", Change(free.A, $"{Ca.BranchId} = '{b2}'")));
        Assert.Equal((null, ""), await At(cs, "READ COMMITTED", Change(free.A, $"{Ca.IsActive} = false")));
        Assert.Equal((false, free.FreeGl, b2, 4L), await State(free.A));

        // THE OTHER DIRECTION: a transfer written by a transaction whose snapshot predates a committed deactivation of either account is never accepted (the rule at READ COMMITTED, a serialization failure at the snapshot levels)
        foreach (var level in new[] { "READ COMMITTED", "REPEATABLE READ", "SERIALIZABLE" })
            foreach (var target in new[] { false, true })
            {
                var d = await NewPair();
                var late = await At(cs, level, Transfer(d.A, d.B, out _), Change(target ? d.B : d.A, $"{Ca.IsActive} = false"));
                Assert.Equal(level == "READ COMMITTED" ? ("P0001", "cash_transfer_account_inactive") : ("40001", late.Message), late);
                Assert.Equal(0L, await Rows(CT.Table, $"{CT.FromAccountId} = '{d.A}'"));
            }
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CT.Table} t JOIN {Ca.Table} a ON a.{Ca.Id} IN (t.{CT.FromAccountId}, t.{CT.ToAccountId}) WHERE (t.{CT.Status} <> 5 AND NOT a.{Ca.IsActive}) OR a.{Ca.BranchId} <> t.{CT.BranchId}"));
    }
}

public class CashTransferIsolationLevelTests : CashTransferIsolationTestBase
{
    [PostgresFact]
    public async Task A_direct_change_of_a_cash_account_is_refused_at_repeatable_read_and_serializable_and_decided_by_the_transfer_rules_at_read_committed()
    {
        await StartV();
        await AccountChangesAreRefusedAboveReadCommitted(OwnerCs);
    }

    /// <summary>No service path writes a transfer or changes a cash account at another level: every one of them runs in <see cref="CompanyAuditedTransactions"/>, whose transaction is begun at READ COMMITTED explicitly, also when the sessions of the deployment default to another level.</summary>
    [PostgresFact]
    public async Task The_cash_services_write_transfers_and_change_accounts_at_read_committed_even_when_the_server_default_is_another_level()
    {
        await StartV();
        var main = await MainBranch(); var manager = await AccountManager();
        var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        var skewed = new CompanyDatabaseResolver(Configured(true), new Hasm.Infrastructure.Companies.CompanyRegistry(Options.BuildSystemConnectionString(admin: true)), Credentials, Clock, Logs.CreateLogger("Hasm.Company"), CompanyScripts)
        {
            ResolutionLifetime = TimeSpan.Zero, SchemaCheckLifetime = TimeSpan.Zero,
            ConnectionStringOverride = (db, _, _) => new NpgsqlConnectionStringBuilder(Options.BuildCompanyAdminConnectionString(db)) { Options = "-c default_transaction_isolation=serializable" }.ConnectionString,
        };
        await using (var conn = await skewed.OpenAsync(Company.Id, default))
        {
            await using (var d = new NpgsqlCommand("SELECT current_setting('default_transaction_isolation')", conn)) Assert.Equal("serializable", (string)(await d.ExecuteScalarAsync())!);
            await using var tx = await conn.BeginTransactionAsync();
            await using var cmd = new NpgsqlCommand("SELECT current_setting('transaction_isolation')", conn, tx);
            Assert.Equal("read committed", (string)(await cmd.ExecuteScalarAsync())!);
        }
        var transactions = new CompanyAuditedTransactions(skewed, Audit, Clock);
        var accounts = new CashAccountService(skewed, transactions, new EnvelopeEncryptor(Keys), new CashDocumentUsageProbe(), Clock);
        var transfers = new CashTransferService(skewed, transactions, Clock);
        var actor = Guid.NewGuid();
        var created = await transfers.CreateAsync(actor, Company.Id, new CashTransferInput(a, b, new DateOnly(2026, 3, 10), 10m, null, null, "skewed-key-0001"));
        Assert.True(created.IsOk, created.Code);
        Assert.True((await transfers.UpdateAsync(actor, Company.Id, created.Value!.Id, 1, new CashTransferInput(null, null, new DateOnly(2026, 3, 11), 12m, null, null, null))).IsOk);
        Assert.True((await transfers.SubmitAsync(actor, Company.Id, created.Value.Id, 2)).IsOk);
        // the merged account operations (each fires the guards): update (what is not frozen), the open-document refusal for the SOURCE and the TARGET, then the deactivation once the transfer is cancelled
        var glB = await Sql<Guid>($"SELECT {Ca.AccountId} FROM {Ca.Table} WHERE {Ca.Id} = '{b}'");
        var renamed = await accounts.UpdateAsync(actor, Company.Id, b, 1, new CashAccountInput("cashbox", "C2", "الصندوق", "Renamed", main, glB, null, null, null));
        Assert.True(renamed.IsOk, renamed.Code);
        foreach (var (box, rev) in new[] { (a, 1L), (b, 2L) })
        {
            var refused = await accounts.DeactivateAsync(actor, Company.Id, box, rev);
            Assert.Equal((ConfigStatus.Conflict, "cash_account_has_open_documents"), (refused.Status, refused.Code));
        }
        Assert.True((await transfers.CancelAsync(actor, Company.Id, created.Value.Id, 3, "skewed")).IsOk);
        Assert.True((await accounts.DeactivateAsync(actor, Company.Id, a, 1)).IsOk);
        Assert.True((await accounts.DeactivateAsync(actor, Company.Id, b, 2)).IsOk);
        Assert.Equal((false, false), (await Sql<bool>($"SELECT {Ca.IsActive} FROM {Ca.Table} WHERE {Ca.Id} = '{a}'"), await Sql<bool>($"SELECT {Ca.IsActive} FROM {Ca.Table} WHERE {Ca.Id} = '{b}'")));
    }
}

/// <summary>The same interleavings as the REAL per-company runtime role (role-capable disposable cluster only): the role holds UPDATE on the cash account table and may choose its isolation level; the guard refuses it.</summary>
public class CashTransferIsolationLevelRuntimeRoleTests : CashTransferIsolationTestBase
{
    protected override bool RolesRequired => true;

    [PostgresRoleFact]
    public async Task The_runtime_role_is_refused_a_change_of_a_cash_account_at_repeatable_read_and_serializable_and_makes_it_at_read_committed()
    {
        await StartV();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        await using (var rt = new NpgsqlConnection(cs))
        {
            await rt.OpenAsync();
            await using (var who = new NpgsqlCommand("SELECT current_user::text", rt)) Assert.Equal(role, (string)(await who.ExecuteScalarAsync())!);
            Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
            Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        }
        await AccountChangesAreRefusedAboveReadCommitted(cs);
    }
}

/// <summary>The REAL per-company runtime role (role-capable disposable cluster only): the service runs under it without a missing grant, and the role can neither rewrite nor remove a transfer or the history.</summary>
public class CashTransferRuntimeRoleTests : CashTransferTestBase
{
    protected override bool RolesRequired => true;

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_runs_the_whole_service_and_can_never_update_an_event_or_delete_or_truncate_anything()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("c1", main, "1101"); var b = await Box("c2", main, "1102");
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;

        var resolver = RealResolver();
        var service = new CashTransferService(resolver, new CompanyAuditedTransactions(resolver, Audit, Clock), Clock);
        var actor = Guid.NewGuid();
        var input = new CashTransferInput(a, b, new DateOnly(2026, 3, 10), 10m, "T-1", null, "runtime-key-0001");
        var created = await service.CreateAsync(actor, Company.Id, input);
        Assert.True(created.IsOk, created.Code);
        var id = created.Value!.Id;
        Assert.True((await service.CreateAsync(actor, Company.Id, input)).Value!.Replayed);
        var updated = await service.UpdateAsync(actor, Company.Id, id, 1, input with { FromAccountId = null, ToAccountId = null, Amount = 3m, IdempotencyKey = null });
        Assert.True(updated.IsOk, updated.Code);
        Assert.True((await service.SubmitAsync(actor, Company.Id, id, 2)).IsOk);
        var cancelled = await service.CancelAsync(actor, Company.Id, id, 3, "runtime");
        Assert.Equal((CashTransferStatus.Cancelled, 4L, 4), (cancelled.Value!.Status, cancelled.Value.Revision, cancelled.Value.Events.Count));
        Assert.Single(await service.ListAsync(Company.Id, new CashTransferFilter()));
        var open = (await service.CreateAsync(actor, Company.Id, input with { IdempotencyKey = "runtime-key-0002" })).Value!.Id;
        var waiting = (await service.CreateAsync(actor, Company.Id, input with { IdempotencyKey = "runtime-key-0003" })).Value!.Id;
        Assert.True((await service.SubmitAsync(actor, Company.Id, waiting, 1)).IsOk);
        // the usage probe of the account master, as the runtime role: both accounts are referenced and have open documents
        await using (var probeConn = await resolver.OpenAsync(Company.Id))
        await using (var tx = await probeConn.BeginTransactionAsync())
        {
            Assert.Equal(new CashAccountUsage(true, true), await new CashDocumentUsageProbe().GetAsync(probeConn, tx, a, default));
            Assert.Equal(new CashAccountUsage(true, true), await new CashDocumentUsageProbe().GetAsync(probeConn, tx, b, default));
        }

        await using var rt = new NpgsqlConnection(cs);
        await rt.OpenAsync();
        await using (var who = new NpgsqlCommand("SELECT current_user::text", rt)) Assert.Equal(role, (string)(await who.ExecuteScalarAsync())!);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"UPDATE {TE.Table} SET {TE.Revision} = 1"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"SELECT 1 FROM {TE.Table} FOR UPDATE"));
        foreach (var table in new[] { CT.Table, TE.Table })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DELETE FROM {table}"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"TRUNCATE {table} CASCADE"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"ALTER TABLE {table} DISABLE TRIGGER USER"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DROP TABLE {table} CASCADE"));
        }
        foreach (var function in new[] { CT.FnGuard, CT.FnHistory, TE.FnGuard, CompanySchema.CashTransferAccountGuard.FnGuard })
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"CREATE OR REPLACE FUNCTION {function}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$"));
        // the UPDATE it does hold on the transfer row is fenced by PostgreSQL: no approval, no silent status change, no change without its history event
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, TMoveSql(open, 3)));
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, TMoveSql(id, 1)));
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, TMoveSql(waiting, 1)));                   // submitted -> draft (a withdrawal): refused for the runtime role too, with or without an event
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, $"{TMoveSql(waiting, 1)}; {TEventSql(waiting, 4, 2, 1, 3)}"));
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, $"{TMoveSql(waiting, 5, actor.ToString())}; {TEventSql(waiting, 5, 2, 5, 3, "NULL")}"));   // a cancellation without its reason
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, TMoveSql(open, 5)));                      // legal transition, but no event: refused at commit
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, $"SET CONSTRAINTS ALL IMMEDIATE; {TMoveSql(open, 5)}"));
        Assert.Equal(((short)5, 4L, (short)1, 1L, (short)2, 2L), (await TStatus(id), await TRevision(id), await TStatus(open), await TRevision(open), await TStatus(waiting), await TRevision(waiting)));
    }
}
