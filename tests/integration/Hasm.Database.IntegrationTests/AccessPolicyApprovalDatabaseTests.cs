using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using Au = Hasm.Infrastructure.SystemDatabase.SystemSchema.AccessAudit;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using Ra = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using Ro = Hasm.Infrastructure.SystemDatabase.SystemSchema.Role;
using Rp = Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UM = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserMfa;
using Codes = Hasm.Infrastructure.Access.PermissionCatalog.Codes;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Owner decision D-596 (audit 5.2 M-1, M-2, M-3) and V-59 against a real disposable PostgreSQL system database. The services under test run WITHOUT the test switches (the reactivation store is a fresh, production-configured one).
/// M-1: a role-widening approval is refused when an assignment of the role appeared after the request was filed (both orders, a parallel race, re-filing, holders that existed before filing or left before execution).
/// M-2: reactivating a user who would regain a privileged effective grant needs an Approved request bound to executor, user and company set. M-3: a revocation that removes a user's MFA-policy coverage needs one too.
/// V-59: the events written before the claim in the same transaction name the consumed request.
/// </summary>
public class AccessPolicyApprovalDatabaseTests : AccessTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private ApprovalService Approvals = null!;
    private AccessService Gated = null!;
    private MfaPolicyService Policies = null!;
    private MfaStore Mfa = null!;
    private IdentityStore Strict = null!;
    private AuthService StrictAuth = null!;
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
        Strict = new IdentityStore(conn, Clock, Audit, keys: SessionKeys);                      // production configuration: no test switch
        StrictAuth = new AuthService(Strict, Passwords, AuthSettings);
    }

    public override async Task DisposeAsync()
    {
        if (Strict is not null) await Strict.DisposeAsync();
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

    /// <summary>Files <paramref name="payload"/> as one administrator at the CURRENT clock time and approves it as another.</summary>
    private async Task<Guid> Approved(ApprovalPayload payload)
    {
        var (_, requester) = await Eligible("req");
        var (_, approver) = await Eligible("app");
        var filed = await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, payload);
        Assert.True(filed.IsOk, filed.Code);
        var approved = await Approvals.ApproveAsync(approver, filed.Value!.Id, null);
        Assert.True(approved.IsOk, approved.Code);
        return filed.Value.Id;
    }

    private Task<short> StatusOf(Guid id) => Scalar<short>($"SELECT {A.Status} FROM {A.Table} WHERE {A.Id} = @i", ("i", id));
    private Task<long> RoleHas(Guid role, string permission) => Scalar<long>($"SELECT count(*) FROM {Rp.Table} WHERE {Rp.RoleId} = @r AND {Rp.Permission} = @p", ("r", role), ("p", permission));
    private Task<long> RoleAssignments(Guid company, Guid role) => Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.CompanyId} = @c AND {Ra.RoleId} = @r AND {Ra.RevokedAtUtc} IS NULL", ("c", company), ("r", role));
    private Task<short> StateOf(UserRecord user) => Scalar<short>($"SELECT {U.State} FROM {U.Table} WHERE {U.Id} = @i", ("i", user.Id));
    private Task<long> CompanyEventsNaming(Guid company, AccessEvent ev, Guid request) =>
        Scalar<long>($"SELECT count(*) FROM {Au.Table} WHERE {Au.CompanyId} = @c AND {Au.EventCode} = @e AND {Au.Detail} LIKE '%approval: ' || @n", ("c", company), ("e", (short)ev), ("n", request.ToString("D")));
    private Task<long> ChainedEventsNaming(Guid company, AccessEvent ev, Guid request) =>
        Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.CompanyId} = @c AND {AE.EventType} = @e AND {AE.Detail} LIKE '%approval: ' || @n", ("c", company), ("e", (short)ev), ("n", request.ToString("D")));
    private Task<long> SystemEventsNaming(short type, Guid request) =>
        Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e AND {AE.Detail} LIKE '%approval: ' || @n", ("e", type), ("n", request.ToString("D")));

    private static void Refused<T>(AccessResult<T> result, string code)
    {
        Assert.Equal(AccessStatus.Forbidden, result.Status);
        Assert.Equal(code, result.Code);
    }

    // ================================================================== M-1

    [PostgresFact]
    public async Task M1_a_widening_is_refused_when_a_holder_appeared_after_filing_and_nothing_changes()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        var request = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]));
        Clock.Advance(TimeSpan.FromMinutes(1));
        var latecomer = await NewMember(company, admin);
        Ok(await Gated.AssignRoleAsync(admin.Id, company, latecomer.Id, role, ScopeKind.Company, null));                // ordinary role: direct, AFTER the filing

        Fails(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, request), AccessStatus.Conflict, "role_holders_changed_since_request");
        Assert.Equal(0L, await RoleHas(role, Privileged));                                                               // not widened
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(request));                                            // the consumption rolled back
        Assert.Equal(1L, await RoleAssignments(company, role));
    }

    [PostgresFact]
    public async Task M1_re_filing_after_the_holder_appeared_lets_the_widening_run()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        var stale = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]));
        Clock.Advance(TimeSpan.FromMinutes(1));
        var latecomer = await NewMember(company, admin);
        Ok(await Gated.AssignRoleAsync(admin.Id, company, latecomer.Id, role, ScopeKind.Company, null));
        Fails(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, stale), AccessStatus.Conflict, "role_holders_changed_since_request");

        Clock.Advance(TimeSpan.FromMinutes(5));                                                                              // beyond the clock-skew allowance
        var fresh = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]));   // the approver now sees the current holder
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, fresh));
        Assert.Equal(1L, await RoleHas(role, Privileged));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(fresh));
    }

    [PostgresFact]
    public async Task M1_holders_that_existed_before_filing_or_left_before_execution_do_not_block_and_a_role_without_holders_is_widened()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var empty = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Empty", [Ordinary])).Id;
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, empty, [Ordinary, Privileged], default, await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, empty, [Ordinary, Privileged]))));

        var held = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Held", [Ordinary])).Id;
        var early = await NewMember(company, admin);
        Ok(await Gated.AssignRoleAsync(admin.Id, company, early.Id, held, ScopeKind.Company, null));                    // BEFORE the filing (and beyond the clock-skew allowance)
        Clock.Advance(TimeSpan.FromMinutes(5));
        var request = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, held, [Ordinary, Privileged]));
        Clock.Advance(TimeSpan.FromMinutes(1));
        var passing = await NewMember(company, admin);
        var passingAssignment = Ok(await Gated.AssignRoleAsync(admin.Id, company, passing.Id, held, ScopeKind.Company, null)).Id;
        Ok(await Gated.RevokeAssignmentAsync(admin.Id, company, passingAssignment));                                      // appeared after filing but gone before execution
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, held, [Ordinary, Privileged], default, request));
        Assert.Equal(1L, await RoleHas(held, Privileged));
    }

    [PostgresFact]
    public async Task M1_a_holder_granted_inside_the_clock_skew_allowance_before_filing_is_refused_and_one_beyond_it_is_not()
    {
        // review 2 G-2: pins FilingClockSkewAllowance (2 minutes) and its fail-closed direction: "after filing" starts 2 minutes BEFORE the recorded filing time
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        var holder = await NewMember(company, admin);
        Ok(await Gated.AssignRoleAsync(admin.Id, company, holder.Id, role, ScopeKind.Company, null));
        var request = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]));
        async Task GrantedBeforeFiling(int seconds) => await Exec(
            $"UPDATE {Ra.Table} SET {Ra.GrantedAtUtc} = (SELECT {A.RequestedAtUtc} FROM {A.Table} WHERE {A.Id} = @i) - make_interval(secs => @s) WHERE {Ra.CompanyId} = @c AND {Ra.RoleId} = @r",
            ("i", request), ("s", (double)seconds), ("c", company), ("r", role));

        await GrantedBeforeFiling(1);                                                                                         // just before filing: inside the allowance
        Fails(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, request), AccessStatus.Conflict, "role_holders_changed_since_request");
        await GrantedBeforeFiling(60);
        Fails(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, request), AccessStatus.Conflict, "role_holders_changed_since_request");
        await GrantedBeforeFiling((int)AccessService.FilingClockSkewAllowance.TotalSeconds - 1);                             // 119 s: still inside
        Fails(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, request), AccessStatus.Conflict, "role_holders_changed_since_request");
        Assert.Equal(0L, await RoleHas(role, Privileged));
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(request));                                                // every refusal rolled the consumption back

        await GrantedBeforeFiling((int)AccessService.FilingClockSkewAllowance.TotalSeconds);                                  // exactly the allowance: not strictly after the cutoff, a holder that existed before filing
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, request));
        Assert.Equal(1L, await RoleHas(role, Privileged));
    }

    [PostgresFact]
    public async Task M1_the_approver_who_holds_the_role_is_still_refused()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        var holder = await Eligible("holder");
        Ok(await Access.GrantMembershipAsync(admin.Id, company, holder.User.Login));
        Ok(await Gated.AssignRoleAsync(admin.Id, company, holder.User.Id, role, ScopeKind.Company, null));
        Clock.Advance(TimeSpan.FromMinutes(1));
        var payload = AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]);
        var (_, requester) = await Eligible("req");
        var filed = (await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, payload)).Value!;
        Assert.True((await Approvals.ApproveAsync(holder.Actor, filed.Id, null)).IsOk);
        Refused(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, filed.Id), "approver_is_beneficiary");
        Assert.Equal(0L, await RoleHas(role, Privileged));
    }

    [PostgresFact]
    public async Task M1_assignment_versus_widening_race_never_leaves_a_holder_that_no_approval_named()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        var request = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]));
        Clock.Advance(TimeSpan.FromMinutes(1));
        var members = new List<UserRecord>();
        for (var i = 0; i < 15; i++) members.Add(await NewMember(company, admin));

        await using var second = new AccessService(Options.BuildSystemConnectionString(admin: true), Clock, PermissionCatalog.Default, Audit, new KnownScopeValidator(), keys: SessionKeys) { Approvals = Approvals };
        var assigns = members.Select((m, i) => (i % 2 == 0 ? Gated : second).AssignRoleAsync(admin.Id, company, m.Id, role, ScopeKind.Company, null));
        var widen = (second).SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, request);
        var results = await Task.WhenAll(assigns.Select(async t => (await t).IsOk).Append(Task.Run(async () => (await widen).IsOk)));
        var widened = results[^1];
        var assigned = await RoleAssignments(company, role);
        // the invariant: a widened role has NO holder (every assignment that lost the race meets a privileged role and needs its own approval); a role that gained holders was not widened
        Assert.True(widened ? assigned == 0 : assigned >= 1, $"widened={widened} holders={assigned}");
        Assert.Equal(widened ? 1L : 0L, await RoleHas(role, Privileged));
    }

    [PostgresFact]
    public async Task M1_widening_order_is_serialized_both_ways_sequentially()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        var request = await Approved(AccessChangeApprovals.RolePermissions(company, admin.Id, role, [Ordinary, Privileged]));
        Clock.Advance(TimeSpan.FromMinutes(1));
        Ok(await Gated.SetRolePermissionsAsync(admin.Id, company, role, [Ordinary, Privileged], default, request));      // widening first
        var late = await NewMember(company, admin);
        Refused(await Gated.AssignRoleAsync(admin.Id, company, late.Id, role, ScopeKind.Company, null), "approval_required");   // the now-privileged role needs its own approval
        Assert.Equal(0L, await RoleAssignments(company, role));
    }

    // ================================================================== M-2

    private sealed record Reactivation(UserRecord Executor, UserRecord User, Guid Company, Guid Other);

    /// <summary>A user disabled while holding a privileged grant in company A (and an ordinary one in company B).</summary>
    private async Task<Reactivation> DisabledPrivilegedUser()
    {
        var a = await NewCompany();
        var b = await NewCompany();
        var adminA = await NewAdmin(a);
        var adminB = await NewAdmin(b);
        var user = await NewMember(a, adminA, "priv");
        Ok(await Access.GrantMembershipAsync(adminB.Id, b, user.Login));
        await SeedAssignment(user.Id, a, PresetRoles.AccessManagerId);                                                      // privileged (access.* is privileged, D-096)
        await SeedAssignment(user.Id, b, await SeedRole(b, "Readers", Ordinary));
        var executor = (await Eligible("exec")).User;
        Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(executor.Id, user.Id, UserState.Disabled));
        return new Reactivation(executor, user, a, b);
    }

    private Task<AuthService.SetStateStatus> Reactivate(Reactivation r, ApprovalClaim? claim) => StrictAuth.SetUserStateAsync(r.Executor.Id, r.User.Id, UserState.Active, default, claim);
    private ApprovalClaim Claim(Reactivation r, Guid request, Guid? executor = null) => new(Approvals, request, $"user:{r.Executor.Id:D}") { ExecutorUserId = executor ?? r.Executor.Id };

    [PostgresFact]
    public async Task M2_a_user_without_privileged_grants_is_reactivated_directly()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var plain = await NewMember(company, admin);
        await SeedAssignment(plain.Id, company, await SeedRole(company, "Readers", Ordinary));
        var executor = (await Eligible("exec")).User;
        Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(executor.Id, plain.Id, UserState.Disabled));
        Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(executor.Id, plain.Id, UserState.Active));   // ordinary grant only: no approval
        Assert.Equal((short)UserState.Active, await StateOf(plain));
    }

    [PostgresFact]
    public async Task M2_revoked_assignments_revoked_memberships_and_inactive_roles_do_not_count()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var executor = (await Eligible("exec")).User;
        var inactive = await NewMember(company, admin, "inactive");
        var inactiveRole = await SeedRole(company, "Dormant manager", Privileged);
        await SeedAssignment(inactive.Id, company, inactiveRole);
        await Exec($"UPDATE {Ro.Table} SET {Ro.IsActive} = false WHERE {Ro.Id} = @r", ("r", inactiveRole));
        var revoked = await NewMember(company, admin, "revoked");
        await SeedAssignment(revoked.Id, company, PresetRoles.AccessManagerId);
        await Exec($"UPDATE {Ra.Table} SET {Ra.RevokedAtUtc} = now() WHERE {Ra.UserId} = @u", ("u", revoked.Id));
        var gone = await NewMember(company, admin, "gone");
        await SeedAssignment(gone.Id, company, PresetRoles.AccessManagerId);
        await Exec($"UPDATE {M.Table} SET {M.RevokedAtUtc} = now() WHERE {M.UserId} = @u", ("u", gone.Id));
        foreach (var user in new[] { inactive, revoked, gone })
        {
            Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(executor.Id, user.Id, UserState.Disabled));
            Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(executor.Id, user.Id, UserState.Active));
        }
    }

    [PostgresFact]
    public async Task M2_a_user_who_would_regain_a_privileged_grant_in_one_of_two_companies_needs_an_approval()
    {
        await Setup();
        var r = await DisabledPrivilegedUser();
        Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRequired, await Reactivate(r, null));
        Assert.Equal((short)UserState.Disabled, await StateOf(r.User));
        // a Locked user is covered by the same rule
        Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(r.Executor.Id, r.User.Id, UserState.Locked));
        Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRequired, await Reactivate(r, null));
        Assert.Equal((short)UserState.Locked, await StateOf(r.User));
    }

    [PostgresFact]
    public async Task M2_an_approval_must_name_the_executor_the_user_and_exactly_the_privileged_companies()
    {
        await Setup();
        var r = await DisabledPrivilegedUser();
        var stranger = (await Eligible("stranger")).User;
        async Task Expect(Guid request, string code, ApprovalClaim? claim = null)
        {
            var claimUsed = claim ?? Claim(r, request);
            Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRefused, await Reactivate(r, claimUsed));
            Assert.Equal(code, claimUsed.RefusalCode);
            Assert.Equal((short)UserState.Disabled, await StateOf(r.User));
            Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(request));
        }
        var wrongSet = await Approved(AccessChangeApprovals.UserReactivation(r.Executor.Id, r.User.Id, [r.Company, r.Other]));      // the ordinary company is not part of the set
        await Expect(wrongSet, "payload_mismatch");
        var extraSet = await Approved(AccessChangeApprovals.UserReactivation(r.Executor.Id, r.User.Id, [r.Company, Guid.NewGuid()]));
        await Expect(extraSet, "payload_mismatch");
        var wrongExecutor = await Approved(AccessChangeApprovals.UserReactivation(stranger.Id, r.User.Id, [r.Company]));
        await Expect(wrongExecutor, "payload_mismatch");
        var wrongUser = await Approved(AccessChangeApprovals.UserReactivation(r.Executor.Id, stranger.Id, [r.Company]));
        await Expect(wrongUser, "payload_mismatch");
        var otherKind = await Approved(AccessChangeApprovals.Membership(r.Company, r.Executor.Id, r.User.Id));
        await Expect(otherKind, "payload_mismatch");
        var good = await Approved(AccessChangeApprovals.UserReactivation(r.Executor.Id, r.User.Id, [r.Company]));
        await Expect(good, "executor_required", new ApprovalClaim(Approvals, good, "admin-tool:someone"));                     // a claim that does not name the executing user
        await Expect(good, "executor_required", Claim(r, good, executor: stranger.Id));                                       // a claim naming somebody else
        var unknown = Claim(r, Guid.NewGuid());
        Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRefused, await Reactivate(r, unknown));
        Assert.Equal("approval_not_found", unknown.RefusalCode);
    }

    [PostgresFact]
    public async Task M2_the_approver_may_not_be_the_executor_and_an_expired_approval_is_refused()
    {
        await Setup();
        var r = await DisabledPrivilegedUser();
        var payload = AccessChangeApprovals.UserReactivation(r.Executor.Id, r.User.Id, [r.Company]);
        var (_, requester) = await Eligible("req");
        var self = (await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, payload)).Value!;
        var executorActor = new ApprovalActor(r.Executor.Id, Clock.GetUtcNow());
        Assert.True((await Approvals.ApproveAsync(executorActor, self.Id, null)).IsOk);                                    // the future executor approves ...
        var claim = Claim(r, self.Id);
        Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRefused, await Reactivate(r, claim));                  // ... and may not execute
        Assert.Equal("executor_is_approver", claim.RefusalCode);
        Assert.Equal((short)UserState.Disabled, await StateOf(r.User));

        var expiring = await Approved(payload);
        Clock.Advance(TimeSpan.FromHours(73));
        var expired = Claim(r, expiring);
        Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRefused, await Reactivate(r, expired));
        Assert.Equal("expired", expired.RefusalCode);
    }

    [PostgresFact]
    public async Task M2_an_approved_reactivation_executes_once_and_its_event_names_the_request()
    {
        await Setup();
        var r = await DisabledPrivilegedUser();
        var id = await Approved(AccessChangeApprovals.UserReactivation(r.Executor.Id, r.User.Id, [r.Company]));
        Assert.Equal(AuthService.SetStateStatus.Changed, await Reactivate(r, Claim(r, id)));
        Assert.Equal((short)UserState.Active, await StateOf(r.User));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(id));
        Assert.Equal(1L, await SystemEventsNaming(AuditEventTypes.UserStateChanged, id));                                   // V-59 (administrator and user reactivation events)

        Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(r.Executor.Id, r.User.Id, UserState.Disabled));
        var replay = Claim(r, id);
        Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRefused, await Reactivate(r, replay));                 // single use
        Assert.Equal("already_executed", replay.RefusalCode);
        Assert.Equal((short)UserState.Disabled, await StateOf(r.User));
    }

    [PostgresFact]
    public async Task M2_a_privileged_grant_that_disappeared_since_filing_voids_the_approval_and_when_all_disappear_none_is_needed()
    {
        await Setup();
        var r = await DisabledPrivilegedUser();
        await SeedAssignment(r.User.Id, r.Other, PresetRoles.AccessManagerId);                                              // the set is now {A, B}
        var id = await Approved(AccessChangeApprovals.UserReactivation(r.Executor.Id, r.User.Id, [r.Company, r.Other]));
        await Exec($"UPDATE {Ra.Table} SET {Ra.RevokedAtUtc} = now() WHERE {Ra.UserId} = @u AND {Ra.CompanyId} = @c AND {Ra.RoleId} = @r", ("u", r.User.Id), ("c", r.Other), ("r", PresetRoles.AccessManagerId));   // the set shrinks to {A}
        var claim = Claim(r, id);
        Assert.Equal(AuthService.SetStateStatus.ReactivationApprovalRefused, await Reactivate(r, claim));
        Assert.Equal("payload_mismatch", claim.RefusalCode);
        Assert.Equal((short)UserState.Disabled, await StateOf(r.User));

        await Exec($"UPDATE {Ra.Table} SET {Ra.RevokedAtUtc} = now() WHERE {Ra.UserId} = @u AND {Ra.RevokedAtUtc} IS NULL AND {Ra.RoleId} = @r", ("u", r.User.Id), ("r", PresetRoles.AccessManagerId));   // no privileged grant is left
        Assert.Equal(AuthService.SetStateStatus.Changed, await Reactivate(r, null));
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(id));                                                   // nothing was consumed
    }

    [PostgresFact]
    public async Task M2_identity_administrator_reactivation_stays_routed_and_its_event_names_the_request()
    {
        await Setup();
        var executor = (await Eligible("exec")).User;
        var victim = (await Eligible("victim")).User;
        Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(executor.Id, victim.Id, UserState.Disabled));
        Assert.Equal(AuthService.SetStateStatus.ApprovalRequired, await StrictAuth.SetUserStateAsync(executor.Id, victim.Id, UserState.Active));
        var id = await Approved(ApprovalPayload.AdministratorReactivation(victim.Id));
        Assert.Equal(AuthService.SetStateStatus.Changed, await StrictAuth.SetUserStateAsync(executor.Id, victim.Id, UserState.Active, default, new ApprovalClaim(Approvals, id, "admin-tool:test")));
        Assert.Equal(1L, await SystemEventsNaming(AuditEventTypes.UserStateChanged, id));
    }

    // ================================================================== M-3

    private async Task<UserRecord> EnrolledAdmin(Guid company)
    {
        var admin = await NewAdmin(company, "enrolled");
        await Exec($"UPDATE {U.Table} SET {UM.State} = 2 WHERE {U.Id} = @i", ("i", admin.Id));
        return admin;
    }

    private sealed record Coverage(Guid Company, UserRecord Admin, Guid Covered, Guid Uncovered, UserRecord User, Guid CoveredAssignment, Guid UncoveredAssignment);

    /// <summary>A company whose MFA policy covers role X; a user assigned X and then also Y (same permissions, not covered).</summary>
    private async Task<Coverage> Covered()
    {
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        var x = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Covered", [Ordinary])).Id;
        var y = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Substitute", [Ordinary])).Id;
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForRoles, [x]));
        var user = await NewMember(company, admin);
        var ax = Ok(await Gated.AssignRoleAsync(admin.Id, company, user.Id, x, ScopeKind.Company, null)).Id;
        var ay = Ok(await Gated.AssignRoleAsync(admin.Id, company, user.Id, y, ScopeKind.Company, null)).Id;
        Assert.True(await Policies.RequiresMfaAsync(user.Id, company));
        return new Coverage(company, admin, x, y, user, ax, ay);
    }

    [PostgresFact]
    public async Task M3_revoking_the_covered_assignment_that_substitutes_it_with_an_uncovered_role_needs_an_approval()
    {
        await Setup();
        var c = await Covered();
        Refused(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment), "approval_required");
        Assert.True(await Policies.RequiresMfaAsync(c.User.Id, c.Company));                                                // still covered: the revocation rolled back
        Assert.Equal(1L, await RoleAssignments(c.Company, c.Covered));

        var stranger = (await Eligible("stranger")).User;
        var wrongAssignment = await Approved(AccessChangeApprovals.MfaCoverageRemoval(c.Company, c.Admin.Id, c.UncoveredAssignment, c.User.Id, c.Covered));
        Refused(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment, default, wrongAssignment), "payload_mismatch");
        var wrongExecutor = await Approved(AccessChangeApprovals.MfaCoverageRemoval(c.Company, stranger.Id, c.CoveredAssignment, c.User.Id, c.Covered));
        Refused(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment, default, wrongExecutor), "payload_mismatch");
        var wrongUser = await Approved(AccessChangeApprovals.MfaCoverageRemoval(c.Company, c.Admin.Id, c.CoveredAssignment, stranger.Id, c.Covered));
        Refused(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment, default, wrongUser), "payload_mismatch");
        Refused(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment, default, Guid.NewGuid()), "approval_not_found");
        Assert.Equal(1L, await RoleAssignments(c.Company, c.Covered));

        var good = await Approved(AccessChangeApprovals.MfaCoverageRemoval(c.Company, c.Admin.Id, c.CoveredAssignment, c.User.Id, c.Covered));
        Ok(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment, default, good));
        Assert.False(await Policies.RequiresMfaAsync(c.User.Id, c.Company));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(good));
        Assert.Equal(1L, await CompanyEventsNaming(c.Company, AccessEvent.RoleAssignmentRevoked, good));
        Assert.Equal(1L, await ChainedEventsNaming(c.Company, AccessEvent.RoleAssignmentRevoked, good));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", ApprovalAuditEvents.Executed)));   // only the good request was consumed; every refusal rolled back
    }

    [PostgresFact]
    public async Task M3_revocations_that_keep_or_never_had_coverage_stay_direct()
    {
        await Setup();
        var c = await Covered();
        Ok(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.UncoveredAssignment));                               // the uncovered substitute: coverage unchanged
        var second = Ok(await Gated.AssignRoleAsync(c.Admin.Id, c.Company, c.User.Id, c.Uncovered, ScopeKind.Company, null)).Id;
        // a second covered role keeps the user covered when the first is revoked
        var x2 = Ok(await Gated.CreateRoleAsync(c.Admin.Id, c.Company, "Covered two", [Ordinary])).Id;
        Ok(await Policies.SetAsync(c.Admin.Id, c.Company, 1, CompanyMfaPolicyKind.RequiredForRoles, [c.Covered, x2]));      // a raise: direct
        Ok(await Gated.AssignRoleAsync(c.Admin.Id, c.Company, c.User.Id, x2, ScopeKind.Company, null));
        Ok(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment));
        Assert.True(await Policies.RequiresMfaAsync(c.User.Id, c.Company));
        Ok(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, second));
        // a user the policy never covered
        var other = await NewMember(c.Company, c.Admin);
        var otherAssignment = Ok(await Gated.AssignRoleAsync(c.Admin.Id, c.Company, other.Id, c.Uncovered, ScopeKind.Company, null)).Id;
        Ok(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, otherAssignment));
    }

    [PostgresFact]
    public async Task M3_a_policy_that_covers_everyone_or_nobody_never_triggers_it()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Readers", [Ordinary])).Id;
        var user = await NewMember(company, admin);
        var assignment = Ok(await Gated.AssignRoleAsync(admin.Id, company, user.Id, role, ScopeKind.Company, null)).Id;
        Ok(await Gated.RevokeAssignmentAsync(admin.Id, company, assignment));                                               // no policy: Off
        var again = Ok(await Gated.AssignRoleAsync(admin.Id, company, user.Id, role, ScopeKind.Company, null)).Id;
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForAll, null));
        Ok(await Gated.RevokeAssignmentAsync(admin.Id, company, again));                                                    // required for all: coverage cannot be lost by a role change
    }

    [PostgresFact]
    public async Task M3_revoking_the_only_covered_assignment_without_a_substitute_is_still_a_downgrade_and_deactivation_does_not_change_coverage()
    {
        await Setup();
        var c = await Covered();
        Ok(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.UncoveredAssignment));
        Refused(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment), "approval_required");        // fail closed: removing the last covered role is the first half of a later substitution

        // deactivating the covered role keeps the assignment, so coverage (role ids, not their activity) is unchanged and no approval is involved
        Ok(await Gated.DeactivateRoleAsync(c.Admin.Id, c.Company, c.Covered));
        Assert.True(await Policies.RequiresMfaAsync(c.User.Id, c.Company));
    }

    [PostgresFact]
    public async Task M3_revoking_the_membership_of_a_covered_user_needs_an_approval_so_revoke_regrant_and_an_uncovered_role_is_not_a_bypass()
    {
        await Setup();
        var c = await Covered();
        // step 1 of the substitution: revoke the membership (which revokes every assignment and so the coverage) with no approval
        Refused(await Gated.RevokeMembershipAsync(c.Admin.Id, c.Company, c.User.Id), "approval_required");
        Assert.True(await Policies.RequiresMfaAsync(c.User.Id, c.Company));                                                // rolled back: still covered
        Assert.Equal(1L, await RoleAssignments(c.Company, c.Covered));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {M.Table} WHERE {M.UserId} = @u AND {M.CompanyId} = @c AND {M.RevokedAtUtc} IS NULL", ("u", c.User.Id), ("c", c.Company)));

        var stranger = (await Eligible("stranger")).User;
        var wrongUser = await Approved(AccessChangeApprovals.MfaCoverageMembershipRemoval(c.Company, c.Admin.Id, stranger.Id));
        Refused(await Gated.RevokeMembershipAsync(c.Admin.Id, c.Company, c.User.Id, default, wrongUser), "payload_mismatch");
        var wrongExecutor = await Approved(AccessChangeApprovals.MfaCoverageMembershipRemoval(c.Company, stranger.Id, c.User.Id));
        Refused(await Gated.RevokeMembershipAsync(c.Admin.Id, c.Company, c.User.Id, default, wrongExecutor), "payload_mismatch");
        var assignmentKind = await Approved(AccessChangeApprovals.MfaCoverageRemoval(c.Company, c.Admin.Id, c.CoveredAssignment, c.User.Id, c.Covered));
        Refused(await Gated.RevokeMembershipAsync(c.Admin.Id, c.Company, c.User.Id, default, assignmentKind), "payload_mismatch");   // another kind

        var good = await Approved(AccessChangeApprovals.MfaCoverageMembershipRemoval(c.Company, c.Admin.Id, c.User.Id));
        Ok(await Gated.RevokeMembershipAsync(c.Admin.Id, c.Company, c.User.Id, default, good));
        Assert.False(await Policies.RequiresMfaAsync(c.User.Id, c.Company));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(good));
        Assert.Equal(1L, await CompanyEventsNaming(c.Company, AccessEvent.MembershipRevoked, good));
    }

    // ------------------------------------------------------------------ review 2 G-1: the offline revoke-*-approver commands obey the same coverage rule

    private sealed record OfflineCoverage(Guid Company, UserRecord Admin, UserRecord User);

    /// <summary>A company whose MFA policy covers the preset Journal Approver (and optionally the Fiscal Approver); a member holds the presets given.</summary>
    private async Task<OfflineCoverage> OfflineCovered(bool coverFiscalToo, bool holdFiscalToo)
    {
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForRoles, coverFiscalToo ? [PresetRoles.JournalApproverId, PresetRoles.FiscalApproverId] : [PresetRoles.JournalApproverId]));
        var user = await NewMember(company, admin);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Gated.GrantJournalApproverUnapprovedAsync(user.Login, company));
        if (holdFiscalToo) Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Gated.GrantFiscalApproverUnapprovedAsync(user.Login, company));
        Assert.True(await Policies.RequiresMfaAsync(user.Id, company));
        return new OfflineCoverage(company, admin, user);
    }

    private ApprovalClaim ToolClaim(Guid request) => new(Approvals, request, ApprovalClaim.AdminToolExecutor());

    [PostgresFact]
    public async Task G1_an_offline_revocation_that_removes_the_mfa_coverage_needs_an_approval_bound_to_company_user_and_role()
    {
        await Setup();
        var c = await OfflineCovered(coverFiscalToo: false, holdFiscalToo: false);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRequired, await Gated.RevokeJournalApproverOfflineAsync(c.User.Login, c.Company));
        Assert.True(await Policies.RequiresMfaAsync(c.User.Id, c.Company));                                                   // rolled back: still covered and still an approver
        Assert.Equal(1L, await RoleAssignments(c.Company, PresetRoles.JournalApproverId));

        var stranger = (await Eligible("stranger")).User;
        var wrongUser = await Approved(AccessChangeApprovals.MfaCoverageOfflineRemoval(c.Company, stranger.Id, PresetRoles.JournalApproverId));
        var claim = ToolClaim(wrongUser);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Gated.RevokeJournalApproverOfflineAsync(c.User.Login, c.Company, default, claim));
        Assert.Equal("payload_mismatch", claim.RefusalCode);
        var wrongRole = await Approved(AccessChangeApprovals.MfaCoverageOfflineRemoval(c.Company, c.User.Id, PresetRoles.FiscalApproverId));
        claim = ToolClaim(wrongRole);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Gated.RevokeJournalApproverOfflineAsync(c.User.Login, c.Company, default, claim));
        Assert.Equal("payload_mismatch", claim.RefusalCode);
        var wrongCompany = await Approved(AccessChangeApprovals.MfaCoverageOfflineRemoval(Guid.NewGuid(), c.User.Id, PresetRoles.JournalApproverId));
        claim = ToolClaim(wrongCompany);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Gated.RevokeJournalApproverOfflineAsync(c.User.Login, c.Company, default, claim));
        Assert.Equal("payload_mismatch", claim.RefusalCode);
        var apiKind = await Approved(AccessChangeApprovals.MfaCoverageMembershipRemoval(c.Company, c.Admin.Id, c.User.Id));   // another kind
        claim = ToolClaim(apiKind);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Gated.RevokeJournalApproverOfflineAsync(c.User.Login, c.Company, default, claim));
        Assert.Equal("payload_mismatch", claim.RefusalCode);
        claim = ToolClaim(Guid.NewGuid());
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Gated.RevokeJournalApproverOfflineAsync(c.User.Login, c.Company, default, claim));
        Assert.Equal("approval_not_found", claim.RefusalCode);
        Assert.True(await Policies.RequiresMfaAsync(c.User.Id, c.Company));
        Assert.Equal(1L, await RoleAssignments(c.Company, PresetRoles.JournalApproverId));

        var good = await Approved(AccessChangeApprovals.MfaCoverageOfflineRemoval(c.Company, c.User.Id, PresetRoles.JournalApproverId));
        Assert.Equal(AccessService.FiscalApproverStatus.Revoked, await Gated.RevokeJournalApproverOfflineAsync(c.User.Login, c.Company, default, ToolClaim(good)));
        Assert.False(await Policies.RequiresMfaAsync(c.User.Id, c.Company));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(good));
        Assert.Equal(0L, await RoleAssignments(c.Company, PresetRoles.JournalApproverId));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", ApprovalAuditEvents.Executed)));   // only the good request was consumed
    }

    [PostgresFact]
    public async Task G1_an_offline_revocation_that_keeps_or_never_had_coverage_stays_direct_and_an_unneeded_approval_is_not_consumed()
    {
        await Setup();
        var kept = await OfflineCovered(coverFiscalToo: true, holdFiscalToo: true);                                         // keeps the covered Fiscal Approver role
        Assert.Equal(AccessService.FiscalApproverStatus.Revoked, await Gated.RevokeJournalApproverOfflineAsync(kept.User.Login, kept.Company));
        Assert.True(await Policies.RequiresMfaAsync(kept.User.Id, kept.Company));

        var uncovered = await OfflineCovered(coverFiscalToo: false, holdFiscalToo: true);                                   // the Fiscal Approver is not covered
        Assert.Equal(AccessService.FiscalApproverStatus.Revoked, await Gated.RevokeFiscalApproverOfflineAsync(uncovered.User.Login, uncovered.Company));
        Assert.True(await Policies.RequiresMfaAsync(uncovered.User.Id, uncovered.Company));                                 // still covered through the Journal Approver
        Assert.Equal(AccessService.FiscalApproverStatus.NotApprover, await Gated.RevokeFiscalApproverOfflineAsync(uncovered.User.Login, uncovered.Company));   // safe to repeat

        var unneeded = await Approved(AccessChangeApprovals.MfaCoverageOfflineRemoval(kept.Company, kept.User.Id, PresetRoles.JournalApproverId));
        var again = await OfflineCovered(coverFiscalToo: true, holdFiscalToo: true);
        Assert.Equal(AccessService.FiscalApproverStatus.Revoked, await Gated.RevokeFiscalApproverOfflineAsync(again.User.Login, again.Company, default, ToolClaim(unneeded)));   // covered through the Journal Approver afterwards: direct, the claim is not used
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(unneeded));
    }

    [PostgresFact]
    public async Task M3_revoking_the_membership_of_an_uncovered_user_stays_direct()
    {
        await Setup();
        var c = await Covered();
        var other = await NewMember(c.Company, c.Admin);
        Ok(await Gated.AssignRoleAsync(c.Admin.Id, c.Company, other.Id, c.Uncovered, ScopeKind.Company, null));
        Ok(await Gated.RevokeMembershipAsync(c.Admin.Id, c.Company, other.Id));
    }

    [PostgresFact]
    public async Task M3_a_raise_of_the_policy_and_a_privileged_role_user_are_unaffected()
    {
        await Setup();
        var c = await Covered();
        var x2 = Ok(await Gated.CreateRoleAsync(c.Admin.Id, c.Company, "Another covered", [Ordinary])).Id;
        Ok(await Policies.SetAsync(c.Admin.Id, c.Company, 1, CompanyMfaPolicyKind.RequiredForRoles, [c.Covered, x2]));      // raise stays direct
        Ok(await Policies.SetAsync(c.Admin.Id, c.Company, 2, CompanyMfaPolicyKind.RequiredForAll, null));                   // raise stays direct
        Ok(await Gated.RevokeAssignmentAsync(c.Admin.Id, c.Company, c.CoveredAssignment));                                  // everyone is covered: no coverage lost
    }

    // ================================================================== V-59

    [PostgresFact]
    public async Task V59_the_bootstrap_grant_names_the_request_on_every_company_event_including_the_membership()
    {
        await Setup();
        var company = await NewCompany();
        var user = await NewPerson("boot");
        var payload = ApprovalPayload.RoleGrant(company, PresetRoles.CompanyAdministratorId, user.Id);
        var id = await Approved(payload);
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Gated.BootstrapCompanyAdministratorAsync(user.Login, company, default, new ApprovalClaim(Approvals, id, "admin-tool:test")));
        Assert.Equal(1L, await CompanyEventsNaming(company, AccessEvent.MembershipGranted, id));
        Assert.Equal(1L, await CompanyEventsNaming(company, AccessEvent.RoleAssigned, id));
        Assert.Equal(1L, await ChainedEventsNaming(company, AccessEvent.MembershipGranted, id));
        Assert.Equal(1L, await ChainedEventsNaming(company, AccessEvent.RoleAssigned, id));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(id));
    }

    [PostgresFact]
    public async Task V59_a_refused_bootstrap_writes_nothing_and_an_existing_administrator_consumes_nothing()
    {
        await Setup();
        var company = await NewCompany();
        var user = await NewPerson("boot");
        var other = await NewPerson("other");
        var wrong = await Approved(ApprovalPayload.RoleGrant(company, PresetRoles.CompanyAdministratorId, other.Id));
        var refused = new ApprovalClaim(Approvals, wrong, "admin-tool:test");
        Assert.Equal(AccessService.BootstrapStatus.ApprovalRefused, await Gated.BootstrapCompanyAdministratorAsync(user.Login, company, default, refused));
        Assert.Equal("payload_mismatch", refused.RefusalCode);
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {M.Table} WHERE {M.UserId} = @u", ("u", user.Id)));       // the membership was rolled back
        Assert.Equal(0L, await AuditCount(company));
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(wrong));

        var admin = await NewAdmin(company);
        var spare = await Approved(ApprovalPayload.RoleGrant(company, PresetRoles.CompanyAdministratorId, admin.Id));
        Assert.Equal(AccessService.BootstrapStatus.AlreadyAdministrator, await Gated.BootstrapCompanyAdministratorAsync(admin.Login, company, default, new ApprovalClaim(Approvals, spare, "admin-tool:test")));
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(spare));                                                // nothing was granted, nothing consumed
        Assert.Equal(AccessService.BootstrapStatus.UserNotFound, await Gated.BootstrapCompanyAdministratorAsync("nobody-here", company, default, new ApprovalClaim(Approvals, spare, "admin-tool:test")));
        Assert.Equal(AccessService.BootstrapStatus.ApprovalRefused, await Gated.BootstrapCompanyAdministratorAsync(user.Login, company, default, null));
    }

    [PostgresFact]
    public async Task V59_an_mfa_policy_downgrade_event_names_the_request_and_a_raise_names_none()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await EnrolledAdmin(company);
        Ok(await Policies.SetAsync(admin.Id, company, 0, CompanyMfaPolicyKind.RequiredForAll, null));                       // raise
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e AND {AE.Detail} LIKE '%approval:%'", ("e", MfaAuditEvents.PolicyChanged)));
        var id = await Approved(AccessChangeApprovals.MfaPolicyDowngrade(company, admin.Id, 1, CompanyMfaPolicyKind.Off, []));
        Ok(await Policies.SetAsync(admin.Id, company, 1, CompanyMfaPolicyKind.Off, null, default, id));
        Assert.Equal(1L, await SystemEventsNaming(MfaAuditEvents.PolicyChanged, id));
    }
}
