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
        // exact allow-list (relative path, ordinal): the endpoint file may name and register the sales services; it must land together with its endpoint file (stale check), never alone
        foreach (var allowed in SalesEndpointAllowList) Assert.True(File.Exists(Path.Combine(api, allowed.Replace('/', Path.DirectorySeparatorChar))), $"stale allow-list entry (file missing): {allowed}");
        var apiFiles = SalesApiSources(api);
        Assert.Empty(SalesNamingOffenders(apiFiles));
        // activation = a reference to the endpoint class, the pinned extensions or ModuleInitializer from any other file (including Program.cs and any composition); the activating change must update this guard deliberately
        Assert.Empty(SalesOtherFileOffenders(apiFiles));
        foreach (var f in apiFiles.Where(f => SalesEndpointAllowList.Contains(f.Rel, StringComparer.Ordinal))) { Assert.Empty(SalesEndpointStructureOffenders(f.Rel, f.Text)); Assert.Contains("AddHasmSalesDocuments", f.Text); Assert.Contains("MapSalesDocumentEndpoints", f.Text); }
        Assert.DoesNotContain(apiFiles, f => f.Rel == "Program.cs" && (f.Text.Contains("SalesDocumentService") || f.Text.Contains("SalesDocumentManagementService")));
    }

    private static readonly string[] SalesEndpointAllowList = ["Company/SalesDocumentEndpoints.cs"];
    // activation = any reference to these from a file other than the allow-listed one; it must deliberately update this guard
    private static readonly string[] SalesPinnedTokens = ["SalesDocumentEndpoints", "AddHasmSalesDocuments", "MapSalesDocumentEndpoints", "ModuleInitializer"];

    private static List<(string Rel, string Text)> SalesApiSources(string api) => Directory.EnumerateFiles(api, "*.cs", SearchOption.AllDirectories)
        .Select(f => (Rel: Path.GetRelativePath(api, f).Replace(Path.DirectorySeparatorChar, '/'), Full: f))
        .Where(f => !f.Rel.StartsWith("obj/", StringComparison.Ordinal) && !f.Rel.StartsWith("bin/", StringComparison.Ordinal))
        .Select(f => (f.Rel, File.ReadAllText(f.Full))).ToList();

    private static readonly System.Text.RegularExpressions.Regex SalesTypeDecl = new(@"(?:(?:^|[;{}])[ \t]*(?:\[[^\]]*\][ \t]*)*|\b(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|file|unsafe|ref)\s+)(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|file|unsafe|ref)\s+)*(?:(class|struct|record|interface|enum)\s+(\w+)|(delegate)\b)", System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>Raw-text scan (no comment stripping, so literals cannot fool it): every type declared in the text; a delegate is reported as "delegate".</summary>
    internal static List<string> SalesDeclaredTypes(string text) =>
        SalesTypeDecl.Matches(text).Select(m => m.Groups[3].Success ? "delegate" : m.Groups[2].Value).ToList();

    /// <summary>Files (exact relative path, ordinal) other than the allow-listed ones that contain a pinned token or any identifier declared as a type in an allow-listed file.</summary>
    internal static List<string> SalesOtherFileOffenders(IEnumerable<(string Rel, string Text)> files, string[]? allow = null)
    {
        allow ??= SalesEndpointAllowList;
        var list = files.ToList();
        var tokens = SalesPinnedTokens.Concat(list.Where(f => allow.Contains(f.Rel, StringComparer.Ordinal)).SelectMany(f => SalesDeclaredTypes(f.Text)).Where(n => n != "delegate")).Distinct().ToList();
        return list.Where(f => !allow.Contains(f.Rel, StringComparer.Ordinal) && tokens.Any(t => f.Text.Contains(t, StringComparison.Ordinal))).Select(f => f.Rel).ToList();
    }

    /// <summary>Whitelist by name on the RAW text (no comment stripper, so string or char literals cannot hide anything; the price is that prose can false-fail, which is fail-safe): exactly one type declaration (the pinned static class), exactly the two pinned this-methods, no extension block, no ModuleInitializer, no unicode escape, no char literal holding a double quote. Regex/text based, not a parser.</summary>
    internal static List<string> SalesEndpointStructureOffenders(string rel, string text)
    {
        var bad = new List<string>();
        var types = SalesDeclaredTypes(text);
        if (!types.SequenceEqual(["SalesDocumentEndpoints"]) || !System.Text.RegularExpressions.Regex.IsMatch(text, @"\bstatic\s+class\s+SalesDocumentEndpoints\b")) bad.Add($"{rel}: type declarations are [{string.Join(", ", types)}], expected exactly the static class SalesDocumentEndpoints");
        var found = System.Text.RegularExpressions.Regex.Matches(text, @"\b(\w+)\s*(?:<[^<>()]*>)?\s*\(\s*(?:\[[^\]]*\]\s*)?this\s+([\w.<>?]+)\s+\w+").Select(m => $"{m.Groups[1].Value}({m.Groups[2].Value})").Order(StringComparer.Ordinal).ToList();
        string[] expected = ["AddHasmSalesDocuments(IServiceCollection)", "MapSalesDocumentEndpoints(IEndpointRouteBuilder)"];
        if (!found.SequenceEqual(expected.Order(StringComparer.Ordinal))) bad.Add($"{rel}: extension declarations are [{string.Join(", ", found)}], expected exactly [{string.Join(", ", expected)}]");
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"\bextension\s*[<(]")) bad.Add($"{rel}: extension block");
        if (text.Contains("ModuleInitializer", StringComparison.Ordinal)) bad.Add($"{rel}: ModuleInitializer");
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"\\[uU][0-9A-Fa-f]")) bad.Add($"{rel}: unicode escape");
        if (System.Text.RegularExpressions.Regex.IsMatch(text, "'\\\\?\"'")) bad.Add($"{rel}: char literal holding a double quote");
        return bad;
    }

    private const string SalesRealShape = "public static class SalesDocumentEndpoints {\n public static IServiceCollection AddHasmSalesDocuments(this IServiceCollection services) { services.AddSingleton<SalesDocumentService>(); services.AddSingleton<SalesDocumentManagementService>(); return services; }\n public static void MapSalesDocumentEndpoints(this IEndpointRouteBuilder app) { } }";

    /// <summary>Files (exact relative path, ordinal) outside the exact allow-list that name the sales service types.</summary>
    internal static List<string> SalesNamingOffenders(IEnumerable<(string Rel, string Text)> files, string[]? allow = null)
    {
        allow ??= SalesEndpointAllowList;
        return files.Where(f => !allow.Contains(f.Rel, StringComparer.Ordinal) && (f.Text.Contains("SalesDocumentService") || f.Text.Contains("SalesDocumentManagementService"))).Select(f => f.Rel).ToList();
    }

    [Fact]
    public void Guard_negative_controls_unlisted_moved_lookalike_case_variant_composition_extension_and_activation_files_are_detected()
    {
        const string R = SalesRealShape;
        // the real shape passes and may name its own services
        Assert.Empty(SalesEndpointStructureOffenders("Company/SalesDocumentEndpoints.cs", R));
        Assert.Empty(SalesNamingOffenders([("Company/SalesDocumentEndpoints.cs", R), ("Program.cs", "x")]));
        Assert.Empty(SalesOtherFileOffenders([("Company/SalesDocumentEndpoints.cs", R), ("Program.cs", "x")]));
        Assert.Empty(SalesEndpointStructureOffenders("f.cs", R.Replace("services.AddSingleton", "// this is a comment\n services.AddSingleton")));
        // extra or altered extension declarations in the allowed file
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class X { static void W(this WebApplication a) { } }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class X { static void W(this IHostBuilder a) { } }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class X { static void W<T>(this T a) where T : class { } }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class X { extension(IServiceCollection s) { void Z() { } } }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class X { extension<T>(T s) where T : class { void Z() { } } }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R.Replace("MapSalesDocumentEndpoints(this IEndpointRouteBuilder", "MapSalesDocumentEndpoints(this WebApplication")));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R.Replace("AddHasmSalesDocuments", "AddOther")));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class X { static void W(this IEndpointRouteBuilder a) => a.MapSalesDocumentEndpoints(); }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class M { [ModuleInitializer] static void I() { } }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R.Replace("MapSalesDocumentEndpoints(this IEndpointRouteBuilder app)", "MapSalesDocumentEndpoints(this IEndpointRouteBuilder app)") + " /* */ static class Y { static void Q(\n this IServiceCollection s) { } }"));
        // the reviewer's four hiding places (R3-1) and the rich real shape
        const string Rich = "namespace Hasm.Api.Company;\n/// <summary>Endpoint class for the documents; this class registers and maps them.</summary>\npublic static class SalesDocumentEndpoints\n{\n /// <summary>Registers the services, which is the pinned Add method.</summary>\n public static IServiceCollection AddHasmSalesDocuments(this IServiceCollection services)\n {\n  services.AddSingleton<SalesDocumentService>();\n  services.AddSingleton<SalesDocumentManagementService>();\n  return services;\n }\n public static void MapSalesDocumentEndpoints(this IEndpointRouteBuilder app)\n {\n  var g = app.MapGroup(\"/x\").RequireAuthorization();\n  var t = @\"a \"\"quoted\"\" b\"; /* block */ var c = 'x';\n }\n}";
        Assert.Empty(SalesEndpointStructureOffenders("f.cs", Rich));
        Assert.Empty(SalesOtherFileOffenders([("Company/SalesDocumentEndpoints.cs", Rich), ("Program.cs", "var x = 1;")]));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " public static class ZedSales { public static void Wire(IEndpointRouteBuilder a) => a.MapSalesDocumentEndpoints(); }")); // (a) second plain class, non-extension wrapper
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " public static class ZedSales { public static void Reg(IServiceCollection s) => s.AddHasmSalesDocuments(); }")); // (b) registration wrapper
        Assert.Equal(["Program.cs"], SalesOtherFileOffenders([("Company/SalesDocumentEndpoints.cs", R + " public static class ZedSales { }"), ("Program.cs", "ZedSales.Wire(app);")])); // (a)/(b) called from another file, even an unexpected name
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R.Replace("this IServiceCollection", "this IServiceColl\\u0065ction"))); // (c) unicode-escaped receiver
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " class Hid { string s = \"/*\"; char c = '\"'; string e = \"*/\"; public static void W(this WebApplication a) { } }")); // (d) literals fooling a comment stripper
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " static class Y { static void W(this IHostBuilder a) { } }"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R.Replace("public static class SalesDocumentEndpoints {", "public static class SalesDocumentEndpoints { public class Nested { }"))); // nested type
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " public delegate void D();"));
        Assert.NotEmpty(SalesEndpointStructureOffenders("f.cs", R + " public record Rec(int A);"));
        // activation: a reference from any other file (pinned names, class name, ModuleInitializer alias file)
        foreach (var t in SalesPinnedTokens)
        {
            Assert.Equal(["Program.cs"], SalesOtherFileOffenders([("Program.cs", "x " + t + " y"), ("Company/SalesDocumentEndpoints.cs", R)]));
            Assert.Equal(["Company/CommercialEndpoints.cs"], SalesOtherFileOffenders([("Company/CommercialEndpoints.cs", t)]));
            Assert.Equal(["Other/Any.cs"], SalesOtherFileOffenders([("Other/Any.cs", t)]));
        }
        Assert.Equal(["Other/SalesDocumentEndpoints.cs"], SalesOtherFileOffenders([("Other/SalesDocumentEndpoints.cs", R)]));
        Assert.Equal(["Company/SalesDocumentEndpointsX.cs"], SalesOtherFileOffenders([("Company/SalesDocumentEndpointsX.cs", R)]));
        Assert.Equal(["Company/XSalesDocumentEndpoints.cs"], SalesOtherFileOffenders([("Company/XSalesDocumentEndpoints.cs", R)]));
        Assert.Equal(["Company/salesdocumentendpoints.cs"], SalesOtherFileOffenders([("Company/salesdocumentendpoints.cs", R)]));
        // naming of the services
        const string svc = "var s = new SalesDocumentService();";
        Assert.Equal(["Company/Other.cs"], SalesNamingOffenders([("Company/Other.cs", svc)]));
        Assert.Equal(["Other/SalesDocumentEndpoints.cs"], SalesNamingOffenders([("Other/SalesDocumentEndpoints.cs", svc)]));
        Assert.Equal(["Company/SalesDocumentEndpointsX.cs"], SalesNamingOffenders([("Company/SalesDocumentEndpointsX.cs", svc)]));
        Assert.Equal(["Company/XSalesDocumentEndpoints.cs"], SalesNamingOffenders([("Company/XSalesDocumentEndpoints.cs", svc)]));
        Assert.Equal(["Company/salesdocumentendpoints.cs"], SalesNamingOffenders([("Company/salesdocumentendpoints.cs", svc)]));
        Assert.Equal(["Company/CommercialEndpoints.cs"], SalesNamingOffenders([("Company/CommercialEndpoints.cs", "SalesDocumentManagementService")]));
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
