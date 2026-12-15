using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserMfa;
using N = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using S = Hasm.Infrastructure.SystemDatabase.SystemSchema.Session;
using TO = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTotp;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using Mem = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using Hasm.Infrastructure.Access;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 4.1 S6b and S7b against a real PostgreSQL (WRITTEN and compiled on the idn-002-003 branch; NOT RUN there: the Cloud validation entry accepts only origin/main commits, docs/evidence/idn-002/REQUESTS.md R-6).</summary>
public class EmergencyAccountDatabaseTests : ApprovalToolTestBase
{
    private const string Ex = "admin-tool:rev@host";
    private sealed class FakeVerifier(bool accept) : IDrTokenVerifier
    {
        public DrTokenExpectation? Last;
        public Task<DrTokenVerdict> VerifyAsync(string token, DrTokenExpectation expectation, CancellationToken ct)
        { Last = expectation; return Task.FromResult(accept && token == "OK" ? new DrTokenVerdict(true, "dr_token_accepted", ["k1", "k2"]) : DrTokenVerdict.Refused(accept ? "dr_token_malformed" : "dr_verifier_unavailable")); }
    }

    private int n;
    private EmergencyAccountService Svc(bool accept = true, FakeVerifier? v = null, bool withApprovals = true)
    {
        var trail = AuditTrail.FromOptions(Opts("k1"), Clock);
        return new EmergencyAccountService(Options.BuildSystemConnectionString(admin: true), Clock, trail, TestIdentityKeys.Instance, new TotpSecretProtector(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Passwords,
            withApprovals ? FileApprovals : null, v ?? new FakeVerifier(accept));
    }
    private string Owner => Options.BuildSystemConnectionString(admin: true);
    private async Task<UserRow?> Row(string login) { await using var c = new NpgsqlConnection(Owner); await c.OpenAsync(); await using var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {U.Table} u WHERE u.{U.Login} = @l", c); cmd.Parameters.AddWithValue("l", login); await using var r = await cmd.ExecuteReaderAsync(); return await r.ReadAsync() ? UserRow.Read(r) : null; }
    private Task<long> Events(short type) => Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.EventType} = @e", ("e", type));
    private async Task<string> Login(EmergencyAccountService s, string? name = null)
    {
        var login = name ?? "em.break" + Interlocked.Increment(ref n);
        var r = await s.CreateAsync(login, EmergencyAuthorization.Token("OK"), Ex);
        Assert.True(r.IsOk, r.Cause);
        return login;
    }

    [PostgresFact]
    public async Task Create_with_an_approved_request_makes_one_authentic_disabled_non_administrator_account_and_consumes_the_request()
    {
        await PrepareAsync();
        await using var s = Svc();
        var (_, requester) = await EligibleAdminAsync(); var (_, approver) = await EligibleAdminAsync();
        var filed = await FileApprovals.RequestAsync(requester, ApprovalOperation.EmergencyCreate, EmergencyApprovals.CreatePayload("em.break1"));
        Assert.True(filed.IsOk, filed.Code);
        Assert.True((await FileApprovals.ApproveAsync(approver, filed.Value!.Id, null)).IsOk);
        var claim = new ApprovalClaim(FileApprovals, filed.Value.Id, Ex);
        var r = await s.CreateAsync("em.break1", EmergencyAuthorization.Approval(claim), Ex);
        Assert.True(r.IsOk, r.Cause);
        Assert.Equal(EmergencyAccountService.PasswordLength, r.Password!.Length); Assert.False(string.IsNullOrEmpty(r.TotpSecret));
        var row = (await Row("em.break1"))!;
        Assert.True(row.IsEmergency); Assert.False(row.IsAdministrator); Assert.Equal((short)UserState.Disabled, row.State);
        Assert.True(row.TrustedEmergency(TestIdentityKeys.Instance));
        Assert.Equal(PasswordVerification.Success, Passwords.Verify(await Scalar<string>($"SELECT {U.PasswordHash} FROM {U.Table} WHERE {U.Id} = @i", ("i", row.Id)), r.Password));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {TO.Table} WHERE {TO.UserId} = @u AND {TO.State} = 1", ("u", row.Id)));
        Assert.Equal(4, await StatusOfRequest(filed.Value.Id));                                                   // Executed
        Assert.Equal(1L, await Events(EmergencyAuditEvents.Created));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.Detail} LIKE @p", ("p", "%" + r.Password + "%")));   // no credential in any audit detail
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {N.Table} WHERE {N.Code} = @c AND {N.AudienceAdmins}", ("c", SecurityNoticeCatalog.EmergencyCreated)));
        Assert.Equal("emergency_exists", (await s.CreateAsync("em.break2", EmergencyAuthorization.Token("OK"), Ex)).Cause);   // exactly one
        Assert.Equal(1L, await Events(EmergencyAuditEvents.Refused));                                          // the refusal was audited
        var replay = await s.CreateAsync("em.break1", EmergencyAuthorization.Approval(claim), Ex);                 // the consumed request never works twice
        Assert.False(replay.IsOk);
    }

