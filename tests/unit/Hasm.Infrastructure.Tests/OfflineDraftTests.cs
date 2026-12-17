using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.OfflineDrafts;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class OfflineDraftTests
{
    private static readonly Guid Branch = Guid.NewGuid(), Party = Guid.NewGuid();

    // access and resolver are null on purpose: every case below must be decided BEFORE any state is read.
    private static OfflineDraftService Svc(params string[] registered) => new(null!, null!, new CommercialDocumentTypeRegistry(registered));

    private static CommercialDocumentInput Valid(string type = "quote_x") => new(type, Branch, Party, "USD", new DateOnly(2026, 12, 15), 1, null, "key-1234567890",
        [new CommercialLineInput(Guid.NewGuid(), Guid.NewGuid(), 2m, null)]);

    [Fact]
    public void Eligible_types_are_exactly_the_registered_set_in_ordinal_order()
    {
        var s = Svc("zeta_doc", "alpha_doc", "mid_doc");
        Assert.Equal(["alpha_doc", "mid_doc", "zeta_doc"], s.EligibleTypes().Select(t => t.DocType));
        Assert.Empty(Svc().EligibleTypes());
    }

    [Fact]
    public void Eligible_modes_follow_the_registry_role()
    {
        var reg = new CommercialDocumentTypeRegistry(["inv_doc", "dlv_doc"], roles: [("dlv_doc", PhysicalRole.ExecutesAlways)]);
        var list = new OfflineDraftService(null!, null!, reg).EligibleTypes();
        Assert.Equal([1, 2], list.Single(t => t.DocType == "inv_doc").Modes);
        Assert.Equal([2], list.Single(t => t.DocType == "dlv_doc").Modes);
    }

    [Fact]
    public async Task Null_input_and_unregistered_type_are_refused_before_any_read()
    {
        var s = Svc("quote_x");
        var none = await s.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), null);
        Assert.Equal(OfflineDraftCodes.InvalidRequest, none.Code);
        var nullInput = await s.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(null));
        Assert.Equal(OfflineDraftCodes.InvalidRequest, nullInput.Code);
        var other = await s.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(Valid("unknown_doc")));
        Assert.False(other.Accepted);
        Assert.Equal(OfflineDraftCodes.TypeNotEligible, other.Code);
    }

    [Fact]
    public async Task Shape_errors_are_listed_by_field()
    {
        var bad = new CommercialDocumentInput("quote_x", null, null, "us", null, 9, new string('x', 501), "short", [new CommercialLineInput(null, null, -1m, null)]);
        var v = await Svc("quote_x").ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(bad));
        Assert.Equal(OfflineDraftCodes.InvalidRequest, v.Code);
        var fields = v.Fields.Select(f => f.Field).ToHashSet();
        foreach (var f in new[] { "currency", "branchId", "partyId", "documentDate", "mode", "note", "idempotencyKey", "lines[0].itemId", "lines[0].unitId", "lines[0].quantity" })
            Assert.Contains(f, fields);
    }

    [Fact]
    public async Task Edit_needs_both_document_id_and_base_revision()
    {
        var s = Svc("quote_x");
        var a = await s.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(Valid(), Guid.NewGuid(), null));
        Assert.Contains(a.Fields, f => f.Field == "baseRevision");
        var b = await s.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(Valid(), null, 3));
        Assert.Contains(b.Fields, f => f.Field == "documentId");
    }

    [Fact]
    public async Task Separate_only_type_refuses_direct_mode()
    {
        var reg = new CommercialDocumentTypeRegistry(["dlv_doc"], roles: [("dlv_doc", PhysicalRole.ExecutesAlways)]);
        var v = await new OfflineDraftService(null!, null!, reg).ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(Valid("dlv_doc")));
        Assert.Contains(v.Fields, f => f.Field == "mode" && f.Code == "mode_not_allowed_for_type");
    }

    [Fact]
    public async Task Lines_with_sources_are_refused_fail_closed()
    {
        var src = new CommercialLineInput(Guid.NewGuid(), Guid.NewGuid(), 1m, null, [new LineSourceInput(Guid.NewGuid(), 1, 1, 1m)]);
        var v = await Svc("quote_x").ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(Valid() with { Lines = [src] }));
        Assert.Equal(OfflineDraftCodes.SourcesUnsupported, v.Code);
    }

    [Fact]
    public async Task License_expiry_never_blocks_a_draft_and_refuses_only_approval()
    {
        // create/edit/validate take no licence input at all: an expired licence cannot refuse them (PHASE-4.7 conflict rule 5)
        var s = Svc("quote_x");
        var create = await s.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(Valid() with { Lines = [new CommercialLineInput(null, null, -1m, null)] }));
        Assert.DoesNotContain(create.Fields, f => f.Code == OfflineDraftCodes.LicenseReadOnly);
        Assert.NotEqual(OfflineDraftCodes.LicenseReadOnly, create.Code);
        var edit = await s.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), new OfflineDraftRequest(Valid(), Guid.NewGuid(), null));
        Assert.NotEqual(OfflineDraftCodes.LicenseReadOnly, edit.Code);
        var src = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Infrastructure", "OfflineDrafts", "OfflineDraftService.cs"));
        Assert.Equal(1, src.Split("OfflineDraftCodes.LicenseReadOnly").Length - 1);   // referenced only by the approval gate
        Assert.DoesNotContain("LicenseGate(", src.Replace("ApprovalLicenseGate(", ""));
        // approval is the only refusal
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, OfflineDraftService.ApprovalLicenseGate(true)!.Code);
        Assert.Null(OfflineDraftService.ApprovalLicenseGate(false));
    }

    [Fact]
    public void The_ok_verdict_is_documented_as_exactly_the_checks_performed()
    {
        var contract = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "api-contracts", "offline-drafts.md"));
        Assert.Contains("NOT a promise of acceptance", contract);
        Assert.Contains("revalidates items, units, accounting period, price/currency rules and Trial/licence limits", contract);
        Assert.DoesNotContain("would be accepted now", contract);
    }

    [Fact]
    public void Vocabulary_is_closed_unique_and_every_code_is_documented_in_the_contract()
    {
        Assert.Equal(OfflineDraftCodes.All.Count, OfflineDraftCodes.All.Distinct().Count());
        var contract = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "api-contracts", "offline-drafts.md"));
        foreach (var c in OfflineDraftCodes.All) Assert.Contains($"`{c}`", contract);
    }

    [Fact]
    public void Contract_routes_exist_in_the_endpoint_class_and_it_is_mapped_through_the_setup_wrapper()
    {
        var root = RepositoryRoot();
        var contract = File.ReadAllText(Path.Combine(root, "docs", "api-contracts", "offline-drafts.md"));
        var endpoints = File.ReadAllText(Path.Combine(root, "src", "backend", "Hasm.Api", "LocalWork", "OfflineDraftsEndpoints.cs"));
        Assert.Contains("GET /api/v1/company/drafts/eligible-types", contract);
        Assert.Contains("POST /api/v1/company/drafts/validate", contract);
        Assert.Contains("\"/api/v1/company/drafts/eligible-types\"", endpoints);
        Assert.Contains("\"/api/v1/company/drafts/validate\"", endpoints);
        Assert.Contains("MapGet(\"/eligible-types\"", endpoints);
        Assert.Contains("MapPost(\"/validate\"", endpoints);
        // Q-L17 (deliberate change of the earlier PENDING-CLOUD pin): Program.cs maps it only through the setup wrapper, never the endpoint extension directly
        var program = File.ReadAllText(Path.Combine(root, "src", "backend", "Hasm.Api", "Program.cs"));
        Assert.Contains("app.MapHasmOfflineDrafts()", program);
        Assert.DoesNotContain("MapOfflineDraftsEndpoints()", program);
    }

    [Fact]
    public void The_offline_draft_code_writes_no_data_statements()
    {
        var root = RepositoryRoot();
        var nonQuery = 0;
        foreach (var f in Directory.EnumerateFiles(Path.Combine(root, "src", "backend", "Hasm.Infrastructure", "OfflineDrafts"), "*.cs"))
        {
            var text = File.ReadAllText(f);
            foreach (var w in new[] { "INSERT INTO", "DELETE FROM", "UPDATE {", "NEXTVAL", "CommitAsync", "AuditedTransactions", "AppendAudit" })
                Assert.DoesNotContain(w, text, StringComparison.OrdinalIgnoreCase);
            nonQuery += text.Split("ExecuteNonQueryAsync").Length - 1;
        }
        Assert.Equal(1, nonQuery);   // the single statement is SET TRANSACTION READ ONLY
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
