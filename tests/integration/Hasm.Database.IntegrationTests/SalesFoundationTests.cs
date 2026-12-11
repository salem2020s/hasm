using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using SH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesDocumentHeader;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesRepresentative;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using PR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PartyRole;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the Phase 3.16 S1 classes (company migration 0068, sales foundation; DRAFT, NOT AUTHORIZED, branch only). The sales types are registered ONLY in this test composition (this slice registers none in production).
/// A customer is a local party holding an active Customer role. Disposable cluster only.
/// </summary>
public abstract class SalesTestBase : CommercialTestBase
{
    protected CommercialDocumentService SDocs = null!;
    protected SalesDocumentService Sales = null!;
    protected SalesDocumentManagementService SalesMgmt = null!;
    protected const string Guard = "P0001", Check = "23514", Unique = "23505";
    protected Guid Branch, Customer, Item, Unit, Rep;
    private int seq;

    protected async Task PrepareSales()
    {
        await Prepare();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var registry = new CommercialDocumentTypeRegistry([.. SalesDocumentTypes.All]);
        SDocs = new CommercialDocumentService(Resolver, tx, Clock, registry, Pricing, Tax);
        Sales = new SalesDocumentService(Resolver, tx, Clock, registry);
        SalesMgmt = new SalesDocumentManagementService(Rbac, Sales);
        Branch = await NewBranchId("SB1");
        Customer = await NewCustomerId("SC1");
        (Item, Unit) = await NewItemAndUnit("SU1");
        Rep = Ok(await Roles.CreateRepresentativeAsync(Admin.Id, Company.Id, new SalesRepresentativeInput("R1", "مندوب", "Rep 1", null))).Id;
    }

    private int holders;
    protected async Task<Hasm.Infrastructure.Identity.UserRecord> SHolder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"salesholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"salesrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        var A = SystemSchema.RoleAssignment.Table;
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {A} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    protected async Task<CommercialDocumentView> NewSale(string type = SalesDocumentTypes.Quotation, Guid? party = null, Guid? branch = null)
    {
        var input = new CommercialDocumentInput(type, branch ?? Branch, party ?? Customer, "jod", Day, 1, null, $"s-key-{Interlocked.Increment(ref seq):00000}", [new CommercialLineInput(Item, Unit, 2m, null)]);
        return Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, input));
    }

    protected async Task<long> Rev(Guid documentId) => (await SDocs.GetAsync(Company.Id, documentId))!.Revision;
    protected static void Refused<T>(ConfigResult<T> r, ConfigStatus status, string code) => Assert.Equal((status, code), (r.Status, r.Code));
    protected async Task<long> Rows(string table) => await Sql<long>($"SELECT count(*) FROM {table}");
}

