using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using Mem = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using Ra = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using Us = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The kit of the end-to-end tests of the administrative tool with the approval framework (Phase 4.1 S4): the system stream is written ONLY through the FILE-based audit trail of the test (the tool process shares its key and checkpoint directory), the users
/// are created through a store on that trail, the clock is moved to the real time (the tool process uses it), and an approved request is produced exactly like production will: a requester and a DIFFERENT approver, both MFA-enrolled identity administrators.
/// </summary>
public abstract class ApprovalToolTestBase : FileEvidenceTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    protected IdentityStore FileStore = null!;
    protected ApprovalService FileApprovals = null!;
    protected MfaStore FileMfa = null!;
    private int seq;

    protected async Task<Guid> PrepareAsync()
    {
        await StartAccess();
        Clock.Advance(DateTimeOffset.UtcNow - Clock.GetUtcNow());
        FileAuditKeyRing.Generate(KeyDir, "k1");
        var trail = AuditTrail.FromOptions(Opts("k1"), Clock);
        var connection = Options.BuildSystemConnectionString(admin: true);
        FileStore = new IdentityStore(connection, Clock, trail, keys: TestIdentityKeys.Instance);
        FileMfa = new MfaStore(connection, Clock, trail, new TotpSecretProtector(ring), keys: TestIdentityKeys.Instance);
        FileApprovals = new ApprovalService(connection, Clock, trail, new FileAuditKeyRing(Opts("k1")), TestIdentityKeys.Instance);
        return await NewCompany();
    }

    protected Dictionary<string, string?> ToolEnv() => new()
    {
        ["Hasm__Audit__KeyDirectory"] = KeyDir, ["Hasm__Audit__ActiveKeyId"] = "k1", ["Hasm__Audit__CheckpointDirectory"] = CpDir,
        ["Hasm__Encryption__KeyDirectory"] = Environment.GetEnvironmentVariable("Hasm__Encryption__KeyDirectory"), ["Hasm__Encryption__ActiveKeyId"] = "k1", ["Hasm__Encryption__AllowInsecureFilePermissions"] = "true",
    };

    protected async Task<(UserRecord User, ApprovalActor Actor)> EligibleAdminAsync()
    {
        var login = "toolrole" + Interlocked.Increment(ref seq);
        var user = await FileStore.CreateAdministratorUnapprovedAsync(login, "Display " + login, Passwords.Hash(Pw));
        var id = await FileMfa.CreatePendingAsync(user.Id, Totp.GenerateSecret(), null);
        Assert.True(await FileMfa.ActivatePendingAsync(user.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        return (user, new ApprovalActor(user.Id, Clock.GetUtcNow()));
    }

    /// <summary>A company member without any role (membership seeded without an audit event: the audit evidence here is the tool's own).</summary>
    protected async Task<UserRecord> MemberAsync(Guid company, string login)
    {
        var user = await FileStore.CreateUserAsync(login, "Display " + login, Passwords.Hash(Pw), isAdministrator: false);
        await Exec($"INSERT INTO {Mem.Table} ({Mem.UserId},{Mem.CompanyId},{Mem.GrantedAtUtc}) VALUES (@u,@c,now())", ("u", user.Id), ("c", company));
        return user;
    }

    /// <summary>A request for the grant of <paramref name="role"/> to <paramref name="user"/> in <paramref name="company"/>, filed by one administrator and approved by another.</summary>
    protected async Task<Guid> ApprovedGrantAsync(Guid company, Guid role, Guid user)
    {
        var (_, requester) = await EligibleAdminAsync();
        var (_, approver) = await EligibleAdminAsync();
        var filed = await FileApprovals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, ApprovalPayload.RoleGrant(company, role, user));
        Assert.True(filed.IsOk, filed.Code);
        var approved = await FileApprovals.ApproveAsync(approver, filed.Value!.Id, null);
        Assert.True(approved.IsOk, approved.Code);
        return filed.Value.Id;
    }

    protected Task<long> RoleCount(Guid user, Guid company, Guid role) =>
        Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u AND {Ra.CompanyId} = @c AND {Ra.RoleId} = @r AND {Ra.RevokedAtUtc} IS NULL", ("u", user), ("c", company), ("r", role));

    protected Task<short> StatusOfRequest(Guid id) => Scalar<short>($"SELECT {A.Status} FROM {A.Table} WHERE {A.Id} = @i", ("i", id));
}

