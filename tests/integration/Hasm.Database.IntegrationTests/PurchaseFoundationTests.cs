using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using PH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentHeader;
using PL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the Phase 3.15 S1 classes (company migration 0046, purchase foundation, D-280). The purchase types are registered ONLY in this test composition (production registers none). A supplier is a local party
/// holding an active Supplier role. Disposable cluster only.
/// </summary>
public abstract class PurchaseTestBase : CommercialTestBase
{
    protected CommercialDocumentService PDocs = null!;
    protected PurchaseDocumentService Purchases = null!;
    protected PurchaseDocumentManagementService PurchaseMgmt = null!;
    protected const string Guard = "P0001", Check = "23514", Unique = "23505";
    protected Guid Branch, Supplier, Item, Unit;
    private int seq;

    protected async Task PreparePurchase()
    {
        await Prepare();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var registry = new CommercialDocumentTypeRegistry([.. PurchaseDocumentTypes.All]);
        PDocs = new CommercialDocumentService(Resolver, tx, Clock, registry, Pricing, Tax);
        Purchases = new PurchaseDocumentService(Resolver, tx, Clock, registry, Pricing);
        PurchaseMgmt = new PurchaseDocumentManagementService(Rbac, Purchases);
        Branch = await NewBranchId("PB1");
        Supplier = await NewSupplierId("S1");
        (Item, Unit) = await NewItemAndUnit("PU1");
    }

    private int holders;
    protected async Task<Hasm.Infrastructure.Identity.UserRecord> PHolder(string[] permissions, ScopeKind scope, Guid? scopeId, Hasm.Infrastructure.Identity.UserRecord? existing = null)
    {
        var n = Interlocked.Increment(ref holders);
        var user = existing ?? await NewUser($"purchaseholder{n}");
        if (existing is null) Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"purchaserole{n}", [PermissionCatalog.Codes.ConfigView]);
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

    protected async Task<Guid> NewSupplierId(string code)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'supplier', true, 1, 1, '{Admin.Id}', now(), now())");
        Ok(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(id, PartyRoleKind.Supplier, PartyPaymentMode.Cash, null, null, null, null)));
        return id;
    }

    protected async Task<CommercialDocumentView> NewPurchase(string type = PurchaseDocumentTypes.PurchaseOrder, Guid? party = null, Guid? branch = null, params decimal[] quantities)
    {
        if (quantities.Length == 0) quantities = [2m];
        var input = new CommercialDocumentInput(type, branch ?? Branch, party ?? Supplier, "jod", Day, 1, null, $"p-key-{Interlocked.Increment(ref seq):00000}", [.. quantities.Select(q => new CommercialLineInput(Item, Unit, q, null))]);
        return Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
    }

    /// <summary>The document's current revision: a purchase header or price edit advances it (F-371, D-441).</summary>
    protected async Task<long> Rev(Guid documentId) => (await PDocs.GetAsync(Company.Id, documentId))!.Revision;

    protected static PurchasePricesInput Prices(params (int Line, decimal Price, decimal Discount)[] lines) =>
        new([.. lines.Select(l => new PurchaseLinePriceInput(l.Line, l.Price, l.Discount, null, "QUOTE-" + l.Line))]);

    protected async Task<PurchaseDetailsView> WithHeader(Guid doc, string? number = null)
    {
        var d = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc, 0, new PurchaseHeaderInput(number, new DateOnly(2026, 6, 1), "ref")));
        Assert.Equal(1L, d.Header!.Revision);
        return d;
    }

    protected static void Refused<T>(ConfigResult<T> r, ConfigStatus status, string code) => Assert.Equal((status, code), (r.Status, r.Code));
    protected async Task<long> Rows(string table) => await Sql<long>($"SELECT count(*) FROM {table}");
}

