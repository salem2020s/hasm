using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.1 (D-096): the central, fail-closed definition of a privileged permission or role.</summary>
public class PrivilegedAccessTests
{
    [Fact]
    public void Every_catalog_resource_is_classified_exactly_once_and_nothing_classified_is_missing_from_the_catalog()
    {
        var catalog = PermissionCatalog.Default.Resources.Select(r => r.Key).ToHashSet();
        var privileged = PrivilegedAccess.PrivilegedResources;
        var ordinary = PrivilegedAccess.OrdinaryResources;
        Assert.Empty(privileged.Intersect(ordinary));                                                         // never both
        Assert.Empty(catalog.Except(privileged).Except(ordinary));                                            // a new catalog resource must be classified on purpose
        Assert.Empty(privileged.Union(ordinary).Except(catalog));                                             // no stale entry
    }

    [Fact]
    public void The_exact_classification_is_pinned_so_flipping_any_entry_fails_a_test()
    {
        // review L1 of PR #172: an explicit expected list, not a rule derived from the table under test. Changing the classification is a deliberate, reviewed change to THIS list.
        Assert.Equal(
            ["access.assignments", "access.audit", "access.members", "access.mfapolicy", "access.roles", "company.approvalpolicies", "company.attachmentquota", "company.attachmentretention", "company.attachmentssensitive", "company.backdatedposting",
             "company.cashaccountssensitive", "company.commercialaccounting", "company.compensationplans", "company.costcenterpolicies", "company.flowmode", "company.fxclassification", "company.journalsoftclosed", "company.ledgersettings", "company.migration", "company.migration.profile", "company.purchasemappings", "company.purchasing.pricing", "company.reconciliation", "company.recurring", "company.reportdesigner", "company.settings", "company.stockexpiry", "company.stockreassignment", "company.stocktracking"],
            PrivilegedAccess.PrivilegedResources.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(["company.cashaccounts.activate", "company.cashaccounts.update", "company.cashtransfers.reverse", "company.cashtransfers.update", "company.cashvouchers.reverse", "company.cashvouchers.update", "company.cheques.transition", "company.imports.configure", "company.printtemplates.publish", "company.printtemplates.retire", "company.purchasing.update", "company.sales.update"], PrivilegedAccess.PrivilegedPermissions.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(
            [PermissionAction.Approve, PermissionAction.FinalClose, PermissionAction.NegativeException, PermissionAction.Override, PermissionAction.Reopen],
            PrivilegedAccess.PrivilegedActions.OrderBy(a => a.ToString(), StringComparer.Ordinal).ToArray());
        Assert.All(PermissionCatalog.Default.Resources.Where(r => r.Key.StartsWith("access.", StringComparison.Ordinal)), r => Assert.Contains(r.Key, PrivilegedAccess.PrivilegedResources));   // every access.* resource is privileged
    }

    [Fact]
    public void Role_grant_member_audit_and_security_settings_permissions_are_privileged()
    {
        foreach (var code in PermissionCatalog.Default.All.Where(p => PrivilegedAccess.PrivilegedResources.Contains(p.Resource.Key)).Select(p => p.Code))
            Assert.True(PrivilegedAccess.IsPrivilegedPermission(code), code);
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.MembersView));            // even viewing is classified: when in doubt it counts
    }

