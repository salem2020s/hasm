using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.16 slice S1 (sales foundation, company migration 0068, owner-authorized 2026-12-11): the opaque names are DERIVED (prefix + the first 8 hex digits of SHA-256("hasm.company.sales-foundation.v1:" + token), as
/// <c>tools/schema/company-0068-sales-foundation.cjs</c> generates them), the migration is additive, the permissions are fail-closed and the slice is inert.
/// </summary>
public class SalesFoundationUnitTests
{
    private const int Version = 68;   // number, allocated by the lead in merge order
    private static readonly string[] Entities = ["SalesDocumentHeader"];

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.sales-foundation.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static IEnumerable<KeyValuePair<string, string>> OwnEntries() => CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0]));
    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");

    [Fact]
    public void Every_sales_foundation_name_is_the_deterministic_derivation_of_its_logical_token()
    {
        var entries = OwnEntries().ToList();
        Assert.True(entries.Count >= 15);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
    }

    [Fact]
    public void Sales_foundation_names_are_unique_and_collide_with_no_other_company_or_system_name()
    {
        var names = OwnEntries().Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        var system = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        Assert.DoesNotContain(names, system.Contains);
    }

    [Fact]
    public void The_migration_is_additive_one_table_no_drop_grant_replacement_alter_seed_or_money_column()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bGRANT\b", sql);
        Assert.DoesNotMatch(@"\bCREATE\s+OR\s+REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bDISABLE\s+TRIGGER\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY\s+DEFINER\b", sql);
        Assert.DoesNotMatch(@"\bALTER\s+TABLE\b", sql);
        Assert.DoesNotMatch(@"\b(numeric|decimal|money|double|real)\b", sql);   // no price, total or cost column: the client sends none (docs/PHASE-3.16.md section 3 principle 5)
        Assert.Equal(1, Regex.Matches(sql, @"\bCREATE\s+TABLE\b").Count);
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|DELETE\s+FROM|UPDATE)\s+t_", Regex.Replace(sql, @"CREATE FUNCTION.*?\$\$;", "", RegexOptions.Singleline));
        var table = CompanySchema.Map["SalesDocumentHeader"];
        Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {table}", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {table}", sql);
        Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
        foreach (var type in SalesDocumentTypes.All) Assert.Contains($"'{type}'", sql);   // the SQL list equals the code list
    }

    [Fact]
    public void Runtime_grants_are_least_privilege_no_delete_no_truncate()
    {
        var header = CompanyRuntimePrivileges.Tables.Single(t => t.Table == CompanySchema.SalesDocumentHeader.Table).Privileges.Order();
        Assert.Equal(["INSERT", "SELECT", "UPDATE"], header);
    }

    [Fact]
    public void The_permissions_are_in_the_catalog_in_no_preset_update_is_privileged_view_is_ordinary_and_branch_scoped()
    {
        string[] codes = [PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.SalesUpdate];
        Assert.All(codes, c => { Assert.True(PermissionCatalog.Default.TryGet(c, out var p)); Assert.Equal(ScopeKind.Branch, p.Resource.Scope); });
        Assert.All(codes, c => Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains(c)));
        Assert.False(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.SalesView));
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.SalesUpdate));
        // no code without a service: create, submit, approve, cancel and close arrive with the slices that implement them
        Assert.Equal(["company.sales.update", "company.sales.view"], PermissionCatalog.Default.All.Select(p => p.Code).Where(c => c.StartsWith("company.sales.")).Order());
    }

    [Fact]
    public void The_sales_types_are_exactly_the_five_of_the_plan_and_the_audit_code_is_in_its_block()
    {
        Assert.Equal(["quotation", "sales_order", "delivery_note", "sales_invoice", "sales_return"], SalesDocumentTypes.All);
        Assert.True(SalesDocumentTypes.IsSalesType("quotation")); Assert.False(SalesDocumentTypes.IsSalesType("purchase_order")); Assert.False(SalesDocumentTypes.IsSalesType(null));
        Assert.InRange(SalesAuditEvents.HeaderSaved, (short)2500, (short)2599);
    }

    [Fact]
    public void Production_composes_no_sales_service_and_no_endpoint_names_the_sales_namespace()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var api = Path.Combine(dir!.FullName, "src", "backend", "Hasm.Api");
        Assert.DoesNotContain(Directory.EnumerateFiles(api, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")),
            f => File.ReadAllText(f).Contains("SalesDocumentService") || File.ReadAllText(f).Contains("SalesDocumentManagementService"));
    }

    // ---------------------------------------------------------------------------------------------------- S2 and S3 definitions

    [Fact]
    public void Every_sales_type_has_a_distinct_non_empty_default_prefix_that_no_other_type_uses_and_none_is_listed_in_All_before_activation()
    {
        var prefixes = SalesDocumentTypes.All.Select(Hasm.Infrastructure.Ledger.DocumentTypes.DefaultPrefix).ToList();
        Assert.All(prefixes, p => Assert.False(string.IsNullOrEmpty(p)));
        Assert.Equal(prefixes.Count, prefixes.Distinct().Count());
        Assert.DoesNotContain(Hasm.Infrastructure.Ledger.DocumentTypes.All.Select(Hasm.Infrastructure.Ledger.DocumentTypes.DefaultPrefix), prefixes.Contains);
        Assert.Equal(["QT", "SO", "DN", "INV", "RTN"], prefixes);
        Assert.DoesNotContain(Hasm.Infrastructure.Ledger.DocumentTypes.All, SalesDocumentTypes.IsSalesType);   // listing a type in All is the activation step
    }

    [Fact]
    public void The_role0_pair_and_the_skeleton_roles_pass_the_composition_guard_with_no_effect_and_declare_every_type_role_0()
    {
        var pair = new Hasm.Infrastructure.Commercial.CommercialDocumentTypeRegistry([.. SalesComposition.Role0Roles.Select(r => r.DocType)], null, null, SalesComposition.Role0Roles);
        Assert.Empty(Hasm.Infrastructure.Commercial.CommercialComposition.Validate(pair, new Hasm.Infrastructure.Commercial.CommercialPhysicalEffectRegistry([])));
        var skeleton = new Hasm.Infrastructure.Commercial.CommercialDocumentTypeRegistry([.. SalesDocumentTypes.All], SalesComposition.LinkPairs, null, SalesComposition.SkeletonRoles);
        Assert.Empty(Hasm.Infrastructure.Commercial.CommercialComposition.Validate(skeleton, new Hasm.Infrastructure.Commercial.CommercialPhysicalEffectRegistry([])));
        Assert.All(SalesDocumentTypes.All, t => Assert.Equal(Hasm.Infrastructure.Commercial.PhysicalRole.None, skeleton.RoleOf(t)));
        Assert.Empty(skeleton.ShortCloseTypes);
        Assert.Equal(5, SalesComposition.LinkPairs.Count);
        Assert.DoesNotContain(SalesComposition.LinkPairs, p => p.From == SalesDocumentTypes.Quotation || p.To == SalesDocumentTypes.Quotation);   // Q-S1 A: no quotation link
        Assert.All(SalesComposition.LinkPairs, p => Assert.Contains(p.Kind, new[] { Hasm.Infrastructure.Commercial.CommercialLinkKind.Fulfils, Hasm.Infrastructure.Commercial.CommercialLinkKind.Invoices, Hasm.Infrastructure.Commercial.CommercialLinkKind.Returns }));
        // declaring an executing role without its physical effect is refused (the guard that Block B must satisfy deliberately)
        var executing = new Hasm.Infrastructure.Commercial.CommercialDocumentTypeRegistry([SalesDocumentTypes.DeliveryNote], null, null, [(SalesDocumentTypes.DeliveryNote, Hasm.Infrastructure.Commercial.PhysicalRole.ExecutesAlways)]);
        Assert.NotEmpty(Hasm.Infrastructure.Commercial.CommercialComposition.Validate(executing, new Hasm.Infrastructure.Commercial.CommercialPhysicalEffectRegistry([])));
    }
}