public class PurchaseFoundationLifecycleTests : PurchaseTestBase
{
    [PostgresFact]
    public async Task Header_and_entered_prices_are_sealed_verified_replaced_as_a_set_and_a_stale_price_is_reported()
    {
        await PreparePurchase();
        var doc = await NewPurchase(quantities: [2m, 3m]);
        Assert.Null((await Purchases.GetAsync(Company.Id, doc.Id))!.Header);
        var h = await WithHeader(doc.Id, "  inv-100 ");
        Assert.Equal("inv-100", h.Header!.SupplierDocumentNumber);
        Assert.Equal("INV-100", await Sql<string>($"SELECT {PH.SupplierDocumentKey} FROM {PH.Table} WHERE {PH.DocumentId} = '{doc.Id}'"));
        var priced = Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchasePricesInput([new(1, 10.5m, 10m, new DateOnly(2026, 7, 1), "QUOTE-A"), new(2, 4m, null, null, "QUOTE-B")])));
        Assert.Equal(2L, priced.Header!.Revision);
        Assert.Equal([(1, 9.45m, 18.9m), (2, 4m, 12m)], priced.Lines.Select(l => (l.LineNo, l.NetUnitPrice, l.LineNet)));
        Assert.All(priced.Lines, l => { Assert.True(l.Verified); Assert.False(l.Stale); Assert.Equal(PurchasePricingSnapshots.SourceEntered, l.PriceSource); Assert.Equal(Admin.Id, l.SealedBy); });
        // a stale revision is refused with the current one, a missing one is required, and the set is replaced as a whole
        var stale = await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, Prices((1, 1m, 0m), (2, 1m, 0m)));
        Refused(stale, ConfigStatus.PreconditionFailed, "revision_conflict"); Assert.Equal(2L, stale.CurrentRevision);
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, null, Prices((1, 1m, 0m), (2, 1m, 0m))), ConfigStatus.PreconditionRequired, "precondition_required");
        var again = Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 2, Prices((1, 5m, 0m), (2, 6m, 50m))));
        Assert.Equal([(5m, 5m), (6m, 3m)], again.Lines.Select(l => (l.UnitPrice, l.NetUnitPrice)));
        Assert.Equal(2L, await Rows(PL.Table));
        // deterministic: the stored snapshot is exactly what recomputation gives
        var hash = await Sql<string>($"SELECT {PL.SnapshotHash} FROM {PL.Table} WHERE {PL.DocumentId} = '{doc.Id}' AND {PL.LineNo} = 1");
        Assert.Equal(again.Lines[0].SnapshotHash, hash);
        // the draft's lines are replaced after pricing: the price no longer belongs to what it priced
        var edited = Ok(await PDocs.UpdateAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day, 1, null, null, [new(Item, Unit, 7m, null), new(Item, Unit, 3m, null)])));
        var after = (await Purchases.GetAsync(Company.Id, doc.Id))!;
        Assert.Equal([true, false], after.Lines.Select(l => l.Stale));
        Assert.True(edited.Revision > doc.Revision);
        // header: a further change bumps the revision and keeps the prices; two audit events were written per kind
        var h2 = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 3, new PurchaseHeaderInput(null, null, null)));
        Assert.Equal((4L, null), (h2.Header!.Revision, h2.Header.SupplierDocumentNumber));
        Assert.Equal(2L, await Events(PurchaseAuditEvents.HeaderSaved));
        Assert.Equal(2L, await Events(PurchaseAuditEvents.PricesSet));
        // after the document leaves the draft status nothing can be written
        Ok(await PDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), "test"));
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 4, new PurchaseHeaderInput("x", null, null)), ConfigStatus.Conflict, "document_not_draft");
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 4, Prices((1, 1m, 0m), (2, 1m, 0m))), ConfigStatus.Conflict, "document_not_draft");
    }

    [PostgresFact]
    public async Task A_price_is_stale_and_never_verified_evidence_once_the_draft_changes_its_currency_or_its_supplier_without_replacing_the_lines()
    {
        await PreparePurchase();
        var other = await NewSupplierId("S2");
        var doc = await NewPurchase();
        await WithHeader(doc.Id);
        var priced = Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, Prices((1, 5m, 0m))));
        Assert.All(priced.Lines, l => { Assert.True(l.Verified); Assert.False(l.Stale); });
        Assert.Equal(Supplier, Guid.Parse(await Sql<string>($"SELECT {PL.PartyId}::text FROM {PL.Table} WHERE {PL.DocumentId} = '{doc.Id}'")));
        Assert.Contains($"\"SupplierId\":\"{Supplier}\"", await Sql<string>($"SELECT {PL.Snapshot} FROM {PL.Table} WHERE {PL.DocumentId} = '{doc.Id}'"));
        // another supplier, same lines
        var cur = (await PDocs.GetAsync(Company.Id, doc.Id))!;
        var moved = Ok(await PDocs.UpdateAsync(Admin.Id, Company.Id, doc.Id, cur.Revision, new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, other, "jod", Day, 1, null, null, [new(Item, Unit, 2m, null)])));
        Assert.Equal(other, moved.PartyId);
        Assert.All((await Purchases.GetAsync(Company.Id, doc.Id))!.Lines, l => Assert.True(l.Stale));
        // re-pricing for the new supplier makes it current again; a currency change makes it stale again
        var again = Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 2, Prices((1, 5m, 0m))));
        Assert.All(again.Lines, l => { Assert.True(l.Verified); Assert.False(l.Stale); });
        var usd = await PDocs.UpdateAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, other, "usd", Day, 1, null, null, [new(Item, Unit, 2m, null)]));
        if (usd.IsOk) Assert.All((await Purchases.GetAsync(Company.Id, doc.Id))!.Lines, l => Assert.True(l.Stale));   // the document currency changed under the price
        else Assert.Fail($"the currency change must be possible for the test: {usd.Status} {usd.Code}");
    }

    [PostgresFact]
    public async Task Validation_and_gates_refuse_a_non_supplier_an_unregistered_type_a_missing_header_bad_prices_and_misplaced_dates()
    {
        await PreparePurchase();
        var doc = await NewPurchase();
        // no header yet: no prices
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 0, Prices((1, 1m, 0m))), ConfigStatus.Conflict, "purchase_header_required");
        await WithHeader(doc.Id);
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchaseHeaderInput(new string('x', 65), null, null)), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchaseHeaderInput("a\nb", null, null)), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, null, new PurchaseHeaderInput("a", null, null)), ConfigStatus.PreconditionRequired, "precondition_required");
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput("a", null, null)), ConfigStatus.PreconditionFailed, "revision_conflict");
        // lines: every line once, no unknown line, no duplicates, evidence required, price required, no negative price, no discount above 100, expected date for orders only
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, Prices((2, 1m, 0m))), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchasePricesInput([])), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchasePricesInput([new(1, 1m, 0m, null, "A"), new(1, 2m, 0m, null, "B")])), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchasePricesInput([new(1, 1m, 0m, null, " ")])), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchasePricesInput([new(1, null, 0m, null, "A")])), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, Prices((1, -1m, 0m))), ConfigStatus.Invalid, "validation_failed");
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, Prices((1, 1m, 101m))), ConfigStatus.Invalid, "validation_failed");
        Assert.Equal(0L, await Rows(PL.Table));
        var invoice = await NewPurchase(PurchaseDocumentTypes.SupplierInvoice);
        await WithHeader(invoice.Id);
        Refused(await Purchases.SetPricesAsync(Admin.Id, Company.Id, invoice.Id, 1, new PurchasePricesInput([new(1, 1m, 0m, new DateOnly(2026, 7, 1), "A")])), ConfigStatus.Invalid, "validation_failed");
        // a party that is not an active supplier is refused (a customer)
        var customer = await NewCustomerId("CU1");
        var forCustomer = await NewPurchase(party: customer);
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, forCustomer.Id, 0, new PurchaseHeaderInput("a", null, null)), ConfigStatus.Conflict, "supplier_required");
        // a document that is not of a purchase type is not a purchase document at all
        var plain = await NewDraft(Branch, Supplier, Item, Unit, "plain-key-0001");
        Assert.Null(await Purchases.GetRefAsync(Company.Id, plain.Id));
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, plain.Id, 0, new PurchaseHeaderInput("a", null, null)), ConfigStatus.NotFound, "purchase_document_not_found");
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, Guid.NewGuid(), 0, new PurchaseHeaderInput("a", null, null)), ConfigStatus.NotFound, "purchase_document_not_found");
        // a purchase type that the registry does not register is refused (fail closed: production registers none)
        var closed = new PurchaseDocumentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, new CommercialDocumentTypeRegistry([]), Pricing);
        Refused(await closed.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchaseHeaderInput("a", null, null)), ConfigStatus.Conflict, "purchase_type_not_registered");
        Assert.Equal(1L, (await Purchases.GetAsync(Company.Id, doc.Id))!.Header!.Revision);
    }

    [PostgresFact]
    public async Task Access_is_branch_scoped_pricing_needs_its_own_privileged_permission_and_an_invisible_document_answers_like_an_unknown_one()
    {
        await PreparePurchase();
        var other = await NewBranchId("PB2");
        var docA = await NewPurchase(); var docB = await NewPurchase(branch: other);
        // nobody can be GRANTED these codes through the API today (no preset holds them), so the test composition writes the role rows directly
        var viewerA = await PHolder([PermissionCatalog.Codes.PurchasingView], ScopeKind.Branch, Branch);
        var editorA = await PHolder([PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate], ScopeKind.Branch, Branch);
        var pricerA = await PHolder([PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate], ScopeKind.Branch, Branch);
        var priceOnly = await PHolder([PermissionCatalog.Codes.PurchasingPricingUpdate], ScopeKind.Branch, Branch);
        var (nobody, _) = await Member([PermissionCatalog.Codes.ItemsView], ScopeKind.Company, null);
        var header = new PurchaseHeaderInput("n-1", null, null);

        Assert.Equal(docA.Id, Ok(await PurchaseMgmt.GetAsync(viewerA.Id, Company.Id, docA.Id)).DocumentId);
        Refused(await PurchaseMgmt.GetAsync(viewerA.Id, Company.Id, docB.Id), ConfigStatus.NotFound, "purchase_document_not_found");          // another branch
        Refused(await PurchaseMgmt.GetAsync(viewerA.Id, Company.Id, Guid.NewGuid()), ConfigStatus.NotFound, "purchase_document_not_found");     // the same answer for an unknown id
        Refused(await PurchaseMgmt.GetAsync(nobody.Id, Company.Id, docA.Id), ConfigStatus.Forbidden, "forbidden");
        Refused(await PurchaseMgmt.SaveHeaderAsync(viewerA.Id, Company.Id, docA.Id, 0, header), ConfigStatus.Forbidden, "forbidden");           // view alone does not update
        Refused(await PurchaseMgmt.SaveHeaderAsync(editorA.Id, Company.Id, docB.Id, 0, header), ConfigStatus.NotFound, "purchase_document_not_found");
        Assert.Equal(1L, Ok(await PurchaseMgmt.SaveHeaderAsync(editorA.Id, Company.Id, docA.Id, 0, header)).Header!.Revision);
        Refused(await PurchaseMgmt.SetPricesAsync(editorA.Id, Company.Id, docA.Id, 1, Prices((1, 1m, 0m))), ConfigStatus.Forbidden, "forbidden");   // update without the pricing permission
        Refused(await PurchaseMgmt.SetPricesAsync(priceOnly.Id, Company.Id, docA.Id, 1, Prices((1, 1m, 0m))), ConfigStatus.Forbidden, "forbidden"); // pricing without update
        Assert.Equal(2L, Ok(await PurchaseMgmt.SetPricesAsync(pricerA.Id, Company.Id, docA.Id, 1, Prices((1, 1m, 0m)))).Header!.Revision);
        // the Company Administrator preset holds none of the purchasing codes: nobody can reach this today
        var roleApi = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, "purchasing-try", [PermissionCatalog.Codes.PurchasingView]);
        Assert.False(roleApi.IsOk);   // cannot_grant_permission: not even the administrator holds the code
        Assert.Empty(PresetHolders.Before0050.Where(d => d.Value.Permissions.Any(p => p.StartsWith("company.purchasing"))));
        foreach (var c in PermissionCatalog.Default.All.Select(p => p.Code).Where(p => p.StartsWith("company.purchasing"))) PresetHolders.AssertHeldOnlyAsTheMatrixSays(c);   // system 0050: purchasing-clerk, purchase-pricing-manager
    }
}

