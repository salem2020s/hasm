using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Npgsql;
using AB = Hasm.Infrastructure.SystemDatabase.SystemSchema.AdminBootstrap;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserMfa;
using Us = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using UT = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTotp;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Owner decision OQ-9, option A: the strictly limited OFFLINE-ONLY bootstrap of the SECOND identity administrator. Mandatory MFA (the operator proves the first administrator's TOTP; the new administrator must enrol), a permanent ONE-TIME marker,
/// audit evidence and no reusable bypass: only while exactly one active, enrolled administrator exists, never again after use (deleting or deactivating either administrator changes nothing), separation of duties preserved.
/// </summary>
public class SecondAdministratorBootstrapTests : ApprovalToolTestBase
{
    private const string Exec1 = "admin-tool:tester@host";
    private SecondAdministratorBootstrapService Service = null!;
    private int people;

    private async Task Setup()
    {
        await PrepareAsync();
        var trail = AuditTrail.FromOptions(Opts("k1"), Clock);
        Service = new SecondAdministratorBootstrapService(Options.BuildSystemConnectionString(admin: true), Clock, trail, TestIdentityKeys.Instance,
            new MfaVerifier(FileMfa, new MfaAttemptLimiter(FileStore, Clock), Clock));
    }

    public override async Task DisposeAsync()
    {
        if (Service is not null) await Service.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <summary>An identity administrator with an enrolled authenticator whose secret the test keeps (to produce the operator's code).</summary>
    private async Task<(UserRecord User, byte[] Secret)> EnrolledAdmin(string prefix = "first")
    {
        var login = prefix + Interlocked.Increment(ref people);
        var user = await FileStore.CreateAdministratorUnapprovedAsync(login, "Display " + login, Passwords.Hash(Pw));
        var secret = Totp.GenerateSecret();
        var id = await FileMfa.CreatePendingAsync(user.Id, secret, null);
        Assert.True(await FileMfa.ActivatePendingAsync(user.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        return (user, secret);
    }

    private async Task<UserRecord> Plain(string prefix = "plain")
    {
        var login = prefix + Interlocked.Increment(ref people);
        return await FileStore.CreateUserAsync(login, "Display " + login, Passwords.Hash(Pw), isAdministrator: false);
    }

    private string Code(byte[] secret, long offset = 0) => Totp.Compute(secret, Totp.StepFor(Clock.GetUtcNow()) + offset);
    /// <summary>V-20: the offline tool verifies against the WALL clock (window +-1 around the step T current when it runs, T never decreases). A step captured once at the top of a long test goes stale when a 30 s boundary passes. Codes are therefore computed from the wall step AT USE. Offset 0 tolerates one boundary between computing and using (T-1 contains it); offset +1 is always inside the window (T >= the step computed in, so step+1 <= T+1) and is strictly newer than any step the setup spent.</summary>
    private static string WallCode(byte[] secret, long offset = 0) => WallCode(secret, offset, out _);
    private static string WallCode(byte[] secret, long offset, out long step) { step = Totp.StepFor(DateTimeOffset.UtcNow) + offset; return Totp.Compute(secret, step); }
    private Task<long?> LastStepOf(Guid userId) => Scalar<long?>($"SELECT {UT.LastStep} FROM {UT.Table} WHERE {UT.UserId} = @u AND {UT.State} = 1", ("u", userId));
    /// <summary>
    /// V-20: the offline tool verifies codes against the WALL clock with window +-1 around the step T current when it runs. A test that spends three consecutive steps of one secret (real-1, real, real+1: the replay guard
    /// is strictly increasing and the database forbids clearing or lowering the stored step, migration 0031 user_totp guard trigger) is valid only while T stays equal to the step captured as <c>real</c>. This waits for the next 30 s step boundary when fewer than
    /// <see cref="MinSecondsLeft"/> seconds remain in the current step and the caller computes its codes AFTER it returns, so the tool calls of the test (about 10 s) fall inside one step. Residual: a test slower than the
    /// remaining step can still cross a boundary (on a very loaded host); the assertions and every consumed-code property are unchanged.
    /// </summary>
    private const int MinSecondsLeft = 22;
    private static async Task AlignToFreshStepAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var intoStep = now.ToUnixTimeMilliseconds() % (Totp.StepSeconds * 1000L);
        var left = Totp.StepSeconds * 1000L - intoStep;
        if (left < MinSecondsLeft * 1000L) await Task.Delay(TimeSpan.FromMilliseconds(left + 300));
    }
    private Task<long> Markers() => Scalar<long>($"SELECT count(*) FROM {AB.Table}");
    private Task<long> Events(short code) => Scalar<long>($"SELECT count(*) FROM {Ev.Table} WHERE {Ev.EventType} = @e", ("e", code));
    private Task<bool> IsAdmin(Guid user) => Scalar<bool>($"SELECT {Us.IsIdentityAdministrator} FROM {Us.Table} WHERE {Us.Id} = @u", ("u", user));

    private async Task AssertNothingChanged(Guid target, long refusals)
    {
        Assert.False(await IsAdmin(target));
        Assert.Equal(MfaState.None, await FileMfa.GetStateAsync(target));
        Assert.Equal((0L, 0L, refusals), (await Markers(), await Events(ApprovalAuditEvents.SecondAdministratorBootstrapped), await Events(ApprovalAuditEvents.SecondAdministratorRefused)));
    }

    [PostgresFact]
    public async Task The_bootstrap_makes_a_second_administrator_with_mandatory_mfa_a_signed_permanent_marker_and_audit_evidence()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        var target = await Plain();
        var result = await Service.BootstrapAsync(first.Login, Code(secret), target.Login, Exec1);
        Assert.True(result.IsOk, result.Cause);
        Assert.Matches("^[A-Z2-7]{16}$", result.EnrolmentCode);

        // the target is an administrator whose second factor is REQUIRED (not yet enrolled): no bypass of D-080 (4)
        Assert.True(await IsAdmin(target.Id));
        Assert.Equal(MfaState.EnrolmentRequired, await FileMfa.GetStateAsync(target.Id));
        Assert.True(await FileMfa.CheckEnrolmentCodeAsync(target.Id, result.EnrolmentCode));
        Assert.Equal(MfaState.Enrolled, await FileMfa.GetStateAsync(first.Id));                                    // the operator is unchanged
        Assert.True(await IsAdmin(first.Id));

        // the marker is signed under the audit key and any alteration is detectable
        Assert.Equal(1L, await Markers());
        await using (var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true)))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"SELECT {AB.UserId}, {AB.OperatorId}, {AB.ConsumedAtUtc}, {AB.ConsumedBy}, {AB.MacKeyId}, {AB.Mac} FROM {AB.Table}", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            var key = new FileAuditKeyRing(Opts("k1")).Find(r.GetString(4))!;
            var (u, o, at, by, mac) = (r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateTimeOffset>(2), r.GetString(3), (byte[])r.GetValue(5));
            Assert.Equal((target.Id, first.Id, Exec1), (u, o, by));
            Assert.Equal(mac, AdminBootstrapMarker.Compute(key, u, o, at, by));
            Assert.NotEqual(mac, AdminBootstrapMarker.Compute(key, Guid.NewGuid(), o, at, by));
            Assert.NotEqual(mac, AdminBootstrapMarker.Compute(key, u, Guid.NewGuid(), at, by));
            Assert.NotEqual(mac, AdminBootstrapMarker.Compute(key, u, o, at.AddSeconds(1), by));
            Assert.NotEqual(mac, AdminBootstrapMarker.Compute(key, u, o, at, "someone-else"));
        }

        // audit evidence: the consumed event (operator, target, executor), the MFA state change, no refusal; the chain verifies and no secret is in it
        Assert.Equal((1L, 0L), (await Events(ApprovalAuditEvents.SecondAdministratorBootstrapped), await Events(ApprovalAuditEvents.SecondAdministratorRefused)));
        var report = await FileVerifier().VerifyAsync(AuditStream.System);
        Assert.Equal(AuditVerdict.Verified, report.Verdict);
        var details = string.Join("|", (await Events(AuditStream.System)).Select(e => e.Detail));
        Assert.DoesNotContain(result.EnrolmentCode!, details);
        Assert.DoesNotContain(Code(secret), details);
        Assert.Contains($"operator: {first.Id:D}", details);
        Assert.Contains($"target: {target.Id:D}", details);

        // separation of duties still holds: the new administrator is NOT an approver until the authenticator is enrolled, and nobody approves their own request
        var firstActor = new ApprovalActor(first.Id, Clock.GetUtcNow());
        var secondActor = new ApprovalActor(target.Id, Clock.GetUtcNow());
        var payload = ApprovalPayload.RoleGrant(Guid.NewGuid(), PresetRoles.FiscalApproverId, (await Plain("grantee")).Id);
        var filed = await FileApprovals.RequestAsync(firstActor, ApprovalOperation.RoleGrantSensitive, payload);
        Assert.True(filed.IsOk, filed.Code);
        Assert.Equal("approver_not_eligible", (await FileApprovals.ApproveAsync(secondActor, filed.Value!.Id, null)).Code);   // EnrolmentRequired: not eligible
        Assert.Equal("self_approval", (await FileApprovals.ApproveAsync(firstActor, filed.Value.Id, null)).Code);
        var enrolSecret = Totp.GenerateSecret();
        var pending = await FileMfa.CreatePendingAsync(target.Id, enrolSecret, null);
        Assert.True(await FileMfa.ActivatePendingAsync(target.Id, pending, Totp.StepFor(Clock.GetUtcNow()) - 10, null, consumeEnrolmentCode: true));
        var approved = await FileApprovals.ApproveAsync(new ApprovalActor(target.Id, Clock.GetUtcNow()), filed.Value.Id, null);
        Assert.True(approved.IsOk, approved.Code);                                                                  // after enrolment the two different administrators complete an approval
    }

    [PostgresFact]
    public async Task The_operators_second_factor_is_mandatory_wrong_missing_replayed_or_not_enrolled_refuses_and_changes_nothing()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        var target = await Plain();
        long refusals = 0;
        foreach (var code in new string?[] { "000000", "", null, "not a code" })
        {
            var r = await Service.BootstrapAsync(first.Login, code, target.Login, Exec1);
            Assert.False(r.IsOk);
            Assert.Equal("operator_mfa_invalid", r.Cause);
            await AssertNothingChanged(target.Id, ++refusals);
        }
        // a code of the wrong person (a stranger's secret) is no proof either
        var other = Totp.GenerateSecret();
        Assert.Equal("operator_mfa_invalid", (await Service.BootstrapAsync(first.Login, Code(other), target.Login, Exec1)).Cause);
        await AssertNothingChanged(target.Id, ++refusals);

        // a password-only administrator (no enrolled authenticator, MFA state None) cannot be the operator
        var unenrolled = await FileStore.CreateAdministratorUnapprovedAsync("noauth" + Interlocked.Increment(ref people), "x", Passwords.Hash(Pw));
        Assert.Equal("operator_not_enrolled_administrator", (await Service.BootstrapAsync(unenrolled.Login, "123456", target.Login, Exec1)).Cause);
        await AssertNothingChanged(target.Id, ++refusals);
        // an operator who is no administrator and an unknown operator
        var plainOp = await Plain("notadmin");
        Assert.Equal("operator_not_enrolled_administrator", (await Service.BootstrapAsync(plainOp.Login, "123456", target.Login, Exec1)).Cause);
        Assert.Equal("operator_not_enrolled_administrator", (await Service.BootstrapAsync("nobody-here", "123456", target.Login, Exec1)).Cause);
        refusals += 2;
        await AssertNothingChanged(target.Id, refusals);
    }

    [PostgresFact]
    public async Task A_code_that_was_used_cannot_be_replayed_to_authorize_the_bootstrap()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        var target = await Plain();
        var code = Code(secret);
        Assert.True((await Service.BootstrapAsync(first.Login, code, target.Login, Exec1)).IsOk);
        // the marker is consumed: even the same (replayed) code and any new one refuse, whatever the cause reported
        var again = await Plain();
        var replay = await Service.BootstrapAsync(first.Login, code, again.Login, Exec1);
        Assert.Equal("operator_mfa_invalid", replay.Cause);                                                         // the TOTP replay guard answers first (the marker is not even consulted)
        Clock.Advance(TimeSpan.FromSeconds(120));
        Assert.Equal("marker_consumed", (await Service.BootstrapAsync(first.Login, Code(secret), again.Login, Exec1)).Cause);
        Assert.False(await IsAdmin(again.Id));
        Assert.Equal(1L, await Markers());
    }

    [PostgresFact]
    public async Task It_works_only_while_exactly_one_administrator_exists()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        var (second, _) = await EnrolledAdmin("other");                                                             // two administrators already exist: the circle does not exist, the normal approval path applies
        var target = await Plain();
        Assert.Equal("not_exactly_one_administrator", (await Service.BootstrapAsync(first.Login, Code(secret), target.Login, Exec1)).Cause);
        await AssertNothingChanged(target.Id, 1);

        // a DEACTIVATED second administrator still counts as an administrator row: deactivation never turns "two" back into "one"
        await Exec($"UPDATE {Us.Table} SET {Us.State} = 1 WHERE {Us.Id} = @u", ("u", second.Id));
        Clock.Advance(TimeSpan.FromSeconds(120));
        Assert.Equal("not_exactly_one_administrator", (await Service.BootstrapAsync(first.Login, Code(secret), target.Login, Exec1)).Cause);
        Assert.Equal(0L, await Markers());
    }

    [PostgresFact]
    public async Task The_marker_is_permanent_and_deleting_or_deactivating_either_administrator_never_re_opens_it()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        var target = await Plain();
        Assert.True((await Service.BootstrapAsync(first.Login, Code(secret), target.Login, Exec1)).IsOk);
        var third = await Plain("third");

        // the marker cannot be changed or removed by any ordinary write
        Assert.Contains("admin_bootstrap_marker_permanent", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"DELETE FROM {AB.Table}"))).MessageText);
        Assert.Contains("admin_bootstrap_marker_permanent", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {AB.Table} SET {AB.ConsumedBy} = 'x'"))).MessageText);
        // only one row can exist at all
        await using (var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true)))
        {
            await conn.OpenAsync();
            await using var dup = new NpgsqlCommand($"INSERT INTO {AB.Table} ({AB.Slot}, {AB.UserId}, {AB.OperatorId}, {AB.ConsumedAtUtc}, {AB.ConsumedBy}, {AB.MacKeyId}, {AB.Mac}) VALUES (1, @u, @o, now(), 'x', 'k1', @m)", conn);
            dup.Parameters.AddWithValue("u", third.Id); dup.Parameters.AddWithValue("o", first.Id); dup.Parameters.AddWithValue("m", new byte[32]);
            await Assert.ThrowsAsync<PostgresException>(() => dup.ExecuteNonQueryAsync());
        }

        // deactivating the new administrator, then the operator, then demoting everyone: the marker alone refuses
        Clock.Advance(TimeSpan.FromSeconds(120));
        await Exec($"UPDATE {Us.Table} SET {Us.State} = 1 WHERE {Us.Id} = @u", ("u", target.Id));
        Assert.Equal("marker_consumed", (await Service.BootstrapAsync(first.Login, Code(secret), third.Login, Exec1)).Cause);
        Clock.Advance(TimeSpan.FromSeconds(120));
        await Exec($"UPDATE {Us.Table} SET {Us.State} = 1 WHERE {Us.Id} = @u", ("u", first.Id));
        Assert.False((await Service.BootstrapAsync(first.Login, Code(secret), third.Login, Exec1)).IsOk);
        // a user can never be deleted while the marker names them (foreign keys), so the marker cannot be orphaned
        await Assert.ThrowsAsync<PostgresException>(() => Exec($"DELETE FROM {Us.Table} WHERE {Us.Id} = @u", ("u", target.Id)));
        Assert.False(await IsAdmin(third.Id));
        Assert.Equal(1L, await Markers());
        Assert.Equal(1L, await Events(ApprovalAuditEvents.SecondAdministratorBootstrapped));
    }

    [PostgresFact]
    public async Task The_target_must_be_an_existing_active_authentic_user_without_an_administrator_flag_or_a_second_factor()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        long refusals = 0;
        Assert.Equal("operator_is_target", (await Service.BootstrapAsync(first.Login, Code(secret), first.Login, Exec1)).Cause); refusals++;
        Assert.Equal("target_not_found", (await Service.BootstrapAsync(first.Login, Code(secret), "no-such-person", Exec1)).Cause); refusals++;
        Clock.Advance(TimeSpan.FromSeconds(120));
        var disabled = await Plain("disabled");
        await Exec($"UPDATE {Us.Table} SET {Us.State} = 1 WHERE {Us.Id} = @u", ("u", disabled.Id));                         // (this changes the tagged state: the row also no longer verifies, so it is not found)
        Assert.Contains((await Service.BootstrapAsync(first.Login, Code(secret), disabled.Login, Exec1)).Cause, new[] { "target_not_found", "target_not_active" }); refusals++;
        Clock.Advance(TimeSpan.FromSeconds(120));
        var enrolled = await Plain("enrolled");
        var id = await FileMfa.CreatePendingAsync(enrolled.Id, Totp.GenerateSecret(), null);
        Assert.True(await FileMfa.ActivatePendingAsync(enrolled.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        Assert.Equal("target_mfa_state_not_none", (await Service.BootstrapAsync(first.Login, Code(secret), enrolled.Login, Exec1)).Cause); refusals++;
        Clock.Advance(TimeSpan.FromSeconds(120));
        var forged = await Plain("forged");
        await Exec($"UPDATE {Us.Table} SET {Us.IsIdentityAdministrator} = true WHERE {Us.Id} = @u", ("u", forged.Id));      // a raw write without a valid tag is not a user
        Assert.Contains((await Service.BootstrapAsync(first.Login, Code(secret), forged.Login, Exec1)).Cause, new[] { "target_not_found", "not_exactly_one_administrator" }); refusals++;
        Assert.Equal((0L, refusals), (await Markers(), await Events(ApprovalAuditEvents.SecondAdministratorRefused)));
        Assert.Equal(MfaState.Enrolled, await FileMfa.GetStateAsync(enrolled.Id));                                          // an existing second factor is never touched
    }

    [PostgresFact]
    public async Task Simultaneous_attempts_with_valid_codes_have_exactly_one_winner()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        var targets = new[] { await Plain("race"), await Plain("race"), await Plain("race") };
        var codes = new[] { Code(secret, -1), Code(secret, 0), Code(secret, 1) };                                           // three different valid steps: replay protection cannot be what serializes them
        var results = await Task.WhenAll(targets.Select((t, i) => Task.Run(() => Service.BootstrapAsync(first.Login, codes[i], t.Login, Exec1))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.Equal(1L, await Markers());
        var admins = 0;
        foreach (var t in targets) if (await IsAdmin(t.Id)) admins++;
        Assert.Equal(1, admins);
        Assert.Equal(AuditVerdict.Verified, (await FileVerifier().VerifyAsync(AuditStream.System)).Verdict);
    }

    [PostgresFact]
    public async Task Truncate_is_refused_on_all_four_tables_of_the_approval_framework()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        Assert.True((await Service.BootstrapAsync(first.Login, Code(secret), (await Plain()).Login, Exec1)).IsOk);   // one row in the marker
        foreach (var table in new[] { Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Table, Hasm.Infrastructure.SystemDatabase.SystemSchema.RestoreMarker.Table,
                                      Hasm.Infrastructure.SystemDatabase.SystemSchema.CompanyBootstrap.Table, AB.Table })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Exec($"TRUNCATE {table}"));                   // as the OWNER: row triggers do not fire on TRUNCATE, the statement-level guards do
            Assert.True(ex.MessageText.Contains("permanent") || ex.MessageText.Contains("never_deleted") || ex.MessageText.Contains("append_only"), ex.MessageText);
        }
        Assert.Equal(1L, await Markers());
    }

    [PostgresFact]
    public async Task Even_with_the_guards_off_and_the_marker_and_flag_removed_the_audit_stream_refuses_a_second_use()
    {
        await Setup();
        var (first, secret) = await EnrolledAdmin();
        var target = await Plain();
        Assert.True((await Service.BootstrapAsync(first.Login, Code(secret), target.Login, Exec1)).IsOk);
        var third = await Plain("third");
        // the reviewed attack: an owner switches the guards off, empties the marker and clears the second administrator's flag
        await Exec($"ALTER TABLE {AB.Table} DISABLE TRIGGER USER; TRUNCATE {AB.Table}; ALTER TABLE {AB.Table} ENABLE TRIGGER USER; UPDATE {Us.Table} SET {Us.IsIdentityAdministrator} = false WHERE {Us.Id} = @u", ("u", target.Id));
        Assert.Equal(0L, await Markers());
        Clock.Advance(TimeSpan.FromSeconds(120));
        var again = await Service.BootstrapAsync(first.Login, Code(secret), third.Login, Exec1);
        Assert.Equal("bootstrap_event_exists", again.Cause);
        Assert.False(await IsAdmin(third.Id));
        Assert.Equal(0L, await Markers());
        // the refusal names who and whom (operator and target ids), never a code
        var refusal = (await Events(AuditStream.System)).Single(e => e.EventType == ApprovalAuditEvents.SecondAdministratorRefused);
        Assert.Equal((first.Id, third.Id), (refusal.ActorUserId, refusal.TargetUserId));
    }

    [PostgresFact]
    public async Task After_the_bootstrap_two_named_administrators_complete_a_privileged_grant_through_the_tool_and_every_proof_is_mandatory()
    {
        await Setup();
        var company = await NewCompany();
        var member = await MemberAsync(company, "importer");
        var (first, secret1) = await EnrolledAdmin();
        var second = await Plain("second");
        var boot = await Service.BootstrapAsync(first.Login, Code(secret1), second.Login, Exec1);
        Assert.True(boot.IsOk, boot.Cause);
        var secret2 = Totp.GenerateSecret();                                                                        // the new administrator enrols (what the enrolment code is for)
        var pending = await FileMfa.CreatePendingAsync(second.Id, secret2, null);
        Assert.True(await FileMfa.ActivatePendingAsync(second.Id, pending, Totp.StepFor(Clock.GetUtcNow()) - 10, null, consumeEnrolmentCode: true));
        var env = ToolEnv();

        // usage and proof: no code in the environment and no terminal, a wrong code, a plain user, an unknown person: all refused, nothing filed
        Assert.Equal(2, (await AdminTool.RunWith(Options, env, "approval-request", member.Login, company.ToString(), "--role", "import-approver", "--operator", first.Login)).Exit);
        Assert.Equal(2, (await AdminTool.RunWith(Options, env, "approval-request", member.Login, company.ToString(), "--role", "commercial-document-closer", "--operator", first.Login)).Exit);   // not a privileged role: no request
        env["HASM_OPERATOR_MFA_CODE"] = "000000";
        Assert.Equal(1, (await AdminTool.RunWith(Options, env, "approval-request", member.Login, company.ToString(), "--role", "import-approver", "--operator", first.Login)).Exit);
        env["HASM_OPERATOR_MFA_CODE"] = WallCode(secret1, 1);                                                          // secret1's last accepted step is the bootstrap's P (the start step of this test's Clock, which PrepareAsync set to wall time): wall+1 is always > P and always <= T+1
        Assert.Equal(1, (await AdminTool.RunWith(Options, env, "approval-request", member.Login, company.ToString(), "--role", "import-approver", "--operator", member.Login)).Exit);   // a plain user is no administrator
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Table}"));

        var filed = await AdminTool.RunWith(Options, env, "approval-request", member.Login, company.ToString(), "--role", "import-approver", "--operator", first.Login);
        Assert.True(filed.Exit == 0, filed.All);
        var request = Guid.Parse(System.Text.RegularExpressions.Regex.Match(filed.Out, "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}").Value);

        // not yet approved: the grant refuses; the second administrator approves; the grant then works exactly once
        Assert.Equal(9, (await AdminTool.RunWith(Options, env, "grant-import-approver", member.Login, company.ToString(), "--approval", request.ToString())).Exit);
        env["HASM_OPERATOR_MFA_CODE"] = WallCode(secret2);                                                          // secret2's last accepted step is the enrolment's P-10 and it is used once here: wall step is newer and within [T-1, T+1]
        // audit 5.2 review H-1: the approver sees the request first. approval-show is read-only and prints the logins, the role and the payload hash; approve needs the hash confirmed
        var apTable = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Table;
        var snapshotSql = $"SELECT {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Status}::bigint * 1000000 + {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Revision} FROM {apTable}";
        var snapshot0 = await Scalar<long>(snapshotSql);
        Assert.Equal(0L, snapshot0 / 1000000);                                                                    // Pending
        var auditBefore = await Scalar<long>($"SELECT count(*) FROM {Ev.Table}");
        var shown = await AdminTool.RunWith(Options, env, "approval-show", request.ToString());
        Assert.True(shown.Exit == 0, shown.All);
        Assert.Contains(member.Login, shown.Out);
        Assert.Contains(first.Login, shown.Out);
        Assert.Contains("role-grant", shown.Out);
        Assert.Equal(snapshot0, await Scalar<long>(snapshotSql));                                                  // showing changed nothing
        Assert.Equal(auditBefore, await Scalar<long>($"SELECT count(*) FROM {Ev.Table}"));
        var hash = System.Text.RegularExpressions.Regex.Match(shown.Out, "Payload SHA-256:\\s+([0-9a-f]{64})").Groups[1].Value;
        Assert.Equal(64, hash.Length);
        var wrong = (hash[0] == 'a' ? "b" : "a") + hash[1..];
        Assert.Equal(2, (await AdminTool.RunWith(Options, env, "approval-approve", request.ToString(), "--operator", second.Login)).Exit);                                  // non-interactive without the hash: refused
        Assert.Equal(9, (await AdminTool.RunWith(Options, env, "approval-approve", request.ToString(), "--operator", second.Login, "--confirm-hash", wrong)).Exit);      // mismatch: refused
        Assert.Equal(9, (await AdminTool.RunWith(Options, env, "approval-approve", request.ToString(), "--operator", second.Login, "--confirm-hash", hash[..15])).Exit); // prefix too short: refused
        Assert.Equal(snapshot0, await Scalar<long>(snapshotSql));                                                  // none of the refusals approved anything
        var approved = await AdminTool.RunWith(Options, env, "approval-approve", request.ToString(), "--operator", second.Login, "--confirm-hash", hash[..16].ToUpperInvariant());
        Assert.True(approved.Exit == 0, approved.All);
        Assert.Contains(hash, approved.Out);
        var granted = await AdminTool.RunWith(Options, env, "grant-import-approver", member.Login, company.ToString(), "--approval", request.ToString());
        Assert.True(granted.Exit == 0, granted.All);
        Assert.Equal(1L, await RoleCount(member.Id, company, PresetRoles.ImportApproverId));
        Assert.Equal(AuditVerdict.Verified, (await FileVerifier().VerifyAsync(AuditStream.System)).Verdict);
    }

    [PostgresFact]
    public async Task Approval_show_lists_every_privileged_permission_of_a_large_role_request_and_names_the_people()
    {
        await Setup();
        var company = await NewCompany();
        var executor = await MemberAsync(company, "executor");
        var (first, secret1) = await EnrolledAdmin();
        var env = ToolEnv();
        env["HASM_OPERATOR_MFA_CODE"] = Totp.Compute(secret1, Totp.StepFor(DateTimeOffset.UtcNow));
        var all = PermissionCatalog.Default.All.Select(x => x.Code).ToList();
        var privileged = AccessChangeApprovals.PrivilegedOf(all);
        Assert.True(privileged.Count > 50);
        var filed = await AdminTool.RunWith(Options, env, "approval-request-access", "role-create", company.ToString(), "--executor", executor.Login, "--name", new string('n', AccessService.MaxRoleNameLength), "--permissions", string.Join(",", all), "--operator", first.Login);
        Assert.True(filed.Exit == 0, filed.All);
        var request = Guid.Parse(System.Text.RegularExpressions.Regex.Match(filed.Out, "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}").Value);
        var shown = await AdminTool.RunWith(Options, env, "approval-show", request.ToString());
        Assert.True(shown.Exit == 0, shown.All);
        foreach (var code in privileged) Assert.Contains("  - " + code + "\n", shown.Out.Replace("\r\n", "\n"));   // every privileged permission, listed in full
        Assert.Contains(executor.Login, shown.Out);
        Assert.Contains(first.Login, shown.Out);
        Assert.Contains("role-create", shown.Out);
        Assert.DoesNotContain("NO list", shown.Out);
    }

    private async Task<(UserRecord First, byte[] Secret1, UserRecord Second, byte[] Secret2, Guid Company, UserRecord Executor)> TwoAdministratorsAsync()
    {
        await Setup();
        var company = await NewCompany();
        var executor = await MemberAsync(company, "executor");
        var (first, secret1) = await EnrolledAdmin();
        var second = await Plain("second");
        Assert.True((await Service.BootstrapAsync(first.Login, Code(secret1), second.Login, Exec1)).IsOk);
        var secret2 = Totp.GenerateSecret();
        var pending = await FileMfa.CreatePendingAsync(second.Id, secret2, null);
        Assert.True(await FileMfa.ActivatePendingAsync(second.Id, pending, Totp.StepFor(Clock.GetUtcNow()) - 10, null, consumeEnrolmentCode: true));
        return (first, secret1, second, secret2, company, executor);
    }

    private static string HashOf(string shownOut) => System.Text.RegularExpressions.Regex.Match(shownOut, "Payload SHA-256:\\s+([0-9a-f]{64})").Groups[1].Value;

    [PostgresFact]
    public async Task Approve_refuses_before_the_second_factor_and_refuses_self_approval_bad_rows_and_closed_requests_through_the_tool()
    {
        var (first, secret1, second, secret2, company, executor) = await TwoAdministratorsAsync();
        var other = await MemberAsync(company, "other");
        var env = ToolEnv();                                                                                        // no HASM_OPERATOR_MFA_CODE in this environment
        var auth = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Table;
        await AlignToFreshStepAsync();                                                                              // V-20: three consecutive steps of secret2 below need the tool's step T unchanged for the whole sequence
        env["HASM_OPERATOR_MFA_CODE"] = WallCode(secret1, 1);          // secret1: last spent step is the bootstrap's P; wall+1 > P and <= T+1
        var a = await AdminTool.RunWith(Options, env, "approval-request-access", "membership", company.ToString(), "--executor", executor.Login, "--user", other.Login, "--operator", first.Login);
        Assert.True(a.Exit == 0, a.All);
        var idA = Guid.Parse(System.Text.RegularExpressions.Regex.Match(a.Out, "Approval request ([0-9a-f-]{36})").Groups[1].Value);
        env["HASM_OPERATOR_MFA_CODE"] = WallCode(secret2, -1, out var filingStep);          // secret2 spends three strictly increasing steps (the database forbids lowering or clearing the stored step, migration 0031): T-1, T, T+1 with T fixed by the align above; last spent step is the enrolment P-10
        var b = await AdminTool.RunWith(Options, env, "approval-request-access", "membership", company.ToString(), "--executor", executor.Login, "--user", first.Login, "--operator", second.Login);
        Assert.True(b.Exit == 0, b.All);
        var idB = Guid.Parse(System.Text.RegularExpressions.Regex.Match(b.Out, "Approval request ([0-9a-f-]{36})").Groups[1].Value);
        var hashA = HashOf((await AdminTool.RunWith(Options, env, "approval-show", idA.ToString())).Out);
        var hashB = HashOf((await AdminTool.RunWith(Options, env, "approval-show", idB.ToString())).Out);
        var statusSql = $"SELECT {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Status} FROM {auth} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Id} = @i";

        // the refusals about the hash come BEFORE the second factor: no code in the environment, yet the wrong hash is a mismatch (9), not a usage error about the missing code (2)
        env.Remove("HASM_OPERATOR_MFA_CODE");
        var wrongHash = (hashA[0] == 'a' ? "b" : "a") + hashA[1..];
        Assert.Equal(9, (await AdminTool.RunWith(Options, env, "approval-approve", idA.ToString(), "--operator", second.Login, "--confirm-hash", wrongHash)).Exit);
        var needsCode = await AdminTool.RunWith(Options, env, "approval-approve", idA.ToString(), "--operator", second.Login, "--confirm-hash", hashA);   // right hash: only now is the code asked for
        Assert.Equal(2, needsCode.Exit);
        Assert.Contains("HASM_OPERATOR_MFA_CODE", needsCode.All);
        Assert.Equal((short)0, await Scalar<short>(statusSql, ("i", idA)));

        // self-approval through the tool: the requester (second) with the correct hash and a valid code is refused by the framework
        // the filing consumed exactly its wall step (proven, not assumed); the rewind below is setup only (this test is not about replay) so a second wall-step code of secret2 is usable without needing three consecutive steps in one window
        Assert.Equal(filingStep, await LastStepOf(second.Id));
        env["HASM_OPERATOR_MFA_CODE"] = WallCode(secret2, 0, out var selfStep);
        var self = await AdminTool.RunWith(Options, env, "approval-approve", idB.ToString(), "--operator", second.Login, "--confirm-hash", hashB);
        Assert.Equal(9, self.Exit);
        Assert.Contains("self_approval", self.All);
        Assert.Equal(selfStep, await LastStepOf(second.Id));                                                         // the refused self-approval DID consume exactly its code's step (the proof is taken before the framework refuses)
        Assert.Equal((short)0, await Scalar<short>(statusSql, ("i", idB)));

        // an integrity-failed row (payload altered behind the service's back): shown as failed (exit 1) and refused (exit 9) BEFORE any code is asked for
        await Exec($"ALTER TABLE {auth} DISABLE TRIGGER USER; UPDATE {auth} SET {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Payload} = {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Payload} || ' ' WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval.Id} = @i; ALTER TABLE {auth} ENABLE TRIGGER USER", ("i", idB));
        env.Remove("HASM_OPERATOR_MFA_CODE");
        var broken = await AdminTool.RunWith(Options, env, "approval-show", idB.ToString());
        Assert.Equal(1, broken.Exit);
        Assert.Contains("INTEGRITY CHECK FAILED", broken.Out);
        var brokenApprove = await AdminTool.RunWith(Options, env, "approval-approve", idB.ToString(), "--operator", second.Login, "--confirm-hash", hashB);
        Assert.Equal(9, brokenApprove.Exit);
        Assert.Contains("approval_integrity_failed", brokenApprove.All);
        Assert.Equal((short)0, await Scalar<short>(statusSql, ("i", idB)));

        // a proper approval works with a code that was not consumed by the earlier refusals (the integrity and hash refusals ask for none; the self-approval spent one, rewound as setup above); then the request is not Pending any more
        Assert.Equal(selfStep, await LastStepOf(second.Id));                                                         // nothing since the self-approval consumed a code
        env["HASM_OPERATOR_MFA_CODE"] = WallCode(secret2, 1);
        var ok = await AdminTool.RunWith(Options, env, "approval-approve", idA.ToString(), "--operator", second.Login, "--confirm-hash", hashA);
        Assert.True(ok.Exit == 0, ok.All);
        Assert.Equal((short)1, await Scalar<short>(statusSql, ("i", idA)));
        var again = await AdminTool.RunWith(Options, env, "approval-approve", idA.ToString(), "--operator", second.Login, "--confirm-hash", hashA);
        Assert.Equal(9, again.Exit);
        Assert.Contains("approval_not_pending", again.All);
    }

    [PostgresFact]
    public async Task Approval_show_of_an_MFA_policy_downgrade_names_the_covered_roles_and_flags_an_unknown_role_id()
    {
        var (first, secret1, _, _, company, executor) = await TwoAdministratorsAsync();
        var env = ToolEnv();
        var unknownRole = Guid.NewGuid();
        env["HASM_OPERATOR_MFA_CODE"] = WallCode(secret1, 1);                                                      // secret1's last spent step is the bootstrap's P; wall+1 > P and <= T+1
        var filed = await AdminTool.RunWith(Options, env, "approval-request-access", "mfa-policy-downgrade", company.ToString(), "--executor", executor.Login, "--policy", "roles", "--from-revision", "1", "--roles", $"{PresetRoles.CompanyAdministratorId},{unknownRole}", "--operator", first.Login);
        Assert.True(filed.Exit == 0, filed.All);
        var id = System.Text.RegularExpressions.Regex.Match(filed.Out, "Approval request ([0-9a-f-]{36})").Groups[1].Value;
        var shown = await AdminTool.RunWith(Options, env, "approval-show", id);
        Assert.True(shown.Exit == 0, shown.All);
        Assert.Contains("MFA policy BEFORE:", shown.Out);
        Assert.Contains("MFA policy AFTER:  roles (2 covered role(s))", shown.Out);
        Assert.Contains($"covered after:  (UNKNOWN role id: no such role in this company) [{unknownRole}]", shown.Out);   // not hidden: an id that names no role is flagged
        Assert.Contains($"[{PresetRoles.CompanyAdministratorId}]", shown.Out);                                         // the covered roles are listed by id (and by name when the role exists)
    }

    [PostgresFact]
    public async Task The_administrative_tool_runs_it_once_with_the_operators_code_from_the_environment_and_never_again()
    {
        var company = await PrepareAsync();
        var (first, secret) = await EnrolledAdmin();
        var target = await Plain();
        var env = ToolEnv();

        Assert.Equal(2, (await AdminTool.RunWith(Options, env, "bootstrap-second-admin", target.Login)).Exit);                           // usage: no operator
        Assert.Equal(2, (await AdminTool.RunWith(Options, env, "bootstrap-second-admin", target.Login, "--operator")).Exit);
        Assert.Equal(2, (await AdminTool.RunWith(Options, env, "bootstrap-second-admin", target.Login, "--operator", first.Login, Code(secret))).Exit);   // a code is never an argument
        var noCode = await AdminTool.RunWith(Options, env, "bootstrap-second-admin", target.Login, "--operator", first.Login);
        Assert.Equal(2, noCode.Exit);
        Assert.Contains("HASM_BOOTSTRAP_OPERATOR_MFA_CODE", noCode.Err);

        env["HASM_BOOTSTRAP_OPERATOR_MFA_CODE"] = "000000";
        var wrong = await AdminTool.RunWith(Options, env, "bootstrap-second-admin", target.Login, "--operator", first.Login);
        Assert.Equal(1, wrong.Exit);
        Assert.Contains("operator_mfa_invalid", wrong.Err);
        Assert.False(await IsAdmin(target.Id));

        env["HASM_BOOTSTRAP_OPERATOR_MFA_CODE"] = Totp.Compute(secret, Totp.StepFor(DateTimeOffset.UtcNow));
        var ok = await AdminTool.RunWith(Options, env, "bootstrap-second-admin", target.Login, "--operator", first.Login);
        Assert.True(ok.Exit == 0, ok.All);
        Assert.Contains("One-time enrolment code", ok.Out);
        Assert.Contains("permanently consumed", ok.Out);
        Assert.True(await IsAdmin(target.Id));
        Assert.Equal(MfaState.EnrolmentRequired, await FileMfa.GetStateAsync(target.Id));

        var third = await Plain("third");
        env["HASM_BOOTSTRAP_OPERATOR_MFA_CODE"] = Totp.Compute(secret, Totp.StepFor(DateTimeOffset.UtcNow) + 1);        // a NEW valid code (the earlier one is spent): the refusal is the permanent marker, not the replay guard
        var repeat = await AdminTool.RunWith(Options, env, "bootstrap-second-admin", third.Login, "--operator", first.Login);
        Assert.Equal(9, repeat.Exit);
        Assert.Contains("marker_consumed", repeat.Err);
        Assert.False(await IsAdmin(third.Id));
        Assert.Equal((1L, 2L), (await Events(ApprovalAuditEvents.SecondAdministratorBootstrapped), await Events(ApprovalAuditEvents.SecondAdministratorRefused)));
        Assert.Equal(AuditVerdict.Verified, (await FileVerifier().VerifyAsync(AuditStream.System)).Verdict);
        Assert.DoesNotContain(env["HASM_BOOTSTRAP_OPERATOR_MFA_CODE"]!, wrong.All + repeat.All + ok.All);
    }
}
