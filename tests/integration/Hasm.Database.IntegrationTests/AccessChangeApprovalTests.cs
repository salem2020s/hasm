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
/// Audit 5.2 SA-01 and SA-03 (owner option A, D-574) against a real disposable PostgreSQL system database: the four privilege-granting access operations and the MFA-policy downgrade consume an Approved request of the
/// independent-approval framework IN their own transaction. Security-negative cases (no approval, wrong payload, wrong executor, executor = approver, approver = beneficiary, expired, rejected), single use (replay and
/// two concurrent executions), rollback of the consumption when the change fails, and the unchanged direct path of ordinary changes and of MFA-policy raises. The services under test run WITHOUT the test switches.
/// </summary>
public class AccessChangeApprovalTests : AccessTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private ApprovalService Approvals = null!;
    private AccessService Gated = null!;
    private MfaPolicyService Policies = null!;
    private MfaStore Mfa = null!;
    private int people;

    private const string Privileged = Codes.MembersView;      // access.* is a privileged resource (D-096)
    private const string Ordinary = Codes.ProfileView;         // company.profile is an ordinary resource

    private async Task Setup()
    {
        await StartAccess();
        var conn = Options.BuildSystemConnectionString(admin: true);
        Mfa = new MfaStore(conn, Clock, Audit, new TotpSecretProtector(ring), keys: TestIdentityKeys.Instance);
        Approvals = new ApprovalService(conn, Clock, Audit, AuditKeys, SessionKeys);
        Gated = new AccessService(conn, Clock, PermissionCatalog.Default, Audit, new KnownScopeValidator(), keys: SessionKeys) { Approvals = Approvals };
        Policies = new MfaPolicyService(conn, Clock, Audit, Gated, Store) { Approvals = Approvals };
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(Privileged));
        Assert.False(PrivilegedAccess.IsPrivilegedPermission(Ordinary));
    }

    public override async Task DisposeAsync()
    {
        if (Policies is not null) await Policies.DisposeAsync();
        if (Gated is not null) await Gated.DisposeAsync();
        if (Approvals is not null) await Approvals.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <summary>An identity administrator with an enrolled authenticator and a session proof from now (eligible requester or approver).</summary>
    private async Task<(UserRecord User, ApprovalActor Actor)> Eligible(string prefix)
    {
        var user = await NewUser(prefix + Interlocked.Increment(ref people), admin: true);
        var id = await Mfa.CreatePendingAsync(user.Id, Totp.GenerateSecret(), null);
        Assert.True(await Mfa.ActivatePendingAsync(user.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        return (user, new ApprovalActor(user.Id, Clock.GetUtcNow()));
    }

    /// <summary>Files <paramref name="payload"/> as one administrator and approves it as another; returns the request id and the approver.</summary>
    private async Task<(Guid Id, UserRecord Approver)> Approved(ApprovalPayload payload, (UserRecord User, ApprovalActor Actor)? approver = null)
    {
        var (_, requester) = await Eligible("req");
        var app = approver ?? await Eligible("app");
        var filed = await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, payload);
        Assert.True(filed.IsOk, filed.Code);
        var approved = await Approvals.ApproveAsync(app.Actor, filed.Value!.Id, null);
        Assert.True(approved.IsOk, approved.Code);
        return (filed.Value.Id, app.User);
    }

    private Task<short> StatusOf(Guid id) => Scalar<short>($"SELECT {A.Status} FROM {A.Table} WHERE {A.Id} = @i", ("i", id));
    private Task<long> Executed() => Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", ApprovalAuditEvents.Executed));
    private Task<long> Assignments(Guid user, Guid company) => Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u AND {Ra.CompanyId} = @c AND {Ra.RevokedAtUtc} IS NULL", ("u", user), ("c", company));
    private Task<long> Roles(Guid company, string name) => Scalar<long>($"SELECT count(*) FROM {Ro.Table} WHERE {Ro.CompanyId} = @c AND {Ro.Name} = @n", ("c", company), ("n", name));
    private Task<long> RoleHas(Guid role, string permission) => Scalar<long>($"SELECT count(*) FROM {Rp.Table} WHERE {Rp.RoleId} = @r AND {Rp.Permission} = @p", ("r", role), ("p", permission));

    private static void Refused<T>(AccessResult<T> result, string code)
    {
        Assert.Equal(AccessStatus.Forbidden, result.Status);
        Assert.Equal(code, result.Code);
    }

    // ------------------------------------------------------------------ assignments

    [PostgresFact]
    public async Task A_privileged_assignment_needs_an_approval_and_an_ordinary_one_does_not()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var ordinary = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Profile readers", [Ordinary]));
        Ok(await Gated.AssignRoleAsync(admin.Id, company, member.Id, ordinary.Id, ScopeKind.Company, null));          // ordinary: direct, no approval
        Assert.Equal(1L, await Assignments(member.Id, company));

        var before = await AuditCount(company);
        Refused(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null), "approval_required");
        Refused(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, Guid.NewGuid()), "approval_not_found");
        Assert.Equal(1L, await Assignments(member.Id, company));                                                      // nothing written
        Assert.Equal(before, await AuditCount(company));
    }

    [PostgresFact]
    public async Task An_approved_assignment_executes_once_and_a_replay_is_refused()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var (id, _) = await Approved(AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null));

        Ok(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(id));
        Assert.Equal(1L, await Executed());

        Ok(await Access.RevokeAssignmentAsync(admin.Id, company, (await Scalar<Guid>($"SELECT {Ra.Id} FROM {Ra.Table} WHERE {Ra.UserId} = @u AND {Ra.RevokedAtUtc} IS NULL", ("u", member.Id)))));
        Refused(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id), "already_executed");   // replay after the revocation
        Assert.Equal(0L, await Assignments(member.Id, company));
        Assert.Equal(1L, await Executed());
    }

    [PostgresFact]
    public async Task The_approval_is_bound_to_the_exact_change_and_to_the_executor()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var otherAdmin = await NewAdmin(company, "admin2");
        var member = await NewMember(company, admin);
        var someoneElse = await NewMember(company, admin);
        var (id, _) = await Approved(AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null));

        Refused(await Gated.AssignRoleAsync(admin.Id, company, someoneElse.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id), "payload_mismatch");   // another target
        Refused(await Gated.AssignRoleAsync(otherAdmin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id), "payload_mismatch"); // another executor
        Refused(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.AccessManagerId, ScopeKind.Company, null, default, id), "payload_mismatch");             // another (privileged) role
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(id));                                             // none of them consumed it
        Ok(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id));
    }

    [PostgresFact]
    public async Task The_approver_can_never_execute_their_own_approval_and_the_requester_can_never_approve_it()
    {
        await Setup();
        var company = await NewCompany();
        var (approver, approverActor) = await Eligible("dual");
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapCompanyAdministratorUnapprovedAsync(approver.Login, company));   // the approver is ALSO a company administrator
        var member = await NewMember(company, approver);
        var payload = AccessChangeApprovals.RoleAssignment(company, approver.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null);

        var (_, requester) = await Eligible("req");
        var filed = (await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, payload)).Value!;
        Assert.Equal("self_approval", (await Approvals.ApproveAsync(requester, filed.Id, null)).Code);              // self-approval: refused by the framework
        Assert.True((await Approvals.ApproveAsync(approverActor, filed.Id, null)).IsOk);
        Refused(await Gated.AssignRoleAsync(approver.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, filed.Id), "executor_is_approver");
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(filed.Id));
        Assert.Equal(0L, await Assignments(member.Id, company));
    }

    [PostgresFact]
    public async Task Two_concurrent_executions_of_one_approval_produce_exactly_one_change()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var (id, _) = await Approved(AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null));

        await using var second = new AccessService(Options.BuildSystemConnectionString(admin: true), Clock, PermissionCatalog.Default, Audit, new KnownScopeValidator(), keys: SessionKeys) { Approvals = Approvals };
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(i => (i % 2 == 0 ? Gated : second).AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id)));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Contains(r.Code, new[] { "already_executed", "already_assigned" }));
        Assert.Equal(1L, await Assignments(member.Id, company));
        Assert.Equal(1L, await Executed());
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(id));
    }

    [PostgresFact]
    public async Task An_expired_or_rejected_request_is_never_consumed()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var payload = AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null);
        var (id, _) = await Approved(payload);
        Clock.Advance(TimeSpan.FromHours(73));
        Refused(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id), "expired");

        var (_, requester) = await Eligible("req");
        var (_, rejecter) = await Eligible("rej");
        var filed = (await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, payload)).Value!;
        Assert.True((await Approvals.RejectAsync(rejecter, filed.Id)).IsOk);
        Refused(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, filed.Id), "not_approved");
        Assert.Equal(0L, await Assignments(member.Id, company));
    }

    [PostgresFact]
    public async Task Without_an_approval_service_every_privileged_change_is_refused()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        await using var bare = new AccessService(Options.BuildSystemConnectionString(admin: true), Clock, PermissionCatalog.Default, Audit, new KnownScopeValidator(), keys: SessionKeys);
        Refused(await bare.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, Guid.NewGuid()), "approval_unavailable");
        Refused(await bare.CreateRoleAsync(admin.Id, company, "Members readers", [Privileged], default, Guid.NewGuid()), "approval_unavailable");
        Ok(await bare.CreateRoleAsync(admin.Id, company, "Profile readers", [Ordinary]));                             // ordinary changes do not need the framework
    }

    // ------------------------------------------------------------------ roles

    [PostgresFact]
    public async Task Creating_a_privileged_role_needs_an_approval_bound_to_name_and_permission_set()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Member readers", [Privileged, Ordinary]), "approval_required");
        Assert.Equal(0L, await Roles(company, "Member readers"));

        var (id, _) = await Approved(AccessChangeApprovals.RoleCreate(company, admin.Id, "Member readers", [Ordinary, Privileged]));   // set order does not matter
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Member readers", [Privileged], default, id), "payload_mismatch");                  // a different set
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Other name", [Privileged, Ordinary], default, id), "payload_mismatch");            // a different name
        Ok(await Gated.CreateRoleAsync(admin.Id, company, "  Member readers ", [Privileged, Ordinary], default, id));                              // the name is normalized before binding
        Assert.Equal(1L, await Roles(company, "Member readers"));
        Refused(await Gated.CreateRoleAsync(admin.Id, company, "Member readers", [Privileged, Ordinary], default, id), "already_executed");
    }

    [PostgresFact]
    public async Task A_failed_change_rolls_the_consumption_back_and_the_approval_stays_usable()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var (id, _) = await Approved(AccessChangeApprovals.RoleCreate(company, admin.Id, "Taken", [Privileged]));
        var existing = await SeedRole(company, "Taken", Ordinary);
        Fails(await Gated.CreateRoleAsync(admin.Id, company, "Taken", [Privileged], default, id), AccessStatus.Conflict, "role_name_taken");      // consumed, then the insert failed: all rolled back
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(id));
        Assert.Equal(0L, await Executed());
        await Exec($"UPDATE {Ro.Table} SET {Ro.Name} = 'Renamed' WHERE {Ro.Id} = @i", ("i", existing));
        Ok(await Gated.CreateRoleAsync(admin.Id, company, "Taken", [Privileged], default, id));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(id));
    }

    [PostgresFact]
    public async Task Adding_a_privileged_permission_to_a_role_needs_an_approval_and_its_holder_may_not_approve()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Codes.CurrenciesView]));            // adding an ordinary permission: direct
        Refused(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged]), "approval_required");
        Assert.Equal(0L, await RoleHas(role, Privileged));

        // an approver who HOLDS the role would benefit from its widening: refused, and the consumption is rolled back
        var holder = await Eligible("holder");
        Ok(await Access.GrantMembershipAsync(admin.Id, company, holder.User.Login));
        await SeedAssignment(holder.User.Id, company, role);
        await Exec($"UPDATE {Ra.Table} SET {Ra.GrantedAtUtc} = @t WHERE {Ra.UserId} = @u", ("t", Clock.GetUtcNow() - TimeSpan.FromDays(1)), ("u", holder.User.Id));   // D-596 M-1: the holder existed long before the filing (the seed stamps the database clock, the test clock is older)
        var payload = AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]);
        var (byHolder, _) = await Approved(payload, holder);
        Refused(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, byHolder), "approver_is_beneficiary");
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(byHolder));
        Assert.Equal(0L, await RoleHas(role, Privileged));

        var (id, _) = await Approved(payload);
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, id));
        Assert.Equal(1L, await RoleHas(role, Privileged));
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary]));                                  // removing (narrowing) is direct
    }

    // ------------------------------------------------------------------ membership

    [PostgresFact]
    public async Task A_membership_that_revives_a_privileged_assignment_needs_an_approval_and_a_plain_one_does_not()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var plain = await NewPerson("plain");
        Ok(await Gated.GrantMembershipAsync(admin.Id, company, plain.Login));                                           // membership alone: direct

        var dormant = await NewMember(company, admin, "dormant");
        await SeedAssignment(dormant.Id, company, PresetRoles.AccessManagerId);
        // a membership revoked outside the service's own revocation (which would also revoke the assignment): the unrevoked privileged assignment is dormant
        await Exec($"UPDATE {M.Table} SET {M.RevokedAtUtc} = now() WHERE {M.UserId} = @u AND {M.CompanyId} = @c", ("u", dormant.Id), ("c", company));
        Refused(await Gated.GrantMembershipAsync(admin.Id, company, dormant.Login), "approval_required");
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {M.Table} WHERE {M.UserId} = @u AND {M.CompanyId} = @c AND {M.RevokedAtUtc} IS NOT NULL", ("u", dormant.Id), ("c", company)));   // rolled back

        var (id, _) = await Approved(AccessChangeApprovals.Membership(company, admin.Id, dormant.Id));
        Ok(await Gated.GrantMembershipAsync(admin.Id, company, dormant.Login, default, id));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {M.Table} WHERE {M.UserId} = @u AND {M.CompanyId} = @c AND {M.RevokedAtUtc} IS NOT NULL", ("u", dormant.Id), ("c", company)));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(id));
    }

    // ------------------------------------------------------------------ MFA policy (SA-03)

    private async Task<UserRecord> EnrolledAdmin(Guid company)
    {
        var admin = await NewAdmin(company, "enrolled");
        await Exec($"UPDATE {U.Table} SET {UM.State} = 2 WHERE {U.Id} = @i", ("i", admin.Id));
        return admin;
    }

    private Task<long> Revision(Guid company) => Scalar<long>($"SELECT coalesce((SELECT {Pm.Revision} FROM {Pm.Table} WHERE {Pm.CompanyId} = @c), 0)", ("c", company));

    [PostgresFact]
    public async Task An_MFA_policy_raise_is_direct_and_a_downgrade_needs_an_approval_bound_to_its_starting_revision()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForRoles, [PresetRoles.CompanyAdministratorId, PresetRoles.AccessManagerId]));   // raise: direct
        Ok(await Policies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.RequiredForAll, null));                   // raise: direct
        Refused(await Policies.SetAsync(admin.Id, company, 2, CompanyMfaPolicyKind.Off, null), "approval_required");    // all -> off
        Refused(await Policies.SetAsync(admin.Id, company, 2, CompanyMfaPolicyKind.RequiredForRoles, [PresetRoles.CompanyAdministratorId]), "approval_required");   // all -> roles
        Assert.Equal(2L, await Revision(company));

        var (id, _) = await Approved(AccessChangeApprovals.MfaPolicyDowngrade(company, admin.Id, 2, CompanyMfaPolicyKind.RequiredForRoles, [PresetRoles.CompanyAdministratorId]));
        Refused(await Policies.SetAsync(admin.Id, company, 2, CompanyMfaPolicyKind.Off, null, default, id), "payload_mismatch");   // not what was approved
        Ok(await Policies.SetAsync(admin.Id, company, 2, CompanyMfaPolicyKind.RequiredForRoles, [PresetRoles.CompanyAdministratorId], default, id));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(id));

        // removing a covered role is a downgrade too; an approval bound to an older revision does not fit the current one
        var (stale, _) = await Approved(AccessChangeApprovals.MfaPolicyDowngrade(company, admin.Id, 2, CompanyMfaPolicyKind.Off, []));
        Refused(await Policies.SetAsync(admin.Id, company, 3, CompanyMfaPolicyKind.Off, null, default, stale), "payload_mismatch");
        Ok(await Policies.SetAsync(admin.Id, company, 3, CompanyMfaPolicyKind.RequiredForRoles, [PresetRoles.CompanyAdministratorId, PresetRoles.AccessManagerId]));   // adding a role: a raise
        Refused(await Policies.SetAsync(admin.Id, company, 4, CompanyMfaPolicyKind.RequiredForRoles, [PresetRoles.AccessManagerId]), "approval_required");
        Assert.Equal(4L, await Revision(company));
    }
}