public class PurchaseFoundationGuardTests : PurchaseTestBase
{
    private string InsertHeader(Guid doc, string? number = null, long revision = 1) =>
        $"INSERT INTO {PH.Table} ({PH.DocumentId}, {PH.SupplierDocumentNumber}, {PH.SupplierDocumentKey}, {PH.Revision}, {PH.CreatedBy}, {PH.CreatedAtUtc}, {PH.UpdatedBy}, {PH.UpdatedAtUtc}) " +
        $"VALUES ('{doc}', {(number is null ? "NULL" : $"'{number}'")}, {(number is null ? "NULL" : $"upper('{number}')")}, {revision}, '{Admin.Id}', now(), '{Admin.Id}', now())";

    private string InsertLine(Guid doc, int line, Guid item, Guid unit, string qty, string currency = "JOD", string price = "1", string net = "1", string lineNet = "2", string hash = null!, Guid? party = null) =>
        $"INSERT INTO {PL.Table} ({PL.DocumentId}, {PL.LineNo}, {PL.ItemId}, {PL.UnitId}, {PL.PartyId}, {PL.Quantity}, {PL.Currency}, {PL.UnitPrice}, {PL.DiscountPercent}, {PL.NetUnitPrice}, {PL.LineNet}, {PL.PriceSource}, {PL.EvidenceReference}, {PL.SnapshotVersion}, {PL.Snapshot}, {PL.SnapshotHash}, {PL.SealedBy}, {PL.SealedAtUtc}) " +
        $"VALUES ('{doc}', {line}, '{item}', '{unit}', '{party ?? Supplier}', {qty}, '{currency}', {price}, 0, {net}, {lineNet}, 1, 'e', 'purchase-pricing-snapshot-v1', '{{}}', '{hash ?? new string('a', 64)}', '{Admin.Id}', now())";

