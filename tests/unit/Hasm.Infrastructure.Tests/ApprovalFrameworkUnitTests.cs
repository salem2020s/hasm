using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.1 S4 (docs/PHASE-4.1-S4-PLAN.md): the pure parts of the independent-approval framework: the MAC domain, the canonical payloads, the closed operation enumeration, the audit codes and the schema derivation.</summary>
public class ApprovalFrameworkUnitTests
{
    private const int Version = 45;

    [Fact]
    public void The_approval_mac_is_a_third_domain_of_the_audit_key_and_never_equals_an_event_or_checkpoint_tag()
    {
        var master = RandomNumberGenerator.GetBytes(32);
        var key = new AuditKeyHandle("k1", master);
        var data = Encoding.UTF8.GetBytes("same bytes");
        var approval = key.ApprovalMac(data);
        Assert.NotEqual(key.EventMac(data), approval);
        Assert.NotEqual(key.CheckpointMac(data), approval);
        Assert.NotEqual(key.EventMac(data), key.CheckpointMac(data));
        Assert.True(key.VerifyApprovalMac(data, approval));
        Assert.False(key.VerifyApprovalMac(data, key.EventMac(data)));           // an event tag never verifies as an approval tag
        Assert.False(key.VerifyEventMac(data, approval));                          // and the reverse
        Assert.False(key.VerifyApprovalMac(Encoding.UTF8.GetBytes("other bytes"), approval));
        Assert.NotEqual(approval, new AuditKeyHandle("k2", master).ApprovalMac(data));   // the key id is part of the derivation: another id never verifies
        Assert.NotEqual(approval, new AuditKeyHandle("k1", RandomNumberGenerator.GetBytes(32)).ApprovalMac(data));
    }

