using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Identity;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 slice S3a, the read-only stock-authority check of a direct-mode approval (Q17 / D-206, team reading R-1; docs/PHASE-3.13.md section 6.2): the approver needs <c>company.stockdocs.approve</c> AND <c>company.stockdocs.post</c> on EVERY
/// warehouse of the document, the submitter <c>create</c> AND <c>submit</c> on every warehouse, and the approver is never the creator, the last editor or the submitter. The check is NOT wired into any approval path and never writes.
/// Disposable cluster only.
/// </summary>
public class StockAuthorityCheckTests : CommercialTestBase
{
    private const string Counts =
        "SELECT COALESCE(string_agg(c.oid::regclass::text || '=' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %s', c.oid::regclass), false, true, '')))[1]::text, ';' ORDER BY c.oid::regclass::text), '') " +
        "FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE c.relkind IN ('r', 'p') AND s.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')";

    private static readonly string[] ApproverCodes = [PermissionCatalog.Codes.StockDocsApprove, PermissionCatalog.Codes.StockDocsPost];
    private static readonly string[] SubmitterCodes = [PermissionCatalog.Codes.StockDocsCreate, PermissionCatalog.Codes.StockDocsSubmit];

    private CompanyWarehouseService? warehouseService;
    private async Task<Guid> NewWarehouseId(string code)
    {
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        warehouseService ??= new CompanyWarehouseService(Resolver, tx, new WarehouseLimitPolicy(50), Clock);
        return Ok(await warehouseService.CreateAsync(Admin.Id, Company.Id, new WarehouseInput(code, (await Main()).Id, "مستودع", "Warehouse " + code, null, null, null, null, null, null, null, null))).Id;
    }

    /// <summary>A member holding the codes on each of the given warehouses (one role, one warehouse-scoped assignment per warehouse).</summary>
    private async Task<(UserRecord User, Guid Role, List<Guid> Assignments)> Holder(string[] codes, params Guid[] warehouses)
    {
        var (user, role) = await Member(codes, ScopeKind.Warehouse, warehouses[0]);
        var assignments = new List<Guid> { (await Rbac.ListAssignmentsAsync(Admin.Id, Company.Id, user.Id)).Value!.Single(a => a.ScopeId == warehouses[0]).Id };
        foreach (var w in warehouses.Skip(1)) assignments.Add(Assigned(await Rbac.AssignRoleAsync(Admin.Id, Company.Id, user.Id, role, ScopeKind.Warehouse, w)).Id);
        return (user, role, assignments);
    }

    private static AssignmentView Assigned(AccessResult<AssignmentView> r) { Assert.True(r.IsOk, r.Code); return r.Value!; }

    /// <summary>A document with two lines, one per warehouse, created by the administrator, last edited by <c>editor</c> and submitted by <c>submitter</c>.</summary>
    private (Guid Party, Guid Item, Guid Unit)? master;
    private int documents;