    [PostgresFact]
    public async Task A_header_is_written_only_for_a_draft_of_a_purchase_type_one_revision_step_at_a_time_and_never_removed()
    {
        await PreparePurchase();
        var doc = await NewPurchase();
        var plain = await NewDraft(Branch, Supplier, Item, Unit, "plain-key-0001");
        Assert.Equal(Guard, await Fails(InsertHeader(plain.Id)));                      // not a purchase type
        Assert.Equal(Guard, await Fails(InsertHeader(doc.Id, revision: 2)));           // starts at revision 1
        Assert.Equal(Guard, await Fails(InsertHeader(doc.Id, revision: 0)));
        Assert.Equal((null, 1L), (await InTx(InsertHeader(doc.Id)), await Rows(PH.Table)));
        Assert.Equal(Unique, await Fails(InsertHeader(doc.Id)));
        Assert.Equal(Guard, await Fails($"UPDATE {PH.Table} SET {PH.Reference} = 'x' WHERE {PH.DocumentId} = '{doc.Id}'"));                                      // no revision step
        Assert.Equal(Guard, await Fails($"UPDATE {PH.Table} SET {PH.Revision} = 3 WHERE {PH.DocumentId} = '{doc.Id}'"));                                        // two steps
        Assert.Equal(Guard, await Fails($"UPDATE {PH.Table} SET {PH.CreatedBy} = gen_random_uuid(), {PH.Revision} = 2 WHERE {PH.DocumentId} = '{doc.Id}'"));     // identity fixed
        Assert.Equal(Check, await Fails($"UPDATE {PH.Table} SET {PH.SupplierDocumentNumber} = 'a', {PH.SupplierDocumentKey} = 'B', {PH.Revision} = 2 WHERE {PH.DocumentId} = '{doc.Id}'"));   // key must be the upper-case number
        Assert.Equal(Check, await Fails($"UPDATE {PH.Table} SET {PH.SupplierDocumentNumber} = 'a', {PH.Revision} = 2 WHERE {PH.DocumentId} = '{doc.Id}'"));       // number without key
        Assert.Equal(Check, await Fails($"UPDATE {PH.Table} SET {PH.Reference} = ' padded ', {PH.Revision} = 2 WHERE {PH.DocumentId} = '{doc.Id}'"));
        Assert.Equal(Guard, await Fails($"DELETE FROM {PH.Table}"));
        Assert.Equal(Guard, await Fails($"TRUNCATE {PH.Table} CASCADE"));
        Assert.Equal(null, await Fails($"UPDATE {PH.Table} SET {PH.Reference} = 'ok', {PH.Revision} = 2 WHERE {PH.DocumentId} = '{doc.Id}'"));
        // once the document is no longer a draft the header is frozen and a new header is refused
        var other = await NewPurchase();
        Ok(await PDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), "x"));
        Assert.Equal(Guard, await Fails($"UPDATE {PH.Table} SET {PH.Reference} = 'late', {PH.Revision} = 3 WHERE {PH.DocumentId} = '{doc.Id}'"));
        Ok(await PDocs.CancelAsync(Admin.Id, Company.Id, other.Id, other.Revision, "x"));
        Assert.Equal(Guard, await Fails(InsertHeader(other.Id)));
    }

    [PostgresFact]
    public async Task A_line_names_a_line_of_its_document_with_the_same_item_unit_and_quantity_is_never_updated_and_changes_only_while_the_document_is_a_draft()
    {
        await PreparePurchase();
        var doc = await NewPurchase(quantities: [2m]);
        await WithHeader(doc.Id);
        var (item2, unit2) = await NewItemAndUnit("PU2");
        Assert.Equal(Guard, await Fails(InsertLine(doc.Id, 2, Item, Unit, "2")));         // no such document line
        Assert.Equal(Guard, await Fails(InsertLine(doc.Id, 1, item2, Unit, "2")));        // another item
        Assert.Equal(Guard, await Fails(InsertLine(doc.Id, 1, Item, unit2, "2")));        // another unit
        Assert.Equal(Guard, await Fails(InsertLine(doc.Id, 1, Item, Unit, "3")));         // another quantity
        Assert.Equal(Guard, await Fails(InsertLine(doc.Id, 1, Item, Unit, "2", currency: "USD")));
        Assert.Equal(Guard, await Fails(InsertLine(doc.Id, 1, Item, Unit, "2", party: await NewSupplierId("S9"))));   // priced for another supplier
        Assert.Equal(Check, await Fails(InsertLine(doc.Id, 1, Item, Unit, "2", price: "-1")));
        Assert.Equal(Check, await Fails(InsertLine(doc.Id, 1, Item, Unit, "2", price: "1", net: "2")));   // net above the price
        Assert.Equal(Check, await Fails(InsertLine(doc.Id, 1, Item, Unit, "2", hash: "XYZ")));
        Assert.Equal((null, 1L), (await InTx(InsertLine(doc.Id, 1, Item, Unit, "2")), await Rows(PL.Table)));
        Assert.Equal(Guard, await Fails($"UPDATE {PL.Table} SET {PL.EvidenceReference} = 'other'"));
        Assert.Equal(Guard, await Fails($"TRUNCATE {PL.Table}"));
        Assert.Equal(null, await Fails($"DELETE FROM {PL.Table} WHERE {PL.DocumentId} = '{doc.Id}'"));   // draft: the set may be replaced
        Assert.Equal(null, await InTx(InsertLine(doc.Id, 1, Item, Unit, "2")));
        Ok(await PDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), "x"));
        Assert.Equal(Guard, await Fails($"DELETE FROM {PL.Table} WHERE {PL.DocumentId} = '{doc.Id}'"));  // frozen with the document
        Assert.Equal(1L, await Rows(PL.Table));
    }

    [PostgresFact]
    public async Task The_duplicate_supplier_invoice_number_is_refused_per_supplier_among_non_cancelled_invoices_and_a_supplier_change_rechecks_it()
    {
        await PreparePurchase();
        var s2 = await NewSupplierId("S2");
        var a = await NewPurchase(PurchaseDocumentTypes.SupplierInvoice); var b = await NewPurchase(PurchaseDocumentTypes.SupplierInvoice);
        var c = await NewPurchase(PurchaseDocumentTypes.SupplierInvoice, s2); var order1 = await NewPurchase(); var order2 = await NewPurchase();
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, a.Id, 0, new PurchaseHeaderInput("INV-1", null, null)));
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, b.Id, 0, new PurchaseHeaderInput(" inv-1", null, null)), ConfigStatus.Conflict, "duplicate_supplier_invoice_number");   // case-insensitive, trimmed
        Assert.Equal(Unique, await Fails(InsertHeader(b.Id, "inv-1")));                                                                                                                      // the database says the same
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, c.Id, 0, new PurchaseHeaderInput("INV-1", null, null)));                                                                  // another supplier
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, order1.Id, 0, new PurchaseHeaderInput("INV-1", null, null)));                                                              // not an invoice: no rule
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, order2.Id, 0, new PurchaseHeaderInput("INV-1", null, null)));
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, b.Id, 0, new PurchaseHeaderInput("INV-2", null, null)));
        // changing b to the number of a is refused; so is moving b to a supplier that already holds its number
        Refused(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, b.Id, 1, new PurchaseHeaderInput("INV-1", null, null)), ConfigStatus.Conflict, "duplicate_supplier_invoice_number");
        // a cancelled invoice frees its number
        Ok(await PDocs.CancelAsync(Admin.Id, Company.Id, a.Id, await Rev(a.Id), "x"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {PH.Table} h JOIN {CD.Table} d ON d.{CD.Id} = h.{PH.DocumentId} WHERE d.{CD.Status} = 5"));
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, b.Id, 1, new PurchaseHeaderInput("INV-1", null, null)));
        // through the document service the refusal is the duplicate code, not a retryable concurrent change (review L2)
        var bNow = (await PDocs.GetAsync(Company.Id, b.Id))!;
        Refused(await PDocs.UpdateAsync(Admin.Id, Company.Id, b.Id, bNow.Revision, new CommercialDocumentInput(PurchaseDocumentTypes.SupplierInvoice, Branch, s2, "jod", Day, 1, null, null, [new(Item, Unit, 2m, null)])), ConfigStatus.Conflict, "duplicate_supplier_invoice_number");
        // direct SQL: the supplier of a draft invoice cannot move to a supplier that holds the same number on another live invoice
        Assert.Equal(Unique, await Fails($"UPDATE {CD.Table} SET {CD.PartyId} = '{s2}', {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{b.Id}'"));
    }

    [PostgresFact]
    public async Task The_duplicate_check_is_refused_at_any_isolation_level_but_read_committed()
    {
        await PreparePurchase();
        var a = await NewPurchase(PurchaseDocumentTypes.SupplierInvoice);
        foreach (var level in new[] { System.Data.IsolationLevel.RepeatableRead, System.Data.IsolationLevel.Serializable })
        {
            await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(level);
            await using var cmd = new NpgsqlCommand(InsertHeader(a.Id, "ISO-1"), conn, tx);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal(Guard, ex.SqlState);
        }
        Assert.Equal(0L, await Rows(PH.Table));
    }
}

