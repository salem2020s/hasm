using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Identity;
using Codes = Hasm.Infrastructure.Access.PermissionCatalog.Codes;

namespace Hasm.Infrastructure.Tests;

/// <summary>Audit 5.2 SA-01/SA-03 (owner option A, D-574): the reviewed classification of privileged access changes, the canonical payloads and the command line of <c>approval-request-access</c>, without a database.</summary>
public class AccessChangeApprovalsTests
{
    private static readonly Guid Company = Guid.Parse("11111111-1111-4111-8111-111111111111"), Executor = Guid.Parse("22222222-2222-4222-8222-222222222222"),
        User = Guid.Parse("33333333-3333-4333-8333-333333333333"), Role = Guid.Parse("44444444-4444-4444-8444-444444444444");

    [Fact]
    public void Privileged_changes_are_classified_through_PrivilegedAccess_and_fail_closed()
    {
        Assert.True(AccessChangeApprovals.RoleCreateNeedsApproval([Codes.ProfileView, Codes.MembersView]));
        Assert.False(AccessChangeApprovals.RoleCreateNeedsApproval([Codes.ProfileView]));
        Assert.False(AccessChangeApprovals.RoleCreateNeedsApproval([]));
        Assert.True(AccessChangeApprovals.RoleCreateNeedsApproval(["no.such.permission"]));                            // unknown: privileged (fail closed)
        Assert.True(AccessChangeApprovals.RolePermissionsNeedApproval([Codes.ProfileView], [Codes.ProfileView, Codes.AuditView]));
        Assert.False(AccessChangeApprovals.RolePermissionsNeedApproval([Codes.ProfileView, Codes.AuditView], [Codes.ProfileView]));   // narrowing
        Assert.False(AccessChangeApprovals.RolePermissionsNeedApproval([Codes.AuditView], [Codes.AuditView, Codes.ProfileView]));    // adding an ordinary permission to a privileged role
        Assert.True(AccessChangeApprovals.AssignmentNeedsApproval(PresetRoles.CompanyAdministratorId, []));
        Assert.True(AccessChangeApprovals.AssignmentNeedsApproval(Role, [Codes.ProfileView, Codes.MfaPolicyUpdate]));
        Assert.False(AccessChangeApprovals.AssignmentNeedsApproval(Role, [Codes.ProfileView]));
    }

    [Theory]
    [InlineData(CompanyMfaPolicyKind.RequiredForAll, CompanyMfaPolicyKind.Off, true)]
    [InlineData(CompanyMfaPolicyKind.RequiredForAll, CompanyMfaPolicyKind.RequiredForRoles, true)]
    [InlineData(CompanyMfaPolicyKind.RequiredForRoles, CompanyMfaPolicyKind.Off, true)]
    [InlineData(CompanyMfaPolicyKind.Off, CompanyMfaPolicyKind.RequiredForRoles, false)]
    [InlineData(CompanyMfaPolicyKind.Off, CompanyMfaPolicyKind.RequiredForAll, false)]
    [InlineData(CompanyMfaPolicyKind.RequiredForRoles, CompanyMfaPolicyKind.RequiredForAll, false)]
    [InlineData(CompanyMfaPolicyKind.Off, CompanyMfaPolicyKind.Off, false)]
    [InlineData(CompanyMfaPolicyKind.RequiredForAll, CompanyMfaPolicyKind.RequiredForAll, false)]
    public void An_MFA_policy_downgrade_is_a_weaker_kind(CompanyMfaPolicyKind before, CompanyMfaPolicyKind after, bool downgrade)
    {
        var roles = before == CompanyMfaPolicyKind.RequiredForRoles ? new[] { Role } : [];
        var next = after == CompanyMfaPolicyKind.RequiredForRoles ? new[] { Role } : [];
        Assert.Equal(downgrade, AccessChangeApprovals.MfaPolicyChangeIsDowngrade(before, roles, after, next));
    }

    [Fact]
    public void Removing_a_covered_role_is_a_downgrade_and_adding_one_is_not()
    {
        var other = Guid.NewGuid();
        Assert.True(AccessChangeApprovals.MfaPolicyChangeIsDowngrade(CompanyMfaPolicyKind.RequiredForRoles, [Role, other], CompanyMfaPolicyKind.RequiredForRoles, [Role]));
        Assert.True(AccessChangeApprovals.MfaPolicyChangeIsDowngrade(CompanyMfaPolicyKind.RequiredForRoles, [Role], CompanyMfaPolicyKind.RequiredForRoles, [other]));
        Assert.False(AccessChangeApprovals.MfaPolicyChangeIsDowngrade(CompanyMfaPolicyKind.RequiredForRoles, [Role], CompanyMfaPolicyKind.RequiredForRoles, [Role, other]));
    }

