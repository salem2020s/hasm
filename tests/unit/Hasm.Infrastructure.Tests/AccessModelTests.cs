using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

public class AccessModelTests
{
    // Test catalog: the production catalog only has company-level administrative resources, so branch/warehouse
    // behavior is exercised with extra resources that exist only in tests.
    private static readonly PermissionCatalog Catalog = new(
    [
        .. PermissionCatalog.Default.Resources,
        new PermissionResource("docs.sample", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Create, PermissionAction.Approve, PermissionAction.Post]),
        new PermissionResource("stock.sample", ScopeKind.Warehouse, [PermissionAction.View, PermissionAction.Update]),
    ]);

    private static readonly Guid BranchA = Guid.NewGuid(), BranchB = Guid.NewGuid(), WarehouseX = Guid.NewGuid(), WarehouseY = Guid.NewGuid();

    private static GrantedRole Grant(ScopeKind kind, Guid? scopeId, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), kind, scopeId, permissions.ToHashSet());

    private static EffectivePermissions Eff(params GrantedRole[] grants) => new(Catalog, grants);

    [Fact]
    public void Catalog_codes_are_unique_valid_and_match_the_database_check()
    {
        var pattern = new Regex(@"^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*){1,3}$");
        Assert.All(PermissionCatalog.Default.All, p => Assert.Matches(pattern, p.Code));
        Assert.Equal(PermissionCatalog.Default.All.Count, PermissionCatalog.Default.All.Select(p => p.Code).Distinct().Count());
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([new("a.b", ScopeKind.Company, [PermissionAction.View]), new("a.b", ScopeKind.Company, [PermissionAction.View])]));
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([new("Bad Key", ScopeKind.Company, [PermissionAction.View])]));
    }

    [Fact]
    public void Preset_roles_only_reference_catalog_permissions_and_administrator_holds_everything_except_the_approval_of_fiscal_reopenings()
    {
        foreach (var (_, (_, permissions)) in PresetRoles.Definitions)
            Assert.All(permissions, code => Assert.True(PermissionCatalog.Default.TryGet(code, out _), code));
        // Segregation of duties: the APPROVAL of exceptional fiscal reopenings, of journal entries and of commercial documents is in the catalog but never in the Company Administrator preset; only Fiscal Approver / Journal Approver hold them.
        string[] approval = [PermissionCatalog.Codes.FiscalReopenApprove, PermissionCatalog.Codes.JournalApprove, PermissionCatalog.Codes.ImportsApprove, PermissionCatalog.Codes.CommercialApprove, PermissionCatalog.Codes.RetentionApprove,
            PermissionCatalog.Codes.CompensationPlansCreate, PermissionCatalog.Codes.CompensationPlansApprove, PermissionCatalog.Codes.CompensationPlansExecute /* Phase 3.8D step 5 and E3: no preset holds the plan codes until owner decision X4 */];
        // The cash and bank account codes (Phase 3.14 S1) are in the catalog but not yet in the preset: the grant is a system migration that waits for the owner's answer on the preset pattern; remove this exclusion with that migration.
        string[] pendingPresetGrant = [PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.CashAccountsCreate, PermissionCatalog.Codes.CashAccountsUpdate, PermissionCatalog.Codes.CashAccountsActivate, PermissionCatalog.Codes.CashAccountsSensitiveView];
        // The short-close code (D-201) is held by the dedicated preset Commercial Document Closer only (X4-PRESET-ROLE, D-254): Company Administrator is not widened.
        string[] dedicatedPreset = [PermissionCatalog.Codes.CommercialClose];
        // The cash voucher codes (Phase 3.14 S2a) are in the catalog and in NO preset role: Company Administrator is not widened, and a dedicated preset is a system migration with its own review (D-254).
        string[] noPreset = [PermissionCatalog.Codes.CashVouchersCreate, PermissionCatalog.Codes.CashVouchersUpdate, PermissionCatalog.Codes.CashVouchersSubmit, PermissionCatalog.Codes.CashVouchersCancel];
        // PA-7 (system migration 0046): approve, reverse and view of vouchers and transfers are held by the dedicated Cash Approver preset ONLY; Company Administrator is not widened and no create, update, submit or cancel code is in any preset.
        string[] cashApproverOnly = [PermissionCatalog.Codes.CashVouchersView, PermissionCatalog.Codes.CashVouchersApprove, PermissionCatalog.Codes.CashVouchersReverse, PermissionCatalog.Codes.CashTransfersView, PermissionCatalog.Codes.CashTransfersApprove, PermissionCatalog.Codes.CashTransfersReverse];
        Assert.All(cashApproverOnly, code => Assert.Equal(PresetRoles.CashApproverId, Assert.Single(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)).Key));
        Assert.All(noPreset, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The cash transfer codes (Phase 3.14 S3a) are likewise in the catalog and in NO preset role (fail-closed, D-254).
        string[] noPresetTransfers = [PermissionCatalog.Codes.CashTransfersCreate, PermissionCatalog.Codes.CashTransfersUpdate, PermissionCatalog.Codes.CashTransfersSubmit, PermissionCatalog.Codes.CashTransfersCancel];
        Assert.All(noPresetTransfers, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The purchasing codes (Phase 3.15 S1) are likewise in the catalog and in NO preset role (fail-closed, D-254, D-280).
        string[] noPresetPurchasing = [PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate];
        Assert.All(noPresetPurchasing, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The sales codes (Phase 3.16 S1) are likewise in the catalog and in NO preset role (fail-closed, D-254, the D-268 pattern).
        string[] noPresetSales = [PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.SalesUpdate];
        Assert.All(noPresetSales, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The company mode policy codes (Phase 3.13 G7, D-317) are likewise in the catalog and in NO preset role (fail-closed, D-254).
        string[] noPresetFlowMode = [PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeConfigure, PermissionCatalog.Codes.FlowModeApprove];
        Assert.All(noPresetFlowMode, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The reconciliation report code (Phase 3.13 S4-R1, D-318) is likewise in the catalog and in NO preset role (fail-closed).
        string[] noPresetReconciliation = [PermissionCatalog.Codes.ReconciliationView, "company.reconciliation.import", "company.reconciliation.match", "company.reconciliation.review", "company.reconciliation.acknowledge"];
        // LW-M12 intake: the print template and recurring document codes are in the catalog and in NO preset role (fail-closed; the Company Administrator is not widened).
        string[] noPresetLwm12 = ["company.recurring.view", "company.recurring.retry", "company.printtemplates.design", "company.printtemplates.publish", "company.printtemplates.retire", "company.printtemplates.print"];
        Assert.All(noPresetLwm12, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The purchase accounting mapping codes (Phase 3.15 S4a, D-313 Q-P1 A) are likewise in the catalog and in NO preset role (fail-closed, D-254).
        string[] noPresetPurchaseMappings = [PermissionCatalog.Codes.PurchaseMappingsView, PermissionCatalog.Codes.PurchaseMappingsConfigure, PermissionCatalog.Codes.PurchaseMappingsApprove];
        Assert.All(noPresetPurchaseMappings, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The commercial accounting mapping codes (Phase 3.13 S4a, D-322) are likewise in the catalog and in NO preset role (fail-closed).
        string[] noPresetCommercialAccounting = [PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure, PermissionCatalog.Codes.CommercialAccountingApprove, PermissionCatalog.Codes.CommercialAccountingRecreate];
        Assert.All(noPresetCommercialAccounting, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        // The cheque register and receivables read codes (Phase 3.19 / 3.17 read slices) are likewise in the catalog and in NO preset role (fail-closed).
        string[] noPresetChequeReceivables = [PermissionCatalog.Codes.ChequesView, PermissionCatalog.Codes.ReceivablesView];
        // LW-M14 wiring catalogue-only codes (D-638): in the catalog and in NO preset role (a preset grant needs the owner's exact-hash authorization, D-254).
        string[] noPresetLwm14 = ["company.documentreports.export", "company.numbering.export", "company.allocations.view", "company.allocations.allocate", "company.allocations.unallocate.request", "company.allocations.unallocate.approve", "company.reconciliation.export", "company.stocktracking.export"];
        // Permission prerequisites of the Local Batch 1 milestones (D-639): catalogue only, in NO preset role.
        string[] noPresetPrereq = ["company.migration.analyze", "company.reservations.view", "company.reservations.create", "company.reservations.release", "company.exchangerates.closing.approve", "company.backdatedposting.override"];
        // CU-1 remaining catalogue-only codes (D-642): catalogue only, in NO preset role.
        string[] noPresetCu1 = ["company.migration.prepare", "company.migration.approve", "company.migration.apply", "company.migration.accept", "company.migration.profile.request", "company.migration.profile.approve", "company.fxrevaluation.request", "company.fxrevaluation.approve", "company.fxclassification.configure", "company.reportdesigner.design", "company.reportdesigner.run", "company.reportdesigner.share", "company.commercialdocs.flow", "company.cheques.register", "company.cheques.transition", "company.recurring.create", "company.recurring.update", "company.recurring.skip"];
        Assert.All(noPresetCu1, code => Assert.Contains(code, PermissionCatalog.Default.All.Select(p => p.Code)));
        Assert.All(noPresetCu1, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        Assert.All(noPresetPrereq, code => Assert.Contains(code, PermissionCatalog.Default.All.Select(p => p.Code)));
        Assert.All(noPresetPrereq, code => Assert.DoesNotContain(LegacyPresets.Definitions.Where(d => d.Key != PresetRoles.MigrationAnalystId), d => d.Value.Permissions.Contains(code)));   // only the Migration Analyst (system migration 0049) holds company.migration.analyze
        Assert.All(noPresetLwm14, code => Assert.Contains(code, PermissionCatalog.Default.All.Select(p => p.Code)));
        Assert.All(noPresetLwm14, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        Assert.All(noPresetChequeReceivables, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        Assert.All(noPresetReconciliation, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        Assert.Equal(PresetRoles.CommercialDocumentCloserId, Assert.Single(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(PermissionCatalog.Codes.CommercialClose)).Key);
        // The attachment quota code (Phase 3.12 remainder, owner decision Q1 of 2026-12-11) is a DEDICATED permission: in the catalog and in NO preset role (a role must be created for it; the approval of an increase needs a second holder).
        string[] noPresetAttachmentQuota = [PermissionCatalog.Codes.AttachmentQuotaConfigure];
        Assert.All(noPresetAttachmentQuota, code => Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(code)));
        Assert.Equal(PermissionCatalog.Default.All.Select(p => p.Code).Except(noPresetAttachmentQuota).Except(approval).Except(pendingPresetGrant).Except(dedicatedPreset).Except(noPreset).Except(cashApproverOnly).Except(noPresetTransfers).Except(noPresetPurchasing).Except(noPresetSales).Except(noPresetFlowMode).Except(noPresetPurchaseMappings).Except(noPresetReconciliation).Except(noPresetLwm12).Except(noPresetChequeReceivables).Except(noPresetLwm14).Except(noPresetPrereq).Except(noPresetCu1).Except([PermissionCatalog.Codes.StockBalanceExport, PermissionCatalog.Codes.StockExpiryCorrect /* Phase 3.8C S3b, D-483: in no preset */, PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockTrackingConfigure /* Phase 3.8C S3a, D-486: in no preset */, PermissionCatalog.Codes.StockReassignmentView, PermissionCatalog.Codes.StockReassignmentCreate, PermissionCatalog.Codes.StockReassignmentSubmit, PermissionCatalog.Codes.StockReassignmentApprove /* Phase 3.8C S4b, D-485: in no preset */]).Except(noPresetCommercialAccounting).Order(), PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions.Order());
        Assert.Equal(PresetRoles.FiscalApproverId, Assert.Single(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(PermissionCatalog.Codes.FiscalReopenApprove)).Key);
        Assert.Equal(PresetRoles.JournalApproverId, Assert.Single(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(PermissionCatalog.Codes.JournalApprove)).Key);
    }

    [Fact]
    public void Migration_seed_equals_the_code_defined_preset_roles()
    {
        // The preset roles are seeded by migration 0004 and extended by the versioned migrations 0006 (company administration), 0007 (branches) 0008 (warehouses) and 0009 (fiscal calendar), 0010 (chart) and 0011 (general ledger foundation).
        var sql = string.Join('\n', MigrationScript.LoadEmbedded().Where(s => s.Version is 4 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16 or 17 or 18 or 19 or 20 or 21 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 29 or 30 or 34 or 36 or 41 or 46 or 49 or 50).Select(s => s.Sql));
        var seeded = Regex.Matches(sql, @"^\s*\('(?<id>5c1b0f6e-[0-9a-f-]+)', '(?<perm>[a-z.]+)'\)", RegexOptions.Multiline)
            .GroupBy(m => Guid.Parse(m.Groups["id"].Value))
            .ToDictionary(g => g.Key, g => g.Select(m => m.Groups["perm"].Value).Order().ToArray());
        Assert.Equal(PresetRoles.Definitions.Keys.Order(), seeded.Keys.Order());
        foreach (var (id, (_, permissions)) in LegacyPresets.Definitions)
            Assert.Equal(permissions.Order(), seeded[id]);
    }

    [Fact]
    public void No_grants_means_everything_is_denied()
    {
        var eff = Eff();
        foreach (var p in Catalog.All) Assert.False(eff.Has(p.Code, ScopeTarget.Company), p.Code);
        Assert.False(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchA)));
    }

    [Fact]
    public void Unknown_permission_codes_are_denied_even_when_a_role_lists_them()
    {
        var eff = Eff(Grant(ScopeKind.Company, null, "made.up.permission"));
        Assert.False(eff.Has("made.up.permission", ScopeTarget.Company));
        Assert.False(eff.Has("", ScopeTarget.Company));
        Assert.False(eff.Has(null!, ScopeTarget.Company));
    }

    [Fact]
    public void Company_wide_grant_covers_every_branch_and_warehouse()
    {
        var eff = Eff(Grant(ScopeKind.Company, null, "docs.sample.view", "stock.sample.view"));
        Assert.True(eff.Has("docs.sample.view", ScopeTarget.Company));
        Assert.True(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchA)));
        Assert.True(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchB)));
        Assert.True(eff.Has("stock.sample.view", ScopeTarget.Warehouse(WarehouseX)));
    }

    [Fact]
    public void Branch_grant_covers_only_its_own_branch()
    {
        var eff = Eff(Grant(ScopeKind.Branch, BranchA, "docs.sample.view", "docs.sample.approve"));
        Assert.True(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchA)));
        Assert.True(eff.Has("docs.sample.approve", ScopeTarget.Branch(BranchA)));
        Assert.False(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchB)));
        Assert.False(eff.Has("docs.sample.post", ScopeTarget.Branch(BranchA)));       // not in the role
        Assert.False(eff.Has("docs.sample.view", ScopeTarget.Company));               // "everywhere" needs a company-wide grant
        Assert.False(eff.Has("stock.sample.view", ScopeTarget.Warehouse(WarehouseX))); // branch grants do not cross into warehouses
    }

    [Fact]
    public void Warehouse_grant_covers_only_its_own_warehouse()
    {
        var eff = Eff(Grant(ScopeKind.Warehouse, WarehouseX, "stock.sample.view"));
        Assert.True(eff.Has("stock.sample.view", ScopeTarget.Warehouse(WarehouseX)));
        Assert.False(eff.Has("stock.sample.view", ScopeTarget.Warehouse(WarehouseY)));
        Assert.False(eff.Has("stock.sample.view", ScopeTarget.Branch(BranchA)));
    }

    [Fact]
    public void Company_level_resources_are_never_exercisable_through_a_narrower_assignment()
    {
        var eff = Eff(Grant(ScopeKind.Branch, BranchA, PermissionCatalog.Codes.RolesUpdate, "docs.sample.view"));
        Assert.False(eff.Has(PermissionCatalog.Codes.RolesUpdate, ScopeTarget.Company));
        Assert.False(eff.Has(PermissionCatalog.Codes.RolesUpdate, ScopeTarget.Branch(BranchA)));
        Assert.True(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchA)));
    }

    [Fact]
    public void Wrong_target_kind_or_malformed_target_is_denied()
    {
        var eff = Eff(Grant(ScopeKind.Company, null, "docs.sample.view", PermissionCatalog.Codes.MembersView));
        Assert.False(eff.Has("docs.sample.view", ScopeTarget.Warehouse(WarehouseX)));            // branch-level resource, warehouse target
        Assert.False(eff.Has(PermissionCatalog.Codes.MembersView, ScopeTarget.Branch(BranchA))); // company-level resource, branch target
        Assert.False(eff.Has("docs.sample.view", new ScopeTarget(ScopeKind.Branch, null)));
        Assert.False(eff.Has("docs.sample.view", new ScopeTarget(ScopeKind.Branch, Guid.Empty)));
        Assert.False(eff.Has("docs.sample.view", new ScopeTarget(ScopeKind.Company, BranchA)));
        Assert.False(eff.Has("docs.sample.view", new ScopeTarget((ScopeKind)99, null)));
    }

    [Fact]
    public void Multiple_roles_combine_additively_but_each_keeps_its_own_scope()
    {
        var eff = Eff(
            Grant(ScopeKind.Branch, BranchA, "docs.sample.view"),
            Grant(ScopeKind.Branch, BranchB, "docs.sample.create"),
            Grant(ScopeKind.Warehouse, WarehouseX, "stock.sample.update"));
        Assert.True(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchA)));
        Assert.False(eff.Has("docs.sample.create", ScopeTarget.Branch(BranchA)));
        Assert.True(eff.Has("docs.sample.create", ScopeTarget.Branch(BranchB)));
        Assert.False(eff.Has("docs.sample.view", ScopeTarget.Branch(BranchB)));
        Assert.True(eff.Has("stock.sample.update", ScopeTarget.Warehouse(WarehouseX)));
    }

    [Fact]
    public void CanGrant_requires_possession_at_the_scope_being_granted()
    {
        var branchManager = Eff(Grant(ScopeKind.Branch, BranchA, "docs.sample.view", "docs.sample.approve"));
        Assert.True(branchManager.CanGrant(["docs.sample.view"], ScopeTarget.Branch(BranchA)));
        Assert.False(branchManager.CanGrant(["docs.sample.view"], ScopeTarget.Branch(BranchB)));
        Assert.False(branchManager.CanGrant(["docs.sample.view"], ScopeTarget.Company));
        Assert.False(branchManager.CanGrant(["docs.sample.post"], ScopeTarget.Branch(BranchA)));
        Assert.False(branchManager.CanGrant(["made.up.permission"], ScopeTarget.Branch(BranchA)));

        var company = Eff(Grant(ScopeKind.Company, null, "docs.sample.view"));
        Assert.True(company.CanGrant(["docs.sample.view"], ScopeTarget.Branch(BranchB)));
        Assert.True(company.CanGrant(["docs.sample.view"], ScopeTarget.Company));
        Assert.False(company.CanGrant(["docs.sample.view", "docs.sample.create"], ScopeTarget.Company));
        Assert.False(company.CanGrant(["made.up.permission"], ScopeTarget.Company));
    }

    [Fact]
    public void CanGrant_treats_coarser_permissions_as_inert_under_a_narrow_scope_but_not_company_wide()
    {
        var branchManager = Eff(Grant(ScopeKind.Branch, BranchA, "docs.sample.view"));
        // roles.update is company-level: inert inside a branch assignment, so it escalates nothing there...
        Assert.True(branchManager.CanGrant(["docs.sample.view", PermissionCatalog.Codes.RolesUpdate], ScopeTarget.Branch(BranchA)));
        // ...but granting it company-wide would be real power that the actor lacks.
        Assert.False(branchManager.CanGrant([PermissionCatalog.Codes.RolesUpdate], ScopeTarget.Company));
    }

    [Fact]
    public void Scope_target_well_formedness()
    {
        Assert.True(ScopeTarget.Company.IsWellFormed);
        Assert.True(ScopeTarget.Branch(BranchA).IsWellFormed);
        Assert.False(new ScopeTarget(ScopeKind.Warehouse, null).IsWellFormed);
        Assert.False(new ScopeTarget(ScopeKind.Company, BranchA).IsWellFormed);
    }
}

public class ScopeSafetyTests
{
    private static readonly PermissionCatalog Cat = new([new PermissionResource("docs.sample", ScopeKind.Branch, [PermissionAction.View]), new PermissionResource("stock.sample", ScopeKind.Warehouse, [PermissionAction.View])]);

    [Fact]
    public void The_same_id_value_used_as_branch_and_warehouse_never_crosses_kinds()
    {
        var id = Guid.NewGuid();
        var branchOnly = new EffectivePermissions(Cat, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Branch, id, new HashSet<string> { "docs.sample.view", "stock.sample.view" })]);
        Assert.True(branchOnly.Has("docs.sample.view", ScopeTarget.Branch(id)));
        Assert.False(branchOnly.Has("stock.sample.view", ScopeTarget.Warehouse(id)));
        Assert.False(branchOnly.Has("docs.sample.view", ScopeTarget.Warehouse(id)));
        Assert.False(branchOnly.Has("docs.sample.view", ScopeTarget.Company));
    }

    [Fact]
    public void The_default_scope_validator_refuses_everything()
        => Assert.False(DenyAllScopeTargetValidator.Instance.ExistsAsync(Guid.NewGuid(), ScopeKind.Branch, Guid.NewGuid(), default).Result);
}