public class PurchaseFoundationConcurrencyTests : PurchaseTestBase
{
    [PostgresFact]
    public async Task Sixteen_parallel_saves_of_one_supplier_number_on_sixteen_invoices_let_exactly_one_win()
    {
        await PreparePurchase();
        var docs = new List<CommercialDocumentView>();
        for (var i = 0; i < 16; i++) docs.Add(await NewPurchase(PurchaseDocumentTypes.SupplierInvoice));
        var results = await Task.WhenAll(docs.Select(d => Purchases.SaveHeaderAsync(Admin.Id, Company.Id, d.Id, 0, new PurchaseHeaderInput("RACE-1", null, null))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal((ConfigStatus.Conflict, "duplicate_supplier_invoice_number"), (r.Status, r.Code)));
        Assert.Equal(1L, await Rows(PH.Table));
    }

    [PostgresFact]
    public async Task Parallel_edits_of_one_header_at_one_revision_let_exactly_one_win_and_a_parallel_cancellation_never_leaves_a_changed_header_on_a_cancelled_document()
    {
        await PreparePurchase();
        var doc = await NewPurchase();
        await WithHeader(doc.Id);
        var edits = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 1, new PurchaseHeaderInput($"N-{i}", null, null))));
        Assert.Equal(1, edits.Count(r => r.IsOk));
        Assert.All(edits.Where(r => !r.IsOk), r => Assert.Equal(ConfigStatus.PreconditionFailed, r.Status));
        Assert.Equal(2L, await Sql<long>($"SELECT {PH.Revision} FROM {PH.Table} WHERE {PH.DocumentId} = '{doc.Id}'"));
        // a save racing a cancellation: either order is consistent (the header is frozen when the document leaves the draft status). A save that commits first advances the commercial revision (F-371, D-441), so the
        // cancellation made at the older revision may be refused as revision_conflict; it is then repeated at the reloaded revision and must succeed (a cancelled document never keeps a changed header either way)
        var rev = (await PDocs.GetAsync(Company.Id, doc.Id))!.Revision;
        var save = Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 2, new PurchaseHeaderInput("LATE", null, null));
        var cancel = PDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, rev, "race");
        await Task.WhenAll(save, cancel);
        var cancelled = await cancel;
        if (!cancelled.IsOk)
        {
            Assert.Equal((ConfigStatus.PreconditionFailed, "revision_conflict"), (cancelled.Status, cancelled.Code));
            Assert.True((await save).IsOk);   // the only way the cancellation can lose its revision
            Ok(await PDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, (await PDocs.GetAsync(Company.Id, doc.Id))!.Revision, "race"));
        }
        Assert.Equal((short)5, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{doc.Id}'"));
        var saved = await save;
        Assert.True(saved.IsOk || saved.Code is "document_not_draft" or "invariant_violation", saved.Code);
        Assert.Equal(saved.IsOk ? 3L : 2L, await Sql<long>($"SELECT {PH.Revision} FROM {PH.Table} WHERE {PH.DocumentId} = '{doc.Id}'"));
    }
}

