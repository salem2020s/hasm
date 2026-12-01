using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The commercial accounting mapping and recognition policies (Phase 3.13 S4a, company migration 0049; owner decisions D-322): the opaque names are DERIVED from their logical tokens, the migration is additive and posts nothing
/// (no drop, grant, replacement; no amount column, no reference to a journal), the content hash is deterministic and order independent, and the closed sets are stable.
/// </summary>
public class CommercialAccountingSchemaDerivationTests
{
    private const int Version = 49;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.commercial-accounting.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static readonly string[] Entities = ["CommercialAccountingDraft", "CommercialAccountingDraftLine", "CommercialAccountingVersion", "CommercialAccountingVersionLine"];
    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0])).ToList();
        Assert.True(entries.Count > 80);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
    }

    [Fact]
    public void The_migration_is_additive_creates_exactly_four_tables_and_has_no_amount_no_drop_no_grant_and_no_journal_reference()
    {
        var sql = Sql();
        Assert.Equal(4, Regex.Matches(sql, @"CREATE TABLE ").Count);
        foreach (var forbidden in new[] { "DROP ", "ALTER TABLE", "GRANT ", "CREATE OR REPLACE", "SECURITY DEFINER", "set_config", "numeric", "decimal", "money", "SEARCH_PATH" })
            Assert.DoesNotContain(forbidden, sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(CompanySchema.JournalEntry.Table, sql);
        Assert.DoesNotContain(CompanySchema.JournalLine.Table, sql);
        Assert.Equal(0, Regex.Matches(sql, @"INSERT INTO ").Count);   // nothing is seeded
        foreach (var table in Entities.Select(e => CompanySchema.Map[e])) Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
    }

    [Fact]
    public void The_closed_sets_of_the_owner_decisions_are_pinned_in_the_line_check_and_delivery_based_tax_is_refused_by_the_guard()
    {
        var sql = Sql();
        Assert.Contains($"{CompanySchema.CommercialAccountingDraftLine.RevenueTrigger} IN (1, 2)", sql);
        Assert.Contains($"{CompanySchema.CommercialAccountingDraftLine.TaxTrigger} IN (0, 1, 2)", sql);
        Assert.Contains($"{CompanySchema.CommercialAccountingDraftLine.DiscountPresentation} IN (1, 2)", sql);
        Assert.Contains("tax_recognition_scenario_not_supported", sql);
        Assert.Contains("cogs_clearing_not_supported", sql);
        Assert.Contains("account_class_mismatch", sql);
    }

    [Fact]
    public void The_content_hash_is_deterministic_independent_of_line_order_and_sensitive_to_every_field()
    {
        var a = Guid.Parse("11111111-1111-1111-1111-111111111111"); var b = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var l1 = new MappingLineView("type_a", 1, 1, 2, a, b, null, null, a, null);
        var l2 = new MappingLineView("type_b", 2, 0, 1, a, b, b, a, null, b);
        var h = CommercialAccountingHash.Compute(3, "note", [l1, l2]);
        Assert.Equal(h, CommercialAccountingHash.Compute(3, "note", [l2, l1]));
        Assert.Matches("^[0-9a-f]{64}$", h);
        Assert.NotEqual(h, CommercialAccountingHash.Compute(4, "note", [l1, l2]));
        Assert.NotEqual(h, CommercialAccountingHash.Compute(3, null, [l1, l2]));
        Assert.NotEqual(h, CommercialAccountingHash.Compute(3, "note", [l1 with { TaxTrigger = 0 }, l2]));
        Assert.NotEqual(h, CommercialAccountingHash.Compute(3, "note", [l1 with { CogsAccountId = a }, l2]));
        Assert.NotEqual(CommercialAccountingHash.Compute(1, "ab", [l1]), CommercialAccountingHash.Compute(1, "a", [l1]));
    }

    [Fact]
    public void The_audit_event_ids_are_unique_and_inside_the_reserved_range()
    {
        short[] ids = [CommercialAccountingAuditEvents.Drafted, CommercialAccountingAuditEvents.Edited, CommercialAccountingAuditEvents.Submitted, CommercialAccountingAuditEvents.Approved, CommercialAccountingAuditEvents.Rejected, CommercialAccountingAuditEvents.Cancelled];
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.InRange(id, (short)2310, (short)2319));
        Assert.Equal((short)2313, CommercialAccountingAuditEvents.Approved);   // the SQL guard looks the approval event up by this number
        Assert.Contains("= 2313", Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", ""));
    }
}