    [PostgresFact]
    public async Task Create_is_refused_for_the_public_constructor_token_a_wrong_approval_and_a_taken_login()
    {
        await PrepareAsync();
        var trail = AuditTrail.FromOptions(Opts("k1"), Clock);
        await using var pub = new EmergencyAccountService(Owner, Clock, trail, TestIdentityKeys.Instance, new TotpSecretProtector(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Passwords, FileApprovals);
        Assert.Equal("dr_verifier_unavailable", (await pub.CreateAsync("em.pub", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Null(await Row("em.pub"));
        await using var s = Svc();
        Assert.Equal("authorization_invalid", (await s.CreateAsync("em.x1", new EmergencyAuthorization(null, null), Ex)).Cause);
        Assert.Equal("login_invalid", (await s.CreateAsync("A", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        var taken = await FileStore.CreateUserAsync("takenlogin", "T", Passwords.Hash(Pw), false);
        Assert.Equal("login_taken", (await s.CreateAsync(taken.Login, EmergencyAuthorization.Token("OK"), Ex)).Cause);
        var (_, requester) = await EligibleAdminAsync(); var (_, approver) = await EligibleAdminAsync();
        var filed = await FileApprovals.RequestAsync(requester, ApprovalOperation.EmergencyCreate, EmergencyApprovals.CreatePayload("em.other"));
        Assert.True((await FileApprovals.ApproveAsync(approver, filed.Value!.Id, null)).IsOk);
        Assert.Equal("payload_mismatch", (await s.CreateAsync("em.mismatch", EmergencyAuthorization.Approval(new ApprovalClaim(FileApprovals, filed.Value.Id, Ex)), Ex)).Cause);   // bound to the login
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {EF.IsEmergency}"));
    }

    [PostgresFact]
    public async Task Activate_needs_a_token_a_valid_window_and_current_custody_and_passes_the_target_binding()
    {
        await PrepareAsync();
        var v = new FakeVerifier(true); await using var s = Svc(v: v);
        var login = await Login(s); var row = (await Row(login))!;
        Assert.Equal("dr_token_required", (await s.ActivateAsync(10, "drill", EmergencyAuthorization.Approval(new ApprovalClaim(FileApprovals, Guid.NewGuid(), Ex)), Ex)).Cause);
        Assert.Equal("minutes_invalid", (await s.ActivateAsync(0, "drill", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal("minutes_invalid", (await s.ActivateAsync(121, "drill", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal("reason_invalid", (await s.ActivateAsync(10, "  ", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal("dr_token_malformed", (await s.ActivateAsync(10, "drill", EmergencyAuthorization.Token("BAD"), Ex)).Cause);
        Assert.Equal((short)UserState.Disabled, (await Row(login))!.State);
        var ok = await s.ActivateAsync(10, "restore drill; broken", EmergencyAuthorization.Token("OK"), Ex);
        Assert.True(ok.IsOk, ok.Cause);
        Assert.Equal(("emergency.activate", row.Id), (v.Last!.Operation, v.Last.TargetUserId!.Value));
        Assert.Equal((short)UserState.Active, (await Row(login))!.State); Assert.True((await Row(login))!.TrustedEmergency(TestIdentityKeys.Instance));
        Assert.Equal(Clock.GetUtcNow().AddMinutes(10).ToUnixTimeSeconds(), ok.Until!.Value.ToUnixTimeSeconds());
        Assert.Equal("already_active", (await s.ActivateAsync(10, "again", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {N.Table} WHERE {N.Code} = @c", ("c", SecurityNoticeCatalog.EmergencyActivated)));
        await using var pub = new EmergencyAccountService(Owner, Clock, AuditTrail.FromOptions(Opts("k1"), Clock), TestIdentityKeys.Instance, new TotpSecretProtector(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Passwords, FileApprovals);
        // the row is Active here: the state check of ActivateAsync (already_active for Active, not_disabled for any other non-Disabled state) runs BEFORE authorization, so the verifier-less public constructor reaches the same refusal and never touches the row
        var activeBefore = (await Row(login))!;
        Assert.Equal("already_active", (await pub.ActivateAsync(10, "x", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        var activeAfter = (await Row(login))!;
        Assert.Equal((activeBefore.State, activeBefore.Revision, activeBefore.PasswordHash), (activeAfter.State, activeAfter.Revision, activeAfter.PasswordHash));
    }

    [PostgresFact]
    public async Task The_public_constructor_never_activates_and_never_changes_the_row()
    {
        await PrepareAsync();
        await using var s = Svc(); var login = await Login(s); var before = (await Row(login))!;
        await using var pub = new EmergencyAccountService(Owner, Clock, AuditTrail.FromOptions(Opts("k1"), Clock), TestIdentityKeys.Instance, new TotpSecretProtector(new InMemoryKekRing("k1", TestIdentityKeys.Master)), Passwords, FileApprovals);
        Assert.Equal("dr_verifier_unavailable", (await pub.ActivateAsync(10, "drill", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        var after = (await Row(login))!;
        Assert.Equal((before.State, before.Revision, before.PasswordHash), (after.State, after.Revision, after.PasswordHash));
    }

    [PostgresFact]
    public async Task Deactivate_disables_revokes_every_session_and_rotates_both_credentials_and_expiry_closes_an_ended_window()
    {
        await PrepareAsync();
        await using var s = Svc(); var login = await Login(s); var row = (await Row(login))!;
        var oldHash = row.PasswordHash;
        Assert.Equal("not_active", (await s.DeactivateAsync(Ex)).Cause);
        Assert.True((await s.ActivateAsync(5, "drill", EmergencyAuthorization.Token("OK"), Ex)).IsOk);
        await FileStore.CreateSessionAsync(Guid.NewGuid(), row.Id, "tok-" + Guid.NewGuid(), SessionClient.Desktop, Clock.GetUtcNow().AddMinutes(5), Clock.GetUtcNow().AddMinutes(5));
        Assert.Null(await s.ExpireDueAsync(Ex));                                                                    // window still open
        Clock.Advance(TimeSpan.FromMinutes(6));
        var expired = await s.ExpireDueAsync(Ex);
        Assert.True(expired!.IsOk, expired.Cause);
        var after = (await Row(login))!;
        Assert.Equal((short)UserState.Disabled, after.State); Assert.NotEqual(oldHash, after.PasswordHash); Assert.True(after.TrustedEmergency(TestIdentityKeys.Instance));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {S.Table} WHERE {S.UserId} = @u AND {S.RevokedAtUtc} IS NULL", ("u", row.Id)));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {TO.Table} WHERE {TO.UserId} = @u AND {TO.State} = 1", ("u", row.Id)));
        Assert.Equal(2L, await Scalar<long>($"SELECT count(*) FROM {TO.Table} WHERE {TO.UserId} = @u", ("u", row.Id)));       // the used secret is revoked, a new one is active
        Assert.Equal(PasswordVerification.Success, Passwords.Verify(after.PasswordHash, expired.Password!));
        Assert.Equal("not_active", (await s.DeactivateAsync(Ex)).Cause);
    }

    [PostgresFact]
    public async Task Rotate_needs_a_disabled_account_and_after_a_restore_activation_stays_refused_until_rotation()
    {
        await PrepareAsync();
        await using var s = Svc(); var login = await Login(s);
        var (_, requester) = await EligibleAdminAsync(); var (_, approver) = await EligibleAdminAsync();
        await FileApprovals.RecordRestoreEpochAsync(null, "restore-procedure");
        Assert.Equal("rotation_required", (await s.ActivateAsync(5, "after restore", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        var row = (await Row(login))!;
        var filed = await FileApprovals.RequestAsync(requester, ApprovalOperation.EmergencyRotate, EmergencyApprovals.RotatePayload(row.Id));
        Assert.True(filed.IsOk, filed.Code); Assert.True((await FileApprovals.ApproveAsync(approver, filed.Value!.Id, null)).IsOk);
        var rotated = await s.RotateAsync(EmergencyAuthorization.Approval(new ApprovalClaim(FileApprovals, filed.Value.Id, Ex)), Ex);
        Assert.True(rotated.IsOk, rotated.Cause);
        Assert.True((await s.ActivateAsync(5, "after rotation", EmergencyAuthorization.Token("OK"), Ex)).IsOk);
        Assert.Equal("not_disabled", (await s.RotateAsync(EmergencyAuthorization.Token("OK"), Ex)).Cause);          // never while Active
    }

    [PostgresFact]
    public async Task A_row_tampered_without_the_key_is_never_activated_or_rotated_and_the_emergency_account_is_never_an_administrator()
    {
        await PrepareAsync();
        await using var s = Svc(); var login = await Login(s); var row = (await Row(login))!;
        await using (var owner = new NpgsqlConnection(Owner))
        {
            await owner.OpenAsync();
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @i", owner);   // NOT Exec: Exec re-tags users (IdentityTestBase.AfterExecAsync) and would bless the forged row; a direct owner connection is a write without the key
            up.Parameters.AddWithValue("i", row.Id);
            Assert.Equal(1, await up.ExecuteNonQueryAsync());
        }
        var forged = (await Row(login))!;
        Assert.True(forged.IsAdministrator); Assert.False(forged.IsValid(TestIdentityKeys.Instance));   // the arrangement: a covered field changed WITHOUT the key
        Assert.Equal("emergency_row_not_authentic", (await s.ActivateAsync(5, "x", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal("emergency_row_not_authentic", (await s.RotateAsync(EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal((short)UserState.Disabled, (await Row(login))!.State);
    }

    [PostgresFact]
    public async Task An_authentic_administrator_flagged_emergency_row_is_never_activated_or_rotated_defence_in_depth()
    {
        await PrepareAsync();
        await using var s = Svc(); var login = await Login(s); var row = (await Row(login))!;
        await Exec($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @i", ("i", row.Id));   // THROUGH Exec: the identity hook re-tags the row, as if a keyed writer had made it an administrator
        var authentic = (await Row(login))!;
        Assert.True(authentic.IsAdministrator); Assert.True(authentic.IsValid(TestIdentityKeys.Instance));
        Assert.Equal("emergency_is_administrator", (await s.ActivateAsync(5, "x", EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal("emergency_is_administrator", (await s.RotateAsync(EmergencyAuthorization.Token("OK"), Ex)).Cause);
        Assert.Equal((short)UserState.Disabled, (await Row(login))!.State);
    }

    [PostgresFact]
    public async Task The_runtime_role_cannot_set_the_flag_and_a_second_flagged_row_is_impossible()
    {
        await PrepareAsync();
        await using var s = Svc(); await Login(s);
        var other = await FileStore.CreateUserAsync("plainuser1", "P", Passwords.Hash(Pw), false);
        await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", other.Id)));   // partial unique index
    }

    [PostgresFact]
    public async Task Dr_reset_refuses_with_the_public_constructor_and_resets_only_with_an_accepted_bound_token()
    {
        await PrepareAsync();
        var trail = AuditTrail.FromOptions(Opts("k1"), Clock);
        var (user, secret) = await Enrolled("dr1");
        await using var pub = new DrResetService(Owner, Clock, trail, TestIdentityKeys.Instance);
        var refused = await pub.ResetAsync(user.Login, "OK", Ex);
        Assert.Equal("dr_verifier_unavailable", refused.Code); Assert.Equal(MfaState.Enrolled, await FileStore.GetMfaStateAsync(user.Id));
        Assert.Equal(1L, await Events(DrAuditEvents.ResetRefused));
        var v = new FakeVerifier(true);
        await using var dr = new DrResetService(Owner, Clock, trail, TestIdentityKeys.Instance, v);
        await FileStore.CreateSessionAsync(Guid.NewGuid(), user.Id, "tok-" + Guid.NewGuid(), SessionClient.Web, Clock.GetUtcNow().AddHours(1), Clock.GetUtcNow().AddHours(8));
        Assert.Equal("target_not_found", (await dr.ResetAsync("nobody.here", "OK", Ex)).Code);
        var ok = await dr.ResetAsync(user.Login, "OK", Ex);
        Assert.True(ok.IsOk, ok.Code); Assert.False(string.IsNullOrEmpty(ok.EnrolmentCode));
        Assert.Equal(("mfa.dr.reset", user.Id), (v.Last!.Operation, v.Last.TargetUserId!.Value));
        Assert.Equal(MfaState.EnrolmentRequired, await FileStore.GetMfaStateAsync(user.Id));
        Assert.True(await FileMfa.CheckEnrolmentCodeAsync(user.Id, ok.EnrolmentCode));
        Assert.Null(await FileMfa.FindActiveSecretAsync(user.Id, default));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {S.Table} WHERE {S.UserId} = @u AND {S.RevokedAtUtc} IS NULL", ("u", user.Id)));
        Assert.Equal(1L, await Events(DrAuditEvents.ResetExecuted));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {N.Table} WHERE {N.Code} = @c", ("c", SecurityNoticeCatalog.DisasterRecoveryUsed)));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.Detail} LIKE @p", ("p", "%" + ok.EnrolmentCode + "%")));
        Assert.Equal("target_mfa_not_resettable", (await dr.ResetAsync(user.Login, "OK", Ex)).Code);                // already EnrolmentRequired: nothing to reset
    }

    [PostgresFact]
    public async Task Dr_reset_never_touches_the_emergency_account_a_disabled_user_or_a_user_without_a_second_factor()
    {
        await PrepareAsync();
        await using var s = Svc(); var em = await Login(s);
        await using var dr = new DrResetService(Owner, Clock, AuditTrail.FromOptions(Opts("k1"), Clock), TestIdentityKeys.Instance, new FakeVerifier(true));
        Assert.Equal("target_is_emergency", (await dr.ResetAsync(em, "OK", Ex)).Code);
        var plain = await FileStore.CreateUserAsync("dr.plain", "P", Passwords.Hash(Pw), false);
        Assert.Equal("target_mfa_not_resettable", (await dr.ResetAsync(plain.Login, "OK", Ex)).Code);
        var (off, _) = await Enrolled("dr.off");
        await FileStore.SetStateAsync(null, off.Id, UserState.Disabled);
        Assert.Equal("target_not_active", (await dr.ResetAsync(off.Login, "OK", Ex)).Code);
        Assert.Equal(MfaState.Enrolled, await FileStore.GetMfaStateAsync(off.Id));
    }

    [PostgresFact]
    public async Task The_user_state_path_can_never_change_the_emergency_account_and_the_refusal_is_audited()
    {
        await PrepareAsync();
        await using var s = Svc(); var login = await Login(s); var row = (await Row(login))!;
        var (admin, _) = await EligibleAdminAsync();
        Assert.Equal(SetStateOutcome.EmergencyAccountProtected, await FileStore.SetStateAsync(admin.Id, row.Id, UserState.Active));   // what POST /api/v1/admin/users/{id}/state reaches
        Assert.Equal((short)UserState.Disabled, (await Row(login))!.State); Assert.True((await Row(login))!.TrustedEmergency(TestIdentityKeys.Instance));
        Assert.Equal(1L, await Events(EmergencyAuditEvents.Refused));
        Assert.True((await s.ActivateAsync(5, "drill", EmergencyAuthorization.Token("OK"), Ex)).IsOk);
        Assert.Equal(SetStateOutcome.EmergencyAccountProtected, await FileStore.SetStateAsync(admin.Id, row.Id, UserState.Disabled));   // even a disable bypasses the rotation and revocation of deactivate
        Assert.Equal((short)UserState.Active, (await Row(login))!.State);
        Assert.Equal(AuthService.SetStateStatus.NotFound, await new AuthService(FileStore, Passwords, AuthSettings).SetUserStateAsync(admin.Id, row.Id, UserState.Disabled));   // neutral through the service
    }

    [PostgresFact]
    public async Task The_emergency_account_is_never_a_member_and_never_receives_an_assignment_even_with_a_membership_row_and_Active()
    {
        await PrepareAsync();
        var company = await NewCompany();
        await using var s = Svc(); var login = await Login(s); var row = (await Row(login))!;
        Assert.True((await s.ActivateAsync(5, "drill", EmergencyAuthorization.Token("OK"), Ex)).IsOk);
        Assert.Equal(AccessService.FiscalApproverStatus.UserNotFound, await Access.GrantFiscalApproverUnapprovedAsync(login, company));
        await Exec($"INSERT INTO {Mem.Table} ({Mem.UserId},{Mem.CompanyId},{Mem.GrantedAtUtc}) VALUES (@u,@c,now())", ("u", row.Id), ("c", company));   // a membership written around the service
        await using var conn = new NpgsqlConnection(Owner); await conn.OpenAsync();
        Assert.False(await AccessService.IsActiveMemberAsync(conn, null, row.Id, company, default));
    }

    private async Task<(UserRecord User, byte[] Secret)> Enrolled(string login)
    {
        var user = await FileStore.CreateUserAsync(login, "D " + login, Passwords.Hash(Pw), false);
        var secret = Totp.GenerateSecret();
        var id = await FileMfa.CreatePendingAsync(user.Id, secret, null);
        Assert.True(await FileMfa.ActivatePendingAsync(user.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        return (user, secret);
    }
}
