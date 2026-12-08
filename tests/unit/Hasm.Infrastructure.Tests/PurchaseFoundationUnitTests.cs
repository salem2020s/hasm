using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.15 slice S1 (purchase foundation, company migration 0046, D-280): the opaque names are DERIVED (prefix + the first 8 hex digits of SHA-256("hasm.company.purchase-foundation.v1:" + token), as
/// <c>tools/schema/company-0046-purchase-foundation.cjs</c> generates them), the migration is additive, the snapshot is deterministic and verified by recomputation, the permissions are fail-closed and the feature is inert.
/// </summary>
public class PurchaseFoundationUnitTests
{
    private const int Version = 46;   // allocated by merge order
    private static readonly string[] Entities = ["PurchaseDocumentHeader", "PurchaseDocumentLine", "PurchaseDuplicateGuard"];

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.purchase-foundation.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static IEnumerable<KeyValuePair<string, string>> OwnEntries() => CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0]));
    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");
    private static string Body(string sql, string function) => Regex.Match(sql, $@"CREATE FUNCTION {function}\(\).*?\$\$;", RegexOptions.Singleline).Value;

    [Fact]
    public void Every_purchase_foundation_name_is_the_deterministic_derivation_of_its_logical_token()
    {
        var entries = OwnEntries().ToList();
        Assert.True(entries.Count >= 40);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
    }

    [Fact]
    public void Purchase_foundation_names_are_unique_and_collide_with_no_other_company_or_system_name()
    {
        var names = OwnEntries().Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        var system = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        Assert.DoesNotContain(names, system.Contains);
    }

    [Fact]
    public void The_migration_is_additive_two_tables_one_trigger_on_the_document_table_no_drop_grant_replacement_alter_or_seed()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bGRANT\b", sql);
        Assert.DoesNotMatch(@"\bCREATE\s+OR\s+REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bDISABLE\s+TRIGGER\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY\s+DEFINER\b", sql);
        Assert.DoesNotMatch(@"\bALTER\s+TABLE\b", sql);
        Assert.Equal(2, Regex.Matches(sql, @"\bCREATE\s+TABLE\b").Count);
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|DELETE\s+FROM|UPDATE)\s+t_", Regex.Replace(sql, @"CREATE FUNCTION.*?\$\$;", "", RegexOptions.Singleline));
        foreach (var entity in new[] { "PurchaseDocumentHeader", "PurchaseDocumentLine" })
        {
            var table = CompanySchema.Map[entity];
            Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {table}", sql);
            Assert.Contains($"BEFORE TRUNCATE ON {table}", sql);
            Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
        }
        Assert.Contains($"CREATE TRIGGER {CompanySchema.PurchaseDuplicateGuard.TrDocGuard} BEFORE UPDATE ON {CompanySchema.CommercialDocument.Table}", sql);
    }

    [Fact]
    public void The_duplicate_invoice_check_locks_the_document_first_then_checks_the_isolation_level_then_the_supplier_row_then_reads()
    {
        var sql = Sql();
        var body = Body(sql, CompanySchema.PurchaseDocumentHeader.FnGuard);
        Assert.NotEmpty(body);
        var share = body.IndexOf("FOR SHARE", StringComparison.Ordinal);
        var iso = body.IndexOf("transaction_isolation", StringComparison.Ordinal);
        var rowLock = body.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal);
        var exists = body.IndexOf("EXISTS", StringComparison.Ordinal);
        Assert.True(share >= 0 && share < iso && iso < rowLock && rowLock < exists);
        Assert.Contains("'supplier_invoice'", body);
        Assert.Contains("<> 5", body);   // cancelled invoices do not count (Q-P6)
        var doc = Body(sql, CompanySchema.PurchaseDuplicateGuard.FnDocGuard);
        Assert.True(doc.IndexOf("transaction_isolation", StringComparison.Ordinal) is var i and >= 0 && i < doc.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal));
    }

    [Fact]
    public void Runtime_grants_are_least_privilege_no_truncate_no_header_delete_no_line_update()
    {
        var header = CompanyRuntimePrivileges.Tables.Single(t => t.Table == CompanySchema.PurchaseDocumentHeader.Table).Privileges.Order();
        var line = CompanyRuntimePrivileges.Tables.Single(t => t.Table == CompanySchema.PurchaseDocumentLine.Table).Privileges.Order();
        Assert.Equal(["INSERT", "SELECT", "UPDATE"], header);
        Assert.Equal(["DELETE", "INSERT", "SELECT"], line);
    }

    [Fact]
    public void The_permissions_are_in_the_catalog_in_no_preset_privileged_where_the_plan_says_and_branch_scoped()
    {
        string[] codes = [PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate];
        Assert.All(codes, c => { Assert.True(PermissionCatalog.Default.TryGet(c, out var p)); Assert.Equal(ScopeKind.Branch, p.Resource.Scope); });
        Assert.All(codes, c => Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains(c)));
        Assert.False(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.PurchasingView));
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.PurchasingUpdate));
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.PurchasingPricingUpdate));
        // no code without a service: create, submit, approve, cancel and close arrive with the slices that implement them
        Assert.Equal(["company.purchasing.pricing.update", "company.purchasing.update", "company.purchasing.view"], PermissionCatalog.Default.All.Select(p => p.Code).Where(c => c.StartsWith("company.purchasing")).Order());
    }

    [Fact]
    public void Production_is_inert_the_registry_registers_only_the_purchase_order_no_endpoint_or_composition_mentions_the_purchase_services_and_the_audit_codes_are_in_the_allocated_block()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var api = Path.Combine(dir!.FullName, "src", "backend", "Hasm.Api");
        Assert.Contains("new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder], null, null, [(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)])", File.ReadAllText(Path.Combine(api, "Company", "CommercialEndpoints.cs")));
        Assert.DoesNotContain(Directory.EnumerateFiles(api, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && Path.GetFileName(f) != "CommercialEndpoints.cs"), f => File.ReadAllText(f).Contains("PurchaseDocument") || File.ReadAllText(f).Contains("Infrastructure.Purchasing"));
        // the one file that may name the purchase namespace is the commercial composition, and only for the order type: no purchase service or management service is composed or mapped
        var composition = File.ReadAllText(Path.Combine(api, "Company", "CommercialEndpoints.cs"));
        Assert.DoesNotContain("PurchaseDocumentService", composition); Assert.DoesNotContain("PurchaseDocumentManagementService", composition); Assert.DoesNotContain("PurchasePricing", composition);
        Assert.InRange(PurchaseAuditEvents.HeaderSaved, (short)2200, (short)2299);
        Assert.InRange(PurchaseAuditEvents.PricesSet, (short)2200, (short)2299);
        Assert.NotEqual(PurchaseAuditEvents.HeaderSaved, PurchaseAuditEvents.PricesSet);
    }

    // ---------------------------------------------------------------------------------------------------- the snapshot

    private static readonly Guid Doc = Guid.Parse("00000000-0000-0000-0000-0000000000a1"), Item = Guid.Parse("00000000-0000-0000-0000-0000000000b1"),
        Unit = Guid.Parse("00000000-0000-0000-0000-0000000000c1"), Actor = Guid.Parse("00000000-0000-0000-0000-0000000000d1"), Supplier = Guid.Parse("00000000-0000-0000-0000-0000000000e1");
    private static readonly PurchasePricingSnapshots.Entry Entry = new(Doc, 1, Supplier, Item, Unit, 2m, "JOD", new DateOnly(2026, 6, 15), 10.5m, 10m, null, "QUOTE-1", Actor);
    private const string GoldenJson = "{\"Version\":\"purchase-pricing-snapshot-v1\",\"Source\":\"entered\",\"DocumentId\":\"00000000-0000-0000-0000-0000000000a1\",\"LineNo\":1,\"SupplierId\":\"00000000-0000-0000-0000-0000000000e1\",\"ItemId\":\"00000000-0000-0000-0000-0000000000b1\"," +
        "\"UnitId\":\"00000000-0000-0000-0000-0000000000c1\",\"Quantity\":\"2\",\"Currency\":\"JOD\",\"DocumentDate\":\"2026-06-15\",\"PriceDecimals\":3,\"MoneyDecimals\":3,\"UnitPrice\":\"10.5\",\"DiscountPercent\":\"10\"," +
        "\"NetUnitPrice\":\"9.45\",\"LineNet\":\"18.9\",\"ExpectedDate\":\"\",\"Evidence\":\"QUOTE-1\",\"Actor\":\"00000000-0000-0000-0000-0000000000d1\"}";
    private const string GoldenHash = "7925f58303c8106b09a8522767ee2eaa93d41cf00276c31dfaf35fe6ce56e78b";

    private static PurchasePricingSnapshots.Stored StoredOf(PurchasePricingSnapshots.Entry e, PurchasePricingSnapshots.Sealed s) =>
        new(e.DocumentId, e.LineNo, e.SupplierId, e.ItemId, e.UnitId, e.Quantity, e.Currency, e.UnitPrice, e.DiscountPercent, e.ExpectedDate, s.NetUnitPrice, s.LineNet, PurchasePricingSnapshots.SourceEntered, e.Evidence, PurchasePricingSnapshots.Version, s.Json, s.Hash, e.Actor);

    [Fact]
    public void The_snapshot_is_deterministic_pinned_by_a_golden_hash_and_the_server_computes_the_net_and_the_line_net()
    {
        var s = PurchasePricingSnapshots.Seal(Entry, 3, 3);
        Assert.Equal(GoldenJson, s.Json);
        Assert.Equal(GoldenHash, s.Hash);
        Assert.Equal((9.45m, 18.9m), (s.NetUnitPrice, s.LineNet));
        Assert.Equal(s, PurchasePricingSnapshots.Seal(Entry, 3, 3));
        Assert.True(PurchasePricingSnapshots.Verify(StoredOf(Entry, s)));
        // the same arithmetic as the sale path: half away from zero at the policy's decimals
        Assert.Equal(0.67m, PurchasePricingSnapshots.Seal(Entry with { UnitPrice = 0.665m, DiscountPercent = 0m, Quantity = 1m }, 2, 2).NetUnitPrice);
    }

    [Fact]
    public void Verification_by_recomputation_refuses_any_tampering_of_the_stored_values_the_hash_or_the_json()
    {
        var s = PurchasePricingSnapshots.Seal(Entry, 3, 3);
        var ok = StoredOf(Entry, s);
        Assert.True(PurchasePricingSnapshots.Verify(ok));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { LineNet = 18.8m }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { NetUnitPrice = 9.4m }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { UnitPrice = 10m }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { Quantity = 3m }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { SealedBy = Guid.NewGuid() }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { SupplierId = Guid.NewGuid() }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { Evidence = "OTHER" }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { SnapshotHash = new string('0', 64) }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { Snapshot = ok.Snapshot.Replace("\"LineNet\":\"18.9\"", "\"LineNet\":\"19\"") }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { Snapshot = "not json", SnapshotHash = PurchasePricingSnapshots.HashOf("not json") }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { PriceSource = 2 }));
        Assert.False(PurchasePricingSnapshots.Verify(ok with { SnapshotVersion = "purchase-pricing-snapshot-v2" }));
    }

    [Fact]
    public void The_canonical_encoding_does_not_depend_on_the_runtime_escaping_of_plus_markup_or_non_ascii_evidence()
    {
        var e = Entry with { Evidence = "Q+1 <a> \u0639\u0631\u0636 \"x\"" };
        var s = PurchasePricingSnapshots.Seal(e, 3, 3);
        Assert.Contains("Q+1 <a> \u0639\u0631\u0636 \\\"x\\\"", s.Json);   // only what JSON requires is escaped (the quote), nothing else
        Assert.DoesNotContain("\\u002B", s.Json);
        Assert.DoesNotContain("\\u003C", s.Json);
        Assert.True(PurchasePricingSnapshots.Verify(StoredOf(e, s)));
    }

    [Fact]
    public void The_engine_refuses_a_negative_price_an_unscaled_price_and_a_discount_above_100()
    {
        Assert.Equal("invalid_resolution", Assert.Throws<PricingException>(() => PurchasePricingSnapshots.Seal(Entry with { UnitPrice = -1m }, 3, 3)).Message);
        Assert.Throws<PricingException>(() => PurchasePricingSnapshots.Seal(Entry with { UnitPrice = 1.0000001m }, 3, 3));
        Assert.Throws<PricingException>(() => PurchasePricingSnapshots.Seal(Entry with { DiscountPercent = 100.5m }, 3, 3));
    }

    [Fact]
    public void The_inputs_carry_no_net_total_tax_or_cost_field()
    {
        var names = typeof(PurchaseLinePriceInput).GetProperties().Select(p => p.Name).Concat(typeof(PurchasePricesInput).GetProperties().Select(p => p.Name)).Concat(typeof(PurchaseHeaderInput).GetProperties().Select(p => p.Name));
        Assert.DoesNotContain(names, n => Regex.IsMatch(n, "(?i)net|total|tax|cost|snapshot|hash"));
    }

    [Fact]
    public void The_purchase_types_are_the_four_of_the_plan()
    {
        Assert.Equal(["purchase_order", "goods_receipt", "supplier_invoice", "purchase_return"], PurchaseDocumentTypes.All);
        Assert.False(PurchaseDocumentTypes.IsPurchaseType("sales_invoice"));
        Assert.False(PurchaseDocumentTypes.IsPurchaseType(null));
    }
}