    private async Task<CommercialDocumentView> Submitted(Guid w1, Guid w2, Guid editor, Guid submitter)
    {
        var branch = (await Main()).Id;
        if (master is null) { var (i, u) = await NewItemAndUnit("SA1"); master = (await NewCustomerId("C1"), i, u); }
        var (party, item, unit) = master.Value;
        var n = Interlocked.Increment(ref documents);
        CommercialDocumentInput Input(string key) => new(CommercialTestType.Name, branch, party, "jod", Day, 1, null, key, [new CommercialLineInput(item, unit, 2m, w1), new CommercialLineInput(item, unit, 1m, w2)]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Input($"sac-key-{n:00000}")));
        var edited = Ok(await Docs.UpdateAsync(editor, Company.Id, d.Id, d.Revision, Input("sac-ignored-01")));
        return Ok(await Docs.SubmitAsync(submitter, Company.Id, edited.Id, edited.Revision));
    }

    private CommercialStockAuthorityCheck Check => new(Rbac);

    [PostgresFact]
    public async Task The_approver_needs_approve_and_post_on_every_warehouse_of_the_document()
    {
        await Prepare();
        var w1 = await NewWarehouseId("SA-W1"); var w2 = await NewWarehouseId("SA-W2");
        var editor = (await Holder(SubmitterCodes, w1, w2)).User; var submitter = (await Holder(SubmitterCodes, w1, w2)).User;
        var doc = await Submitted(w1, w2, editor.Id, submitter.Id);

        var all = (await Holder(ApproverCodes, w1, w2)).User;
        Assert.Equal(StockAuthorityResult.Ok, await Check.CheckAsync(Company.Id, doc, all.Id));

        var approveOnOne = (await Holder(ApproverCodes, w1)).User;                                               // both codes, but only on one of the two warehouses
        var postOnOne = (await Holder([PermissionCatalog.Codes.StockDocsApprove], w1, w2)).User;                 // approve on both, no post at all
        var (partial, role, _) = await Holder(ApproverCodes, w1);
        var halfPost = await Member([PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Company, null);        // approve company-wide ...
        var postOneWarehouse = await Member([PermissionCatalog.Codes.StockDocsPost], ScopeKind.Warehouse, w1);   // ... post on one warehouse only
        Assert.True((await Rbac.AssignRoleAsync(Admin.Id, Company.Id, postOneWarehouse.User.Id, halfPost.RoleId, ScopeKind.Company, null)).IsOk);
        foreach (var lacking in new[] { approveOnOne.Id, postOnOne.Id, partial.Id, postOneWarehouse.User.Id })
            Assert.Equal(StockAuthorityResult.Refused("stock_authority_missing"), await Check.CheckAsync(Company.Id, doc, lacking));

        var companyWide = await Member(ApproverCodes, ScopeKind.Company, null);                                  // a company-wide grant covers every warehouse
        Assert.Equal(StockAuthorityResult.Ok, await Check.CheckAsync(Company.Id, doc, companyWide.User.Id));
        var stranger = await NewUser("sa-stranger");                                                             // no membership at all: fail closed
        Assert.Equal("stock_authority_missing", (await Check.CheckAsync(Company.Id, doc, stranger.Id)).Code);
    }

    [PostgresFact]
    public async Task The_approver_is_never_the_creator_the_last_editor_or_the_submitter()
    {
        await Prepare();
        var w1 = await NewWarehouseId("SA-W1"); var w2 = await NewWarehouseId("SA-W2");
        var editor = (await Holder([.. SubmitterCodes, .. ApproverCodes], w1, w2)).User;
        var submitter = (await Holder([.. SubmitterCodes, .. ApproverCodes], w1, w2)).User;
        var doc = await Submitted(w1, w2, editor.Id, submitter.Id);
        Assert.Equal((Admin.Id, editor.Id, submitter.Id), (doc.CreatedBy, doc.LastEditedBy ?? Guid.Empty, doc.SubmittedBy ?? Guid.Empty));

        foreach (var notIndependent in new[] { Admin.Id, editor.Id, submitter.Id })                              // all three hold every stock permission: independence alone refuses
            Assert.Equal(StockAuthorityResult.Refused("approver_not_independent"), await Check.CheckAsync(Company.Id, doc, notIndependent));
        var independent = (await Holder(ApproverCodes, w1, w2)).User;
        Assert.Equal(StockAuthorityResult.Ok, await Check.CheckAsync(Company.Id, doc, independent.Id));
    }

    [PostgresFact]
    public async Task The_submitter_needs_create_and_submit_on_every_warehouse_and_a_draft_or_a_line_without_warehouse_is_refused()
    {
        await Prepare();
        var w1 = await NewWarehouseId("SA-W1"); var w2 = await NewWarehouseId("SA-W2");
        var approver = (await Holder(ApproverCodes, w1, w2)).User;
        var editor = (await Holder(SubmitterCodes, w1, w2)).User;

        foreach (var (codes, warehouses) in new (string[], Guid[])[] { (SubmitterCodes, [w1]), ([PermissionCatalog.Codes.StockDocsCreate], [w1, w2]), ([PermissionCatalog.Codes.StockDocsSubmit], [w1, w2]) })
        {
            var weak = (await Holder(codes, warehouses)).User;
            var doc = await Submitted(w1, w2, editor.Id, weak.Id);
            Assert.Equal(StockAuthorityResult.Refused("stock_authority_missing"), await Check.CheckAsync(Company.Id, doc, approver.Id));
        }
        var good = (await Holder(SubmitterCodes, w1, w2)).User;
        Assert.Equal(StockAuthorityResult.Ok, await Check.CheckAsync(Company.Id, await Submitted(w1, w2, editor.Id, good.Id), approver.Id));

        // fail closed on a document that cannot be checked: not submitted, or a line without warehouse (the view is only read, so a copy is enough)
        var ok = await Submitted(w1, w2, editor.Id, good.Id);
        Assert.Equal("document_not_submitted", (await Check.CheckAsync(Company.Id, ok with { SubmittedBy = null }, approver.Id)).Code);
        Assert.Equal("warehouse_required", (await Check.CheckAsync(Company.Id, ok with { Lines = [ok.Lines[0], ok.Lines[1] with { WarehouseId = null }] }, approver.Id)).Code);
        Assert.Equal("warehouse_required", (await Check.CheckAsync(Company.Id, ok with { Lines = [] }, approver.Id)).Code);
    }

    [PostgresFact]
    public async Task A_permission_revoked_between_two_calls_is_seen_by_the_second_call()
    {
        await Prepare();
        var w1 = await NewWarehouseId("SA-W1"); var w2 = await NewWarehouseId("SA-W2");
        var editor = (await Holder(SubmitterCodes, w1, w2)).User; var submitter = (await Holder(SubmitterCodes, w1, w2));
        var doc = await Submitted(w1, w2, editor.Id, submitter.User.Id);
        var (approver, _, approverAssignments) = await Holder(ApproverCodes, w1, w2);

        Assert.True((await Check.CheckAsync(Company.Id, doc, approver.Id)).IsOk);
        Assert.True((await Rbac.RevokeAssignmentAsync(Admin.Id, Company.Id, approverAssignments[1])).IsOk);        // the approver loses the second warehouse
        Assert.Equal("stock_authority_missing", (await Check.CheckAsync(Company.Id, doc, approver.Id)).Code);

        var (approver2, _, _) = await Holder(ApproverCodes, w1, w2);
        Assert.True((await Check.CheckAsync(Company.Id, doc, approver2.Id)).IsOk);
        Assert.True((await Rbac.RevokeAssignmentAsync(Admin.Id, Company.Id, submitter.Assignments[0])).IsOk);     // the submitter loses the first warehouse
        Assert.Equal("stock_authority_missing", (await Check.CheckAsync(Company.Id, doc, approver2.Id)).Code);
    }

    [PostgresFact]
    public async Task The_check_never_writes_any_row_of_the_company_database_whatever_its_answer()
    {
        await Prepare();
        var w1 = await NewWarehouseId("SA-W1"); var w2 = await NewWarehouseId("SA-W2");
        var editor = (await Holder(SubmitterCodes, w1, w2)).User; var submitter = (await Holder(SubmitterCodes, w1, w2)).User;
        var doc = await Submitted(w1, w2, editor.Id, submitter.Id);
        var good = (await Holder(ApproverCodes, w1, w2)).User; var bad = (await Holder(ApproverCodes, w1)).User;

        var before = await Sql<string>(Counts);
        var systemBefore = await SystemRows();
        Assert.True((await Check.CheckAsync(Company.Id, doc, good.Id)).IsOk);
        Assert.False((await Check.CheckAsync(Company.Id, doc, bad.Id)).IsOk);
        Assert.False((await Check.CheckAsync(Company.Id, doc, Admin.Id)).IsOk);
        Assert.False((await Check.CheckAsync(Company.Id, doc with { SubmittedBy = null }, good.Id)).IsOk);
        Assert.Equal(before, await Sql<string>(Counts));                                                          // every table of the company database: same rows (the audit stream included)
        Assert.Equal(systemBefore, await SystemRows());
    }

    private async Task<string> SystemRows()
    {
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var q = new Npgsql.NpgsqlCommand(Counts, conn);
        return (string)(await q.ExecuteScalarAsync())!;
    }
}
