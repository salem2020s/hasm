using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// D-677 L-1 / D-254 Option A / Q-ADM-001 (system migration 0050): the 31 operational preset roles of docs/strategy/c0/OPERATIONAL-PRESET-MATRIX-2026-12-18.md.
/// Pins: exact roles and codes (migration text equals definitions), one scope kind per preset, privileged classification, separation of preparer and approver duties,
/// Company Administrator unchanged, company.backdatedposting.override in no preset, nobody is assigned by the migration, the guard entry is bound to the exact bytes.
/// Nothing here activates a feature (D-214 and the other gates are untouched).
/// </summary>
public class OperationalPresetTests
{
    /// <summary>key, scope kind, privileged (mandatory MFA), codes: transcribed independently from the matrix (not from the generator) so a generator or definition drift fails.</summary>
    private static readonly (string Key, ScopeKind Scope, bool Privileged, string[] Codes)[] Matrix =
    [
        ("cashier", ScopeKind.Branch, true, ["cashvouchers.create", "cashvouchers.update", "cashvouchers.submit", "cashvouchers.cancel", "cashtransfers.create", "cashtransfers.update", "cashtransfers.submit", "cashtransfers.cancel"]),
        ("cheque-clerk", ScopeKind.Branch, false, ["cheques.view", "cheques.register"]),
        ("sales-clerk", ScopeKind.Branch, true, ["sales.view", "sales.update", "commercialdocs.flow"]),
        ("purchasing-clerk", ScopeKind.Branch, true, ["purchasing.view", "purchasing.update"]),
        ("purchase-pricing-manager", ScopeKind.Branch, true, ["purchasing.pricing.update"]),
        ("receivables-clerk", ScopeKind.Branch, false, ["receivables.view", "allocations.view", "allocations.allocate", "allocations.unallocate.request", "documentreports.export"]),
        ("allocation-approver", ScopeKind.Branch, true, ["allocations.view", "allocations.unallocate.approve"]),
        ("stock-balance-exporter", ScopeKind.Warehouse, false, ["stockbalance.export"]),
        ("storekeeper", ScopeKind.Warehouse, false, ["reservations.view", "reservations.create", "reservations.release"]),
        ("compensation-planner", ScopeKind.Warehouse, true, ["compensationplans.create", "compensationplans.execute"]),
        ("compensation-approver", ScopeKind.Warehouse, true, ["compensationplans.approve"]),
        ("inventory-controller", ScopeKind.Company, true, ["stocktracking.view", "stocktracking.configure", "stocktracking.export", "stockreassignment.view", "stockreassignment.create", "stockreassignment.submit"]),
        ("stock-reassignment-approver", ScopeKind.Company, true, ["stockreassignment.view", "stockreassignment.approve"]),
        ("purchase-mapping-configurer", ScopeKind.Company, true, ["purchasemappings.view", "purchasemappings.configure"]),
        ("purchase-mapping-approver", ScopeKind.Company, true, ["purchasemappings.view", "purchasemappings.approve"]),
        ("fx-accountant", ScopeKind.Company, false, ["fxrevaluation.request"]),
        ("fx-approver", ScopeKind.Company, true, ["fxrevaluation.approve", "exchangerates.closing.approve"]),
        ("reconciliation-preparer", ScopeKind.Company, true, ["reconciliation.view", "reconciliation.import", "reconciliation.match", "reconciliation.export"]),
        ("reconciliation-reviewer", ScopeKind.Company, true, ["reconciliation.view", "reconciliation.review", "reconciliation.acknowledge"]),
        ("print-designer", ScopeKind.Company, false, ["printtemplates.design"]),
        ("print-publisher", ScopeKind.Company, true, ["printtemplates.publish", "printtemplates.retire"]),
        ("print-operator", ScopeKind.Company, false, ["printtemplates.print"]),
        ("numbering-exporter", ScopeKind.Company, false, ["numbering.export"]),
        ("report-designer", ScopeKind.Company, true, ["reportdesigner.design", "reportdesigner.run", "reportdesigner.share"]),
        ("recurring-operator", ScopeKind.Company, true, ["recurring.view", "recurring.create", "recurring.update", "recurring.retry", "recurring.skip"]),
        ("migration-operator", ScopeKind.Company, true, ["migration.prepare", "migration.apply", "migration.profile.request"]),
        ("migration-approver", ScopeKind.Company, true, ["migration.approve", "migration.accept", "migration.profile.approve"]),
        ("commercial-accounting-configurer", ScopeKind.Company, true, ["commercialaccounting.view", "commercialaccounting.configure"]),
        ("commercial-accounting-approver", ScopeKind.Company, true, ["commercialaccounting.view", "commercialaccounting.approve"]),
        ("flow-mode-configurer", ScopeKind.Company, true, ["flowmode.view", "flowmode.configure"]),
        ("flow-mode-approver", ScopeKind.Company, true, ["flowmode.view", "flowmode.approve"]),
        ("attachment-quota-administrator", ScopeKind.Company, true, ["attachmentquota.configure"]),
    ];

