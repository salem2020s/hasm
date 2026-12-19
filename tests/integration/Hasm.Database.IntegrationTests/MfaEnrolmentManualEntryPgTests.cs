using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;

namespace Hasm.Database.IntegrationTests;

/// <summary>QA-009 against real PostgreSQL: the enrolment start returns the otpauth URI AND the manual-entry fallback, both describing the SAME pending secret, and the fallback is not available to a caller who may not enrol. Disposable cluster only.</summary>
public class MfaEnrolmentManualEntryPgTests : IdentityTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private MfaStore Mfa = null!;
    private AuthService MfaAuth = null!;

    private async Task Setup()
    {
        await Start();
        var connection = Options.BuildSystemConnectionString(admin: true);
        Mfa = new MfaStore(connection, Clock, Audit, new TotpSecretProtector(ring), keys: TestIdentityKeys.Instance);
        var limiter = new MfaAttemptLimiter(Store, Clock);
        MfaAuth = new AuthService(Store, Passwords, AuthSettings, null, new MfaLoginServices(new MfaChallengeStore(connection, Clock, keys: TestIdentityKeys.Instance), new MfaVerifier(Mfa, limiter, Clock), Mfa, limiter));
    }

    [PostgresFact]
    public async Task A_voluntary_enrolment_start_returns_the_uri_and_a_manual_entry_for_the_same_secret_and_the_manual_key_confirms()
    {
        await Setup();
        var user = await NewUser("manual");
        var ok = Assert.IsType<LoginOutcome.Success>(await MfaAuth.LoginAsync("manual", Pw, SessionClient.Web, "10.0.0.1"));
        var session = (await MfaAuth.AuthenticateAsync(ok.Token))!;
        var started = Assert.IsType<MfaEnrolOutcome.Started>(await MfaAuth.BeginEnrolmentWithSessionAsync(session, Pw, "10.0.0.1"));
        Assert.StartsWith("otpauth://totp/HASM:", started.OtpauthUri);
        var manual = Assert.IsType<Totp.ManualEntry>(started.Manual);
        Assert.Equal(started.SecretBase32, manual.SecretBase32);
        Assert.Contains("secret=" + manual.SecretBase32, started.OtpauthUri);
        Assert.Equal("manual", manual.Account);
        Assert.Equal(manual.SecretBase32, manual.SecretGrouped.Replace(" ", ""));
        // an authenticator configured only from the typed (grouped) key produces codes the server accepts
        Assert.True(Totp.TryFromBase32(manual.SecretGrouped.Replace(" ", ""), out var secret));
        var code = Totp.Compute(secret, Totp.StepFor(Clock.GetUtcNow()));
        Assert.IsType<MfaEnrolOutcome.Confirmed>(await MfaAuth.ConfirmEnrolmentWithSessionAsync(session, code, "10.0.0.1"));
        Assert.Equal(MfaState.Enrolled, await Mfa.GetStateAsync(user.Id));
    }

    [PostgresFact]
    public async Task A_wrong_password_gets_no_secret_and_no_manual_entry_and_creates_no_pending_secret()
    {
        await Setup();
        var user = await NewUser("nopw");
        var ok = Assert.IsType<LoginOutcome.Success>(await MfaAuth.LoginAsync("nopw", Pw, SessionClient.Web, "10.0.0.1"));
        var session = (await MfaAuth.AuthenticateAsync(ok.Token))!;
        Assert.IsType<MfaEnrolOutcome.Refused>(await MfaAuth.BeginEnrolmentWithSessionAsync(session, "wrong-password-1", "10.0.0.1"));
        Assert.Null(await Mfa.FindPendingSecretAsync(user.Id, CancellationToken.None));
    }

    [PostgresFact]
    public async Task Starting_the_enrolment_again_replaces_the_pending_secret_so_an_old_manual_key_no_longer_confirms()
    {
        await Setup();
        await NewUser("again");
        var ok = Assert.IsType<LoginOutcome.Success>(await MfaAuth.LoginAsync("again", Pw, SessionClient.Web, "10.0.0.1"));
        var session = (await MfaAuth.AuthenticateAsync(ok.Token))!;
        var first = Assert.IsType<MfaEnrolOutcome.Started>(await MfaAuth.BeginEnrolmentWithSessionAsync(session, Pw, "10.0.0.1"));
        var second = Assert.IsType<MfaEnrolOutcome.Started>(await MfaAuth.BeginEnrolmentWithSessionAsync(session, Pw, "10.0.0.1"));
        Assert.NotEqual(first.Manual!.SecretBase32, second.Manual!.SecretBase32);
        Assert.True(Totp.TryFromBase32(first.Manual.SecretBase32, out var stale));
        Assert.IsType<MfaEnrolOutcome.Refused>(await MfaAuth.ConfirmEnrolmentWithSessionAsync(session, Totp.Compute(stale, Totp.StepFor(Clock.GetUtcNow())), "10.0.0.1"));
    }
}
