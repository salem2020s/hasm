using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;
using AR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentDueDate;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared composition of the LW-M14 M-F tests: sales invoice = receivable target, sales return = credit source (the test composition the production does not have), a sealed due date written by a test trigger (the product has no due-date producer yet).</summary>
public abstract class AllocationReadTestBase : Lw14TestBase
{
    protected const string Base = "/api/v1/company/receivables";
    protected static readonly string[] View = [PermissionCatalog.Codes.ReceivablesView];
    protected Guid Branch1, Branch2, Customer, Item, Approver, Approver2;
    protected new Guid Unit;
    protected AllocationService Alloc = null!;

    private static AllocatableDocumentTypes Composition() => new(new Dictionary<string, DocumentTypeClassification>
    {
        [SalesDocumentTypes.SalesInvoice] = new(AllocationDirection.Receivable, "test composition"),
        [SalesDocumentTypes.SalesReturn] = new(AllocationDirection.Receivable, "test composition", MaySource: true),
    });

    private sealed class Types : IReceivableDocumentTypes
    {
        public IReadOnlyCollection<string> Receivable => [SalesDocumentTypes.SalesInvoice];
        public IReadOnlyCollection<string> Payable => [];
    }

    protected async Task Start(bool allocatable = true)
    {
        await StartLw14Async(s =>
        {
            if (allocatable) { s.AddSingleton<IAllocatableDocumentTypes>(Composition()); s.AddSingleton<IReceivableDocumentTypes>(new Types()); }
            s.AddHasmAllocationRead();
        }, e => e.MapAllocationReadEndpoints());
        Branch1 = await NewBranchId("AB1"); Branch2 = await NewBranchId("AB2"); Customer = await NewCustomerId("AC1"); (Item, Unit) = await NewItemAndUnit("AI1"); Approver = await NewApprover(); Approver2 = await NewApprover();
        Alloc = new AllocationService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Composition());
    }

    /// <summary>From now on an approval seals document date + 30 days as the due date (the test stand-in for the unbuilt due-date producer).</summary>
    protected Task SealDueDates() => Sql($@"CREATE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
            IF OLD.{CD.Status} = 2 AND NEW.{CD.Status} = 3 THEN NEW.{DD.DueDate} := NEW.{CD.DocumentDate} + 30; NEW.{DD.TermsDaysSealed} := 30; END IF; RETURN NEW; END; $$;
            CREATE TRIGGER r_aa_zz_seal BEFORE UPDATE ON {CD.Table} FOR EACH ROW EXECUTE FUNCTION zz_seal();");

    protected Task<Hasm.Infrastructure.Commercial.CommercialDocumentView> Invoice(Guid branch, decimal qty, int dayOffset = 0, Guid? customer = null) =>
        ApprovedSale(SalesDocumentTypes.SalesInvoice, branch, customer ?? Customer, Approver, Day.AddDays(dayOffset), null, (Item, Unit, qty));

    protected Task<Hasm.Infrastructure.Commercial.CommercialDocumentView> Credit(Guid branch, decimal qty) =>
        ApprovedSale(SalesDocumentTypes.SalesReturn, branch, Customer, Approver, Day, null, (Item, Unit, qty));

    protected async Task<AllocationRecordView> Allocate(Guid creditId, Guid invoiceId, decimal amount, string key)
    {
        var req = Ok(await Alloc.RequestAsync(Admin.Id, Company.Id, new AllocationInput(AllocationDirection.Receivable, AllocationSourceKind.Document, creditId, invoiceId, amount, key)));
        return Ok(await Alloc.ApproveAsync(Approver2, Company.Id, req.Id));
    }

    protected static JsonElement Json(string body) => JsonDocument.Parse(body).RootElement;
    protected static string Suggest(Guid source, string amount, string? extra = null) => $"{Base}/allocation-suggestion?sourceKind=document&sourceId={source}&sourceOpenAmount={amount}{extra}";
}