public class SalesFoundationLifecycleTests : SalesTestBase
{
    [PostgresFact]
    public async Task Header_is_created_changed_by_revision_audited_marks_the_document_edited_and_freezes_with_the_draft()
    {
        await PrepareSales();
        var doc = await NewSale(SalesDocumentTypes.SalesOrder);
        Assert.Null((await Sales.GetAsync(Company.Id, doc.Id))!.Header);
        var h = Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput("  ref-1 ", " PO-77 ", Rep)));
        Assert.Equal(("ref-1", "PO-77", Rep, 1L), (h.Header!.Reference, h.Header.CustomerReference, h.Header.RepresentativeId, h.Header.Revision));
        Assert.True((await Rev(doc.Id)) > doc.Revision);   // the commercial document revision advanced (last editor recorded)
        var h2 = Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 1, new SalesHeaderInput(null, "", null)));
        Assert.Equal((2L, null, null, null), (h2.Header!.Revision, h2.Header.Reference, h2.Header.CustomerReference, h2.Header.RepresentativeId));
        var stale = await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 1, new SalesHeaderInput("x", null, null));
        Refused(stale, ConfigStatus.PreconditionFailed, "revision_conflict"); Assert.Equal(2L, stale.CurrentRevision);
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, null, new SalesHeaderInput("x", null, null)), ConfigStatus.PreconditionRequired, "precondition_required");
        Assert.Equal(2L, await Events(SalesAuditEvents.HeaderSaved));
        // no price, total or cost exists anywhere in the sales header table
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{SH.Table}' AND data_type IN ('numeric', 'double precision', 'real', 'money')"));
        Ok(await SDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), "test"));
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 2, new SalesHeaderInput("late", null, null)), ConfigStatus.Conflict, "document_not_draft");
    }

    [PostgresFact]
    public async Task Gates_refuse_a_non_customer_an_unregistered_type_a_foreign_type_a_bad_representative_and_bad_texts()
    {
        await PrepareSales();
        var doc = await NewSale();
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput(new string('x', 201), null, null)), ConfigStatus.Invalid, "validation_failed");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput(null, new string('x', 65), null)), ConfigStatus.Invalid, "validation_failed");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput("a\nb", null, null)), ConfigStatus.Invalid, "validation_failed");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput(null, null, Guid.Empty)), ConfigStatus.Invalid, "validation_failed");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput(null, null, Guid.NewGuid())), ConfigStatus.Conflict, "representative_inactive_or_unknown");
        var inactive = Ok(await Roles.CreateRepresentativeAsync(Admin.Id, Company.Id, new SalesRepresentativeInput("R2", "غير فعال", null, null, false)));
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput(null, null, inactive.Id)), ConfigStatus.Conflict, "representative_inactive_or_unknown");
        Assert.Equal(0L, await Rows(SH.Table));
        // a party that is not a customer (a supplier) is refused; a deactivated customer role is refused
        var supplier = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{supplier}', 'SS1', 's', true, 1, 1, '{Admin.Id}', now(), now())");
        Ok(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(supplier, PartyRoleKind.Supplier, PartyPaymentMode.Cash, null, null, null, null)));
        var forSupplier = await NewSale(party: supplier);
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, forSupplier.Id, 0, new SalesHeaderInput("a", null, null)), ConfigStatus.Conflict, "customer_required");
        // not a sales document at all (a purchase-typed or untyped document answers like an unknown one)
        var plain = await NewDraft(Branch, Customer, Item, Unit, "plain-key-0001");
        Assert.Null(await Sales.GetRefAsync(Company.Id, plain.Id));
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, plain.Id, 0, new SalesHeaderInput("a", null, null)), ConfigStatus.NotFound, "sales_document_not_found");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, Guid.NewGuid(), 0, new SalesHeaderInput("a", null, null)), ConfigStatus.NotFound, "sales_document_not_found");
        // a sales type that the registry does not register is refused (fail closed: this slice registers none in production)
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var bare = new SalesDocumentService(Resolver, tx, Clock, new CommercialDocumentTypeRegistry(["quotation_other"]));
        Refused(await bare.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput("a", null, null)), ConfigStatus.Conflict, "sales_type_not_registered");
        Assert.Equal(0L, await Rows(SH.Table));
        Assert.Equal(0L, await Events(SalesAuditEvents.HeaderSaved));
    }

    [PostgresFact]
    public async Task Two_first_saves_of_the_same_header_serialize_exactly_one_wins()
    {
        await PrepareSales();
        var doc = await NewSale();
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Sales.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput($"r{i}", null, null))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Contains((r.Status, r.Code), new[] { (ConfigStatus.PreconditionFailed, "revision_conflict"), (ConfigStatus.Conflict, "concurrent_change") }));
        Assert.Equal(1L, await Rows(SH.Table));
    }
}

public class SalesFoundationGuardTests : SalesTestBase
{
    private string InsertHeader(Guid doc, long revision = 1, Guid? rep = null, string? reference = null) =>
        $"INSERT INTO {SH.Table} ({SH.DocumentId}, {SH.Reference}, {SH.RepresentativeId}, {SH.Revision}, {SH.CreatedBy}, {SH.CreatedAtUtc}, {SH.UpdatedBy}, {SH.UpdatedAtUtc}) " +
        $"VALUES ('{doc}', {(reference is null ? "NULL" : $"'{reference}'")}, {(rep is null ? "NULL" : $"'{rep}'")}, {revision}, '{Admin.Id}', now(), '{Admin.Id}', now())";

