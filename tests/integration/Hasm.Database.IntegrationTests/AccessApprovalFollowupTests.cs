using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using Au = Hasm.Infrastructure.SystemDatabase.SystemSchema.AccessAudit;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using Ra = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Audit 5.2 follow-ups L-1 and L-2 (docs/SECURITY-5.2-FOLLOWUPS-2026-12-12.md) against a real disposable PostgreSQL system database:
/// L-1 the company-stream access events of an approved change name the consumed request id (legacy projection and hash-chained event);
/// L-2 the requester is re-checked at claim (a requester disabled or demoted after filing no longer has an executable request; nothing is written and the request stays Approved).
/// </summary>
public class AccessApprovalFollowupTests : AccessTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private ApprovalService Approvals = null!;
    private AccessService Gated = null!;
    private MfaStore Mfa = null!;
    private int people;

    private async Task Setup()
    {
        await StartAccess();
        var conn = Options.BuildSystemConnectionString(admin: true);
        Mfa = new MfaStore(conn, Clock, Audit, new TotpSecretProtector(ring), keys: TestIdentityKeys.Instance);
        Approvals = new ApprovalService(conn, Clock, Audit, AuditKeys, SessionKeys);
        Gated = new AccessService(conn, Clock, PermissionCatalog.Default, Audit, new KnownScopeValidator(), keys: SessionKeys) { Approvals = Approvals };
    }

    public override async Task DisposeAsync()
    {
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

    private async Task<(Guid Id, UserRecord Requester)> Approved(ApprovalPayload payload)
    {
        var (requester, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var filed = await Approvals.RequestAsync(req, ApprovalOperation.RoleGrantSensitive, payload);
        Assert.True(filed.IsOk, filed.Code);
        Assert.True((await Approvals.ApproveAsync(app, filed.Value!.Id, null)).IsOk);
        return (filed.Value.Id, requester);
    }

    [PostgresFact]
    public async Task L1_the_company_stream_events_of_an_approved_change_name_the_consumed_request()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var (id, _) = await Approved(AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null));
        Ok(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id));

        var needle = $"approval: {id:D}";
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Au.Table} WHERE {Au.CompanyId} = @c AND {Au.EventCode} = @e AND {Au.Detail} LIKE '%' || @n", ("c", company), ("e", (short)AccessEvent.RoleAssigned), ("n", needle)));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.CompanyId} = @c AND {AE.EventType} = @e AND {AE.Detail} LIKE '%' || @n", ("c", company), ("e", (short)AccessEvent.RoleAssigned), ("n", needle)));
    }

    [PostgresFact]
    public async Task L1_an_ordinary_change_without_an_approval_carries_no_approval_suffix()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var role = Ok(await Gated.CreateRoleAsync(admin.Id, company, "Profile readers", [PermissionCatalog.Codes.ProfileView]));
        Ok(await Gated.AssignRoleAsync(admin.Id, company, member.Id, role.Id, ScopeKind.Company, null));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Au.Table} WHERE {Au.CompanyId} = @c AND {Au.Detail} LIKE '%approval: %'", ("c", company)));
    }

    [PostgresFact]
    public async Task L2_a_requester_disabled_after_filing_voids_the_approved_request()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var (id, requester) = await Approved(AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null));
        Assert.Equal(SetStateOutcome.Changed, await Store.SetStateAsync(null, requester.Id, UserState.Disabled));   // the KEYED path: the integrity tag stays valid, so only the state check can refuse

        var result = await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id);
        Fails(result, AccessStatus.Forbidden, "requester_no_longer_eligible");
        Assert.Equal((short)ApprovalStatus.Approved, await Scalar<short>($"SELECT {A.Status} FROM {A.Table} WHERE {A.Id} = @i", ("i", id)));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u AND {Ra.CompanyId} = @c AND {Ra.RoleId} = @r AND {Ra.RevokedAtUtc} IS NULL", ("u", member.Id), ("c", company), ("r", PresetRoles.CompanyAdministratorId)));
    }

    [PostgresFact]
    public async Task L2_a_requester_who_lost_the_identity_administrator_flag_voids_the_request_and_an_eligible_one_still_executes()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var (id, requester) = await Approved(AccessChangeApprovals.RoleAssignment(company, admin.Id, PresetRoles.CompanyAdministratorId, member.Id, ScopeKind.Company, null));
        await Exec($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = false WHERE {U.Id} = @u", ("u", requester.Id));
        Fails(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id), AccessStatus.Forbidden, "requester_no_longer_eligible");
        await Exec($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @u", ("u", requester.Id));
        Ok(await Gated.AssignRoleAsync(admin.Id, company, member.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null, default, id));   // eligible again: single-use claim unchanged
        Assert.Equal((short)ApprovalStatus.Executed, await Scalar<short>($"SELECT {A.Status} FROM {A.Table} WHERE {A.Id} = @i", ("i", id)));
    }
}
