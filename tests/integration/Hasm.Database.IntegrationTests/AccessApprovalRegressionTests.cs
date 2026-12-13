using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using Pm = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaPolicy;
using Ra = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using Ro = Hasm.Infrastructure.SystemDatabase.SystemSchema.Role;
using Rp = Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UM = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserMfa;
using Codes = Hasm.Infrastructure.Access.PermissionCatalog.Codes;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 4.1 slice S8 (regression of EXISTING behaviour, no production change): the invariants of the independent-approval consumption of the four privileged access changes and the MFA-policy downgrade
/// (audit 5.2 SA-01/SA-03, D-574) that <see cref="AccessChangeApprovalTests"/> does not already pin: single use for EVERY kind (not only assignments), an approval of one kind or company never serves another,
/// a cancelled or expired request is never consumed, the fail-closed refusal when the framework is not configured on every route (including the MFA policy), and rollback with the approval still usable
/// after a change that fails. The runbook is docs/RUNBOOK-IDENTITY-APPROVALS.md.
/// </summary>
public class AccessApprovalRegressionTests : AccessTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private ApprovalService Approvals = null!;
    private AccessService Gated = null!;
    private MfaPolicyService Policies = null!;
    private MfaStore Mfa = null!;
    private int people;
    private const string Privileged = Codes.MembersView;
    private const string Ordinary = Codes.ProfileView;

    private async Task Setup()
    {
        await StartAccess();
        var conn = Options.BuildSystemConnectionString(admin: true);
        Mfa = new MfaStore(conn, Clock, Audit, new TotpSecretProtector(ring), keys: TestIdentityKeys.Instance);
        Approvals = new ApprovalService(conn, Clock, Audit, AuditKeys, SessionKeys);
        Gated = new AccessService(conn, Clock, PermissionCatalog.Default, Audit, new KnownScopeValidator(), keys: SessionKeys) { Approvals = Approvals };
        Policies = new MfaPolicyService(conn, Clock, Audit, Gated, Store) { Approvals = Approvals };
    }

    public override async Task DisposeAsync()
    {
        if (Policies is not null) await Policies.DisposeAsync();
        if (Gated is not null) await Gated.DisposeAsync();
        if (Approvals is not null) await Approvals.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<(UserRecord User, ApprovalActor Actor)> Eligible(string prefix)
    {
        var user = await NewUser(prefix + Interlocked.Increment(ref people), admin: true);
        var id = await Mfa.CreatePendingAsync(user.Id, Totp.GenerateSecret(), null);
        Assert.True(await Mfa.ActivatePendingAsync(user.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        return (user, new ApprovalActor(user.Id, Clock.GetUtcNow()));
    }

    private async Task<Guid> Filed(ApprovalPayload payload)
    {
        var (_, requester) = await Eligible("req");
        var filed = await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, payload);
        Assert.True(filed.IsOk, filed.Code);
        return filed.Value!.Id;
    }

    private async Task<Guid> Approved(ApprovalPayload payload)
    {
        var id = await Filed(payload);
        var (_, approver) = await Eligible("app");
        var approved = await Approvals.ApproveAsync(approver, id, null);
        Assert.True(approved.IsOk, approved.Code);
        return id;
    }

    private Task<short> StatusOf(Guid id) => Scalar<short>($"SELECT {A.Status} FROM {A.Table} WHERE {A.Id} = @i", ("i", id));
    private Task<long> Executed() => Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", ApprovalAuditEvents.Executed));
    private Task<long> Roles(Guid company, string name) => Scalar<long>($"SELECT count(*) FROM {Ro.Table} WHERE {Ro.CompanyId} = @c AND {Ro.Name} = @n", ("c", company), ("n", name));
    private Task<long> RoleHas(Guid role, string permission) => Scalar<long>($"SELECT count(*) FROM {Rp.Table} WHERE {Rp.RoleId} = @r AND {Rp.Permission} = @p", ("r", role), ("p", permission));
    private Task<long> Assignments(Guid user, Guid company) => Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u AND {Ra.CompanyId} = @c AND {Ra.RevokedAtUtc} IS NULL", ("u", user), ("c", company));
    private Task<long> RevokedMemberships(Guid user, Guid company) => Scalar<long>($"SELECT count(*) FROM {M.Table} WHERE {M.UserId} = @u AND {M.CompanyId} = @c AND {M.RevokedAtUtc} IS NOT NULL", ("u", user), ("c", company));
    private Task<long> Revision(Guid company) => Scalar<long>($"SELECT coalesce((SELECT {Pm.Revision} FROM {Pm.Table} WHERE {Pm.CompanyId} = @c), 0)", ("c", company));

    private static void Refused<T>(AccessResult<T> result, string code)
    {
        Assert.Equal(AccessStatus.Forbidden, result.Status);
        Assert.Equal(code, result.Code);
    }

    private async Task<UserRecord> EnrolledAdmin(Guid company)
    {
        var admin = await NewAdmin(company, "enrolled");
        await Exec($"UPDATE {U.Table} SET {UM.State} = 2 WHERE {U.Id} = @i", ("i", admin.Id));
        return admin;
    }

    /// <summary>A membership that was revoked outside the service while a privileged assignment stayed unrevoked: granting it again revives privilege and needs an approval.</summary>
    private async Task<UserRecord> Dormant(Guid company, UserRecord admin)
    {
        var dormant = await NewMember(company, admin, "dormant");
        await SeedAssignment(dormant.Id, company, PresetRoles.AccessManagerId);
        await Exec($"UPDATE {M.Table} SET {M.RevokedAtUtc} = now() WHERE {M.UserId} = @u AND {M.CompanyId} = @c", ("u", dormant.Id), ("c", company));
        return dormant;
    }

    // ------------------------------------------------------------------ single use, every kind

    [PostgresFact]
    public async Task Every_kind_of_approval_is_single_use_and_a_replay_changes_nothing()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);

        var roleApproval = await Approved(AccessChangeApprovals.RoleCreate(company, admin.Id, "Readers", [Privileged]));
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Privileged], default, roleApproval)).Id;
        await Exec($"UPDATE {Ro.Table} SET {Ro.Name} = 'Renamed' WHERE {Ro.Id} = @r", ("r", role));
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Privileged], default, roleApproval), "already_executed");
        Assert.Equal(0L, await Roles(company, "Readers"));                                                            // the replay created nothing even though the name is free again

        var plain = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Plain", [Ordinary])).Id;
        var permApproval = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, plain, [Ordinary, Privileged]));
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, plain, [Ordinary, Privileged], default, permApproval));
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, plain, [Ordinary]));                               // narrowing is direct
        Refused(await Gated.SetRolePermissionsAsync(admin.Id, company, plain, [Ordinary, Privileged], default, permApproval), "already_executed");
        Assert.Equal(0L, await RoleHas(plain, Privileged));

        var dormant = await Dormant(company, admin);
        var memberApproval = await Approved(AccessChangeApprovals.Membership(company, admin.Id, dormant.Id));
        Ok(await Gated.GrantMembershipAsync(admin.Id, company, dormant.Login, default, memberApproval));
        await Exec($"UPDATE {M.Table} SET {M.RevokedAtUtc} = now() WHERE {M.UserId} = @u AND {M.CompanyId} = @c", ("u", dormant.Id), ("c", company));
        Refused(await Gated.GrantMembershipAsync(admin.Id, company, dormant.Login, default, memberApproval), "already_executed");
        Assert.Equal(1L, await RevokedMemberships(dormant.Id, company));

        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForAll, null));
        var policyApproval = await Approved(AccessChangeApprovals.MfaPolicyDowngrade(company, admin.Id, 1, CompanyMfaPolicyKind.Off, []));
        Ok(await Policies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.Off, null, default, policyApproval));
        Ok(await Policies.SetAsync(admin.Id, company, 2, CompanyMfaPolicyKind.RequiredForAll, null));                 // raise is direct
        Assert.False((await Policies.SetAsync(admin.Id, company, 3, CompanyMfaPolicyKind.Off, null, default, policyApproval)).IsOk);   // a replay never weakens the policy again
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(policyApproval));
        Assert.Equal(3L, await Revision(company));

        Assert.Equal(4L, await Executed());                                                                           // exactly one execution event per approval
    }

    // ------------------------------------------------------------------ payload binding across kinds and companies

    [PostgresFact]
    public async Task An_approval_of_one_kind_or_one_company_never_serves_another()
    {
        await Setup();
        var company = await NewCompany();
        var other = await NewCompany();
        var admin = await EnrolledAdmin(company);
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapCompanyAdministratorUnapprovedAsync(admin.Login, other));   // the same executor administers both companies
        var member = await NewMember(company, admin);
        Ok(await Access.GrantMembershipAsync(admin.Id, other, member.Login));
        var plain = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Plain", [Ordinary])).Id;
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForAll, null));
        var dormant = await Dormant(company, admin);

        var assignment = await Approved(AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null));
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Cross", [Privileged], default, assignment), "payload_mismatch");
        Refused(await Gated.SetRolePermissionsAsync(admin.Id, company, plain, [Ordinary, Privileged], default, assignment), "payload_mismatch");
        Refused(await Gated.GrantMembershipAsync(admin.Id, company, dormant.Login, default, assignment), "payload_mismatch");
        Refused(await Policies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.Off, null, default, assignment), "payload_mismatch");
        Refused(await Gated.AssignRoleAsync(admin.Id, other, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, assignment), "payload_mismatch");   // same change, another company
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(assignment));
        Assert.Equal(0L, await Roles(company, "Cross"));
        Assert.Equal(0L, await RoleHas(plain, Privileged));
        Assert.Equal(1L, await RevokedMemberships(dormant.Id, company));
        Assert.Equal(1L, await Revision(company));
        Assert.Equal(0L, await Assignments(member.Id, company));

        var policy = await Approved(AccessChangeApprovals.MfaPolicyDowngrade(company, admin.Id, 1, CompanyMfaPolicyKind.Off, []));
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Cross", [Privileged], default, policy), "payload_mismatch");
        Refused(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, policy), "payload_mismatch");
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(policy));
        Assert.Equal(0L, await Executed());
    }

    // ------------------------------------------------------------------ cancelled and expired, every kind

    [PostgresFact]
    public async Task A_cancelled_or_expired_request_is_never_consumed_by_any_kind()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForAll, null));

        var roleCreate = AccessChangeApprovals.RoleCreate(company, admin.Id, "Never", [Privileged]);
        var policy = AccessChangeApprovals.MfaPolicyDowngrade(company, admin.Id, 1, CompanyMfaPolicyKind.Off, []);

        // cancelled by its requester after approval was NOT possible: a pending request that is cancelled is closed for good
        var (_, requester) = await Eligible("canceller");
        var pending = (await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, roleCreate)).Value!;
        Assert.True((await Approvals.CancelAsync(requester, pending.Id)).IsOk);
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Never", [Privileged], default, pending.Id), "not_approved");
        var (_, lateApprover) = await Eligible("late");
        Assert.False((await Approvals.ApproveAsync(lateApprover, pending.Id, null)).IsOk);                           // a decided request cannot be decided again

        var approvedRole = await Approved(roleCreate);
        var approvedPolicy = await Approved(policy);
        Clock.Advance(TimeSpan.FromHours(73));
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Never", [Privileged], default, approvedRole), "expired");
        Refused(await Policies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.Off, null, default, approvedPolicy), "expired");
        Assert.Equal(0L, await Roles(company, "Never"));
        Assert.Equal(1L, await Revision(company));
        Assert.Equal(0L, await Executed());
    }

    // ------------------------------------------------------------------ fail closed

    [PostgresFact]
    public async Task Without_the_framework_every_privileged_route_and_the_mfa_downgrade_refuse_and_change_nothing()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        var plain = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Plain", [Ordinary])).Id;
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForAll, null));
        var dormant = await Dormant(company, admin);

        var conn = Options.BuildSystemConnectionString(admin: true);
        await using var bare = new AccessService(conn, Clock, PermissionCatalog.Default, Audit, new KnownScopeValidator(), keys: SessionKeys);
        await using var barePolicies = new MfaPolicyService(conn, Clock, Audit, bare, Store);
        var any = Guid.NewGuid();
        Refused(await bare.SetRolePermissionsAsync(admin.Id, company, plain, [Ordinary, Privileged], default, any), "approval_unavailable");
        Refused(await bare.GrantMembershipAsync(admin.Id, company, dormant.Login, default, any), "approval_unavailable");
        Refused(await barePolicies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.Off, null, default, any), "approval_unavailable");
        // and the "required" refusal comes first when no request id is given at all (also with an empty id)
        Refused(await bare.SetRolePermissionsAsync(admin.Id, company, plain, [Ordinary, Privileged]), "approval_required");
        Refused(await bare.GrantMembershipAsync(admin.Id, company, dormant.Login, default, Guid.Empty), "approval_required");
        Refused(await barePolicies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.Off, null), "approval_required");
        Assert.Equal(0L, await RoleHas(plain, Privileged));
        Assert.Equal(1L, await RevokedMemberships(dormant.Id, company));
        Assert.Equal(1L, await Revision(company));
        Ok(await barePolicies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.RequiredForAll, null));            // a no-weakening change stays direct without the framework
    }

    // ------------------------------------------------------------------ rollback

    [PostgresFact]
    public async Task A_policy_change_bound_to_a_superseded_revision_is_refused_and_leaves_the_approval_usable()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForAll, null));

        // policy: the revision moved on after the approval was bound to it -> stale; the approval for the OLD revision does not fit and stays usable only for that revision
        var policyApproval = await Approved(AccessChangeApprovals.MfaPolicyDowngrade(company, admin.Id, 1, CompanyMfaPolicyKind.Off, []));
        var stale = await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.Off, null, default, policyApproval);
        Assert.False(stale.IsOk);
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(policyApproval));
        Assert.Equal(0L, await Executed());
        Assert.Equal(1L, await Revision(company));
        Ok(await Policies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.Off, null, default, policyApproval));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(policyApproval));
    }

    // ------------------------------------------------------------------ approver description: role resolution (review N-1)

    [PostgresFact]
    public async Task The_describer_resolves_a_preset_role_with_company_null_and_its_permission_list()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        var id = await Filed(AccessChangeApprovals.RolePermissions(company, admin.Id, PresetRoles.AccessAuditorId, [Ordinary]));
        var lines = await ApprovalDescriber.DescribeAsync(Options.BuildSystemConnectionString(admin: true), (await Approvals.GetAsync(id))!);
        Assert.DoesNotContain(lines, l => l.Contains("(role not found)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Role:", StringComparison.Ordinal) && l.Contains(PresetRoles.AccessAuditorId.ToString(), StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Role today holds " + PresetRoles.Definitions[PresetRoles.AccessAuditorId].Permissions.Count() + " permission(s)", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task The_describer_does_not_resolve_a_role_that_belongs_to_another_company()
    {
        await Setup();
        var company = await NewCompany();
        var other = await NewCompany();
        var admin = await EnrolledAdmin(company);
        var otherAdmin = await EnrolledAdmin(other);
        var foreign = Ok(await Gated.CreateRoleAsync(otherAdmin.Id, other, "ForeignReaders", [Ordinary])).Id;
        var id = await Filed(AccessChangeApprovals.RolePermissions(company, admin.Id, foreign, [Ordinary]));
        var lines = await ApprovalDescriber.DescribeAsync(Options.BuildSystemConnectionString(admin: true), (await Approvals.GetAsync(id))!);
        Assert.Contains(lines, l => l.StartsWith("Role:", StringComparison.Ordinal) && l.Contains("(role not found)", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("Role today holds", StringComparison.Ordinal));
    }
}