public class PurchaseFoundationFootprintTests : PurchaseTestBase
{
    private const string Counts =
        "SELECT COALESCE(string_agg(c.oid::regclass::text || '=' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %s', c.oid::regclass), false, true, '')))[1]::text, ';' ORDER BY c.oid::regclass::text), '') " +
        "FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE c.relkind IN ('r', 'p') AND s.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')";
    private async Task<Dictionary<string, long>> CompanyCounts() => (await Sql<string>(Counts)).Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=')).ToDictionary(p => p[0].Split('.')[^1].Trim('"'), p => long.Parse(p[1]));

    [PostgresFact]
    public async Task The_purchase_foundation_writes_only_its_two_tables_and_the_audit_stream_and_no_journal_stock_cost_number_or_cash_row()
    {
        await PreparePurchase();
        var doc = await NewPurchase();
        var before = await CompanyCounts();
        Assert.True(before.Count > 60);
        await WithHeader(doc.Id, "F-1");
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, Prices((1, 3m, 0m))));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 2, Prices((1, 4m, 5m))));
        var after = await CompanyCounts();
        var changed = after.Where(kv => before.GetValueOrDefault(kv.Key, -1) != kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value - before.GetValueOrDefault(kv.Key));
        Assert.Equal(new Dictionary<string, long> { [PH.Table] = 1, [PL.Table] = 1, [CompanySchema.CommercialDocumentEvent.Table] = 3, [CompanySchema.BusinessAudit.Table] = 3 }.OrderBy(kv => kv.Key), changed.OrderBy(kv => kv.Key));
        Assert.Equal((0L, 0L), (after[CompanySchema.JournalEntry.Table], after[CompanySchema.NumberIssue.Table]));
        Assert.Equal(0L, after[CompanySchema.StockDocument.Table]);
        Assert.Equal(4L, await Sql<long>($"SELECT {CD.Revision} FROM {CD.Table} WHERE {CD.Id} = '{doc.Id}'"));   // F-371 (D-441): each of the three purchase edits is an edit of the document (revision +1, one Updated event); nothing else of it changes
    }
}

