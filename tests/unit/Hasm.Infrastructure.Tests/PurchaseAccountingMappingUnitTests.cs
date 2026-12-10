using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The purchase accounting mapping (Phase 3.15 S4a, company migration 0066; D-313 Q-P1 A): names derived from their logical tokens, an additive migration that posts nothing, the closed sets, the content hash, the structure
/// validation and the catalog-only permissions that no preset holds. No database.
/// </summary>
public class PurchaseAccountingMappingUnitTests
{
    private const int Version = 66;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)
    private static readonly Guid A = Guid.Parse("11111111-1111-1111-1111-111111111111"), B = Guid.Parse("22222222-2222-2222-2222-222222222222"), C = Guid.Parse("33333333-3333-3333-3333-333333333333"), T1 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"), T2 = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.purchase-accounting-mapping.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static readonly string[] Entities = ["PurchaseAccountingRule", "PurchaseAccountingDraft", "PurchaseAccountingDraftTax", "PurchaseAccountingVersion", "PurchaseAccountingVersionTax"];
    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0])).ToList();
        Assert.True(entries.Count > 60);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
    }

    [Fact]
    public void The_migration_is_additive_creates_exactly_four_tables_one_rule_function_and_has_no_amount_no_drop_no_grant_no_seed_and_no_journal_reference()
    {
        var sql = Sql();
        Assert.Equal(4, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Equal(1, Regex.Matches(sql, @"CREATE FUNCTION " + CompanySchema.PurchaseAccountingRule.FnAccount).Count);
        foreach (var forbidden in new[] { "DROP ", "ALTER TABLE", "GRANT ", "CREATE OR REPLACE", "SECURITY DEFINER", "set_config", "numeric", "decimal", "money", "SEARCH_PATH" })
            Assert.DoesNotContain(forbidden, sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(CompanySchema.JournalEntry.Table, sql);
        Assert.DoesNotContain(CompanySchema.JournalLine.Table, sql);
        Assert.Equal(0, Regex.Matches(sql, @"INSERT INTO ").Count);   // nothing is seeded
        foreach (var table in new[] { CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table })
            Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
    }

    [Fact]
    public void The_closed_sets_and_the_account_rule_codes_are_pinned_in_the_migration()
    {
        var sql = Sql();
        Assert.Contains($"{CompanySchema.PurchaseAccountingDraftTax.Recoverability} IN (1, 2)", sql);   // non-recoverable and partly recoverable are NOT in the set (D-258 LQ-12)
        foreach (var code in new[] { "account_not_found", "account_not_postable", "account_inactive", "account_currency_not_base", "account_is_inventory", "account_is_cash_bank", "account_is_party_control", "accounts_must_differ", "tax_not_active" })
            Assert.Contains(code, sql);
        Assert.Contains("= 2323", sql);   // the approval audit event number
    }

    [Fact]
    public void The_content_hash_is_deterministic_independent_of_tax_order_and_sensitive_to_every_field()
    {
        PurchaseTaxDeclarationView t1 = new(T1, 1, C), t2 = new(T2, 2, null);
        var h = PurchaseAccountingHash.Compute(3, "note", A, B, null, [t1, t2]);
        Assert.Equal(h, PurchaseAccountingHash.Compute(3, "note", A, B, null, [t2, t1]));
        Assert.Matches("^[0-9a-f]{64}$", h);
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(4, "note", A, B, null, [t1, t2]));
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(3, null, A, B, null, [t1, t2]));
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(3, "note", B, B, null, [t1, t2]));
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(3, "note", A, null, B, [t1, t2]));
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(3, "note", A, B, C, [t1, t2]));
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(3, "note", A, B, null, [t1 with { Recoverability = 2, InputTaxAccountId = null }, t2]));
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(3, "note", A, B, null, [t1 with { InputTaxAccountId = B }, t2]));
        Assert.NotEqual(h, PurchaseAccountingHash.Compute(3, "note", A, B, null, [t1]));
        Assert.NotEqual(PurchaseAccountingHash.Compute(1, "ab", A, null, null, []), PurchaseAccountingHash.Compute(1, "a", A, null, null, []));
    }

    [Fact]
    public void The_audit_event_ids_are_unique_and_inside_the_reserved_range()
    {
        short[] ids = [PurchaseMappingAuditEvents.Drafted, PurchaseMappingAuditEvents.Edited, PurchaseMappingAuditEvents.Submitted, PurchaseMappingAuditEvents.Approved, PurchaseMappingAuditEvents.Rejected, PurchaseMappingAuditEvents.Cancelled];
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.InRange(id, (short)2320, (short)2329));
        Assert.Equal((short)2323, PurchaseMappingAuditEvents.Approved);
    }

    private static PurchaseMappingDraftInput Ok(Guid? grni = null, Guid? ret = null, Guid? charge = null, params PurchaseTaxDeclarationInput[] taxes) => new("n", grni ?? A, ret, charge, taxes);
    private static string[] Codes(PurchaseMappingDraftInput i) => [.. PurchaseAccountingService.CheckStructure(i).Select(e => $"{e.Field}:{e.Code}")];

    [Fact]
    public void Structure_accepts_a_minimal_mapping_and_refuses_every_closed_set_violation_with_a_stable_code()
    {
        Assert.Empty(Codes(Ok()));
        Assert.Empty(Codes(Ok(A, B, C, new(T1, 1, Guid.Parse("44444444-4444-4444-4444-444444444444")), new(T2, 2, null))));
        Assert.Equal(["grniAccountId:required"], Codes(new("n", null, null, null, [])));
        Assert.Equal(["grniAccountId:accounts_must_differ"], Codes(Ok(A, A, null)));
        Assert.Equal(["grniAccountId:accounts_must_differ"], Codes(Ok(A, B, B)));
        Assert.Equal(["taxes[0].taxId:required"], Codes(Ok(taxes: [new(null, 2, null)])));
        Assert.Equal(["taxes[1].taxId:duplicate_tax"], Codes(Ok(taxes: [new(T1, 2, null), new(T1, 2, null)])));
        Assert.Equal(["taxes[0].inputTaxAccountId:input_tax_account_required"], Codes(Ok(taxes: [new(T1, 1, null)])));
        Assert.Equal(["taxes[0].inputTaxAccountId:input_tax_account_not_allowed"], Codes(Ok(taxes: [new(T1, 2, C)])));
        Assert.Equal(["taxes[0].recoverability:invalid_recoverability"], Codes(Ok(taxes: [new(T1, 0, null)])));
        Assert.Equal(["taxes[0].recoverability:invalid_recoverability"], Codes(Ok(taxes: [new(T1, 9, null)])));
        Assert.Equal(["taxes[0].inputTaxAccountId:accounts_must_differ"], Codes(Ok(A, taxes: [new(T1, 1, A)])));
    }

    [Fact]
    public void Non_recoverable_and_partly_recoverable_tax_declarations_are_refused_until_a_recoverability_model_exists()
    {
        Assert.Equal(["taxes[0].recoverability:tax_recoverability_not_supported"], Codes(Ok(taxes: [new(T1, TaxRecoverability.NonRecoverable, null)])));
        Assert.Equal(["taxes[0].recoverability:tax_recoverability_not_supported"], Codes(Ok(taxes: [new(T1, TaxRecoverability.PartlyRecoverable, C)])));
    }

    [Fact]
    public void Structure_refuses_a_long_or_control_character_note_and_too_many_taxes()
    {
        Assert.Equal(["note:invalid_text"], Codes(new(new string('x', 501), A, null, null, [])));
        Assert.Equal(["note:invalid_text"], Codes(new("a\u0001b", A, null, null, [])));
        var many = Enumerable.Range(0, PurchaseAccountingService.MaxTaxes + 1).Select(_ => new PurchaseTaxDeclarationInput(Guid.NewGuid(), 2, null)).ToArray();
        Assert.Equal(["taxes:too_many_taxes"], Codes(Ok(taxes: many)));
    }

    private static readonly string[] Codes3 = [PermissionCatalog.Codes.PurchaseMappingsView, PermissionCatalog.Codes.PurchaseMappingsConfigure, PermissionCatalog.Codes.PurchaseMappingsApprove];

    [Fact]
    public void The_permissions_are_company_scoped_catalog_only_privileged_and_held_by_no_preset_role()
    {
        Assert.Equal(["company.purchasemappings.view", "company.purchasemappings.configure", "company.purchasemappings.approve"], Codes3);
        foreach (var c in Codes3)
        {
            Assert.True(PermissionCatalog.Default.TryGet(c, out var p));
            Assert.Equal(ScopeKind.Company, p!.Resource.Scope);
            Assert.True(PrivilegedAccess.IsPrivilegedRole(null, [c]));
            foreach (var (_, (_, permissions)) in PresetRoles.Definitions) Assert.DoesNotContain(c, permissions);
            Assert.DoesNotContain(c, PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions);
        }
        Assert.Equal(3, PermissionCatalog.Default.All.Count(x => x.Resource.Key == "company.purchasemappings"));
    }

    [Fact]
    public void The_refusal_map_translates_only_the_codes_of_the_guards()
    {
        Assert.Equal("approver_not_independent", PurchaseAccountingService.Refusal(Pg(Npgsql.PostgresErrorCodes.RaiseException, "the approver of a purchase mapping differs from its creator, last editor and submitter")));
        Assert.Equal("account_is_cash_bank", PurchaseAccountingService.Refusal(Pg(Npgsql.PostgresErrorCodes.RaiseException, "account_is_cash_bank")));
        Assert.Equal("mapping_draft_not_editable", PurchaseAccountingService.Refusal(Pg(Npgsql.PostgresErrorCodes.RaiseException, "only a draft purchase mapping is edited")));
        Assert.Null(PurchaseAccountingService.Refusal(Pg(Npgsql.PostgresErrorCodes.RaiseException, "something else")));
        Assert.Null(PurchaseAccountingService.Refusal(Pg(Npgsql.PostgresErrorCodes.SyntaxError, "version_conflict")));
    }

    private static Npgsql.PostgresException Pg(string sqlState, string message) => new(message, "ERROR", "ERROR", sqlState);
}
