using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Licensing;
using Hasm.Infrastructure.Licensing.State;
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

    // ---- D-577 (Q-L43): licence read-only refuses a new draft and an edit; the Trial limit does not; failure is a refusal; reads and retention are not affected ----
    /// <summary>The reference adapter the wiring slice registers: the real licence policy answers the draft create-or-edit class (no mock of the rule itself). It records what it was asked.</summary>
    private sealed class PolicyGate(LicenceSnapshot? state, UsageSnapshot? usage) : IDraftWriteLicence
    {
        public List<LicensedOperation> Seen { get; } = [];
        public bool IsDraftWriteAllowed() { var r = new EnforcementRequest(LicensedOperation.DraftCreateOrEdit); Seen.Add(r.Operation); return LicenceEnforcementPolicy.Decide(state, usage, r).Allowed; }
    }
    private sealed class FuncGate(Func<bool> f) : IDraftWriteLicence { public bool IsDraftWriteAllowed() => f(); }

    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);
    private static readonly UsageSnapshot Low = new(1, 1, 1, 1, 0);
    private static LicenceSnapshot ReadOnly() => LicenceStateDerivation.Trial("license_absent", Low, Now) with { Capability = Capability.ReadOnly };

    [Fact]
    public void No_gate_registered_means_no_licence_state_exists_yet_and_changes_nothing()
    {
        Assert.Null(OfflineDraftService.DraftWriteLicenceGate(null));   // D-569: licensing is not activated; Cloud registers the gate
    }

    [Fact]
    public void Licence_read_only_refuses_a_new_draft_or_edit_with_the_existing_code()
    {
        var gate = new PolicyGate(ReadOnly(), Low);
        var v = OfflineDraftService.DraftWriteLicenceGate(gate)!;
        Assert.False(v.Accepted);
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, v.Code);
        Assert.Equal([LicensedOperation.DraftCreateOrEdit], gate.Seen);   // asks for exactly the draft-write class, nothing broader
    }

    [Fact]
    public void Every_licence_state_that_the_policy_calls_read_only_refuses_and_the_trial_states_allow()
    {
        var trialActive = LicenceStateDerivation.Trial("license_absent", Low, Now);
        Assert.Equal(Capability.TrialRules, trialActive.Capability);
        Assert.Null(OfflineDraftService.DraftWriteLicenceGate(new PolicyGate(trialActive, Low)));                                   // Trial: allowed
        var atLimit = new UsageSnapshot(1, 1, 1, 1, trialActive.Limits.TrialTransactions ?? 100);
        var limitState = LicenceStateDerivation.Trial("license_absent", atLimit, Now);
        Assert.Equal(LicenceStateKind.TrialLimitReached, limitState.Kind);
        Assert.Null(OfflineDraftService.DraftWriteLicenceGate(new PolicyGate(limitState, atLimit)));                                // Trial LIMIT: drafts stay allowed (D-577 mode 1)
        var over = new UsageSnapshot(500, 500, 500, 500, 0);
        var overState = LicenceStateDerivation.Trial("license_absent", over, Now);
        Assert.Equal(Capability.ReadOnly, overState.Capability);
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, OfflineDraftService.DraftWriteLicenceGate(new PolicyGate(overState, over))!.Code);   // unlicensed over limit: read-only
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, OfflineDraftService.DraftWriteLicenceGate(new PolicyGate(null, null))!.Code);       // no state: fail closed
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, OfflineDraftService.DraftWriteLicenceGate(new PolicyGate(trialActive, null))!.Code);
    }

    [Fact]
    public void A_failing_gate_is_a_refusal_fail_closed()
    {
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, OfflineDraftService.DraftWriteLicenceGate(new FuncGate(() => throw new InvalidOperationException("boom")))!.Code);
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, OfflineDraftService.DraftWriteLicenceGate(new FuncGate(() => false))!.Code);
        Assert.Null(OfflineDraftService.DraftWriteLicenceGate(new FuncGate(() => true)));
    }

    [Fact]
    public void Retention_and_reads_are_never_refused_by_the_licence_policy()
    {
        var ro = ReadOnly();
        foreach (var op in new[] { LicensedOperation.DraftRetain, LicensedOperation.Read, LicensedOperation.Report, LicensedOperation.Export, LicensedOperation.Backup, LicensedOperation.LicenceManagement })
            Assert.True(LicenceEnforcementPolicy.Decide(ro, Low, new EnforcementRequest(op)).Allowed, op.ToString());
        Assert.False(LicenceEnforcementPolicy.Decide(ro, Low, new EnforcementRequest(LicensedOperation.DraftCreateOrEdit)).Allowed);
        // the service consults the gate only inside ValidateAsync (a write dry run); EligibleTypes (a read) has no licence input
        var src = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Infrastructure", "OfflineDrafts", "OfflineDraftService.cs"));
        Assert.Equal(2, src.Split("DraftWriteLicenceGate(").Length - 1);   // exactly the definition and the single call in ValidateAsync
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, OfflineDraftService.ApprovalLicenseGate(true)!.Code);   // approval refusal kept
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