/// <summary>The REAL per-company runtime role (role-capable disposable cluster only): the services run under it without a missing grant, and the role can neither update a line nor delete a header, nor truncate either table.</summary>
public class PurchaseFoundationRuntimeRoleTests : PurchaseTestBase
{
    protected override bool RolesRequired => true;

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_runs_the_services_and_can_never_update_a_line_or_delete_a_header_or_truncate_either_table()
    {
        await PreparePurchase();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;
        var resolver = RealResolver();
        var tx = new CompanyAuditedTransactions(resolver, Audit, Clock);
        var registry = new CommercialDocumentTypeRegistry([.. PurchaseDocumentTypes.All]);
        var docs = new CommercialDocumentService(resolver, tx, Clock, registry, Pricing, Tax);
        var service = new PurchaseDocumentService(resolver, tx, Clock, registry, Pricing);
        var doc = Ok(await docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(PurchaseDocumentTypes.SupplierInvoice, Branch, Supplier, "jod", Day, 1, null, "runtime-key-0001", [new(Item, Unit, 2m, null)])));
        Assert.True((await service.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput("RT-1", null, null))).IsOk);
        Assert.True((await service.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 1, Prices((1, 3m, 0m)))).IsOk);
        Assert.True((await service.SetPricesAsync(Admin.Id, Company.Id, doc.Id, 2, Prices((1, 4m, 0m)))).IsOk);   // DELETE then INSERT under the role

        await using var rt = new NpgsqlConnection(cs);
        await rt.OpenAsync();
        await using (var who = new NpgsqlCommand("SELECT current_user::text", rt)) Assert.Equal(role, (string)(await who.ExecuteScalarAsync())!);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"UPDATE {PL.Table} SET {PL.EvidenceReference} = 'x'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DELETE FROM {PH.Table}"));
        foreach (var table in new[] { PH.Table, PL.Table })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"TRUNCATE {table} CASCADE"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"ALTER TABLE {table} DISABLE TRIGGER USER"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DROP TABLE {table} CASCADE"));
        }
        foreach (var function in new[] { PH.FnGuard, PL.FnGuard, CompanySchema.PurchaseDuplicateGuard.FnDocGuard })
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"CREATE OR REPLACE FUNCTION {function}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$"));
        // the rules hold for the role too: a revision-less header update and a mismatching line are refused by PostgreSQL
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, $"UPDATE {PH.Table} SET {PH.Reference} = 'x'"));
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try(rt, $"DELETE FROM {PL.Table} WHERE {PL.DocumentId} = '{Guid.NewGuid()}' OR true; UPDATE {CD.Table} SET {CD.Status} = 1 WHERE false; UPDATE {PH.Table} SET {PH.Revision} = {PH.Revision} + 5"));
    }
}