/// <summary>Hasm.Admin as an operator runs it (real process, real file keys): a privileged grant needs an Approved request, consumed in the grant's transaction; every other path refuses and changes nothing.</summary>
public class ApprovalAdminToolTests : ApprovalToolTestBase
{
    [PostgresFact]
    public async Task A_privileged_grant_without_an_approval_is_refused_with_exit_9_and_changes_nothing()
    {
        var company = await PrepareAsync();
        var member = await MemberAsync(company, "plainmember");
        foreach (var command in ApprovalRouting.RoutedCommands.Where(c => c != "grant-company-admin"))   // the company administrator has the D-536 initial-provisioning bootstrap, tested below
        {
            var run = await AdminTool.RunWith(Options, ToolEnv(), command, member.Login, company.ToString());
            Assert.Equal(9, run.Exit);
            Assert.Contains("--approval", run.Err);
            Assert.DoesNotContain("was granted", run.All);
        }
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u", ("u", member.Id)));
        Assert.Equal(2, (await AdminTool.RunWith(Options, ToolEnv(), "grant-fiscal-approver", member.Login, company.ToString(), "--approval", "not-a-guid")).Exit);                // usage
        Assert.Equal(2, (await AdminTool.RunWith(Options, ToolEnv(), "grant-fiscal-approver", member.Login, company.ToString(), "--approval")).Exit);
        Assert.Equal(2, (await AdminTool.RunWith(Options, ToolEnv(), "revoke-fiscal-approver", member.Login, company.ToString(), "--approval", Guid.NewGuid().ToString())).Exit);   // a revocation takes no approval
    }

    [PostgresFact]
    public async Task An_approved_request_authorizes_exactly_its_grant_once()
    {
        var company = await PrepareAsync();
        var member = await MemberAsync(company, "approvedmember");
        var request = await ApprovedGrantAsync(company, PresetRoles.FiscalApproverId, member.Id);

        var wrongRole = await AdminTool.RunWith(Options, ToolEnv(), "grant-journal-approver", member.Login, company.ToString(), "--approval", request.ToString());
        Assert.Equal(9, wrongRole.Exit);
        Assert.Contains("payload_mismatch", wrongRole.Err);
        var stranger = await MemberAsync(company, "othermember");
        var wrongUser = await AdminTool.RunWith(Options, ToolEnv(), "grant-fiscal-approver", stranger.Login, company.ToString(), "--approval", request.ToString());
        Assert.Equal(9, wrongUser.Exit);
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOfRequest(request));                               // the refusals consumed nothing and granted nothing
        Assert.Equal(0L, await RoleCount(stranger.Id, company, PresetRoles.FiscalApproverId));
        Assert.Equal(0L, await RoleCount(member.Id, company, PresetRoles.JournalApproverId));