    [PostgresFact]
    public async Task A_header_is_written_only_for_a_draft_of_a_sales_type_of_an_active_customer_one_revision_step_at_a_time_and_never_removed()
    {
        await PrepareSales();
        var doc = await NewSale();
        var plain = await NewDraft(Branch, Customer, Item, Unit, "plain-key-0001");
        Assert.Equal(Guard, await Fails(InsertHeader(plain.Id)));              // not a sales type
        Assert.Equal(Guard, await Fails(InsertHeader(doc.Id, revision: 2)));   // starts at revision 1
        Assert.Equal(Guard, await Fails(InsertHeader(doc.Id, rep: Guid.NewGuid())));   // unknown representative (FK or guard: never accepted)
        Assert.Equal((null, 1L), (await InTx(InsertHeader(doc.Id, rep: Rep)), await Rows(SH.Table)));
        Assert.Equal(Unique, await Fails(InsertHeader(doc.Id)));
        Assert.Equal(Guard, await Fails($"UPDATE {SH.Table} SET {SH.Reference} = 'x' WHERE {SH.DocumentId} = '{doc.Id}'"));                                     // no revision step
        Assert.Equal(Guard, await Fails($"UPDATE {SH.Table} SET {SH.Revision} = 3 WHERE {SH.DocumentId} = '{doc.Id}'"));                                       // two steps
        Assert.Equal(Guard, await Fails($"UPDATE {SH.Table} SET {SH.CreatedBy} = gen_random_uuid(), {SH.Revision} = 2 WHERE {SH.DocumentId} = '{doc.Id}'"));    // identity fixed
        Assert.Equal(Check, await Fails($"UPDATE {SH.Table} SET {SH.Reference} = ' padded ', {SH.Revision} = 2 WHERE {SH.DocumentId} = '{doc.Id}'"));
        Assert.Equal(Guard, await Fails($"DELETE FROM {SH.Table}"));
        Assert.Equal(Guard, await Fails($"TRUNCATE {SH.Table} CASCADE"));
        Assert.Null(await Fails($"UPDATE {SH.Table} SET {SH.Reference} = 'ok', {SH.Revision} = 2 WHERE {SH.DocumentId} = '{doc.Id}'"));
        // a representative deactivated afterwards refuses the next change
        await Sql($"UPDATE {SR.Table} SET {SR.IsActive} = false, {SR.Revision} = {SR.Revision} + 1 WHERE {SR.Id} = '{Rep}'");
        Assert.Equal(Guard, await Fails($"UPDATE {SH.Table} SET {SH.Reference} = 'again', {SH.Revision} = 3 WHERE {SH.DocumentId} = '{doc.Id}'"));
        // once the document is no longer a draft the header is frozen and a new header is refused
        var other = await NewSale();
        Ok(await SDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), "x"));
        Assert.Equal(Guard, await Fails($"UPDATE {SH.Table} SET {SH.Reference} = 'late', {SH.Revision} = 3 WHERE {SH.DocumentId} = '{doc.Id}'"));
        Ok(await SDocs.CancelAsync(Admin.Id, Company.Id, other.Id, await Rev(other.Id), "x"));
        Assert.Equal(Guard, await Fails(InsertHeader(other.Id)));
    }

    [PostgresFact]
    public async Task A_header_of_a_document_of_a_supplier_or_of_a_deactivated_customer_is_refused_by_postgres_itself()
    {
        await PrepareSales();
        var doc = await NewSale();
        await Sql($"UPDATE {PR.Table} SET {PR.IsActive} = false, {PR.Revision} = {PR.Revision} + 1 WHERE {PR.PartyId} = '{Customer}' AND {PR.Role} = 1");
        Assert.Equal(Guard, await Fails(InsertHeader(doc.Id)));
        await Sql($"UPDATE {PR.Table} SET {PR.IsActive} = true, {PR.Revision} = {PR.Revision} + 1 WHERE {PR.PartyId} = '{Customer}' AND {PR.Role} = 1");
        await Sql($"UPDATE {LP.Table} SET {LP.IsActive} = false, {LP.Revision} = {LP.Revision} + 1 WHERE {LP.Id} = '{Customer}'");
        Assert.Equal(Guard, await Fails(InsertHeader(doc.Id)));
        await Sql($"UPDATE {LP.Table} SET {LP.IsActive} = true, {LP.Revision} = {LP.Revision} + 1 WHERE {LP.Id} = '{Customer}'");
        Assert.Null(await Fails(InsertHeader(doc.Id)));
    }
}

