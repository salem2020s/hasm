using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// QA-015 (Preview 17: "MFA is marked required but access seemed possible without a second factor") against real PostgreSQL. These tests pin, in one place, WHO can obtain a session without a second factor:
/// a user whose MFA state is Enrolled or EnrolmentRequired can never; a user who is subject to the central requirement but whose state is still None is, by the recorded limitation D-165 (c) / D-161,
/// REPORTED as mandatory and NOT yet blocked (the enforcement switch is an open owner decision, see docs/evidence/qa-p17/QA-015.md). Disposable cluster only.
/// </summary>
public class MfaMandatoryEnforcementPgTests : AccessTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private MfaStore Mfa = null!;
    private AuthService MfaAuth = null!;

    private async Task Setup()
    {
        await StartAccess();
        var connection = Options.BuildSystemConnectionString(admin: true);
        Mfa = new MfaStore(connection, Clock, Audit, new TotpSecretProtector(ring), keys: TestIdentityKeys.Instance);
        var limiter = new MfaAttemptLimiter(Store, Clock);
        MfaAuth = new AuthService(Store, Passwords, AuthSettings, null, new MfaLoginServices(new MfaChallengeStore(connection, Clock, keys: TestIdentityKeys.Instance), new MfaVerifier(Mfa, limiter, Clock), Mfa, limiter));
    }

    private long Step => Totp.StepFor(Clock.GetUtcNow());

    private async Task<UserRecord> PrivilegedUser(Guid company, string prefix)
    {
        var boot = await NewAdmin(company, prefix + "boot");
        var user = await NewMember(company, boot, prefix);
        await SeedAssignment(user.Id, company, await SeedRole(company, "Grants" + prefix, "access.assignments.create"));
        Assert.True((await Store.GetMfaRequirementAsync(user.Id)).Mandatory);
        return user;
    }

    [PostgresFact]
    public async Task Known_limitation_D165c_a_mandatory_user_whose_state_is_None_gets_a_password_only_session_and_is_reported_as_required()
    {
        await Setup();
        var company = await NewCompany();
        var user = await PrivilegedUser(company, "priv");
        Assert.Equal(MfaState.None, await Mfa.GetStateAsync(user.Id));
        var ok = Assert.IsType<LoginOutcome.Success>(await MfaAuth.LoginAsync(user.Login, Pw, SessionClient.Web, "10.0.0.1"));
        var session = (await MfaAuth.AuthenticateAsync(ok.Token))!;
        Assert.Null(session.MfaVerifiedAtUtc);                                                         // no second factor was proven
        Assert.Equal(MfaState.None, session.MfaState);
        Assert.True((await Store.GetMfaRequirementAsync(user.Id)).Mandatory);                         // yet /auth/status reports mfa.required = true: the Preview 17 symptom
    }

    [PostgresFact]
    public async Task A_mandatory_user_who_is_Enrolled_never_gets_a_session_from_the_password_alone()
    {
        await Setup();
        var company = await NewCompany();
        var user = await PrivilegedUser(company, "enrolled");
        var secret = Totp.GenerateSecret();
        Assert.True(await Mfa.ActivatePendingAsync(user.Id, await Mfa.CreatePendingAsync(user.Id, secret, null), Step - 10, null));
        var challenge = Assert.IsType<LoginOutcome.MfaRequired>(await MfaAuth.LoginAsync(user.Login, Pw, SessionClient.Web, "10.0.0.1"));    // no Success, no token
        Assert.IsType<LoginOutcome.InvalidCredentials>(await MfaAuth.CompleteMfaLoginAsync(challenge.Challenge, "000000", SessionClient.Web, "10.0.0.1"));   // a wrong code yields nothing
        Assert.IsType<LoginOutcome.InvalidCredentials>(await MfaAuth.CompleteMfaLoginAsync(null, Totp.Compute(secret, Step), SessionClient.Web, "10.0.0.1"));   // the code without the challenge yields nothing
        Assert.IsType<LoginOutcome.Success>(await MfaAuth.CompleteMfaLoginAsync(challenge.Challenge, Totp.Compute(secret, Step), SessionClient.Web, "10.0.0.1"));  // the right code does
    }

    [PostgresFact]
    public async Task A_mandatory_user_in_EnrolmentRequired_without_a_code_gets_no_session_and_cannot_enrol_with_the_password_alone()
    {
        await Setup();
        var company = await NewCompany();
        var user = await PrivilegedUser(company, "needs");
        Assert.True(await Mfa.TryChangeStateAsync(user.Id, MfaState.None, MfaState.EnrolmentRequired, MfaStateCause.Requirement, null));
        var challenge = Assert.IsType<LoginOutcome.MfaEnrolmentRequired>(await MfaAuth.LoginAsync(user.Login, Pw, SessionClient.Web, "10.0.0.1"));
        Assert.IsType<MfaEnrolOutcome.Refused>(await MfaAuth.BeginEnrolmentWithChallengeAsync(challenge.Challenge, null, SessionClient.Web, "10.0.0.1"));      // no code
        Assert.IsType<MfaEnrolOutcome.Refused>(await MfaAuth.BeginEnrolmentWithChallengeAsync(challenge.Challenge, "WRONG-CODE", SessionClient.Web, "10.0.0.1")); // wrong code
        Assert.Equal(MfaState.EnrolmentRequired, await Mfa.GetStateAsync(user.Id));
    }

    [PostgresFact]
    public async Task A_password_only_session_that_predates_enrolment_stops_being_a_session_once_the_user_is_Enrolled()
    {
        await Setup();
        var company = await NewCompany();
        var user = await PrivilegedUser(company, "older");
        var old = Assert.IsType<LoginOutcome.Success>(await MfaAuth.LoginAsync(user.Login, Pw, SessionClient.Web, "10.0.0.1"));
        Assert.NotNull(await MfaAuth.AuthenticateAsync(old.Token));
        Assert.True(await Mfa.ActivatePendingAsync(user.Id, await Mfa.CreatePendingAsync(user.Id, Totp.GenerateSecret(), null), Step - 10, null));   // enrolled on another device
        Assert.Null(await MfaAuth.AuthenticateAsync(old.Token));                                                                                          // the old session carries no proof: refused everywhere
    }

    [PostgresFact]
    public async Task A_user_with_no_privilege_and_no_policy_is_not_mandatory_and_keeps_the_ordinary_login()
    {
        await Setup();
        var company = await NewCompany();
        var plain = await NewMember(company, await NewAdmin(company, "boot"), "plain");
        Assert.False((await Store.GetMfaRequirementAsync(plain.Id)).Mandatory);
        Assert.IsType<LoginOutcome.Success>(await MfaAuth.LoginAsync(plain.Login, Pw, SessionClient.Web, "10.0.0.1"));
    }

    [PostgresFact]
    public async Task The_state_graph_never_allows_a_return_to_None()
    {
        foreach (var from in Enum.GetValues<MfaState>())
            foreach (var cause in Enum.GetValues<MfaStateCause>())
                Assert.False(MfaStateGraph.IsAllowed(from, MfaState.None, cause));
        await Task.CompletedTask;
    }
}
