using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.8C S4a (CQ-14, D-491; company migration 0063): the pure shape rules of the per-lot and per-serial count rows of a stocktake line, the derivation of the opaque names, the additive nature of the migration and the runtime privileges of the new table.
/// </summary>
public class StocktakeTrackingCountRulesTests
{
    private const int Version = 63;
    private const string Entity = "StocktakeTrackingCount";
    private static StocktakeTrackingCountInput Row(Guid? lot = null, Guid? serial = null, string? code = null, string? sn = null, string? mfg = null, string? exp = null, decimal? q = 1m) => new(lot, serial, code, sn, mfg, exp, q);
    private static List<StocktakeValidation.TrackingCount>? Norm(out List<FieldError> errors, params StocktakeTrackingCountInput[] rows)
    {
        errors = [];
        return StocktakeValidation.NormalizeTracking(rows, "lines[0].tracking", errors);
    }

    [Fact]
    public void A_row_names_exactly_one_lot_or_serial_and_codes_are_normalised()
    {
        var ok = Norm(out var e, Row(code: " lot-a ", q: 3m), Row(lot: Guid.NewGuid(), q: 0m), Row(serial: Guid.NewGuid()), Row(sn: " sn-1 "))!;
        Assert.Empty(e);
        Assert.Equal("LOT-A", ok[0].LotCode); Assert.Equal("SN-1", ok[3].SerialNo);
        Assert.Equal(["tracking_row_identification"], Errors(Row(), Row(lot: Guid.NewGuid(), code: "X"), Row(lot: Guid.NewGuid(), serial: Guid.NewGuid())).Distinct());
        Assert.Contains(Errors(Row(code: "X", q: null)), c => c == "required");
        Assert.Contains(Errors(Row(code: "X", q: -1m)), c => c == "invalid_quantity");
    }

    private static List<string> Errors(params StocktakeTrackingCountInput[] rows) { Norm(out var e, rows); return [.. e.Select(x => x.Code)]; }

    [Fact]
    public void A_serial_is_counted_one_or_zero_dates_parse_and_a_registered_row_never_restates_dates_and_duplicates_are_refused()
    {
        Assert.Equal(["serial_quantity_not_whole"], Errors(Row(sn: "S1", q: 2m)));
        Assert.Empty(Errors(Row(sn: "S1", q: 0m)));
        Assert.Equal(["invalid_date"], Errors(Row(code: "L", exp: "2026-13-40")));
        Assert.Equal(["tracking_not_allowed"], Errors(Row(lot: Guid.NewGuid(), exp: "2027-01-01")));
        var id = Guid.NewGuid();
        Assert.Equal(["tracking_duplicate"], Errors(Row(lot: id), Row(lot: id)));
        Assert.Equal(["tracking_duplicate"], Errors(Row(code: "l1"), Row(code: "L1 ")));
        Assert.Equal(["serial_duplicate"], Errors(Row(sn: "s1"), Row(sn: "S1")));
        Assert.Equal(["too_long"], Errors(Row(code: new string('x', 51))));
    }

    [Fact]
    public void The_validation_carries_the_rows_with_their_line()
    {
        var item = Guid.NewGuid(); var unit = Guid.NewGuid();
        var input = new StocktakeInput(Guid.NewGuid(), "2026-03-11", null, null, [new StocktakeLineInput(item, unit, null, null, [Row(code: "a", q: 2m)])]);
        Assert.True(StocktakeValidation.TryNormalize(input, null, out _, out var lines, out var errors), string.Join(",", errors.Select(x => x.Code)));
        Assert.Equal("A", lines.Single().Tracking!.Single().LotCode);
        var bad = input with { Lines = [new StocktakeLineInput(item, unit, null, null, [Row()])] };
        Assert.False(StocktakeValidation.TryNormalize(bad, null, out _, out _, out var e2));
        Assert.Equal("lines[0].tracking[0]", e2.Single().Field);
    }

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.stocktake-tracking-count.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");
    private static bool Own(string key) => key == Entity || key.StartsWith(Entity + ".", StringComparison.Ordinal);

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(30, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.DoesNotContain(names, CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet().Contains);
        foreach (var n in names) Assert.Contains(n, Sql());
        Assert.All(Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:CONSTRAINT )?(?:TABLE|INDEX|FUNCTION|TRIGGER) (\w+)").Select(m => m.Groups[1].Value), c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_migration_is_purely_additive_with_no_drop_alter_replace_data_statement_or_security_definer()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\b(DROP|ALTER|REPLACE|INSERT\s+INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM|TRUNCATE\s+\w|GRANT|SECURITY\s+DEFINER|set_config|SET\s+ROLE)\b",
            sql.Replace("BEFORE INSERT OR UPDATE OR DELETE", "").Replace("BEFORE TRUNCATE", "").Replace("AFTER INSERT OR DELETE", "").Replace("AFTER UPDATE OF", "").Replace("RAISE EXCEPTION", "").Replace("TG_OP = 'DELETE'", "").Replace("TG_OP = 'UPDATE'", ""));
        Assert.Single(Regex.Matches(sql, @"CREATE TABLE "));
        Assert.Equal(3, Regex.Matches(sql, @"CREATE FUNCTION ").Count);
        Assert.Equal(4, Regex.Matches(sql, @"CREATE (?:CONSTRAINT )?TRIGGER ").Count);
        Assert.Contains("REVOKE ALL ON TABLE", sql);
    }

    [Fact]
    public void The_runtime_role_may_select_insert_and_delete_the_draft_rows_and_never_update_or_truncate()
    {
        var grant = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.StocktakeTrackingCount.Table);
        Assert.Equal(["DELETE", "INSERT", "SELECT"], grant.Privileges.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(CompanyRuntimePrivileges.ColumnUpdates, t => t.Table == CompanySchema.StocktakeTrackingCount.Table);
    }
}