public class SalesFoundationAccessTests : SalesTestBase
{
    [PostgresFact]
    public async Task Access_is_branch_scoped_update_is_separate_and_an_invisible_document_answers_like_an_unknown_one()
    {
        await PrepareSales();
        var other = await NewBranchId("SB2");
        var docA = await NewSale(); var docB = await NewSale(branch: other);
        // nobody can be GRANTED these codes through the API today (no preset holds them), so the test composition writes the role rows directly
        var viewerA = await SHolder([PermissionCatalog.Codes.SalesView], ScopeKind.Branch, Branch);
        var editorA = await SHolder([PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.SalesUpdate], ScopeKind.Branch, Branch);
        var (nobody, _) = await Member([PermissionCatalog.Codes.ItemsView], ScopeKind.Company, null);
        var header = new SalesHeaderInput("r", "c", Rep);
        Assert.Equal(docA.Id, Ok(await SalesMgmt.GetAsync(viewerA.Id, Company.Id, docA.Id)).DocumentId);
        Refused(await SalesMgmt.GetAsync(viewerA.Id, Company.Id, docB.Id), ConfigStatus.NotFound, "sales_document_not_found");          // another branch
        Refused(await SalesMgmt.GetAsync(viewerA.Id, Company.Id, Guid.NewGuid()), ConfigStatus.NotFound, "sales_document_not_found");    // the same answer for an unknown id
        Refused(await SalesMgmt.GetAsync(nobody.Id, Company.Id, docA.Id), ConfigStatus.Forbidden, "forbidden");
        Refused(await SalesMgmt.SaveHeaderAsync(viewerA.Id, Company.Id, docA.Id, 0, header), ConfigStatus.Forbidden, "forbidden");        // view alone does not update
        Refused(await SalesMgmt.SaveHeaderAsync(editorA.Id, Company.Id, docB.Id, 0, header), ConfigStatus.NotFound, "sales_document_not_found");
        Assert.Equal(1L, Ok(await SalesMgmt.SaveHeaderAsync(editorA.Id, Company.Id, docA.Id, 0, header)).Header!.Revision);
        Assert.Equal(1L, await Events(SalesAuditEvents.HeaderSaved));
    }
}

/// <summary>The REAL per-company runtime role (role-capable disposable cluster only; review L-2): the service runs under it without a missing grant, and the role can neither delete a header, nor truncate, alter, drop or replace the guard of the table, and PostgreSQL still refuses a revision-less update.</summary>
public class SalesFoundationRuntimeRoleTests : SalesTestBase
{
    protected override bool RolesRequired => true;

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_runs_the_service_and_can_never_delete_a_header_or_truncate_alter_drop_the_table_or_replace_its_guard()
    {
        await PrepareSales();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;
        var resolver = RealResolver();
        var tx = new CompanyAuditedTransactions(resolver, Audit, Clock);
        var registry = new CommercialDocumentTypeRegistry([.. SalesDocumentTypes.All]);
        var docs = new CommercialDocumentService(resolver, tx, Clock, registry, Pricing, Tax);
        var service = new SalesDocumentService(resolver, tx, Clock, registry);
        var doc = Ok(await docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "runtime-key-0001", [new(Item, Unit, 2m, null)])));
        Assert.True((await service.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new SalesHeaderInput("RT-1", "C-1", Rep))).IsOk);   // INSERT under the role
        Assert.True((await service.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 1, new SalesHeaderInput("RT-2", null, null))).IsOk);   // UPDATE under the role

        await using var rt = new NpgsqlConnection(cs);
        await rt.OpenAsync();
        await using (var who = new NpgsqlCommand("SELECT current_user::text", rt)) Assert.Equal(role, (string)(await who.ExecuteScalarAsync())!);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DELETE FROM {SH.Table}"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"TRUNCATE {SH.Table} CASCADE"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"ALTER TABLE {SH.Table} DISABLE TRIGGER USER"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DROP TABLE {SH.Table} CASCADE"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"CREATE OR REPLACE FUNCTION {SH.FnGuard}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$"));
        // the rules hold for the role too: a revision-less update is refused by PostgreSQL
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, $"UPDATE {SH.Table} SET {SH.Reference} = 'x'"));
    }
}