/// <summary>LW-M14 M-F: the allocation read surface over real HTTP and PostgreSQL (read only; records created through the real AllocationService). Disposable cluster only.</summary>
public class AllocationReadEndpointTests : AllocationReadTestBase
{
    [PostgresFact]
    public async Task Suggestion_is_the_pure_due_date_proposal_over_the_real_open_items_with_undated_kept_apart_and_nothing_written()
    {
        await Start();
        var undated = await Invoice(Branch1, 3m);                 // approved before the seal trigger exists: no due date, never proposed
        await SealDueDates();
        var late = await Invoice(Branch1, 5m, 20);                 // gross 58, due Day+50
        var early = await Invoice(Branch1, 10m, 0);                // gross 116, due Day+30
        var credit = await Credit(Branch1, 10m);
        Assert.Equal(116m, early.TotalGross); Assert.Equal(58m, late.TotalGross);
        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        var rows = await Sql<long>($"SELECT count(*) FROM {AR.Table}");

        var r = await Get(Suggest(credit.Id, "150"), cookie);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal("no-store", r.Raw.Headers.CacheControl?.ToString());
        var j = Json(r.Body);
        Assert.Equal("registered", j.GetProperty("allocatableTypes").GetString());
        Assert.False(j.GetProperty("sourceOpenAmountVerified").GetBoolean());
        Assert.False(j.GetProperty("partialScope").GetBoolean());
        Assert.Equal("receivable", j.GetProperty("direction").GetString());
        var lines = j.GetProperty("lines").EnumerateArray().Select(l => (l.GetProperty("documentId").GetGuid(), l.GetProperty("amount").GetString())).ToList();
        Assert.Equal([(early.Id, "116"), (late.Id, "34")], lines);
        Assert.Equal("0", j.GetProperty("unallocated").GetString());
        Assert.Equal([undated.Id], j.GetProperty("undated").EnumerateArray().Select(x => x.GetGuid()).ToList());

        // an amount smaller than the first item: partial first line, the rest of the items are not proposed
        var small = Json((await Get(Suggest(credit.Id, "100.5"), cookie)).Body);
        Assert.Equal([(early.Id, "100.5")], small.GetProperty("lines").EnumerateArray().Select(l => (l.GetProperty("documentId").GetGuid(), l.GetProperty("amount").GetString())).ToList());
        // two runs identical
        Assert.Equal(r.Body, (await Get(Suggest(credit.Id, "150"), cookie)).Body);
        Assert.Equal(rows, await Sql<long>($"SELECT count(*) FROM {AR.Table}"));
    }