    [Fact]
    public void Payloads_are_canonical_valid_JSON_and_bind_every_value()
    {
        var a = AccessChangeApprovals.RoleCreate(Company, Executor, "Readers", [Codes.MembersView, Codes.ProfileView]);
        var b = AccessChangeApprovals.RoleCreate(Company, Executor, "Readers", [Codes.ProfileView, Codes.MembersView, Codes.MembersView]);
        Assert.Equal(a.Json, b.Json);                                                                                  // order and duplicates do not matter
        Assert.Equal(a.Hash, b.Hash);
        using (var doc = JsonDocument.Parse(a.Json))
        {
            var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Equal(keys.Order(StringComparer.Ordinal), keys);                                                   // members in ordinal key order
            Assert.Equal("role-create", doc.RootElement.GetProperty("kind").GetString());
            Assert.Equal([Codes.MembersView], doc.RootElement.GetProperty("privileged").EnumerateArray().Select(e => e.GetString()));
            Assert.Equal(Executor.ToString("D"), doc.RootElement.GetProperty("executor").GetString());
        }
        Assert.Null(a.TargetRef);
        var variants = new[]
        {
            AccessChangeApprovals.RoleCreate(Company, Executor, "Readers2", [Codes.MembersView, Codes.ProfileView]),
            AccessChangeApprovals.RoleCreate(Company, Guid.NewGuid(), "Readers", [Codes.MembersView, Codes.ProfileView]),
            AccessChangeApprovals.RoleCreate(Guid.NewGuid(), Executor, "Readers", [Codes.MembersView, Codes.ProfileView]),
            AccessChangeApprovals.RoleCreate(Company, Executor, "Readers", [Codes.MembersView]),
            AccessChangeApprovals.RolePermissions(Company, Executor, Role, [Codes.MembersView, Codes.ProfileView]),
        };
        Assert.All(variants, v => Assert.NotEqual(a.Json, v.Json));

        var assign = AccessChangeApprovals.RoleAssignment(Company, Executor, Role, User, ScopeKind.Branch, Role);
        Assert.Equal(User.ToString("D"), assign.TargetRef);                                                           // the target is a user: the framework refuses an approver or executor who is the target
        Assert.NotEqual(assign.Json, AccessChangeApprovals.RoleAssignment(Company, Executor, Role, User, ScopeKind.Company, null).Json);
        Assert.NotEqual(assign.Json, AccessChangeApprovals.RoleAssignment(Company, Executor, Role, User, ScopeKind.Warehouse, Role).Json);
        Assert.Equal(User.ToString("D"), AccessChangeApprovals.Membership(Company, Executor, User).TargetRef);

        var down = AccessChangeApprovals.MfaPolicyDowngrade(Company, Executor, 3, CompanyMfaPolicyKind.RequiredForRoles, [Role]);
        Assert.NotEqual(down.Json, AccessChangeApprovals.MfaPolicyDowngrade(Company, Executor, 4, CompanyMfaPolicyKind.RequiredForRoles, [Role]).Json);   // bound to the starting revision
        Assert.NotEqual(down.Json, AccessChangeApprovals.MfaPolicyDowngrade(Company, Executor, 3, CompanyMfaPolicyKind.Off, []).Json);
        foreach (var p in new[] { a, assign, down }) using (JsonDocument.Parse(p.Json)) { }
    }

    [Fact]
    public void A_hostile_role_name_is_escaped_and_cannot_change_the_structure()
    {
        var p = AccessChangeApprovals.RoleCreate(Company, Executor, "x\",\"kind\":\"membership", [Codes.MembersView]);
        using var doc = JsonDocument.Parse(p.Json);
        Assert.Equal("role-create", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal("x\",\"kind\":\"membership", doc.RootElement.GetProperty("name").GetString());
    }

    [Fact]
    public void A_very_large_privileged_set_is_still_bound_and_fits_the_payload_limit()
    {
        var all = PermissionCatalog.Default.All.Select(x => x.Code).ToList();
        var p = AccessChangeApprovals.RoleCreate(Company, Executor, new string('n', AccessService.MaxRoleNameLength), all);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(p.Json) <= ApprovalPayload.MaxBytes);
        using var doc = JsonDocument.Parse(p.Json);
        Assert.Equal(AccessChangeApprovals.PrivilegedOf(all).Count, doc.RootElement.GetProperty("privilegedCount").GetInt32());
        Assert.NotEqual(p.Json, AccessChangeApprovals.RoleCreate(Company, Executor, new string('n', AccessService.MaxRoleNameLength), all.Skip(1)).Json);
    }