/// <summary>
/// MIGRATION ON EXISTING DATA (company 0046): a company database at migration 0045 that already holds drafts, cancelled documents and a sale-type document is migrated to 0046: every existing row keeps its meaning, nothing is
/// back-filled, the new tables are empty, and the first purchase header can then be written. Disposable cluster only.
/// </summary>
public class PurchaseFoundationExistingDataTests : PurchaseTestBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 45)];   // lazy (read during base construction); widened after the migration
    /// <summary>The runtime-access check requires the tables of the migration under test, so they exist EMPTY as placeholders while the old data is written; they are dropped again just before the migration.</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in new[] { PH.Table, PL.Table, CompanySchema.ItemMinStock.Table }.Concat(FlowModeTestTables.All).Concat(CommercialAccountingTestTables.All))   // the last five belong to migrations 0047 and 0048, which the migrator applies after 0046
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await create.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task Migrating_a_database_with_existing_documents_keeps_every_row_adds_two_empty_tables_and_then_accepts_the_first_purchase_header()
    {
        await Prepare();
        Branch = await NewBranchId("PB1"); Supplier = await NewSupplierId("S1"); (Item, Unit) = await NewItemAndUnit("PU1");
        Assert.Equal(0L, await Sql<long>("SELECT count(*) FROM information_schema.columns WHERE table_name = '" + PH.Table + "' AND column_name = '" + PH.DocumentId + "'"));   // the pre-0046 schema (placeholders only)
        var d1 = await NewDraft(Branch, Supplier, Item, Unit, "old-key-0001"); var d2 = await NewDraft(Branch, Supplier, Item, Unit, "old-key-0002");
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, d2.Id, d2.Revision, "old"));
        var before = (await Sql<long>($"SELECT count(*) FROM {CD.Table}"), await Sql<long>($"SELECT count(*) FROM {CL.Table}"), await Sql<string>($"SELECT string_agg({CD.Status}::text || ':' || {CD.Revision}::text, ',' ORDER BY {CD.Id}) FROM {CD.Table}"));

        Assert.Null(await InTx([$"DROP TABLE {PH.Table}", $"DROP TABLE {PL.Table}", $"DROP TABLE {CompanySchema.ItemMinStock.Table}", .. FlowModeTestTables.All.Concat(CommercialAccountingTestTables.All).Select(t => $"DROP TABLE {t}")]));
        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82, 83, 84, 85], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version is 46 or 47 or 48 or 49 or 50 or 51 or 52 or 53 or 54 or 55 or 56 or 57 or 58 or 59 or 60 or 61 or 62 or 63 or 64 or 65 or 66 or 67 or 68 or 69 or 70 or 71 or 72 or 73 or 74 or 75 or 76 or 77 or 78 or 79 or 80 or 81 or 82 or 83 or 84 or 85));   // the SAME list the resolver holds

        Assert.Equal(before, (await Sql<long>($"SELECT count(*) FROM {CD.Table}"), await Sql<long>($"SELECT count(*) FROM {CL.Table}"), await Sql<string>($"SELECT string_agg({CD.Status}::text || ':' || {CD.Revision}::text, ',' ORDER BY {CD.Id}) FROM {CD.Table}")));
        Assert.Equal((0L, 0L), (await Rows(PH.Table), await Rows(PL.Table)));
        // the old documents work as before (a draft can still be edited and cancelled) and the new guard is live
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, d1.Id, d1.Revision, "old"));
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var registry = new CommercialDocumentTypeRegistry([.. PurchaseDocumentTypes.All]);
        var pdocs = new CommercialDocumentService(Resolver, tx, Clock, registry, Pricing, Tax);
        var purchases = new PurchaseDocumentService(Resolver, tx, Clock, registry, Pricing);
        var po = Ok(await pdocs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day, 1, null, "new-key-00001", [new(Item, Unit, 2m, null)])));
        Assert.Equal(1L, Ok(await purchases.SaveHeaderAsync(Admin.Id, Company.Id, po.Id, 0, new PurchaseHeaderInput("A", null, null))).Header!.Revision);
        Assert.Equal(Guard, await Fails($"DELETE FROM {PH.Table}"));
        // running the migrator again changes nothing
        Assert.Equal(CompanyMigrationStatus.UpToDate, Assert.Single(await new CompanyMigrator(Options, Registry).MigrateAsync(), o => o.CompanyId == Company.Id).Status);
    }
}