    [PostgresFact]
    public async Task Records_by_id_and_by_document_show_state_and_remaining_and_an_allocated_invoice_leaves_the_open_items()
    {
        await Start();
        await SealDueDates();
        var inv = await Invoice(Branch1, 10m); var other = await Invoice(Branch1, 5m, 5);
        var credit = await Credit(Branch1, 10m);
        var approval = await Allocate(credit.Id, inv.Id, 116m, "alloc-read-0001");
        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));

        var one = Json((await Get($"{Base}/allocations/{approval.Id}", cookie)).Body);
        Assert.Equal("approval", one.GetProperty("record").GetProperty("kind").GetString());
        Assert.Equal("active", one.GetProperty("state").GetString());
        Assert.Equal("116", one.GetProperty("record").GetProperty("amount").GetString());
        Assert.Equal("116", one.GetProperty("record").GetProperty("remaining").GetString());
        Assert.Equal(inv.Id, one.GetProperty("record").GetProperty("targetDocumentId").GetGuid());

        var forDoc = Json((await Get($"{Base}/documents/{inv.Id}/allocations", cookie)).Body);
        Assert.Equal([approval.Id], forDoc.GetProperty("allocations").EnumerateArray().Select(a => a.GetProperty("id").GetGuid()).ToList());
        Assert.False(forDoc.GetProperty("partialScope").GetBoolean());
        Assert.Empty(Json((await Get($"{Base}/documents/{other.Id}/allocations", cookie)).Body).GetProperty("allocations").EnumerateArray());

        // the fully allocated invoice is no longer open: only the other one is proposed
        var s = Json((await Get(Suggest(credit.Id, "500"), cookie)).Body);
        Assert.Equal([other.Id], s.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("documentId").GetGuid()).ToList());
        Assert.Equal("442", s.GetProperty("unallocated").GetString());   // 500 - 58

        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{Base}/allocations/{Guid.NewGuid()}", cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{Base}/documents/{Guid.NewGuid()}/allocations", cookie)).Status);
    }

    [PostgresFact]
    public async Task Branch_scope_hides_other_branches_in_suggestions_records_and_lists_and_says_partial_scope()
    {
        await Start();
        await SealDueDates();
        var mine = await Invoice(Branch1, 10m); var theirs = await Invoice(Branch2, 5m, 3);
        var credit = await Credit(Branch1, 10m);
        var crossBranch = await Allocate(credit.Id, theirs.Id, 58m, "alloc-read-0002");
        var cookie = await SignIn(await Holder(View, ScopeKind.Branch, Branch1));

        var s = Json((await Get(Suggest(credit.Id, "500"), cookie)).Body);
        Assert.True(s.GetProperty("partialScope").GetBoolean());
        Assert.Equal([mine.Id], s.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("documentId").GetGuid()).ToList());
        // the record's target is in a hidden branch: not found, and the source document's list drops it and says so
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{Base}/allocations/{crossBranch.Id}", cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{Base}/documents/{theirs.Id}/allocations", cookie)).Status);
        var list = Json((await Get($"{Base}/documents/{credit.Id}/allocations", cookie)).Body);
        Assert.Empty(list.GetProperty("allocations").EnumerateArray());
        Assert.True(list.GetProperty("partialScope").GetBoolean());
        // a source in a hidden branch is not found
        var otherBranchCredit = await Credit(Branch2, 1m);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Suggest(otherBranchCredit.Id, "10"), cookie)).Status);
        // the holder of the other branch sees the record
        var cookie2 = await SignIn(await Holder(View, ScopeKind.Branch, Branch2));
        Assert.Equal(HttpStatusCode.OK, (await Get($"{Base}/allocations/{crossBranch.Id}", cookie2)).Status);
    }

    [PostgresFact]
    public async Task Authorization_precedes_validation_and_malformed_or_inconsistent_input_is_a_400_naming_the_field()
    {
        await Start();
        var inv = await Invoice(Branch1, 1m); var credit = await Credit(Branch1, 1m);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(Suggest(credit.Id, "10"), null)).Status);
        var nobody = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null));
        foreach (var path in new[] { Suggest(credit.Id, "10"), $"{Base}/allocation-suggestion?junk=1", $"{Base}/allocations/{Guid.NewGuid()}", $"{Base}/allocations/not-a-guid", $"{Base}/documents/{inv.Id}/allocations" })
            Assert.Equal(HttpStatusCode.Forbidden, (await Get(path, nobody)).Status);

        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        async Task<string> Field(string path)
        {
            var r = await Get(path, cookie);
            Assert.Equal(HttpStatusCode.BadRequest, r.Status);
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
            return Json(r.Body).GetProperty("fields")[0].GetProperty("field").GetString()!;
        }
        Assert.Equal("junk", await Field($"{Base}/allocation-suggestion?junk=1"));
        Assert.Equal("sourceKind", await Field($"{Base}/allocation-suggestion?sourceId={credit.Id}&sourceOpenAmount=1"));
        Assert.Equal("sourceKind", await Field($"{Base}/allocation-suggestion?sourceKind=voucher&sourceId={credit.Id}&sourceOpenAmount=1"));
        Assert.Equal("sourceId", await Field($"{Base}/allocation-suggestion?sourceKind=document&sourceId=nope&sourceOpenAmount=1"));
        Assert.Equal("sourceOpenAmount", await Field($"{Base}/allocation-suggestion?sourceKind=document&sourceId={credit.Id}"));
        Assert.Equal("sourceOpenAmount", await Field(Suggest(credit.Id, "abc")));
        Assert.Equal("sourceOpenAmount", await Field(Suggest(credit.Id, "-5")));
        Assert.Equal("sourceOpenAmount", await Field(Suggest(credit.Id, "0")));
        Assert.Equal("sourceOpenAmount", await Field(Suggest(credit.Id, "1.1234567")));
        Assert.Equal("sourceOpenAmount", await Field(Suggest(credit.Id, "1&sourceOpenAmount=2")));
        Assert.Equal("currency", await Field(Suggest(credit.Id, "1", "&currency=ZZZZ")));
        Assert.Equal("partyId", await Field(Suggest(credit.Id, "1", $"&partyId={Customer}x")));
        Assert.Equal("id", await Field($"{Base}/allocations/not-a-guid"));
        Assert.Equal("documentId", await Field($"{Base}/documents/{Guid.Empty}/allocations"));
        // a party or currency that disagrees with the sealed source is refused, not used
        Assert.Equal("partyId", await Field(Suggest(credit.Id, "1", $"&partyId={Guid.NewGuid()}")));
        Assert.Equal("currency", await Field(Suggest(credit.Id, "1", "&currency=USD")));
        // an unknown source is a 404, an invoice (not a credit source) too
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Suggest(Guid.NewGuid(), "1"), cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Suggest(inv.Id, "1"), cookie)).Status);
        // stated party and currency that agree are accepted
        Assert.Equal(HttpStatusCode.OK, (await Get(Suggest(credit.Id, "1", $"&partyId={Customer}&currency=jod"), cookie)).Status);
    }

    [PostgresFact]
    public async Task A_production_like_composition_answers_an_empty_suggestion_that_says_why()
    {
        await Start(allocatable: false);
        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        var r = await Get(Suggest(Guid.NewGuid(), "100"), cookie);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        var j = Json(r.Body);
        Assert.Equal("none", j.GetProperty("allocatableTypes").GetString());
        Assert.Empty(j.GetProperty("lines").EnumerateArray());
        Assert.Equal("100", j.GetProperty("unallocated").GetString());
        Assert.False(j.GetProperty("sourceOpenAmountVerified").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{Base}/allocations/{Guid.NewGuid()}", cookie)).Status);
    }
}