    [Fact]
    public void The_role_grant_payload_is_canonical_and_its_hash_binds_every_parameter()
    {
        var company = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var role = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var user = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var p = ApprovalPayload.RoleGrant(company, role, user);
        Assert.Equal("{\"company\":\"11111111-1111-4111-8111-111111111111\",\"kind\":\"role-grant\",\"role\":\"22222222-2222-4222-8222-222222222222\",\"user\":\"33333333-3333-4333-8333-333333333333\"}", p.Json);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(p.Json)), p.Hash);
        Assert.Equal(user.ToString("D"), p.TargetRef);
        Assert.Equal(p.Hash, ApprovalPayload.RoleGrant(company, role, user).Hash);                       // deterministic
        Assert.NotEqual(p.Hash, ApprovalPayload.RoleGrant(Guid.NewGuid(), role, user).Hash);              // each parameter changes the hash
        Assert.NotEqual(p.Hash, ApprovalPayload.RoleGrant(company, Guid.NewGuid(), user).Hash);
        Assert.NotEqual(p.Hash, ApprovalPayload.RoleGrant(company, role, Guid.NewGuid()).Hash);
        Assert.NotEqual(p.Hash, ApprovalPayload.AdministratorReactivation(user).Hash);                    // a different kind never collides
    }

    [Fact]
    public void A_custom_payload_is_bounded_and_a_reactivation_payload_names_only_the_user()
    {
        Assert.Throws<ArgumentException>(() => ApprovalPayload.Custom("", null));
        Assert.Throws<ArgumentException>(() => ApprovalPayload.Custom(new string('x', ApprovalPayload.MaxBytes + 1), null));
        Assert.Throws<ArgumentException>(() => ApprovalPayload.Custom("{}", new string('x', 201)));
        Assert.Equal("{}", ApprovalPayload.Custom("{}", "t").Json);
        var u = Guid.NewGuid();
        Assert.Equal($"{{\"kind\":\"administrator-reactivation\",\"state\":\"active\",\"user\":\"{u:D}\"}}", ApprovalPayload.AdministratorReactivation(u).Json);
    }

    [Fact]
    public void The_operation_enumeration_is_closed_pinned_and_only_the_role_grant_and_the_update_apply_have_a_consumer()
    {
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], Enum.GetValues<ApprovalOperation>().Select(o => (int)o).Order());
        Assert.Equal(["mfa.recovery", "role.grant.sensitive", "encryption.key.retire", "restore.execute", "emergency.create", "emergency.rotate", "dr.keys.change", "update.apply"],
            Enum.GetValues<ApprovalOperation>().OrderBy(o => (int)o).Select(o => ApprovalOperationPolicy.For(o).Code));
        Assert.Equal([ApprovalOperation.RoleGrantSensitive, ApprovalOperation.EmergencyCreate, ApprovalOperation.EmergencyRotate, ApprovalOperation.UpdateApply], Enum.GetValues<ApprovalOperation>().Where(o => ApprovalOperationPolicy.For(o).Wired));
        Assert.True(ApprovalOperationPolicy.For(ApprovalOperation.MfaRecovery).EvidenceRequired);         // the approver enters the identity evidence (S5)
        Assert.All(Enum.GetValues<ApprovalOperation>(), o => Assert.True(ApprovalOperationPolicy.For(o).CoolingOff < ApprovalOperationPolicy.For(o).Lifetime));
        Assert.Throws<ArgumentOutOfRangeException>(() => ApprovalOperationPolicy.For((ApprovalOperation)99));
        Assert.Equal([0, 1, 2, 3, 4, 5], Enum.GetValues<ApprovalStatus>().Select(s => (int)s).Order());
    }

    [Fact]
    public void The_audit_codes_are_the_allocated_block_and_unique()
    {
        var codes = typeof(ApprovalAuditEvents).GetFields().Where(f => f.IsLiteral).Select(f => (short)f.GetRawConstantValue()!).Order().ToArray();
        Assert.Equal(Enumerable.Range(1341, 13).Select(i => (short)i), codes);
    }

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.system.approval.v1:" + token)))[..8].ToLowerInvariant();
    }

    [Fact]
    public void The_physical_names_are_the_deterministic_derivation_of_their_tokens_and_unique()
    {
        foreach (var (type, entity) in new[] { (typeof(SystemSchema.Approval), "Approval"), (typeof(SystemSchema.RestoreMarker), "RestoreMarker"), (typeof(SystemSchema.CompanyBootstrap), "CompanyBootstrap"), (typeof(SystemSchema.AdminBootstrap), "AdminBootstrap") })
        {
            var all = type.GetFields().Where(f => f.IsLiteral).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);
            foreach (var (field, name) in all)
            {
                var token = field == "Table" ? entity : entity + "." + field;
                Assert.Equal(Derive(token), name);
                Assert.Equal(name, SystemSchema.Map[entity + "." + field]);
            }
        }
        Assert.Equal(SystemSchema.Map.Count, SystemSchema.Map.Values.Distinct().Count());
        var elsewhere = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Where(s => s.Version != Version).Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        foreach (var name in typeof(SystemSchema.Approval).GetFields().Concat(typeof(SystemSchema.RestoreMarker).GetFields()).Concat(typeof(SystemSchema.CompanyBootstrap).GetFields()).Concat(typeof(SystemSchema.AdminBootstrap).GetFields()).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!))
            Assert.DoesNotContain(name, elsewhere);
    }

    [Fact]
    public void The_migration_is_additive_creates_the_four_tables_with_their_guards_and_passes_the_guard()
    {
        var script = MigrationScript.LoadEmbedded().Single(s => s.Version == Version);
        Assert.Equal("0045_admin_approval", Path.GetFileNameWithoutExtension(script.Name));
        var sql = Regex.Replace(script.Sql, "--[^\n]*", "");
        Assert.Equal(4, Regex.Matches(sql, @"\bCREATE\s+TABLE\b").Count);
        Assert.Equal(4, Regex.Matches(sql, @"\bCREATE\s+FUNCTION\b").Count);
        Assert.Equal(8, Regex.Matches(sql, @"\bCREATE\s+TRIGGER\b").Count);                                    // four row guards and four statement-level TRUNCATE guards
        Assert.DoesNotMatch(new Regex(@"\b(OR\s+REPLACE|DROP|ALTER|INSERT\s+INTO|UPDATE\s+t_|DISABLE|ENABLE|SECURITY\s+DEFINER|search_path|set_config)\b", RegexOptions.IgnoreCase), sql);
        Assert.Contains($"REVOKE ALL ON TABLE {SystemSchema.Approval.Table} FROM PUBLIC", sql);
        Assert.Contains($"REVOKE ALL ON TABLE {SystemSchema.RestoreMarker.Table} FROM PUBLIC", sql);
        Assert.Contains($"REFERENCES {SystemSchema.User.Table} ({SystemSchema.User.Id})", sql);
        MigrationGuard.EnsureAcceptable(script.Name, script.Sql);
    }

    [Fact]
    public void The_runtime_account_may_only_read_the_approval_tables_and_execute_an_approval_until_an_endpoint_needs_more()
    {
        foreach (var logical in new[] { "Approval", "RestoreMarker", "CompanyBootstrap", "AdminBootstrap" })
        {
            var grant = SystemRuntimePrivileges.Tables.Single(t => t.Logical == logical);
            Assert.Equal(["SELECT"], grant.Privileges);
            if (logical == "Approval")   // audit 5.2 SA-01 (D-574): the API consumes Approved requests: UPDATE of exactly the execution columns, never a decision column
                Assert.Equal(ApprovalService.ExecuteColumns.Order(StringComparer.Ordinal), grant.UpdateColumns!.Order(StringComparer.Ordinal));
            else
                Assert.Null(grant.UpdateColumns);
        }
    }

    [Fact]
    public void Neither_table_is_a_secret_store_and_the_admin_tool_executor_is_bounded_and_safe()
    {
        Assert.DoesNotContain("Approval.Table", SystemSchema.SecretStoreTables.Keys);
        Assert.DoesNotContain("RestoreMarker.Table", SystemSchema.SecretStoreTables.Keys);
        var executor = ApprovalClaim.AdminToolExecutor();
        Assert.Matches(@"^admin-tool:[A-Za-z0-9._:-]+@[A-Za-z0-9._:-]+$", executor);
        Assert.True(executor.Length <= 200);
    }

    [Fact]
    public async Task The_first_grant_verifier_of_this_slice_refuses_every_token_whatever_it_contains()
    {
        var verifier = new UnavailableDrTokenVerifier();
        foreach (var token in new[] { "", "x", "{\"operation\":\"role.grant.first\",\"signatures\":[\"a\",\"b\"]}", new string('a', 70000) })
        {
            var verdict = await verifier.VerifyAsync(token, new DrTokenExpectation("role.grant.first", Guid.NewGuid(), Guid.NewGuid()), default);
            Assert.False(verdict.Accepted);
            Assert.Equal("dr_verifier_unavailable", verdict.Code);
            Assert.Empty(verdict.SignerKeyIds);
        }
        // no seam for a caller to choose a verifier: the only public constructor of the service takes none
        Assert.Single(typeof(FirstGrantService).GetConstructors(), c => c.IsPublic);
        Assert.DoesNotContain(typeof(FirstGrantService).GetConstructors().Where(c => c.IsPublic).SelectMany(c => c.GetParameters()), p => p.ParameterType == typeof(IDrTokenVerifier));
    }
}