    /// <summary>Duty pairs that must never be held by one preset (the matrix's separation-of-duties list; the cash approver is an existing preset).</summary>
    private static readonly (string A, string B)[] Pairs =
    [
        ("cashier", "cash-approver"), ("purchasing-clerk", "purchase-pricing-manager"), ("receivables-clerk", "allocation-approver"),
        ("compensation-planner", "compensation-approver"), ("inventory-controller", "stock-reassignment-approver"), ("purchase-mapping-configurer", "purchase-mapping-approver"),
        ("fx-accountant", "fx-approver"), ("reconciliation-preparer", "reconciliation-reviewer"), ("print-designer", "print-publisher"), ("migration-operator", "migration-approver"),
        ("commercial-accounting-configurer", "commercial-accounting-approver"), ("flow-mode-configurer", "flow-mode-approver"),
    ];

    private static readonly Guid[] ExistingIds =
    [
        PresetRoles.CompanyAdministratorId, PresetRoles.AccessManagerId, PresetRoles.AccessAuditorId, PresetRoles.FiscalApproverId, PresetRoles.JournalApproverId, PresetRoles.ImportApproverId,
        PresetRoles.CommercialApproverId, PresetRoles.RetentionApproverId, PresetRoles.CashAccountManagerId, PresetRoles.CashAccountSensitiveViewerId, PresetRoles.CommercialDocumentCloserId,
        PresetRoles.CashApproverId, PresetRoles.MigrationAnalystId,
    ];

    private static string Full(string c) => "company." + c;
    private static (Guid Id, IReadOnlySet<string> Perms) ByKey(string key)
    {
        var d = Assert.Single(PresetRoles.Definitions, x => x.Value.Key == key);
        return (d.Key, d.Value.Permissions);
    }

    [Fact]
    public void The_matrix_has_32_presets_and_74_distinct_codes()
    {
        Assert.Equal(32, Matrix.Length);
        Assert.Equal(32, Matrix.Select(m => m.Key).Distinct().Count());
        Assert.Equal(74, Matrix.SelectMany(m => m.Codes).Distinct().Count());
        Assert.Equal(13 + 32, PresetRoles.Definitions.Count);
    }

