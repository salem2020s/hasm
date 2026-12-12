using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.Approval;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using E = Hasm.Infrastructure.SystemDatabase.SystemSchema.RestoreMarker;
using Ra = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 4.1 slice S4 (docs/PHASE-4.1-S4-PLAN.md) against a real disposable PostgreSQL system database (system migration 0045): the rules of the ONE approval service (self-approval, target, MFA freshness, emergency, eligibility, payload binding,
/// single use under concurrency, expiry, no re-decision, retry after a failed execution), the MAC (every column, key rotation, removed key), the restore epoch, the table guards, the consumers (offline grants, administrator re-activation, user creation)
/// and the fail-closed first grant.
/// </summary>
public class ApprovalFrameworkTests : AccessTestBase
{
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private ApprovalService Approvals = null!;
    private MfaStore Mfa = null!;
    private string Conn = null!;
    private int logins;

    private async Task Setup()
    {
        await StartAccess();
        Conn = Options.BuildSystemConnectionString(admin: true);
        Mfa = new MfaStore(Conn, Clock, Audit, new TotpSecretProtector(ring), keys: TestIdentityKeys.Instance);
        Approvals = new ApprovalService(Conn, Clock, Audit, AuditKeys, SessionKeys);
    }

    public override async Task DisposeAsync()
    {
        if (Approvals is not null) await Approvals.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <summary>An identity administrator with an enrolled authenticator and a session proof from now: what the framework accepts as a requester or approver.</summary>
    private async Task<(UserRecord User, ApprovalActor Actor)> Eligible(string? prefix = null)
    {
        var user = await NewUser((prefix ?? "adm") + Interlocked.Increment(ref logins), admin: true);
        var id = await Mfa.CreatePendingAsync(user.Id, Totp.GenerateSecret(), null);
        Assert.True(await Mfa.ActivatePendingAsync(user.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        return (user, new ApprovalActor(user.Id, Clock.GetUtcNow()));
    }

    private static ApprovalPayload Grant(Guid user, Guid? company = null, Guid? role = null) => ApprovalPayload.RoleGrant(company ?? Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001"), role ?? PresetRoles.FiscalApproverId, user);

    private static T Ok<T>(ApprovalResult<T> r) { Assert.True(r.IsOk, "expected Ok but was " + r.Code); return r.Value!; }
    private static void Refused<T>(ApprovalResult<T> r, string code) { Assert.False(r.IsOk); Assert.Equal(code, r.Code); }

    /// <summary>A request of a target person (a plain user), filed by <paramref name="requester"/>.</summary>
    private async Task<ApprovalRequestView> Request(ApprovalActor requester, Guid target) => Ok(await Approvals.RequestAsync(requester, ApprovalOperation.RoleGrantSensitive, Grant(target)));

    private async Task<ApprovalRequestView> Approved(Guid target)
    {
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var r = await Request(req, target);
        return Ok(await Approvals.ApproveAsync(app, r.Id, null));
    }

    [PostgresFact]
    public async Task Approving_with_a_confirmed_hash_refuses_a_different_hash_under_the_row_lock_and_changes_nothing()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewUser("tgt" + Interlocked.Increment(ref logins))).Id;
        var r = await Request(req, target);
        var wrong = (byte[])r.PayloadHash.Clone(); wrong[0] ^= 0xFF;
        Refused(await Approvals.ApproveConfirmedAsync(app, r.Id, null, wrong), "confirmed_hash_mismatch");
        Refused(await Approvals.ApproveConfirmedAsync(app, r.Id, null, []), "confirmed_hash_mismatch");
        Assert.Equal((short)ApprovalStatus.Pending, await StatusOf(r.Id));
        Assert.Equal(ApprovalStatus.Approved, Ok(await Approvals.ApproveConfirmedAsync(app, r.Id, null, r.PayloadHash)).Status);
    }

    private async Task<ApprovalResult<AuditReceipt>> Claim(Guid id, ApprovalPayload payload, ApprovalOperation op = ApprovalOperation.RoleGrantSensitive, bool commit = true)
    {
        await using var conn = new NpgsqlConnection(Conn);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var r = await Approvals.ClaimAsync(conn, tx, new ApprovalClaim(Approvals, id, "admin-tool:tester@host"), op, payload);
        if (r.IsOk && commit) await Audit.CommitAsync(tx, r.Value!); else await tx.RollbackAsync();
        return r;
    }

    private Task<short> StatusOf(Guid id) => Scalar<short>($"SELECT {A.Status} FROM {A.Table} WHERE {A.Id} = @i", ("i", id));
    private Task<long> Events(short code) => Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", code));

    // ------------------------------------------------------------------ rules

    [PostgresFact]
    public async Task A_request_is_filed_signed_audited_and_carries_the_current_epoch()
    {
        await Setup();
        var (_, requester) = await Eligible();
        var target = (await NewPerson()).Id;
        var view = await Request(requester, target);
        Assert.Equal((ApprovalStatus.Pending, 0, 0L, Guid.Empty, true), (view.Status, view.Revision, view.RestoreEpoch, view.RestoreEpochId, view.IntegrityOk));
        Assert.Equal(view.RequestedAtUtc.AddHours(72), view.ExpiresAtUtc);
        Assert.Equal(view.RequestedAtUtc, view.NotBeforeUtc);
        Assert.Equal("k1", view.MacKeyId);
        Assert.Equal(1L, await Events(ApprovalAuditEvents.Requested));
        var read = await Approvals.GetAsync(view.Id);
        Assert.True(read!.IntegrityOk);
        Assert.Null(await Approvals.GetAsync(Guid.NewGuid()));
    }

    [PostgresFact]
    public async Task Only_an_eligible_administrator_with_a_fresh_second_factor_may_request_or_approve()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var payload = Grant(target);
        var plain = await NewPerson("plain");                                                                    // not an administrator
        Refused(await Approvals.RequestAsync(new ApprovalActor(plain.Id, Clock.GetUtcNow()), ApprovalOperation.RoleGrantSensitive, payload), "approver_not_eligible");
        var noMfa = await NewUser("nomfa", admin: true);                                                         // administrator, MFA state None: the framework fails closed (stricter than the S3a gate)
        Refused(await Approvals.RequestAsync(new ApprovalActor(noMfa.Id, Clock.GetUtcNow()), ApprovalOperation.RoleGrantSensitive, payload), "approver_not_eligible");
        Refused(await Approvals.RequestAsync(req with { IsEmergency = true }, ApprovalOperation.RoleGrantSensitive, payload), "emergency_account_refused");
        Refused(await Approvals.RequestAsync(req with { MfaVerifiedAtUtc = null }, ApprovalOperation.RoleGrantSensitive, payload), "mfa_not_fresh");
        Refused(await Approvals.RequestAsync(req with { MfaVerifiedAtUtc = Clock.GetUtcNow().AddMinutes(-16) }, ApprovalOperation.RoleGrantSensitive, payload), "mfa_not_fresh");
        Refused(await Approvals.RequestAsync(req with { MfaVerifiedAtUtc = Clock.GetUtcNow().AddMinutes(5) }, ApprovalOperation.RoleGrantSensitive, payload), "mfa_not_fresh");   // a proof from the future (clock skew) is not fresh
        Refused(await Approvals.RequestAsync(req, (ApprovalOperation)99, payload), "unknown_operation");
        var r = await Request(req, target);
        Refused(await Approvals.ApproveAsync(app with { IsEmergency = true }, r.Id, null), "emergency_account_refused");
        Refused(await Approvals.ApproveAsync(new ApprovalActor(plain.Id, Clock.GetUtcNow()), r.Id, null), "approver_not_eligible");
        Refused(await Approvals.ApproveAsync(app with { MfaVerifiedAtUtc = Clock.GetUtcNow().AddMinutes(-20) }, r.Id, null), "mfa_not_fresh");
        Refused(await Approvals.ApproveAsync(app, Guid.NewGuid(), null), "approval_not_found");
        Assert.Equal((short)ApprovalStatus.Pending, await StatusOf(r.Id));                                       // every refusal left the request untouched
        await Exec($"UPDATE {U.Table} SET {U.State} = 1 WHERE {U.Id} = @u", ("u", app.UserId));         // a disabled administrator is no longer eligible
        Refused(await Approvals.ApproveAsync(app, r.Id, null), "approver_not_eligible");
    }

    [PostgresFact]
    public async Task Self_approval_and_approving_a_grant_to_oneself_are_refused()
    {
        await Setup();
        var (reqUser, req) = await Eligible("req");
        var (appUser, app) = await Eligible("app");
        var own = await Request(req, reqUser.Id);
        Refused(await Approvals.ApproveAsync(req, own.Id, null), "self_approval");                                // approver = requester
        Refused(await Approvals.RejectAsync(req, own.Id), "self_approval");                                       // a requester withdraws by cancelling
        var forApprover = await Request(req, appUser.Id);                                                         // the grant is FOR the would-be approver
        Refused(await Approvals.ApproveAsync(app, forApprover.Id, null), "approver_is_target");
        Assert.Equal((short)ApprovalStatus.Pending, await StatusOf(forApprover.Id));
        Ok(await Approvals.CancelAsync(req, own.Id));                                                             // the requester may cancel own request
        Assert.Equal((short)ApprovalStatus.Cancelled, await StatusOf(own.Id));
        // the database refuses the same thing by itself (a raw write cannot make a requester the approver)
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {A.Table} SET {A.Status} = 1, {A.ApprovedBy} = {A.RequestedBy}, {A.ApprovedAtUtc} = now(), {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = @i", ("i", forApprover.Id)));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    [PostgresFact]
    public async Task An_approval_is_a_decision_once_and_a_decided_request_cannot_be_decided_again()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, a1) = await Eligible("app");
        var (_, a2) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var r = await Request(req, target);
        var approved = Ok(await Approvals.ApproveAsync(a1, r.Id, "  checked by phone  "));
        Assert.Equal((ApprovalStatus.Approved, a1.UserId, 1, "checked by phone", true), (approved.Status, approved.ApprovedBy, approved.Revision, approved.Evidence, approved.IntegrityOk));
        Assert.Equal(1L, await Events(ApprovalAuditEvents.Approved));
        Refused(await Approvals.ApproveAsync(a2, r.Id, null), "not_pending");                                     // no second approval
        Refused(await Approvals.RejectAsync(a2, r.Id), "not_pending");                                            // no reject after approve (cancel is the way back)
        Ok(await Approvals.CancelAsync(a2, r.Id));                                                                // any eligible administrator may cancel an approved request
        var cancelled = (await Approvals.GetAsync(r.Id))!;
        Assert.Equal((ApprovalStatus.Cancelled, a1.UserId, a2.UserId, true), (cancelled.Status, cancelled.ApprovedBy, cancelled.ClosedBy, cancelled.IntegrityOk));   // the approver stays on the record
        Refused(await Approvals.ApproveAsync(a1, r.Id, null), "not_open");
        Refused(await Approvals.CancelAsync(a1, r.Id), "not_open");
        var other = await Request(req, target);
        Ok(await Approvals.RejectAsync(a1, other.Id));
        Refused(await Approvals.ApproveAsync(a2, other.Id, null), "not_open");
        Assert.Equal((short)ApprovalStatus.Rejected, await StatusOf(other.Id));
        Assert.Equal((1L, 1L), (await Events(ApprovalAuditEvents.Rejected), await Events(ApprovalAuditEvents.Cancelled)));
    }

    [PostgresFact]
    public async Task Evidence_is_entered_by_the_approver_bounded_and_required_where_the_operation_says_so()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var recovery = Ok(await Approvals.RequestAsync(req, ApprovalOperation.MfaRecovery, ApprovalPayload.Custom("{\"kind\":\"mfa-recovery\"}", target.ToString("D"))));
        Refused(await Approvals.ApproveAsync(app, recovery.Id, null), "evidence_required");
        Refused(await Approvals.ApproveAsync(app, recovery.Id, "   "), "evidence_required");
        Refused(await Approvals.ApproveAsync(app, recovery.Id, new string('x', 2001)), "invalid_evidence");
        Refused(await Approvals.ApproveAsync(app, recovery.Id, "bad\u0000text"), "invalid_evidence");
        var done = Ok(await Approvals.ApproveAsync(app, recovery.Id, "callback to the number registered before the request, ref 4411"));
        Assert.Equal("callback to the number registered before the request, ref 4411", done.Evidence);
        Assert.Equal(done.ApprovedAtUtc!.Value.AddHours(4), done.NotBeforeUtc);                                    // the cooling-off starts at approval
        var detail = await Scalar<string>($"SELECT {AE.Detail} FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", ApprovalAuditEvents.Approved));
        Assert.DoesNotContain("callback", detail);                                                                 // the audit event never carries the evidence text
    }

    [PostgresFact]
    public async Task A_request_expires_after_its_lifetime_and_the_sweep_closes_every_stale_one()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var t1 = (await NewPerson()).Id; var t2 = (await NewPerson()).Id; var t3 = (await NewPerson()).Id;
        var late = await Request(req, t1);
        var approved = Ok(await Approvals.ApproveAsync(app, (await Request(req, t2)).Id, null));
        var fresh = await Request(req, t3);
        Clock.Advance(TimeSpan.FromHours(71));
        var survivor = await Request(req with { MfaVerifiedAtUtc = Clock.GetUtcNow() }, t3);                          // filed late (fresh proof): still alive when the others die
        Clock.Advance(TimeSpan.FromHours(2));
        var (_, app2) = await Eligible("app");
        Refused(await Approvals.ApproveAsync(app2, late.Id, null), "expired");                                     // noticed lazily: closed and audited
        Assert.Equal((short)ApprovalStatus.Expired, await StatusOf(late.Id));
        Refused(await Claim(approved.Id, Grant(t2)), "expired");
        Assert.Equal(2, await Approvals.ExpireStaleAsync());                                                       // the approved one and the second pending one
        Assert.Equal((short)ApprovalStatus.Expired, await StatusOf(approved.Id));
        Assert.Equal((short)ApprovalStatus.Expired, await StatusOf(fresh.Id));
        Assert.Equal((short)ApprovalStatus.Pending, await StatusOf(survivor.Id));
        Assert.Equal(3L, await Events(ApprovalAuditEvents.Expired));
        Assert.Equal(0, await Approvals.ExpireStaleAsync());
    }

    // ------------------------------------------------------------------ single use

    [PostgresFact]
    public async Task Claiming_consumes_the_request_once_bound_to_its_payload_operation_and_state()
    {
        await Setup();
        var target = (await NewPerson()).Id;
        var approved = await Approved(target);
        Refused(await Claim(approved.Id, Grant(target, role: PresetRoles.JournalApproverId)), "payload_mismatch");                       // another role than the approved one
        Refused(await Claim(approved.Id, Grant(target, company: Guid.NewGuid())), "payload_mismatch");                                    // another company
        Refused(await Claim(approved.Id, Grant((await NewPerson()).Id)), "payload_mismatch");                                             // another person
        Refused(await Claim(approved.Id, Grant(target), ApprovalOperation.MfaRecovery), "operation_mismatch");
        Refused(await Claim(Guid.NewGuid(), Grant(target)), "approval_not_found");
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(approved.Id));                                                        // refusals consume nothing
        var done = await Claim(approved.Id, Grant(target));
        Assert.True(done.IsOk);
        var executed = (await Approvals.GetAsync(approved.Id))!;
        Assert.Equal((ApprovalStatus.Executed, "admin-tool:tester@host", 2, true), (executed.Status, executed.ExecutedBy, executed.Revision, executed.IntegrityOk));
        Assert.Equal(1L, await Events(ApprovalAuditEvents.Executed));
        Refused(await Claim(approved.Id, Grant(target)), "already_executed");                                                             // single use
        Refused(await Approvals.CancelAsync((await Eligible("late")).Actor, approved.Id), "not_open");                                    // an executed request is final
        // a request that was never approved cannot be claimed; an operation with no consumer cannot either
        var (_, req) = await Eligible("req");
        var pending = await Request(req, target);
        Refused(await Claim(pending.Id, Grant(target)), "not_approved");
        var (_, app) = await Eligible("app");
        var unwired = Ok(await Approvals.RequestAsync(req, ApprovalOperation.RestoreExecute, ApprovalPayload.Custom("{\"kind\":\"restore\"}", null)));
        Ok(await Approvals.ApproveAsync(app, unwired.Id, null));
        Refused(await Claim(unwired.Id, ApprovalPayload.Custom("{\"kind\":\"restore\"}", null), ApprovalOperation.RestoreExecute), "operation_not_wired");
    }

    [PostgresFact]
    public async Task A_hash_supplied_by_the_caller_is_never_trusted_on_filing_or_on_claiming()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var real = Grant(target);
        var forgedOnFiling = new ApprovalPayload(real.Json, new byte[32], real.TargetRef);                         // a wrong hash on filing is replaced by the hash of the text
        var filed = Ok(await Approvals.RequestAsync(req, ApprovalOperation.RoleGrantSensitive, forgedOnFiling));
        Assert.Equal(real.Hash, filed.PayloadHash);
        Assert.True(filed.IntegrityOk);
        Ok(await Approvals.ApproveAsync(app, filed.Id, null));
        var other = Grant((await NewPerson()).Id, role: PresetRoles.CompanyAdministratorId);
        Refused(await Claim(filed.Id, new ApprovalPayload(other.Json, real.Hash, real.TargetRef)), "payload_mismatch");   // another text under the approved hash
        Assert.True((await Claim(filed.Id, real)).IsOk);
    }

    [PostgresFact]
    public async Task A_failed_execution_leaves_the_request_approved_and_retryable_until_it_expires()
    {
        await Setup();
        var target = (await NewPerson()).Id;
        var approved = await Approved(target);
        var rolledBack = await Claim(approved.Id, Grant(target), commit: false);                                   // the operation failed after the claim: the caller rolls back
        Assert.True(rolledBack.IsOk);
        var view = (await Approvals.GetAsync(approved.Id))!;
        Assert.Equal((ApprovalStatus.Approved, 1, true), (view.Status, view.Revision, view.IntegrityOk));          // never half applied
        Assert.Equal(0L, await Events(ApprovalAuditEvents.Executed));
        Assert.True((await Claim(approved.Id, Grant(target))).IsOk);                                               // the retry succeeds
    }

    [PostgresFact]
    public async Task Sixteen_concurrent_executions_of_one_approval_exactly_one_wins()
    {
        await Setup();
        var target = (await NewPerson()).Id;
        var approved = await Approved(target);
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => Claim(approved.Id, Grant(target)))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.Equal(15, results.Count(r => r.Code == "already_executed"));
        Assert.Equal(1L, await Events(ApprovalAuditEvents.Executed));
        Assert.Equal(2, (await Approvals.GetAsync(approved.Id))!.Revision);
    }

    [PostgresFact]
    public async Task Approving_and_cancelling_at_the_same_time_leaves_exactly_one_decision()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        for (var round = 0; round < 5; round++)
        {
            var r = await Request(req, target);
            var results = await Task.WhenAll(Task.Run(() => Approvals.ApproveAsync(app, r.Id, null)), Task.Run(() => Approvals.CancelAsync(req, r.Id)));
            var view = (await Approvals.GetAsync(r.Id))!;
            Assert.True(view.IntegrityOk);
            Assert.Contains(view.Status, new[] { ApprovalStatus.Approved, ApprovalStatus.Cancelled });
            Assert.True(results.Count(x => x.IsOk) >= 1);
        }
    }

    [PostgresFact]
    public async Task An_approver_who_is_no_longer_eligible_at_execution_time_voids_the_approval()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (appUser, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var r = Ok(await Approvals.ApproveAsync(app, (await Request(req, target)).Id, null));
        await Exec($"UPDATE {U.Table} SET {U.State} = 1 WHERE {U.Id} = @u", ("u", appUser.Id));                    // the approver was disabled after approving
        Refused(await Claim(r.Id, Grant(target)), "approver_no_longer_eligible");
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(r.Id));
    }

    // ------------------------------------------------------------------ the MAC

    public static IEnumerable<object[]> TamperedColumns() =>
    [
        ["operation", $"{A.Operation} = 3", "approval_integrity_failed"], ["target_ref", $"{A.TargetRef} = 'someone-else'", "approval_integrity_failed"],
        ["payload", $"{A.Payload} = '{{\"kind\":\"other\"}}'", "approval_payload_hash_mismatch"], ["payload_hash", $"{A.PayloadHash} = decode(repeat('ab', 32), 'hex')", "approval_payload_hash_mismatch"],
        ["requested_by", $"{A.RequestedBy} = (SELECT {U.Id} FROM {SystemDatabaseUser} WHERE {U.Id} <> {A.RequestedBy} AND {U.Id} <> {A.ApprovedBy} LIMIT 1)", "approval_integrity_failed"],
        ["requested_at", $"{A.RequestedAtUtc} = {A.RequestedAtUtc} - interval '1 second'", "approval_integrity_failed"], ["expires_at", $"{A.ExpiresAtUtc} = {A.ExpiresAtUtc} + interval '30 days'", "approval_integrity_failed"],
        ["not_before", $"{A.NotBeforeUtc} = {A.NotBeforeUtc} + interval '1 second'", "approval_integrity_failed"], ["approved_by", $"{A.ApprovedBy} = (SELECT {U.Id} FROM {SystemDatabaseUser} WHERE {U.Id} <> {A.RequestedBy} AND {U.Id} <> {A.ApprovedBy} LIMIT 1)", "approval_integrity_failed"],
        ["approved_at", $"{A.ApprovedAtUtc} = {A.ApprovedAtUtc} - interval '1 second'", "approval_integrity_failed"], ["evidence", $"{A.Evidence} = 'forged'", "approval_integrity_failed"],
        ["enrolment_code_hash", $"{A.EnrolmentCodeHash} = decode(repeat('cd', 32), 'hex')", "approval_integrity_failed"], ["restore_epoch", $"{A.RestoreEpoch} = {A.RestoreEpoch} + 1", "approval_integrity_failed"],
        ["restore_epoch_id", $"{A.RestoreEpochId} = gen_random_uuid()", "approval_integrity_failed"], ["revision", $"{A.Revision} = {A.Revision} + 1", "approval_integrity_failed"],
        ["mac_key_id", $"{A.MacKeyId} = 'k2'", "approval_key_unavailable"], ["mac", $"{A.Mac} = decode(repeat('00', 32), 'hex')", "approval_integrity_failed"],
    ];

    private static string SystemDatabaseUser => U.Table;

    [PostgresTheory]
    [MemberData(nameof(TamperedColumns))]
    public async Task A_row_altered_in_any_column_by_raw_access_is_never_acted_on_and_is_audited(string column, string assignment, string code)
    {
        await Setup();
        _ = column;
        var target = (await NewPerson()).Id;
        var approved = await Approved(target);
        await ForgeAsync($"UPDATE {A.Table} SET {assignment} WHERE {A.Id} = @i", approved.Id);                       // an owner with the guard triggers off: the strongest raw writer WITHOUT the key
        var read = (await Approvals.GetAsync(approved.Id))!;
        Assert.False(read.IntegrityOk);
        Refused(await Claim(approved.Id, Grant(target)), code);
        Refused(await Approvals.CancelAsync((await Eligible("canceller")).Actor, approved.Id), code);               // not even decided on
        Assert.Equal(2L, await Events(ApprovalAuditEvents.IntegrityRefused));                                       // both refusals audited, the claim on its own connection
        var details = await Scalar<string>($"SELECT string_agg({AE.Detail}, '|') FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", ApprovalAuditEvents.IntegrityRefused));
        Assert.DoesNotContain(approved.Payload, details);
    }

    /// <summary>Writes a row with the guard triggers switched off for this statement only (an owner-account attacker).</summary>
    private async Task ForgeAsync(string sql, Guid id)
    {
        await using var conn = new NpgsqlConnection(Conn);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var off = new NpgsqlCommand($"ALTER TABLE {A.Table} DISABLE TRIGGER {A.TrGuard}", conn, tx)) await off.ExecuteNonQueryAsync();
        await using (var write = new NpgsqlCommand(sql, conn, tx)) { write.Parameters.AddWithValue("i", id); await write.ExecuteNonQueryAsync(); }
        await using (var on = new NpgsqlCommand($"ALTER TABLE {A.Table} ENABLE TRIGGER {A.TrGuard}", conn, tx)) await on.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    [PostgresFact]
    public async Task A_forged_approval_written_with_valid_shape_but_no_key_fails_verification()
    {
        await Setup();
        var (reqUser, req) = await Eligible("req");
        var (appUser, _) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var pending = await Request(req, target);
        // the forgery: a raw write that satisfies every constraint and trigger (a legal transition) but cannot carry a valid MAC
        await Exec($"UPDATE {A.Table} SET {A.Status} = 1, {A.ApprovedBy} = @a, {A.ApprovedAtUtc} = {A.RequestedAtUtc} + interval '1 minute', {A.NotBeforeUtc} = {A.RequestedAtUtc} + interval '1 minute', {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = @i", ("a", appUser.Id), ("i", pending.Id));
        Assert.False((await Approvals.GetAsync(pending.Id))!.IntegrityOk);
        Refused(await Claim(pending.Id, Grant(target)), "approval_integrity_failed");
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(pending.Id));
        _ = reqUser;
    }

    [PostgresFact]
    public async Task The_mac_keeps_verifying_after_a_key_rotation_and_a_removed_key_fails_closed()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var t1 = (await NewPerson()).Id; var t2 = (await NewPerson()).Id;
        var old = await Request(req, t1);                                                                          // signed under k1
        Assert.Equal("k1", old.MacKeyId);
        AuditKeys.Add("k2", System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        AuditKeys.Activate("k2");
        Assert.True((await Approvals.GetAsync(old.Id))!.IntegrityOk);                                              // the old row verifies under the key it names
        var approved = Ok(await Approvals.ApproveAsync(app, old.Id, null));
        Assert.Equal("k2", approved.MacKeyId);                                                                     // the transition re-signs under the active key
        Assert.True(approved.IntegrityOk);
        var second = await Request(req, t2);
        Assert.Equal("k2", second.MacKeyId);
        Assert.Equal(["k2"], await Approvals.KeyIdsInUseAsync());                                                  // k1 is retirable for Pending/Approved rows now
        Assert.True((await Claim(approved.Id, Grant(t1))).IsOk);
        // a row that still depends on a key that is gone fails closed
        var canceller = (await Eligible("canceller")).Actor;
        AuditKeys.Add("k3", System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        AuditKeys.Activate("k3");
        var third = await Request(req with { MfaVerifiedAtUtc = Clock.GetUtcNow() }, t2);                           // an event under k3 now ends the audit chain, so k2 may be removed without breaking the trail
        Assert.Equal("k3", third.MacKeyId);
        Assert.True(AuditKeys.Remove("k2"));
        Assert.False((await Approvals.GetAsync(second.Id))!.IntegrityOk);
        Assert.True((await Approvals.GetAsync(third.Id))!.IntegrityOk);
        Refused(await Approvals.CancelAsync(canceller, second.Id), "approval_key_unavailable");
    }

    // ------------------------------------------------------------------ restore epoch

    [PostgresFact]
    public async Task A_restore_expires_every_pending_and_approved_request_and_later_execution_is_refused()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var t1 = (await NewPerson()).Id; var t2 = (await NewPerson()).Id;
        var approved = Ok(await Approvals.ApproveAsync(app, (await Request(req, t1)).Id, null));
        var pending = await Request(req, t2);
        var epoch = await Approvals.RecordRestoreEpochAsync(null, "restore-procedure");
        Assert.Equal((1L, 2), (epoch.Epoch, epoch.Expired));
        Assert.Equal(((short)ApprovalStatus.Expired, (short)ApprovalStatus.Expired), (await StatusOf(approved.Id), await StatusOf(pending.Id)));
        Assert.True((await Approvals.GetAsync(approved.Id))!.IntegrityOk);                                         // the sweep re-signed them
        Refused(await Claim(approved.Id, Grant(t1)), "not_approved");
        Refused(await Approvals.ApproveAsync(app, pending.Id, null), "not_open");
        Assert.Equal((2L, 1L), (await Events(ApprovalAuditEvents.Expired), await Events(ApprovalAuditEvents.RestoreEpochRecorded)));
        var fresh = await Request(req, t1);                                                                        // a request made after the restore carries the new epoch and works
        Assert.Equal((1L, epoch.EpochId), (fresh.RestoreEpoch, fresh.RestoreEpochId));
        Ok(await Approvals.ApproveAsync(app, fresh.Id, null));
        Assert.True((await Claim(fresh.Id, Grant(t1))).IsOk);
        Assert.Equal(2L, (await Approvals.RecordRestoreEpochAsync(Guid.NewGuid(), "second restore")).Epoch);
    }

    [PostgresFact]
    public async Task A_request_of_an_earlier_epoch_cannot_execute_even_if_the_sweep_never_ran_or_the_counter_was_reused()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var approved = Ok(await Approvals.ApproveAsync(app, (await Request(req, target)).Id, null));
        // a restore recorded WITHOUT the sweep (the epoch row alone): the epoch comparison is what stops the request
        await Exec($"INSERT INTO {E.Table} ({E.Epoch}, {E.EpochId}, {E.RestoredAtUtc}, {E.RecordedBy}) VALUES (1, gen_random_uuid(), now(), 'manual')");
        Refused(await Claim(approved.Id, Grant(target)), "epoch_mismatch");
        Ok(await Approvals.CancelAsync(req, approved.Id));                                                          // closing is always allowed: it can only make a request unusable
        // counter reuse: a second timeline reaches "epoch 1" again with another random id; a request signed in the first timeline still cannot run
        var other = Ok(await Approvals.ApproveAsync(app, (await Request(req, target)).Id, null));                 // made in epoch 1 (id A)
        await using (var conn = new NpgsqlConnection(Conn))
        {
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            await using (var off = new NpgsqlCommand($"ALTER TABLE {E.Table} DISABLE TRIGGER {E.TrGuard}", conn, tx)) await off.ExecuteNonQueryAsync();
            await using (var swap = new NpgsqlCommand($"UPDATE {E.Table} SET {E.EpochId} = gen_random_uuid() WHERE {E.Epoch} = 1", conn, tx)) await swap.ExecuteNonQueryAsync();   // the restored database reports epoch 1 under another id
            await using (var on = new NpgsqlCommand($"ALTER TABLE {E.Table} ENABLE TRIGGER {E.TrGuard}", conn, tx)) await on.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }
        Refused(await Claim(other.Id, Grant(target)), "epoch_mismatch");
    }

    // ------------------------------------------------------------------ table guards

    [PostgresFact]
    public async Task The_state_machine_refuses_a_skipped_step_a_wrong_revision_a_changed_decision_and_any_change_of_a_closed_row()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var r = await Request(req, target);
        async Task Fails(string sql, string message)
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Exec(sql, ("i", r.Id), ("a", app.UserId)));
            Assert.Contains(message, ex.MessageText);
        }
        await Fails($"DELETE FROM {A.Table} WHERE {A.Id} = @i", "approval_request_never_deleted");
        await Fails($"UPDATE {A.Table} SET {A.Payload} = '{{}}' WHERE {A.Id} = @i", "approval_request_identity_immutable");
        await Fails($"UPDATE {A.Table} SET {A.ExpiresAtUtc} = {A.ExpiresAtUtc} + interval '1 day' WHERE {A.Id} = @i", "approval_request_identity_immutable");
        await Fails($"UPDATE {A.Table} SET {A.Status} = 4, {A.ApprovedBy} = @a, {A.ApprovedAtUtc} = now(), {A.ExecutedAtUtc} = now(), {A.ExecutedBy} = 'x', {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = @i", "approval_request_transition");   // Pending cannot be Executed
        await Fails($"UPDATE {A.Table} SET {A.Status} = 1, {A.ApprovedBy} = @a, {A.ApprovedAtUtc} = now(), {A.NotBeforeUtc} = now(), {A.Revision} = {A.Revision} + 2 WHERE {A.Id} = @i", "approval_request_revision");
        await Fails($"UPDATE {A.Table} SET {A.NotBeforeUtc} = {A.NotBeforeUtc} + interval '1 hour', {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = @i", "approval_request_transition");   // no status change at all is not a transition
        Ok(await Approvals.ApproveAsync(app, r.Id, "e"));
        await Fails($"UPDATE {A.Table} SET {A.Evidence} = 'changed', {A.Status} = 4, {A.ExecutedAtUtc} = now(), {A.ExecutedBy} = 'x', {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = @i", "approval_decision_immutable");
        await Fails($"UPDATE {A.Table} SET {A.Status} = 0, {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = @i", "approval_request_transition");   // no way back to Pending
        Assert.True((await Claim(r.Id, Grant(target))).IsOk);
        await Fails($"UPDATE {A.Table} SET {A.Status} = 1, {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = @i", "approval_request_closed");   // an Executed row is final: no rollback to Approved
        var epoch = await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {E.Table} ({E.Epoch}, {E.EpochId}, {E.RestoredAtUtc}, {E.RecordedBy}) VALUES (5, gen_random_uuid(), now(), 'x')"));
        Assert.Contains("restore_epoch_not_next", epoch.MessageText);
        await Exec($"INSERT INTO {E.Table} ({E.Epoch}, {E.EpochId}, {E.RestoredAtUtc}, {E.RecordedBy}) VALUES (1, gen_random_uuid(), now(), 'x')");
        Assert.Contains("restore_epoch_not_next", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {E.Table} ({E.Epoch}, {E.EpochId}, {E.RestoredAtUtc}, {E.RecordedBy}) VALUES (1, gen_random_uuid(), now(), 'x')"))).MessageText);
        Assert.Contains("restore_epoch_append_only", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {E.Table} SET {E.RecordedBy} = 'y'"))).MessageText);
        Assert.Contains("restore_epoch_append_only", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"DELETE FROM {E.Table}"))).MessageText);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<PostgresException>(() => Exec($"INSERT INTO {E.Table} ({E.Epoch}, {E.EpochId}, {E.RestoredAtUtc}, {E.RecordedBy}) VALUES (2, (SELECT {E.EpochId} FROM {E.Table} LIMIT 1), now(), 'x')"))).SqlState);   // an epoch id is never reused
    }

    // ------------------------------------------------------------------ the consumers (H2)

    [PostgresFact]
    public async Task A_privileged_offline_grant_consumes_its_approval_in_its_own_transaction_and_refuses_without_a_matching_one()
    {
        await Setup();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        async Task<long> Assignments() => await Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u AND {Ra.RoleId} = @r AND {Ra.RevokedAtUtc} IS NULL", ("u", member.Id), ("r", PresetRoles.FiscalApproverId));
        ApprovalClaim ClaimOf(Guid id) => new(Approvals, id, ApprovalClaim.AdminToolExecutor());

        var wrongPerson = Ok(await Approvals.ApproveAsync(app, (await Request(req, (await NewPerson()).Id)) .Id, null));     // approved for ANOTHER user
        var c1 = ClaimOf(wrongPerson.Id);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Access.GrantFiscalApproverOfflineAsync(member.Login, company, default, c1));
        Assert.Equal("payload_mismatch", c1.RefusalCode);
        Assert.Equal(0L, await Assignments());                                                                      // the refusal rolled the grant back
        var notApproved = ClaimOf((await Request(req, member.Id)).Id);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Access.GrantFiscalApproverOfflineAsync(member.Login, company, default, notApproved));
        Assert.Equal("not_approved", notApproved.RefusalCode);

        var request = await Request(req, member.Id);
        var payload = ApprovalPayload.RoleGrant(company, PresetRoles.FiscalApproverId, member.Id);
        var issued = Ok(await Approvals.RequestAsync(req, ApprovalOperation.RoleGrantSensitive, payload));
        Ok(await Approvals.ApproveAsync(app, issued.Id, null));
        var good = ClaimOf(issued.Id);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Access.GrantFiscalApproverOfflineAsync(member.Login, company, default, good));
        Assert.Equal(1L, await Assignments());
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(issued.Id));
        Assert.Equal(1L, await Events(ApprovalAuditEvents.Executed));
        // the same approval cannot grant again (it is consumed), and an already-held role does not consume anything
        var again = ClaimOf(issued.Id);
        Assert.Equal(AccessService.FiscalApproverStatus.AlreadyApprover, await Access.GrantFiscalApproverOfflineAsync(member.Login, company, default, again));
        Assert.Equal((short)ApprovalStatus.Pending, await StatusOf(request.Id));
        // a request approved for the Journal Approver cannot be spent on the Fiscal Approver
        var journal = Ok(await Approvals.RequestAsync(req, ApprovalOperation.RoleGrantSensitive, ApprovalPayload.RoleGrant(company, PresetRoles.JournalApproverId, member.Id)));
        Ok(await Approvals.ApproveAsync(app, journal.Id, null));
        var c2 = ClaimOf(journal.Id);
        await Exec($"UPDATE {Ra.Table} SET {Ra.RevokedAtUtc} = now() WHERE {Ra.UserId} = @u AND {Ra.RoleId} = @r", ("u", member.Id), ("r", PresetRoles.FiscalApproverId));
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Access.GrantFiscalApproverOfflineAsync(member.Login, company, default, c2));
        Assert.Equal("payload_mismatch", c2.RefusalCode);
        Assert.Equal((short)ApprovalStatus.Approved, await StatusOf(journal.Id));
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Access.GrantJournalApproverOfflineAsync(member.Login, company, default, c2));
        // the Company Administrator grant is routed the same way
        var other = await NewMember(company, admin);
        var adminRequest = Ok(await Approvals.RequestAsync(req, ApprovalOperation.RoleGrantSensitive, ApprovalPayload.RoleGrant(company, PresetRoles.CompanyAdministratorId, other.Id)));
        Ok(await Approvals.ApproveAsync(app, adminRequest.Id, null));
        var wrong = ClaimOf(journal.Id);                                                                           // an executed request of another grant
        Assert.Equal(AccessService.BootstrapStatus.ApprovalRefused, await Access.BootstrapCompanyAdministratorAsync(other.Login, company, default, wrong));
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapCompanyAdministratorAsync(other.Login, company, default, ClaimOf(adminRequest.Id)));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(adminRequest.Id));
    }

    [PostgresFact]
    public async Task The_services_themselves_refuse_a_privileged_grant_or_an_administrator_without_an_approval()
    {
        await Setup();                                                                                               // defence in depth, review L-1: not only the tool refuses
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Access.GrantFiscalApproverOfflineAsync(member.Login, company));
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Access.GrantCashAccountManagerOfflineAsync(member.Login, company));
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await Access.GrantJournalApproverOfflineAsync(member.Login, company));
        Assert.Equal(AccessService.BootstrapStatus.ApprovalRefused, await Access.BootstrapCompanyAdministratorAsync(member.Login, company));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u", ("u", member.Id)));
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Access.GrantCommercialDocumentCloserOfflineAsync(member.Login, company));   // a role that is not privileged needs none
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store.CreateUserAsync("sneaky2", "Sneaky", Passwords.Hash(Pw), isAdministrator: true));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {U.Login} = 'sneaky2'"));
    }

    [PostgresFact]
    public async Task User_creation_never_accepts_the_administrator_flag_and_bootstrap_refuses_once_an_administrator_exists()
    {
        await Setup();
        var refused = await Auth.CreateUserAsync("sneaky", "Sneaky", Pw, isIdentityAdministrator: true);
        Assert.Equal(CreateUserStatus.ApprovalRequired, refused.Status);
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {U.Login} = 'sneaky'"));
        Assert.Equal(CreateUserStatus.Created, (await Auth.CreateUserAsync("normal", "Normal", Pw, false)).Status);
        Assert.False((await Auth.CreateUserAsync("normal2", "Normal", Pw, false)).User!.IsIdentityAdministrator);
        Assert.Equal(CreateUserStatus.Created, (await Auth.BootstrapAdministratorAsync("first", "First", Pw))!.Status);
        Assert.Null(await Auth.BootstrapAdministratorAsync("second", "Second", Pw));                                  // exit 5 in the tool: one administrator exists
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {U.Table} WHERE {U.IsIdentityAdministrator}"));
    }

    [PostgresFact]
    public async Task Re_activating_a_disabled_identity_administrator_needs_an_approval_consumed_in_the_state_change()
    {
        await Setup();
        var (rootUser, root) = await Eligible("root");
        var (_, other) = await Eligible("other");
        var (_, app) = await Eligible("app");
        var (victimUser, _) = await Eligible("victim");
        Assert.Equal(AuthService.SetStateStatus.Changed, await Auth.SetUserStateAsync(rootUser.Id, victimUser.Id, UserState.Disabled));          // disabling reduces privilege: unchanged
        Assert.Equal(AuthService.SetStateStatus.ApprovalRequired, await Auth.SetUserStateAsync(rootUser.Id, victimUser.Id, UserState.Active));
        Assert.Equal((short)1, await Scalar<short>($"SELECT {U.State} FROM {U.Table} WHERE {U.Id} = @u", ("u", victimUser.Id)));                          // still disabled
        // an approval for the reactivation of ANOTHER user does not work; the right one does, once
        var wrong = ApprovalPayload.AdministratorReactivation(rootUser.Id);
        var wrongRequest = Ok(await Approvals.RequestAsync(other, ApprovalOperation.RoleGrantSensitive, wrong));
        Ok(await Approvals.ApproveAsync(app, wrongRequest.Id, null));
        var badClaim = new ApprovalClaim(Approvals, wrongRequest.Id, rootUser.Id.ToString());
        Assert.Equal(AuthService.SetStateStatus.ApprovalRefused, await Auth.SetUserStateAsync(rootUser.Id, victimUser.Id, UserState.Active, default, badClaim));
        Assert.Equal("payload_mismatch", badClaim.RefusalCode);
        var right = Ok(await Approvals.RequestAsync(other, ApprovalOperation.RoleGrantSensitive, ApprovalPayload.AdministratorReactivation(victimUser.Id)));
        Ok(await Approvals.ApproveAsync(app, right.Id, null));
        var claim = new ApprovalClaim(Approvals, right.Id, rootUser.Id.ToString());
        Assert.Equal(AuthService.SetStateStatus.Changed, await Auth.SetUserStateAsync(rootUser.Id, victimUser.Id, UserState.Active, default, claim));
        Assert.Equal((short)0, await Scalar<short>($"SELECT {U.State} FROM {U.Table} WHERE {U.Id} = @u", ("u", victimUser.Id)));
        Assert.Equal((short)ApprovalStatus.Executed, await StatusOf(right.Id));
        Assert.Equal(AuthService.SetStateStatus.Changed, await Auth.SetUserStateAsync(rootUser.Id, victimUser.Id, UserState.Disabled));
        Assert.Equal(AuthService.SetStateStatus.ApprovalRefused, await Auth.SetUserStateAsync(rootUser.Id, victimUser.Id, UserState.Active, default, new ApprovalClaim(Approvals, right.Id, "again")));   // single use
        // an ordinary (non-administrator) user is re-activated without any approval
        var plain = await NewPerson();
        Assert.Equal(AuthService.SetStateStatus.Changed, await Auth.SetUserStateAsync(rootUser.Id, plain.Id, UserState.Disabled));
        Assert.Equal(AuthService.SetStateStatus.Changed, await Auth.SetUserStateAsync(rootUser.Id, plain.Id, UserState.Active));
        _ = root;
    }

    // ------------------------------------------------------------------ the first grant (D-105), fail closed until S7

    [PostgresFact]
    public async Task The_first_grant_refuses_every_token_and_every_configuration_until_the_s7_verifier_exists()
    {
        await Setup();
        var company = await NewCompany();
        var target = await NewPerson();
        var first = new FirstGrantService(Conn, Clock, Audit, Approvals);
        var token = "{\"operation\":\"role.grant.first\",\"signatures\":[\"s1\",\"s2\"],\"nonce\":\"n\"}";
        var outcome = await first.GrantAsync(token, company, target.Id, "admin-tool:op@host");                      // no eligible approver exists
        Assert.Equal((false, "dr_verifier_unavailable"), (outcome.Granted, outcome.Code));
        var empty = await first.GrantAsync("", company, target.Id, "admin-tool:op@host");
        Assert.Equal((false, "invalid_token"), (empty.Granted, empty.Code));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ra.Table}"));
        // even a verifier that accepted (the internal test seam) reaches the second layer, which grants nothing
        var accepting = new FirstGrantService(Conn, Clock, Audit, Approvals, new AcceptingVerifier());
        var accepted = await accepting.GrantAsync(token, company, target.Id, "admin-tool:op@host");
        Assert.Equal((false, "first_grant_not_available"), (accepted.Granted, accepted.Code));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Ra.Table}"));
        // the "no eligible approver" condition is computed by the server: with an eligible approver the first grant is not the path
        await Eligible("someone");
        Assert.Equal("eligible_approver_exists", (await first.GrantAsync(token, company, target.Id, "admin-tool:op@host")).Code);
        Assert.Equal(4L, await Events(ApprovalAuditEvents.FirstGrantRefused));                                      // every refusal audited
        var details = await Scalar<string>($"SELECT string_agg({AE.Detail}, '|') FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", ApprovalAuditEvents.FirstGrantRefused));
        Assert.DoesNotContain("signatures", details);                                                              // the token never reaches the audit log
        Assert.Contains("operator: admin-tool", details);
    }

    private sealed class AcceptingVerifier : IDrTokenVerifier
    {
        public Task<DrTokenVerdict> VerifyAsync(string token, DrTokenExpectation expectation, CancellationToken ct) => Task.FromResult(new DrTokenVerdict(true, "ok", ["dr1", "dr2"]));
    }

    [PostgresFact]
    public async Task The_audit_events_of_the_framework_carry_ids_and_codes_only()
    {
        await Setup();
        var (_, req) = await Eligible("req");
        var (_, app) = await Eligible("app");
        var target = (await NewPerson()).Id;
        var r = Ok(await Approvals.RequestAsync(req, ApprovalOperation.RoleGrantSensitive, Grant(target)));
        Ok(await Approvals.ApproveAsync(app, r.Id, "secret-looking evidence 123456"));
        Assert.True((await Claim(r.Id, Grant(target))).IsOk);
        await Approvals.RecordRestoreEpochAsync(null, "restore");
        var all = await Scalar<string>($"SELECT string_agg({AE.Detail}, '|') FROM {AE.Table} WHERE {AE.EventType} BETWEEN 1341 AND 1349");
        foreach (var forbidden in new[] { "secret-looking", r.Payload, Convert.ToHexString(r.PayloadHash), "password", "token" }) Assert.DoesNotContain(forbidden, all, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("role.grant.sensitive", all);
    }
}