        var granted = await AdminTool.RunWith(Options, ToolEnv(), "grant-fiscal-approver", member.Login, company.ToString(), "--approval", request.ToString());
        Assert.True(granted.Exit == 0, granted.All);
        Assert.Contains("The Fiscal Approver role was granted (company-wide).", granted.Out);
        Assert.Equal(1L, await RoleCount(member.Id, company, PresetRoles.FiscalApproverId));
        var view = (await FileApprovals.GetAsync(request))!;
        Assert.Equal((ApprovalStatus.Executed, true), (view.Status, view.IntegrityOk));
        Assert.Matches(@"^admin-tool:[A-Za-z0-9._:-]+@[A-Za-z0-9._:-]+$", view.ExecutedBy!);                      // D-099: the executor is attributed as the tool plus the host account
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.EventType} = @e", ("e", ApprovalAuditEvents.Executed)));

        Assert.Equal(0, (await AdminTool.RunWith(Options, ToolEnv(), "revoke-fiscal-approver", member.Login, company.ToString())).Exit);
        var replay = await AdminTool.RunWith(Options, ToolEnv(), "grant-fiscal-approver", member.Login, company.ToString(), "--approval", request.ToString());
        Assert.Equal(9, replay.Exit);                                                                               // single use: the same request cannot grant again
        Assert.Contains("already_executed", replay.Err);
        Assert.Equal(0L, await RoleCount(member.Id, company, PresetRoles.FiscalApproverId));
        var unknown = await AdminTool.RunWith(Options, ToolEnv(), "grant-fiscal-approver", member.Login, company.ToString(), "--approval", Guid.NewGuid().ToString());
        Assert.Equal(9, unknown.Exit);
        Assert.Contains("approval_not_found", unknown.Err);
    }

    [PostgresFact]
    public async Task The_first_company_administrator_is_the_one_initial_provisioning_bootstrap_and_every_later_grant_needs_an_approval()
    {
        var company = await PrepareAsync();
        var first = await MemberAsync(company, "futureadmin");
        var second = await MemberAsync(company, "futureadmin2");
        var boot = await AdminTool.RunWith(Options, ToolEnv(), "grant-company-admin", first.Login, company.ToString());          // D-536: no --approval, genuine initial provisioning
        Assert.True(boot.Exit == 0, boot.All);
        Assert.Contains("initial provisioning", boot.Out);
        Assert.Equal(1L, await RoleCount(first.Id, company, PresetRoles.CompanyAdministratorId));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.CompanyBootstrap.Table} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.CompanyBootstrap.CompanyId} = @c", ("c", company)));
        var again = await AdminTool.RunWith(Options, ToolEnv(), "grant-company-admin", second.Login, company.ToString());           // a second bootstrap is refused
        Assert.Equal(9, again.Exit);
        Assert.Contains("past its initial provisioning", again.Err);
        Assert.Equal(0L, await RoleCount(second.Id, company, PresetRoles.CompanyAdministratorId));
        var request = await ApprovedGrantAsync(company, PresetRoles.CompanyAdministratorId, second.Id);                            // the approved path still works
        var run = await AdminTool.RunWith(Options, ToolEnv(), "grant-company-admin", second.Login, company.ToString(), "--approval", request.ToString());
        Assert.True(run.Exit == 0, run.All);
        Assert.Contains("approval consumed", run.Out);
        Assert.Equal(1L, await RoleCount(second.Id, company, PresetRoles.CompanyAdministratorId));
        // an approved Company Administrator request cannot be spent on the Fiscal Approver
        var third = await MemberAsync(company, "futureadmin3");
        var other = await ApprovedGrantAsync(company, PresetRoles.CompanyAdministratorId, third.Id);
        Assert.Equal(9, (await AdminTool.RunWith(Options, ToolEnv(), "grant-fiscal-approver", third.Login, company.ToString(), "--approval", other.ToString())).Exit);
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOfRequest(other));
    }

    [PostgresFact]
    public async Task The_first_grant_command_refuses_every_token_and_audits_the_refusal()
    {
        var company = await PrepareAsync();
        var member = await MemberAsync(company, "firstgrantee");
        var tokenFile = Path.Combine(Root, "token.json");
        Directory.CreateDirectory(Root);
        await File.WriteAllTextAsync(tokenFile, "{\"operation\":\"role.grant.first\",\"signatures\":[\"s1\",\"s2\"],\"nonce\":\"n1\"}");
        var run = await AdminTool.RunWith(Options, ToolEnv(), "grant-first-approver", member.Login, company.ToString(), "--token", tokenFile);
        Assert.Equal(1, run.Exit);
        Assert.Contains("dr_verifier_unavailable", run.Err);
        Assert.DoesNotContain("s1", run.All);                                                                       // the token is never printed
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u", ("u", member.Id)));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.EventType} = @e", ("e", ApprovalAuditEvents.FirstGrantRefused)));
        Assert.Equal(1, (await AdminTool.RunWith(Options, ToolEnv(), "grant-first-approver", member.Login, company.ToString(), "--token", Path.Combine(Root, "missing.json"))).Exit);
        Assert.Equal(2, (await AdminTool.RunWith(Options, ToolEnv(), "grant-first-approver", member.Login, company.ToString())).Exit);   // usage
    }

    [PostgresFact]
    public async Task Bootstrap_admin_is_refused_once_an_identity_administrator_exists_and_the_tool_has_no_unclassified_command()
    {
        var company = await PrepareAsync();
        _ = company;
        await EligibleAdminAsync();                                                                                  // an identity administrator exists
        var env = ToolEnv();
        env["HASM_BOOTSTRAP_ADMIN_PASSWORD"] = "Second-Bootstrap-Passphrase-1";
        var run = await AdminTool.RunWith(Options, env, "bootstrap-admin", "secondroot");
        Assert.Equal(5, run.Exit);
        Assert.Contains("already exists", run.Err);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {Us.Table} WHERE {Us.IsIdentityAdministrator}"));
        Assert.Equal(2, (await AdminTool.RunWith(Options, ToolEnv(), "promote-everyone")).Exit);                      // an unknown command is a usage error
    }
}