    [Fact]
    public void Each_definition_equals_the_matrix_exactly_with_ids_0f_to_2f_except_the_retired_11()
    {
        // the 30 presets that existed before the review keep their ids (0f..2d without the retired 11, in the order of the pre-review package); the two added by the review take 2e and 2f
        var next = 0x0f;
        foreach (var m in Matrix)
        {
            var (id, perms) = ByKey(m.Key);
            int expected;
            if (m.Key == "stock-balance-exporter") expected = 0x2e; else if (m.Key == "numbering-exporter") expected = 0x2f; else { if (next == 0x11) next++; expected = next++; }
            Assert.Equal($"5c1b0f6e-0000-4a00-8000-0000000000{expected:x2}", id.ToString());
            Assert.Equal(m.Codes.Select(Full).Order(StringComparer.Ordinal), perms.Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public void Every_code_exists_and_each_preset_uses_exactly_one_scope_kind_equal_to_the_matrix()
    {
        foreach (var m in Matrix)
        {
            var kinds = m.Codes.Select(c => { Assert.True(PermissionCatalog.Default.TryGet(Full(c), out var p), c); return p.Resource.Scope; }).Distinct().ToArray();
            Assert.Equal([m.Scope], kinds);
        }
    }

    [Fact]
    public void Privileged_classification_equals_the_matrix_so_mfa_and_approval_routing_apply_as_documented()
    {
        foreach (var m in Matrix)
        {
            var (id, perms) = ByKey(m.Key);
            Assert.True(m.Privileged == PrivilegedAccess.IsPrivilegedRole(id, perms), m.Key);
        }
    }

    [Fact]
    public void Preparer_and_approver_duties_are_never_in_the_same_preset_and_approve_codes_are_alone()
    {
        foreach (var (a, b) in Pairs)
        {
            var pa = PresetRoles.Definitions.Single(d => d.Value.Key == a).Value.Permissions;
            var pb = PresetRoles.Definitions.Single(d => d.Value.Key == b).Value.Permissions;
            // the two presets share at most view codes
            Assert.All(pa.Intersect(pb), c => Assert.EndsWith(".view", c, StringComparison.Ordinal));
        }
        foreach (var m in Matrix.Where(m => m.Codes.Any(c => c.EndsWith(".approve", StringComparison.Ordinal) || c.EndsWith(".unallocate.approve", StringComparison.Ordinal) || c.EndsWith(".closing.approve", StringComparison.Ordinal) || c == "migration.accept" || c == "reconciliation.review")))
            Assert.DoesNotContain(m.Codes, c => Regex.IsMatch(c, @"\.(create|update|submit|configure|request|register|transition|import|match|execute|prepare|apply|recreate)$"));
    }

    [Fact]
    public void The_five_codes_without_an_independent_approval_stay_in_no_preset_and_the_pre_review_cheque_controller_is_gone()
    {
        // reviewed matrix @ 06ff735b (P18-T2 M1/M2, D-677 (s2) and (s4)): fail closed until the prerequisite approval exists
        foreach (var code in new[] { "company.backdatedposting.override", "company.fxclassification.configure", "company.cheques.transition", "company.stockexpiry.correct", "company.commercialaccounting.recreate" })
        {
            Assert.True(PermissionCatalog.Default.TryGet(code, out _), code);
            Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains(code));
        }
        Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Key == "cheque-controller");
        Assert.DoesNotContain(PresetRoles.Definitions.Keys, id => id.ToString() == "5c1b0f6e-0000-4a00-8000-000000000011");   // retired id, never reused
        Assert.Equal(["numbering.export", "stockbalance.export"], Matrix.Where(m => m.Key.EndsWith("-exporter")).SelectMany(m => m.Codes).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void No_preset_holds_the_backdated_posting_override_and_company_administrator_is_unchanged()
    {
        Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains("company.backdatedposting.override"));
        var admin = PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions;
        foreach (var c in Matrix.SelectMany(m => m.Codes).Distinct()) Assert.DoesNotContain(Full(c), admin);
        Assert.DoesNotContain(PresetRoles.Definitions.Where(d => !ExistingIds.Contains(d.Key)), d => d.Value.Key == PresetRoles.CompanyAdministratorKey);
    }

    [Fact]
    public void Existing_roles_keep_their_ids_and_their_permissions_do_not_include_any_new_code()
    {
        var newCodes = Matrix.SelectMany(m => m.Codes).Select(Full).ToHashSet();
        foreach (var id in ExistingIds.Where(i => i != PresetRoles.CompanyAdministratorId))
            Assert.Empty(PresetRoles.Definitions[id].Permissions.Where(c => newCodes.Contains(c) && c != "company.migration.analyze"));
        Assert.Equal(PresetRoles.Definitions.Count, PresetRoles.Definitions.Keys.Distinct().Count());
        Assert.Equal(PresetRoles.Definitions.Count, PresetRoles.Definitions.Values.Select(v => v.Key).Distinct().Count());
    }

    [Fact]
    public void The_migration_seeds_exactly_the_definitions_assigns_nobody_and_touches_no_other_role()
    {
        var script = MigrationScript.LoadEmbedded().Single(s => s.Version == 50);
        Assert.Equal("0050_operational_presets.sql", script.Name);
        var sql = Regex.Replace(script.Sql, "--[^\n]*", "");
        var seeded = Regex.Matches(sql, @"^\s*\('(?<id>5c1b0f6e-[0-9a-f-]{27})', '(?<perm>[a-z.]+)'\),?;?\s*$", RegexOptions.Multiline)
            .GroupBy(m => Guid.Parse(m.Groups["id"].Value)).ToDictionary(g => g.Key, g => g.Select(m => m.Groups["perm"].Value).Order(StringComparer.Ordinal).ToArray());
        var expected = Matrix.Select(m => ByKey(m.Key)).ToDictionary(x => x.Id, x => x.Perms.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(expected.Keys.Order(), seeded.Keys.Order());
        foreach (var (id, perms) in expected) Assert.Equal(perms, seeded[id]);
        Assert.Equal(74, Matrix.SelectMany(m => m.Codes).Distinct().Count());
        Assert.Equal(Matrix.Sum(m => m.Codes.Length), Regex.Matches(sql, @"'company\.[a-z.]+'\)").Count);
        var roleRows = Regex.Matches(sql, @"\('(?<id>5c1b0f6e-[0-9a-f-]{27})', NULL, '(?<key>[a-z-]+)', '(?<name>[A-Za-z ]+)', true, now\(\), NULL, now\(\)\)");
        Assert.Equal(32, roleRows.Count);
        Assert.Equal(Matrix.Select(m => m.Key).Order(StringComparer.Ordinal), roleRows.Select(m => m.Groups["key"].Value).Order(StringComparer.Ordinal));
        Assert.Equal(2, Regex.Matches(sql, @"\bINSERT\s+INTO\b").Count);
        Assert.DoesNotMatch(@"\b(UPDATE|DELETE|DROP|GRANT|CREATE|TRUNCATE|SELECT)\b", sql);
        Assert.Equal(2, Regex.Matches(sql, @"\bDISABLE TRIGGER\b").Count);
        Assert.Equal(2, Regex.Matches(sql, @"\bENABLE TRIGGER\b").Count);
        var entry = Assert.Single(MigrationGuard.ApprovedTriggerSwitches, a => a.Version == 50);
        Assert.Equal((MigrationSet.System, script.Name, script.Checksum), (entry.Set, entry.Name, entry.Checksum));
        Assert.Equal(["t_359332ac/r_d3408f58", "t_3e3d4119/r_2601e368"], entry.Triggers);
    }

    /// <summary>
    /// Review P18-T3 M2/L3: the guarantees the historical tests give for the PRE-0050 presets also hold for every operational preset wherever the matrix does not move a code:
    /// the approval-side codes below stay with their dedicated holders (or nobody), and the FX pair of the matrix holds (no operational preset holds exchange-rate creation,
    /// and the closing approval is held only by fx-approver, never together with creation).
    /// </summary>
    [Fact]
    public void No_operational_preset_takes_over_an_approval_duty_of_an_earlier_preset_and_the_fx_pair_is_separated()
    {
        string[] keptOut =
        [
            "company.cashvouchers.approve", "company.cashvouchers.reverse", "company.cashtransfers.approve", "company.cashtransfers.reverse",
            PermissionCatalog.Codes.FiscalReopenApprove, PermissionCatalog.Codes.JournalApprove, "company.commercialdocs.close",
            "company.exchangerates.create", "company.exchangerates.view",
        ];
        var operational = PresetRoles.Definitions.Where(d => LegacyPresets.IsOperational(d.Key)).ToList();
        Assert.NotEmpty(operational);
        foreach (var (_, (key, permissions)) in operational)
            foreach (var code in keptOut) Assert.False(permissions.Contains(code), $"{key} holds {code}");
        var closing = PresetRoles.Definitions.Where(d => d.Value.Permissions.Contains("company.exchangerates.closing.approve")).Select(d => d.Value.Key).ToList();
        Assert.Equal(["fx-approver"], closing);
        Assert.DoesNotContain(PresetRoles.Definitions.Values, d => d.Permissions.Contains("company.exchangerates.closing.approve") && d.Permissions.Contains("company.exchangerates.create"));
    }
}