public class PurchaseLinkPairsUnitTests
{
    [Fact]
    public void The_plan_pairs_are_exactly_five_between_purchase_types_and_never_target_an_order_or_link_a_type_to_itself()
    {
        Assert.Equal(5, PurchaseLinkPairs.All.Count);
        Assert.Equal(5, PurchaseLinkPairs.All.Distinct().Count());
        Assert.All(PurchaseLinkPairs.All, p =>
        {
            Assert.True(PurchaseDocumentTypes.IsPurchaseType(p.From));
            Assert.True(PurchaseDocumentTypes.IsPurchaseType(p.To));
            Assert.NotEqual(p.From, p.To);
            Assert.NotEqual(PurchaseDocumentTypes.PurchaseOrder, p.To);
            Assert.NotEqual(Hasm.Infrastructure.Commercial.CommercialLinkKind.Amends, p.Kind);
        });
        Assert.Contains((PurchaseDocumentTypes.PurchaseOrder, PurchaseDocumentTypes.GoodsReceipt, Hasm.Infrastructure.Commercial.CommercialLinkKind.Fulfils), PurchaseLinkPairs.All);
        Assert.Contains((PurchaseDocumentTypes.GoodsReceipt, PurchaseDocumentTypes.PurchaseReturn, Hasm.Infrastructure.Commercial.CommercialLinkKind.Returns), PurchaseLinkPairs.All);
    }

    [Fact]
    public void Production_registers_no_purchase_link_pair()
    {
        var src = File.ReadAllText(Path.Combine(FindRoot(), "src/backend/Hasm.Api/Company/CommercialEndpoints.cs"));
        Assert.DoesNotContain("PurchaseLinkPairs", src);
    }

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