    [Fact]
    public void The_privileged_list_is_never_replaced_by_null_and_an_oversized_list_is_refused()
    {
        var all = PermissionCatalog.Default.All.Select(x => x.Code).ToList();
        using var doc = JsonDocument.Parse(AccessChangeApprovals.RoleCreate(Company, Executor, new string('n', AccessService.MaxRoleNameLength), all).Json);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.GetProperty("privileged").ValueKind);
        Assert.Equal(AccessChangeApprovals.PrivilegedOf(all), doc.RootElement.GetProperty("privileged").EnumerateArray().Select(e => e.GetString()));
        // a list that cannot fit the payload is refused (fail closed), never shown to the approver as null
        var unknown = Enumerable.Range(0, 400).Select(i => $"unknown.permission{i:D4}.view");
        Assert.Throws<ArgumentException>(() => AccessChangeApprovals.RoleCreate(Company, Executor, "x", unknown));
    }

    [Fact]
    public void A_confirmation_must_be_the_payload_hash_or_a_prefix_of_at_least_sixteen_hex_characters()
    {
        var payload = AccessChangeApprovals.Membership(Company, Executor, User);
        var view = new ApprovalRequestView(Guid.NewGuid(), ApprovalOperation.RoleGrantSensitive, payload.TargetRef, payload.Json, payload.Hash, Executor, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            ApprovalStatus.Pending, null, null, null, null, null, null, null, null, 0, Guid.Empty, 0, "k", true);
        var hash = ApprovalDescriber.HashHex(view);
        Assert.Equal(64, hash.Length);
        Assert.True(ApprovalDescriber.ConfirmationMatches(hash, view));
        Assert.True(ApprovalDescriber.ConfirmationMatches("  " + hash[..16].ToUpperInvariant() + " ", view));
        Assert.False(ApprovalDescriber.ConfirmationMatches(hash[..15], view));
        Assert.False(ApprovalDescriber.ConfirmationMatches((hash[0] == 'a' ? "b" : "a") + hash[1..], view));
        Assert.False(ApprovalDescriber.ConfirmationMatches(hash + "0", view));
        Assert.False(ApprovalDescriber.ConfirmationMatches("zzzzzzzzzzzz", view));
        Assert.False(ApprovalDescriber.ConfirmationMatches(null, view));
        Assert.False(ApprovalDescriber.ConfirmationMatches("", view));
    }

    [Fact]
    public void The_MFA_downgrade_payload_binds_the_covered_role_ids_themselves()
    {
        var other = Guid.Parse("55555555-5555-4555-8555-555555555555");
        var p = AccessChangeApprovals.MfaPolicyDowngrade(Company, Executor, 3, CompanyMfaPolicyKind.RequiredForRoles, [other, Role, Role]);
        using var doc = JsonDocument.Parse(p.Json);
        Assert.Equal([Role.ToString(), other.ToString()], doc.RootElement.GetProperty("roleIds").EnumerateArray().Select(e => e.GetString()));   // sorted, distinct
        Assert.NotEqual(p.Json, AccessChangeApprovals.MfaPolicyDowngrade(Company, Executor, 3, CompanyMfaPolicyKind.RequiredForRoles, [Role, Guid.NewGuid()]).Json);
    }

    [Theory]
    [InlineData("a\u202Eb")]
    [InlineData("a\u2066b")]
    [InlineData("a\u200Bb")]
    [InlineData("a\uFEFFb")]
    public void Hidden_formatting_characters_are_refused_in_a_role_name_at_filing_and_shown_escaped(string name)
    {
        Assert.True(ApprovalDescriber.HasHiddenFormatting(name));
        Assert.Null(Parse("role-create", Company.ToString(), "--executor", "alice", "--name", name, "--permissions", Codes.ProfileView, "--operator", "root"));
        Assert.DoesNotContain(name[1], ApprovalDescriber.Escape(name));
        Assert.Contains("\\u", ApprovalDescriber.Escape(name));
        Assert.False(ApprovalDescriber.HasHiddenFormatting("Readers \u0627\u0644\u0645\u0631\u0627\u062C\u0639"));   // ordinary Arabic letters stay allowed
    }

    // ------------------------------------------------------------------ the command line

    private static AccessApprovalRequestSpec? Parse(params string[] args) => AccessApprovalRequestSpec.TryParse(["approval-request-access", .. args]);

    [Fact]
    public void The_command_line_builds_the_same_payload_as_the_service()
    {
        var c = Company.ToString();
        var create = Parse("role-create", c, "--executor", "alice", "--name", " Readers ", "--permissions", $"{Codes.ProfileView},{Codes.MembersView}", "--operator", "root")!;
        Assert.Equal(AccessChangeApprovals.RoleCreate(Company, Executor, "Readers", [Codes.MembersView, Codes.ProfileView]).Json, create.Payload(Executor, null).Json);
        Assert.Equal(("alice", "root"), (create.ExecutorLogin, create.OperatorLogin));

        var assign = Parse("role-assignment", c, "--executor", "alice", "--user", "bob", "--role", Role.ToString(), "--scope", "branch", "--scope-id", Role.ToString(), "--operator", "root")!;
        Assert.Equal(AccessChangeApprovals.RoleAssignment(Company, Executor, Role, User, ScopeKind.Branch, Role).Json, assign.Payload(Executor, User).Json);
        Assert.Equal("bob", assign.UserLogin);

        var member = Parse("membership", c, "--executor", "alice", "--user", "bob", "--operator", "root")!;
        Assert.Equal(AccessChangeApprovals.Membership(Company, Executor, User).Json, member.Payload(Executor, User).Json);

        var widen = Parse("role-permissions", c, "--executor", "alice", "--role", Role.ToString(), "--permissions", Codes.MembersView, "--operator", "root")!;
        Assert.Equal(AccessChangeApprovals.RolePermissions(Company, Executor, Role, [Codes.MembersView]).Json, widen.Payload(Executor, null).Json);

        var down = Parse("mfa-policy-downgrade", c, "--executor", "alice", "--policy", "roles", "--from-revision", "7", "--roles", Role.ToString(), "--operator", "root")!;
        Assert.Equal(AccessChangeApprovals.MfaPolicyDowngrade(Company, Executor, 7, CompanyMfaPolicyKind.RequiredForRoles, [Role]).Json, down.Payload(Executor, null).Json);
    }

    [Fact]
    public void A_malformed_command_line_is_refused()
    {
        var c = Company.ToString();
        Assert.Null(Parse("role-grant", c, "--executor", "a", "--operator", "r"));                                      // unknown kind
        Assert.Null(Parse("membership", Guid.Empty.ToString(), "--executor", "a", "--user", "b", "--operator", "r"));  // empty company
        Assert.Null(Parse("membership", c, "--user", "b", "--operator", "r"));                                         // no executor
        Assert.Null(Parse("membership", c, "--executor", "a", "--user", "b"));                                          // no operator
        Assert.Null(Parse("membership", c, "--executor", "a", "--user", "b", "--user", "c", "--operator", "r"));        // repeated option
        Assert.Null(Parse("membership", c, "--executor", "a", "--user", "b", "--role", Role.ToString(), "--operator", "r"));   // option of another kind
        Assert.Null(Parse("membership", c, "--executor", "a", "--user", "--operator", "r"));                            // missing value
        Assert.Null(Parse("role-create", c, "--executor", "a", "--name", "n", "--permissions", "no.such.code", "--operator", "r"));
        Assert.Null(Parse("role-assignment", c, "--executor", "a", "--user", "b", "--role", Role.ToString(), "--scope", "company", "--scope-id", Role.ToString(), "--operator", "r"));
        Assert.Null(Parse("role-assignment", c, "--executor", "a", "--user", "b", "--role", Role.ToString(), "--scope", "branch", "--operator", "r"));
        Assert.Null(Parse("mfa-policy-downgrade", c, "--executor", "a", "--policy", "roles", "--from-revision", "2", "--operator", "r"));   // roles policy without roles
        Assert.Null(Parse("mfa-policy-downgrade", c, "--executor", "a", "--policy", "off", "--from-revision", "0", "--operator", "r"));     // nothing to downgrade at revision 0
        Assert.Null(Parse("mfa-policy-downgrade", c, "--executor", "a", "--policy", "off", "--from-revision", "-1", "--operator", "r"));
    }
}
