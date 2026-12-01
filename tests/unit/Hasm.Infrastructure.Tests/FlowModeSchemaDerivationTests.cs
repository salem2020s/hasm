using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.FlowMode;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The company mode policy per business flow (Phase 3.13 G7, company migration 0048; docs/PHASE-3.13-G7-DESIGN.md, D-314, D-317): the opaque names are DERIVED (prefix + first 8 hex digits of SHA-256("hasm.company.flow-mode.v1:" + token)),
/// the migration is additive and INERT (no drop, grant or replacement; the type-flow table stays empty so no document is judged), and the guards read the marker and request no lock.
/// </summary>
public class FlowModeSchemaDerivationTests
{
    private const int Version = 48;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.flow-mode.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static readonly string[] Entities = ["CompanyFlowAnchor", "CommercialTypeFlow", "CompanyFlowModePolicyDraft", "CompanyFlowModePolicy"];
    private static IEnumerable<KeyValuePair<string, string>> OwnEntries() => CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0]));
    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");

    private static string Function(string sql, string name)
    {
        var m = Regex.Match(sql, $@"CREATE FUNCTION {name}\(\).*?\n\$\$;", RegexOptions.Singleline);
        Assert.True(m.Success, name);
        return m.Value;
    }

    [Fact]
    public void Every_flow_mode_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = OwnEntries().ToList();
        Assert.True(entries.Count > 60);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        var system = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        Assert.DoesNotContain(names, system.Contains);
    }

    [Fact]
    public void The_migration_is_additive_four_tables_no_drop_grant_replacement_or_policy_seed_and_creates_one_deferred_trigger_on_the_document_table()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bGRANT\b", sql);
        Assert.DoesNotMatch(@"\bALTER\b", sql);
        Assert.DoesNotMatch(@"\bCREATE\s+OR\s+REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bDISABLE\s+TRIGGER\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY\s+DEFINER\b", sql);
        Assert.DoesNotMatch(@"\bset_config\b", sql);   // the marker is set by the application statement (the migration guard refuses set_config in a migration)
        Assert.DoesNotMatch(@"\bNOWAIT\b", sql);
        Assert.Equal(4, Regex.Matches(sql, @"\bCREATE\s+TABLE\b").Count);
        // the ONLY row the migration writes is the closed list of flow anchors: no policy, no type flow, no default mode
        var inserts = Regex.Matches(sql, @"\bINSERT\s+INTO\s+(\w+)").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(CompanySchema.CompanyFlowAnchor.Table, Assert.Single(inserts.Where(t => t == CompanySchema.CompanyFlowAnchor.Table)));
        Assert.Contains("VALUES ('sales_outbound'), ('purchase_inbound');", sql);
        var outsideFunctions = Regex.Replace(sql, @"CREATE FUNCTION.*?\n\$\$;", "", RegexOptions.Singleline);
        Assert.DoesNotMatch(@"\b(DELETE\s+FROM|UPDATE\s+t_)", outsideFunctions);
        var constraintTriggers = Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER\s+(\w+)\s+AFTER UPDATE ON\s+(\w+)\s+DEFERRABLE INITIALLY DEFERRED").ToList();
        var g7b = Assert.Single(constraintTriggers);
        Assert.Equal((CompanySchema.CompanyFlowModePolicy.TrG7b, CompanySchema.CommercialDocument.Table), (g7b.Groups[1].Value, g7b.Groups[2].Value));
        foreach (var table in new[] { CompanySchema.CompanyFlowAnchor.Table, CompanySchema.CommercialTypeFlow.Table, CompanySchema.CompanyFlowModePolicyDraft.Table, CompanySchema.CompanyFlowModePolicy.Table })
        {
            Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
            Assert.Contains($"BEFORE TRUNCATE ON {table}", sql);
        }
    }

    [Fact]
    public void The_guards_read_the_marker_by_equality_request_no_lock_and_judge_the_marker_before_the_policy()
    {
        var sql = Sql();
        var g7a = Function(sql, CompanySchema.CompanyFlowModePolicy.FnG7a);
        var g7b = Function(sql, CompanySchema.CompanyFlowModePolicy.FnG7b);
        foreach (var guard in new[] { g7a, g7b })
        {
            Assert.DoesNotMatch(@"\bFOR\s+(NO\s+KEY\s+)?(UPDATE|SHARE|KEY\s+SHARE)\b", guard);   // a guard requests NO lock: the anchor is never requested after the audit advisory lock
            Assert.DoesNotMatch(@"\b(pg_advisory|LOCK\s+TABLE)", guard);
            Assert.Contains("current_setting('hasm.g7_anchor_locked.'", guard);
            Assert.Contains("flow_anchor_not_locked", guard);
            Assert.DoesNotContain("<> 'update'", guard);   // equality comparisons only (review 5, L1)
        }
        Assert.Contains("= 'update'", g7a);
        Assert.Contains("IN ('share', 'update')", g7b);
        // G7b reads the marker FIRST and the policy only afterwards (review 4, R4-M1)
        Assert.True(g7b.IndexOf("flow_anchor_not_locked", StringComparison.Ordinal) < g7b.IndexOf(CompanySchema.CompanyFlowModePolicy.Table, g7b.IndexOf("flow_anchor_not_locked", StringComparison.Ordinal), StringComparison.Ordinal));
        Assert.Contains("flow_mode_policy_missing", g7b);
        Assert.Contains("mode_not_allowed_by_company_policy", g7b);
        // G7b is dormant for a type without a flow row and judges role 1 and 2 only
        Assert.Contains("IF type_flow IS NULL THEN RETURN NULL; END IF;", g7b);
        Assert.Contains("NOT IN (1, 2) THEN RETURN NULL", g7b);
        // G7a: contiguous versions, recomputed hash, approved draft, audit event of type 2303, and the change rule
        Assert.Contains("policy versions of a flow are contiguous", g7a);
        Assert.Contains("encode(sha256(convert_to(", g7a);
        Assert.Contains("= 2303", g7a);
        Assert.Contains("a mode is removed only when no open document of the flow needs it", g7a);
    }

    [Fact]
    public void The_marker_and_the_anchor_lock_exist_in_ONE_application_statement_and_nowhere_else_in_the_sources()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../src/backend/Hasm.Infrastructure"));
        var hits = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("hasm.g7_anchor_locked", StringComparison.Ordinal) && !f.EndsWith("CompanySchema.FlowMode.cs", StringComparison.Ordinal)).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["FlowAnchorLock.cs"], hits);   // the marker name appears only in the single lock entry
        var anchorLockers = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("CompanySchema.CompanyFlowAnchor", StringComparison.Ordinal)).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["CompanyRuntimePrivileges.cs", "FlowAnchorLock.cs"], anchorLockers);   // the anchor table is read or locked only by the single lock entry (and listed in the grants)
        var code = File.ReadAllText(Path.Combine(root, "FlowMode", "FlowAnchorLock.cs"));
        Assert.Contains("WITH l AS (SELECT a.{Anchor.Flow} AS flow FROM {Anchor.Table} a WHERE a.{Anchor.Flow} = @flow {clause}) SELECT set_config('{MarkerPrefix}' || l.flow, @mode, true) FROM l", code);
        Assert.Contains("work.Receipts.Count > 0", code);   // never requested after the audit advisory lock
    }

    [Fact]
    public void The_content_hash_is_a_stable_sha256_over_a_length_prefixed_canonical_text()
    {
        // a pinned vector: flow|version|direct|separate|len:reason|len:ack (UTF-8 byte lengths); '-' when there is no acknowledgement
        var text = "sales_outbound|1|0|1|6:سبب|-";   // "سبب" is 6 UTF-8 bytes
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        Assert.Equal(expected, FlowModeContentHash.Compute("sales_outbound", 1, false, true, "سبب", null));
        Assert.NotEqual(FlowModeContentHash.Compute("sales_outbound", 1, false, true, "x", null), FlowModeContentHash.Compute("sales_outbound", 2, false, true, "x", null));
        Assert.NotEqual(FlowModeContentHash.Compute("sales_outbound", 1, true, true, "x", "a"), FlowModeContentHash.Compute("sales_outbound", 1, true, true, "xa", null));   // the length prefix keeps the fields apart
        Assert.Matches("^[0-9a-f]{64}$", FlowModeContentHash.Compute("purchase_inbound", 3, true, true, "r", "ack"));
    }

    [Fact]
    public void Draft_validation_requires_a_mode_a_reason_a_known_flow_and_the_acknowledgement_only_for_both_modes()
    {
        static string[] Codes(FlowModeDraftInput i, bool submit) => [.. FlowModeValidation.Check(i, submit).Select(e => $"{e.Field}:{e.Code}")];
        Assert.Empty(Codes(new("sales_outbound", true, false, "r", null), true));
        Assert.Equal(["flow:unknown_flow"], Codes(new("nope", true, false, "r", null), false));
        Assert.Equal(["allowedModes:at_least_one_mode"], Codes(new("sales_outbound", false, false, "r", null), false));
        Assert.Equal(["reason:required"], Codes(new("sales_outbound", true, false, "  ", null), false));
        Assert.Equal(["acknowledgementText:only_when_both_modes"], Codes(new("sales_outbound", true, false, "r", "ack"), false));
        Assert.Empty(Codes(new("sales_outbound", true, true, "r", null), false));   // a draft of both modes may still lack its acknowledgement
        Assert.Equal(["acknowledgementText:acknowledgement_required"], Codes(new("sales_outbound", true, true, "r", null), true));
        Assert.Empty(Codes(new("purchase_inbound", true, true, "r", "I accept the residual risk RR-1"), true));
    }

    [Fact]
    public void The_permissions_are_company_scoped_privileged_and_in_no_preset_and_the_audit_events_are_unique()
    {
        foreach (var code in new[] { PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeConfigure, PermissionCatalog.Codes.FlowModeApprove })
        {
            Assert.True(PermissionCatalog.Default.TryGet(code, out var p));
            Assert.Equal(ScopeKind.Company, p.Resource.Scope);
            Assert.True(PrivilegedAccess.IsPrivilegedPermission(code));
            Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains(code));
        }
        var events = typeof(FlowModeAuditEvents).GetFields().Select(f => (short)f.GetValue(null)!).ToList();
        Assert.Equal(6, events.Distinct().Count());
        Assert.All(events, e => Assert.InRange(e, (short)2300, (short)2309));
        var others = typeof(Hasm.Infrastructure.Purchasing.PurchaseAuditEvents).Assembly.GetTypes().Where(t => t.IsAbstract && t.IsSealed && t.Name.EndsWith("AuditEvents") && t != typeof(FlowModeAuditEvents))
            .SelectMany(t => t.GetFields().Where(f => f.FieldType == typeof(short)).Select(f => (short)f.GetValue(null)!)).ToHashSet();
        Assert.DoesNotContain(events, others.Contains);
    }
}