/// <summary>Phase 3.16 slice S4: the PINNED contract of the credit-limit seam. Phase 3.17 replaces the default without changing the call site, the request or the answer set; a change here is a deliberate, reviewed change.</summary>
public class SalesCreditLimitSeamContractTests
{
    [Fact]
    public void The_outcome_set_the_interface_and_the_request_are_pinned()
    {
        Assert.Equal(["NotEvaluated"], Enum.GetNames<CreditLimitOutcome>());
        var method = Assert.Single(typeof(ICreditLimitCheck).GetMethods());
        Assert.Equal("EvaluateAsync", method.Name);
        Assert.Equal([typeof(Hasm.Infrastructure.CompanyDatabase.CompanyAuditedWork), typeof(CreditLimitRequest), typeof(CancellationToken)], method.GetParameters().Select(p => p.ParameterType));
        Assert.Equal(typeof(Task<CreditLimitOutcome>), method.ReturnType);
        Assert.Equal(["DocumentId", "DocType", "BranchId", "CustomerId", "PaymentMode", "CreditLimit", "DocumentGrossTotal", "DocumentCurrency", "BaseCurrency", "RateToBase"],
            typeof(CreditLimitRequest).GetConstructors().Single().GetParameters().Select(p => p.Name));
    }

    [Fact]
    public async Task The_default_answers_not_evaluated_touches_nothing_and_never_refuses()
    {
        var request = new CreditLimitRequest(Guid.NewGuid(), "sales_invoice", Guid.NewGuid(), Guid.NewGuid(), Hasm.Infrastructure.Parties.PartyPaymentMode.Credit, 1m, 1_000_000m, "JOD", "JOD", 1m);
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await NoOpCreditLimitCheck.Instance.EvaluateAsync(null!, request, CancellationToken.None));   // no work object is needed: it reads nothing and writes nothing
        Assert.Same(NoOpCreditLimitCheck.Instance, NoOpCreditLimitCheck.Instance);
    }
}