    [Fact]
    public void Approval_override_reopen_final_close_and_negative_exception_are_privileged_on_every_resource()
    {
        foreach (var p in PermissionCatalog.Default.All.Where(p => PrivilegedAccess.PrivilegedActions.Contains(p.Action)))
            Assert.True(PrivilegedAccess.IsPrivilegedPermission(p.Code), p.Code);
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.JournalApprove));
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.FiscalReopenApprove));
    }

    [Fact]
    public void Ordinary_business_permissions_are_not_privileged()
    {
        foreach (var code in new[] { "company.items.view", "company.items.create", "company.journal.create", "company.journal.post", "company.stockdocs.submit", "company.ledgerreports.export", "company.pricing.configure" })
            Assert.False(PrivilegedAccess.IsPrivilegedPermission(code), code);
    }

    [Theory]
    [InlineData("company.attachmentssensitive.view")]
    [InlineData("company.attachmentssensitive.upload")]            // authorizes the encryption-key rewrap of attachments (review M3 of PR #133)
    [InlineData("company.journalsoftclosed.post")]                  // override-like: posting into a soft-closed period
    [InlineData("company.imports.configure")]                       // import maintenance, including the key rewrap of imported files
    [InlineData("company.attachmentretention.hold")]               // Phase R R1: retention policy, legal holds and attachment deletion
    [InlineData("company.attachmentretention.execute")]
    [InlineData("company.compensationplans.create")]              // Phase 3.8D step 5: planning, approving and executing a compensation plan rewrites the cost history
    [InlineData("company.compensationplans.approve")]
    [InlineData("company.compensationplans.execute")]
    [InlineData("company.stocktracking.view")]                      // Phase 3.8C S3a (D-486)
    [InlineData("company.stocktracking.configure")]                 // Phase 3.8C S3a (D-486)
    [InlineData("company.stockreassignment.view")]                  // Phase 3.8C S4b (D-485): the reassignment changes which lot holds stock
    [InlineData("company.stockreassignment.create")]
    [InlineData("company.stockreassignment.submit")]
    [InlineData("company.stockreassignment.approve")]
    [InlineData("company.migration.analyze")]                       // D-639: resource privileged (Analyze is not a privileged action)
    [InlineData("company.backdatedposting.override")]               // D-639: Override is privileged by action and the resource is privileged
    [InlineData("company.exchangerates.closing.approve")]           // D-639: privileged BY ACTION (Approve)
    [InlineData("company.allocations.unallocate.approve")]          // D-637/D-638: privileged BY ACTION (Approve), the only privileged allocation code
    [InlineData("company.reconciliation.export")]                   // LW-M14 wiring (D-638): the resource is privileged, so its export code is
    [InlineData("company.stocktracking.export")]                    // LW-M14 wiring (D-638): Company scope of its privileged resource; a warehouse restriction is not available
    [InlineData("company.stockexpiry.correct")]                     // Phase 3.8C S3b (D-483): correcting an expiry date can make expired stock dispatchable again
    public void Permissions_that_authorize_key_rewrap_or_override_a_control_are_privileged(string code) => Assert.True(PrivilegedAccess.IsPrivilegedPermission(code), code);

    [Theory]
    [InlineData("company.imports.view")]
    [InlineData("company.attachments.view")]
    [InlineData("company.attachments.upload")]
    [InlineData("company.allocations.view")]                        // D-637/D-638: ordinary again (supersedes the C1b review M-1 privileged choice)
    [InlineData("company.allocations.allocate")]
    [InlineData("company.allocations.unallocate.request")]
    [InlineData("company.reservations.view")]                       // D-639 (D-257): ordinary, no override code exists
    [InlineData("company.reservations.create")]
    [InlineData("company.reservations.release")]
    [InlineData("company.exchangerates.create")]                    // D-639: entering a closing rate stays ordinary (the maker); only the confirmation is privileged
    [InlineData("company.documentreports.export")]                  // LW-M14 wiring (D-638)
    [InlineData("company.numbering.export")]
    public void Their_ordinary_neighbours_stay_ordinary(string code) => Assert.False(PrivilegedAccess.IsPrivilegedPermission(code), code);

    [Fact]
    public void The_lwm14_catalogue_only_codes_have_the_decided_scope_and_the_resources_are_classified()
    {
        var c = PermissionCatalog.Default;
        foreach (var (code, scope) in new[] { ("company.documentreports.export", ScopeKind.Branch), ("company.allocations.view", ScopeKind.Branch), ("company.allocations.allocate", ScopeKind.Branch), ("company.allocations.unallocate.request", ScopeKind.Branch), ("company.allocations.unallocate.approve", ScopeKind.Branch), ("company.numbering.export", ScopeKind.Company), ("company.reconciliation.export", ScopeKind.Company), ("company.stocktracking.export", ScopeKind.Company) })
        {
            Assert.True(c.TryGet(code, out var p), code);
            Assert.Equal(scope, p.Resource.Scope);
        }
        Assert.True(c.TryGet("company.commercialdocs.flow", out _));    // created by CU-1 (D-642), ordinary
        Assert.DoesNotContain(c.All, p => p.Code.StartsWith("company.reservations.", StringComparison.Ordinal) && p.Code.EndsWith(".override", StringComparison.Ordinal));
    }

    [Fact]
    public void The_permission_prerequisite_codes_of_d639_have_the_decided_scope_class_and_no_extras()
    {
        var c = PermissionCatalog.Default;
        foreach (var (code, scope, privileged) in new[]
        {
            ("company.migration.analyze", ScopeKind.Company, true), ("company.reservations.view", ScopeKind.Warehouse, false), ("company.reservations.create", ScopeKind.Warehouse, false),
            ("company.reservations.release", ScopeKind.Warehouse, false), ("company.exchangerates.closing.approve", ScopeKind.Company, true), ("company.backdatedposting.override", ScopeKind.Company, true),
        })
        {
            Assert.True(c.TryGet(code, out var p), code);
            Assert.Equal(scope, p.Resource.Scope);
            Assert.Equal(privileged, PrivilegedAccess.IsPrivilegedPermission(code));
        }
        // the resource sets are exactly the pinned ones (no code beyond the six exists for these resources)
        Assert.Contains("company.migration.analyze", c.All.Select(p => p.Code));   // CU-1 (D-642) adds prepare/approve/apply/accept and profile.request/approve: pinned in the D-642 test
        Assert.Equal(["company.reservations.create", "company.reservations.release", "company.reservations.view"], c.All.Where(p => p.Code.StartsWith("company.reservations.", StringComparison.Ordinal)).Select(p => p.Code).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(["company.exchangerates.closing.approve"], c.All.Where(p => p.Code.StartsWith("company.exchangerates.closing.", StringComparison.Ordinal)).Select(p => p.Code).ToArray());
        Assert.Equal(["company.backdatedposting.override"], c.All.Where(p => p.Code.StartsWith("company.backdatedposting.", StringComparison.Ordinal)).Select(p => p.Code).ToArray());
        // deliberately NOT created (D-639, D-642): the provisional `exchangerates.confirm` (it is closing.approve), reservation override (Q-R7); the FX run and migration duty codes were created later by D-642
        foreach (var code in new[] { "company.exchangerates.confirm", "company.reservations.override" })
            Assert.False(c.TryGet(code, out _), code);
        // no preset holds any of them and the Company Administrator is not widened
        foreach (var code in new[] { "company.migration.analyze", "company.reservations.view", "company.reservations.create", "company.reservations.release", "company.exchangerates.closing.approve", "company.backdatedposting.override" })
            Assert.DoesNotContain(LegacyPresets.Definitions.Where(d => d.Key != PresetRoles.MigrationAnalystId), d => d.Value.Permissions.Contains(code));   // the Migration Analyst (system migration 0049) holds analyze only
    }

    [Fact]
    public void The_cu1_codes_of_d642_have_the_decided_scope_class_and_no_extras_and_are_held_by_no_preset()
    {
        var c = PermissionCatalog.Default;
        (string Code, ScopeKind Scope, bool Privileged)[] expected =
        [
            ("company.migration.prepare", ScopeKind.Company, true), ("company.migration.approve", ScopeKind.Company, true), ("company.migration.apply", ScopeKind.Company, true), ("company.migration.accept", ScopeKind.Company, true),
            ("company.migration.profile.request", ScopeKind.Company, true), ("company.migration.profile.approve", ScopeKind.Company, true),
            ("company.fxrevaluation.request", ScopeKind.Company, false), ("company.fxrevaluation.approve", ScopeKind.Company, true), ("company.fxclassification.configure", ScopeKind.Company, true),
            ("company.reportdesigner.design", ScopeKind.Company, true), ("company.reportdesigner.run", ScopeKind.Company, true), ("company.reportdesigner.share", ScopeKind.Company, true),
            ("company.commercialdocs.flow", ScopeKind.Branch, false),
            ("company.cheques.register", ScopeKind.Branch, false), ("company.cheques.transition", ScopeKind.Branch, true),
            ("company.recurring.create", ScopeKind.Company, true), ("company.recurring.update", ScopeKind.Company, true), ("company.recurring.skip", ScopeKind.Company, true),
        ];
        foreach (var (code, scope, privileged) in expected)
        {
            Assert.True(c.TryGet(code, out var p), code);
            Assert.Equal(scope, p.Resource.Scope);
            Assert.Equal(privileged, PrivilegedAccess.IsPrivilegedPermission(code));
            Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code));
        }
        Assert.Equal(18, expected.Length);
        // the resource sets are exactly the pinned ones
        string[] Of(string prefix) => c.All.Where(p => p.Code.StartsWith(prefix, StringComparison.Ordinal)).Select(p => p.Code).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(["company.migration.accept", "company.migration.analyze", "company.migration.apply", "company.migration.approve", "company.migration.prepare", "company.migration.profile.approve", "company.migration.profile.request"], Of("company.migration."));
        Assert.Equal(["company.fxrevaluation.approve", "company.fxrevaluation.request"], Of("company.fxrevaluation."));
        Assert.Equal(["company.fxclassification.configure"], Of("company.fxclassification."));
        Assert.Equal(["company.reportdesigner.design", "company.reportdesigner.run", "company.reportdesigner.share"], Of("company.reportdesigner."));
        Assert.Equal(["company.cheques.register", "company.cheques.transition", "company.cheques.view"], Of("company.cheques."));
        Assert.Equal(["company.recurring.create", "company.recurring.retry", "company.recurring.skip", "company.recurring.update", "company.recurring.view"], Of("company.recurring."));
        // Q-FX-006 (OPEN) and the reconciliation close (V-36/V-37 design OPEN) get no code
        Assert.DoesNotContain(c.All, p => p.Code.StartsWith("company.fx", StringComparison.Ordinal) && !p.Code.StartsWith("company.fxrevaluation.", StringComparison.Ordinal) && !p.Code.StartsWith("company.fxclassification.", StringComparison.Ordinal));
        Assert.False(c.TryGet("company.reconciliation.close", out _));
        foreach (var code in new[] { "company.stockdocs.print", "company.stocktake.print", "company.cashtransfers.print", "company.cheques.stop", "company.cheques.settle", "company.cheques.create", "company.chequepolicy.configure" }) Assert.False(c.TryGet(code, out _), code);   // Q-RPT-003 (print codes not created now) and Q-CHQ-3/4/5 stay owner questions
        // every code of this decision is excluded from the Company Administrator seed (equal to its seed, not widened)
        foreach (var (code, _, _) in expected) Assert.DoesNotContain(code, PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions);
    }

    [Fact]
    public void Unknown_malformed_and_unclassified_codes_fail_closed()
    {
        foreach (var code in new[] { null, "", "nonsense", "company.unknownresource.view", "access.roles.frobnicate", " " })
            Assert.True(PrivilegedAccess.IsPrivilegedPermission(code), code ?? "(null)");
    }

    [Fact]
    public void A_role_is_privileged_when_it_is_the_company_administrator_preset_or_holds_any_privileged_permission()
    {
        Assert.True(PrivilegedAccess.IsPrivilegedRole(PresetRoles.CompanyAdministratorId, []));
        Assert.True(PrivilegedAccess.IsPrivilegedRole(null, ["company.items.view", "access.roles.view"]));
        Assert.True(PrivilegedAccess.IsPrivilegedRole(null, ["company.items.view", "not.a.permission"]));
        Assert.False(PrivilegedAccess.IsPrivilegedRole(null, ["company.items.view", "company.items.create"]));
        Assert.False(PrivilegedAccess.IsPrivilegedRole(null, []));
    }

    [Fact]
    public void Every_preset_role_is_classified_as_expected()
    {
        Assert.True(PrivilegedAccess.IsPrivilegedRole(PresetRoles.CompanyAdministratorId, PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions));
        Assert.True(PrivilegedAccess.IsPrivilegedRole(PresetRoles.AccessManagerId, PresetRoles.Definitions[PresetRoles.AccessManagerId].Permissions));
        Assert.True(PrivilegedAccess.IsPrivilegedRole(PresetRoles.AccessAuditorId, PresetRoles.Definitions[PresetRoles.AccessAuditorId].Permissions));
        foreach (var approver in new[] { PresetRoles.FiscalApproverId, PresetRoles.JournalApproverId, PresetRoles.ImportApproverId, PresetRoles.CommercialApproverId })
            Assert.True(PrivilegedAccess.IsPrivilegedRole(approver, PresetRoles.Definitions[approver].Permissions), approver.ToString());
    }
}