/// <summary>LW-M14 M-F: isolation and hostile input of the allocation read surface. Disposable cluster only.</summary>
public class AllocationReadIsolationTests : AllocationReadTestBase
{
    [PostgresFact]
    public async Task A_session_reads_only_its_own_company_and_hostile_ids_and_methods_are_refused_cleanly()
    {
        await Start();
        await SealDueDates();
        var inv = await Invoice(Branch1, 10m); var credit = await Credit(Branch1, 10m);
        var approval = await Allocate(credit.Id, inv.Id, 50m, "alloc-read-0003");
        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.OK, (await Get($"{Base}/allocations/{approval.Id}", cookie)).Status);

        // a company id as a parameter is not a known parameter; the company is only the session's
        var other = await ReadyCompany();
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Suggest(credit.Id, "10", $"&companyId={other.Id}"), cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{Base}/allocations/{approval.Id}?companyId={other.Id}", cookie)).Status);
        var select = await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookie);
        Assert.NotEqual(HttpStatusCode.OK, select.Status);
        Assert.Equal(HttpStatusCode.OK, (await Get($"{Base}/allocations/{approval.Id}", cookie)).Status);

        foreach (var hostile in new[] { "&sourceOpenAmount=" + new string('9', 5000), "&partyId=" + Uri.EscapeDataString("' OR 1=1 --"), "&currency=" + Uri.EscapeDataString("<script>"), "&sourceKind=document%00" })
        {
            var r = await Get(Suggest(credit.Id, "10", hostile), cookie);
            Assert.True((int)r.Status is 400 or 414, $"{hostile[..Math.Min(30, hostile.Length)]}: {r.Status}");
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("   at ", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
        }
        var huge = await Get(Suggest(credit.Id, "10", "&" + string.Join("&", Enumerable.Range(0, 400).Select(i => $"k{i}=v"))), cookie);
        Assert.Equal(HttpStatusCode.BadRequest, huge.Status);
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
        {
            using var req = new HttpRequestMessage(method, $"{Base}/allocations/{approval.Id}"); req.Headers.Add("X-Hasm-Request", "1"); req.Headers.Add("Cookie", $"{CookieName}={cookie}");
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(req)).StatusCode);
        }
        // reads change nothing
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {AR.Table}"));
    }
}
