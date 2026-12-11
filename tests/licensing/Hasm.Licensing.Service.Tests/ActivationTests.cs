using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Core;
using Npgsql;

namespace Hasm.Licensing.Service.Tests;

public class ActivationTests
{
    internal static async Task<string> Code(Func<Task> act)
    {
        var e = await Assert.ThrowsAsync<LicensingException>(act);
        return e.Code;
    }

    internal static async Task AssertInvariants(Harness h)
    {
        // slot counter == real active activations, never above the limit; code use_count == distinct installations that consumed it
        Assert.Equal(0L, await h.ScalarAsync<long>("SELECT count(*) FROM licence l WHERE active_count <> (SELECT count(*) FROM activation a WHERE a.licence_id = l.id AND a.state = 'active') OR active_count > max_activations"));
        Assert.Equal(0L, await h.ScalarAsync<long>("SELECT count(*) FROM activation_code c WHERE use_count > use_limit OR use_count <> (SELECT count(*) FROM activation a WHERE a.code_id = c.id)"));
        Assert.Null(await Audit.FirstBrokenLinkAsync(h.Db));
    }

    private static async Task<VerifyResult> Verify(Harness h, string line) => EntitlementVerifier.Verify(line, new StaticKeySet(await h.TrustedAsync()));

    [PgFact]
    public async Task Valid_activation_issues_a_bound_verifiable_entitlement_and_consumes_exactly_one_slot()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync();
        var resp = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);
        var v = await Verify(h, resp.Entitlement);
        Assert.True(v.Ok, v.Error);
        Assert.Equal(lic.ToString(), v.Payload!.LicenceId);
        Assert.Equal(resp.ActivationId, v.Payload.ActivationId);
        Assert.Equal(inst.Thumbprint, v.Payload.InstallationKey);
        Assert.Equal(inst.InstallationId, v.Payload.InstallationId);
        Assert.Equal("1", v.Payload.Serial);
        Assert.Equal("perpetual", v.Payload.Model);
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        Assert.Null(resp.StatusToken);
        // code stored only as a 32-byte keyed hash, never in clear
        Assert.Equal(0L, await h.ScalarAsync<long>("SELECT count(*) FROM activation_code WHERE encode(code_hash,'escape') LIKE '%HASM%'"));
        Assert.Equal(Codes.Hash(h.Pepper, Codes.Normalize(code)!).Length, await h.ScalarAsync<int>("SELECT octet_length(code_hash) FROM activation_code"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Invalid_and_unknown_codes_give_the_same_uniform_error_and_consume_nothing()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        await h.NewLicenceWithCodeAsync();
        foreach (var bad in new[] { Codes.Generate(), "garbage", "HASM-0000-0000", new string('Z', 60), "" })
            Assert.Equal(ErrorCodes.ActivationCodeInvalid, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, bad), RequestSource.Local)));
        Assert.Equal(0, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task One_time_code_cannot_be_reused_by_another_installation()
    {
        await using var h = await Harness.CreateAsync(); using var a = new TestInstallation(); using var b = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 5), useLimit: 1);
        await h.Activation.ActivateAsync(await h.SignedActivationAsync(a, code), RequestSource.Local);
        Assert.Equal(ErrorCodes.ActivationCodeInvalid, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(b, code), RequestSource.Local)));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Limit_is_enforced_and_a_refused_attempt_consumes_neither_slot_nor_code_use()
    {
        await using var h = await Harness.CreateAsync();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 2), useLimit: 10);
        for (var i = 0; i < 2; i++) { using var ok = new TestInstallation(); await h.Activation.ActivateAsync(await h.SignedActivationAsync(ok, code), RequestSource.Local); }
        using var third = new TestInstallation();
        Assert.Equal(ErrorCodes.ActivationLimitReached, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(third, code), RequestSource.Local)));
        Assert.Equal(2, await h.ScalarAsync<int>("SELECT use_count FROM activation_code"));
        await AssertInvariants(h);
    }

    [PgTheory]
    [InlineData(3, 24)]
    [InlineData(1, 16)]
    [InlineData(7, 7)]
    public async Task Simultaneous_activations_of_distinct_installations_succeed_exactly_up_to_the_limit(int limit, int attempts)
    {
        await using var h = await Harness.CreateAsync();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: limit), useLimit: 1000);
        var installs = Enumerable.Range(0, attempts).Select(_ => new TestInstallation()).ToList();
        var reqs = new List<ActivationRequest>();
        foreach (var i in installs) reqs.Add(await h.SignedActivationAsync(i, code));
        using var gate = new ManualResetEventSlim();
        var tasks = reqs.Select(r => Task.Run(async () =>
        {
            gate.Wait();
            try { await h.Activation.ActivateAsync(r, RequestSource.Local); return "ok"; }
            catch (LicensingException e) { return e.Code; }
        })).ToList();
        gate.Set();
        var results = await Task.WhenAll(tasks);
        Assert.Equal(Math.Min(limit, attempts), results.Count(x => x == "ok"));
        Assert.All(results.Where(x => x != "ok"), x => Assert.Equal(ErrorCodes.ActivationLimitReached, x));
        Assert.Equal(Math.Min(limit, attempts), await h.ScalarAsync<int>("SELECT active_count FROM licence WHERE id = $1", lic));
        await AssertInvariants(h);
        installs.ForEach(i => i.Dispose());
    }

    [PgFact]
    public async Task Simultaneous_use_of_a_one_time_code_by_many_installations_activates_exactly_one()
    {
        await using var h = await Harness.CreateAsync();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 50), useLimit: 1);
        var installs = Enumerable.Range(0, 20).Select(_ => new TestInstallation()).ToList();
        var reqs = new List<ActivationRequest>(); foreach (var i in installs) reqs.Add(await h.SignedActivationAsync(i, code));
        using var gate = new ManualResetEventSlim();
        var res = await Task.WhenAll(reqs.Select(r => Task.Run(async () => { gate.Wait(); try { await h.Activation.ActivateAsync(r, RequestSource.Local); return "ok"; } catch (LicensingException e) { return e.Code; } })).Append(Task.Run(() => { Thread.Sleep(50); gate.Set(); return "x"; })));
        Assert.Equal(1, res.Count(x => x == "ok"));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        await AssertInvariants(h);
        installs.ForEach(i => i.Dispose());
    }

    [PgFact]
    public async Task Retry_of_the_same_request_returns_the_same_response_without_a_second_slot()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var req = await h.SignedActivationAsync(inst, code);
        var r1 = await h.Activation.ActivateAsync(req, RequestSource.Local);
        var r2 = await h.Activation.ActivateAsync(req, RequestSource.Local);
        Assert.Equal(r1, r2);
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM activation"));
        // the same request id with a different body is a conflict, not a second activation
        var other = req with { Product = "HASM", Build = TestInstallation.Build(1, "2026-05-01") };
        Assert.Equal(ErrorCodes.RequestConflict, await Code(() => h.Activation.ActivateAsync(other, RequestSource.Local)));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Parallel_duplicate_deliveries_of_one_request_all_return_the_single_activation()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var req = await h.SignedActivationAsync(inst, code);
        using var gate = new ManualResetEventSlim();
        var tasks = Enumerable.Range(0, 10).Select(_ => Task.Run(async () => { gate.Wait(); return await h.Activation.ActivateAsync(req, RequestSource.Local); })).ToList();
        gate.Set();
        var all = await Task.WhenAll(tasks);
        Assert.Single(all.Distinct());
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM activation"));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM entitlement_issue"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Simultaneous_reinstalls_of_one_installation_key_share_a_single_slot()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 3), useLimit: 3);
        var reqs = new List<ActivationRequest>(); for (var i = 0; i < 12; i++) reqs.Add(await h.SignedActivationAsync(inst, code));   // distinct request ids and challenges
        using var gate = new ManualResetEventSlim();
        var tasks = reqs.Select(r => Task.Run(async () => { gate.Wait(); return await h.Activation.ActivateAsync(r, RequestSource.Local); })).ToList();
        gate.Set();
        var res = await Task.WhenAll(tasks);
        Assert.Single(res.Select(x => x.ActivationId).Distinct());
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM activation"));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT use_count FROM activation_code"));
        Assert.Equal(12L, await h.ScalarAsync<long>("SELECT count(*) FROM entitlement_issue"));   // every delivery got its own serial
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Reinstall_or_restore_with_the_same_installation_key_reuses_the_slot_and_the_code_use()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 1));
        var first = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);
        var again = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);   // new request id, new challenge
        Assert.Equal(first.ActivationId, again.ActivationId);
        Assert.Equal("2", (await Verify(h, again.Entitlement)).Payload!.Serial);
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT use_count FROM activation_code"));
        // both entitlements remain individually valid
        Assert.True((await Verify(h, first.Entitlement)).Ok);
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Same_key_with_another_installation_id_is_an_identity_mismatch()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 3));
        await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);
        var otherId = "inst-" + Guid.NewGuid().ToString("N")[..16];
        var ch = await h.Activation.CreateChallengeAsync(new ChallengeRequest(otherId), RequestSource.Local);
        var u = new ActivationRequest("req-" + Guid.NewGuid().ToString("N")[..16], code, ch.ChallengeId, new InstallationInfo(inst.SpkiB64, otherId, "file", "standalone"), "HASM", TestInstallation.Build(), "");
        u = u with { Proof = inst.Sign(ProofMessages.Activate(u, ch.Nonce)) };
        Assert.Equal(ErrorCodes.InstallationMismatch, await Code(() => h.Activation.ActivateAsync(u, RequestSource.Local)));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Wrong_proof_of_possession_is_refused()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation(); using var thief = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        // signature by another key than the SPKI that is presented
        var ch = await h.Activation.CreateChallengeAsync(new ChallengeRequest(inst.InstallationId), RequestSource.Local);
        var u = new ActivationRequest("req-" + Guid.NewGuid().ToString("N")[..16], code, ch.ChallengeId, new InstallationInfo(inst.SpkiB64, inst.InstallationId, "file", "standalone"), "HASM", TestInstallation.Build(), "");
        Assert.Equal(ErrorCodes.ProofInvalid, await Code(() => h.Activation.ActivateAsync(u with { Proof = thief.Sign(ProofMessages.Activate(u, ch.Nonce)) }, RequestSource.Local)));
        // signature over a wrong nonce
        Assert.Equal(ErrorCodes.ProofInvalid, await Code(() => h.Activation.ActivateAsync(u with { Proof = inst.Sign(ProofMessages.Activate(u, Canon.B64(new byte[32]))) }, RequestSource.Local)));
        // non-P256 / garbage key and a zeroed proof
        Assert.Equal(ErrorCodes.ProofInvalid, await Code(() => h.Activation.ActivateAsync(u with { Installation = u.Installation with { PublicKeySpki = Canon.B64(new byte[91]) } }, RequestSource.Local)));
        Assert.Equal(ErrorCodes.ProofInvalid, await Code(() => h.Activation.ActivateAsync(u with { Proof = Canon.B64(new byte[64]) }, RequestSource.Local)));
        Assert.Equal(0, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        // the failed attempts did not burn the legitimate challenge (refused BEFORE it is consumed): the owner can still use it
        var good = u with { Proof = inst.Sign(ProofMessages.Activate(u, ch.Nonce)) };
        Assert.NotNull(await h.Activation.ActivateAsync(good, RequestSource.Local));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Tampering_with_any_signed_request_field_is_refused()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 3));
        var (_, _, code2) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 3));
        var req = await h.SignedActivationAsync(inst, code);
        var fresh = () => "req-" + Guid.NewGuid().ToString("N")[..16];
        var tampered = new ActivationRequest[]
        {
            req with { RequestId = fresh() },
            req with { ActivationCode = code2 },
            req with { Product = "other" },
            req with { Build = req.Build with { Major = 9 } },
            req with { Build = req.Build with { Version = "9.9.9" } },
            req with { Build = req.Build with { MajorGaDate = "2020-01-01" } },
            req with { Installation = req.Installation with { KeyProtection = "tpm" } },
            req with { Installation = req.Installation with { Deployment = "server" } },
            req with { Installation = req.Installation with { InstallationId = "inst-aaaaaaaaaaaaaaaa" } },
        };
        foreach (var t in tampered)
        {
            var c = await Code(() => h.Activation.ActivateAsync(t, RequestSource.Local));
            Assert.Contains(c, new[] { ErrorCodes.ProofInvalid, ErrorCodes.ChallengeInvalid, ErrorCodes.InstallationMismatch });
        }
        Assert.Equal(0, await h.ScalarAsync<int>("SELECT sum(active_count) FROM licence"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Challenge_replay_expiry_and_foreign_challenge_are_refused()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation(); using var other = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 5), useLimit: 10);
        var req = await h.SignedActivationAsync(inst, code);
        await h.Activation.ActivateAsync(req, RequestSource.Local);
        // a new request id reusing the SAME (consumed) challenge: single use
        var again = req with { RequestId = "req-" + Guid.NewGuid().ToString("N")[..16] };
        again = again with { Proof = inst.Sign(ProofMessages.Activate(again, (await Nonce(h, req.ChallengeId)))) };
        Assert.Equal(ErrorCodes.ChallengeInvalid, await Code(() => h.Activation.ActivateAsync(again, RequestSource.Local)));
        // expired
        var exp = await h.SignedActivationAsync(other, code);
        h.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(ErrorCodes.ChallengeInvalid, await Code(() => h.Activation.ActivateAsync(exp, RequestSource.Local)));
        // challenge issued for another installation id
        var ch = await h.Activation.CreateChallengeAsync(new ChallengeRequest("inst-bbbbbbbbbbbbbbbb"), RequestSource.Local);
        var u = new ActivationRequest("req-" + Guid.NewGuid().ToString("N")[..16], code, ch.ChallengeId, new InstallationInfo(other.SpkiB64, other.InstallationId, "file", "standalone"), "HASM", TestInstallation.Build(), "");
        Assert.Equal(ErrorCodes.ChallengeInvalid, await Code(() => h.Activation.ActivateAsync(u with { Proof = other.Sign(ProofMessages.Activate(u, ch.Nonce)) }, RequestSource.Local)));
        // unknown challenge
        var unknown = u with { ChallengeId = Guid.NewGuid().ToString() };
        Assert.Equal(ErrorCodes.ChallengeInvalid, await Code(() => h.Activation.ActivateAsync(unknown with { Proof = other.Sign(ProofMessages.Activate(unknown, ch.Nonce)) }, RequestSource.Local)));
        await AssertInvariants(h);
    }

    private static Task<string> Nonce(Harness h, string challengeId) => h.ScalarAsync<byte[]>("SELECT nonce FROM challenge WHERE id = $1", Guid.Parse(challengeId)).ContinueWith(t => Canon.B64(t.Result));

    [PgFact]
    public async Task One_challenge_used_by_many_parallel_requests_succeeds_once()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 5), useLimit: 10);
        var first = await h.SignedActivationAsync(inst, code);
        var nonce = await Nonce(h, first.ChallengeId);
        var reqs = Enumerable.Range(0, 12).Select(_ => { var u = first with { RequestId = "req-" + Guid.NewGuid().ToString("N")[..16] }; return u with { Proof = inst.Sign(ProofMessages.Activate(u, nonce)) }; }).ToList();
        using var gate = new ManualResetEventSlim();
        var tasks = reqs.Select(r => Task.Run(async () => { gate.Wait(); try { await h.Activation.ActivateAsync(r, RequestSource.Local); return "ok"; } catch (LicensingException e) { return e.Code; } })).ToList();
        gate.Set();
        var res = await Task.WhenAll(tasks);
        Assert.Equal(1, res.Count(x => x == "ok"));
        Assert.All(res.Where(x => x != "ok"), x => Assert.Equal(ErrorCodes.ChallengeInvalid, x));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task A_refused_activation_burns_its_challenge()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var req = await h.SignedActivationAsync(inst, Codes.Generate());
        Assert.Equal(ErrorCodes.ActivationCodeInvalid, await Code(() => h.Activation.ActivateAsync(req, RequestSource.Local)));
        var again = req with { RequestId = "req-" + Guid.NewGuid().ToString("N")[..16] };
        again = again with { Proof = inst.Sign(ProofMessages.Activate(again, await Nonce(h, req.ChallengeId))) };
        Assert.Equal(ErrorCodes.ChallengeInvalid, await Code(() => h.Activation.ActivateAsync(again, RequestSource.Local)));
    }

    [PgFact]
    public async Task Product_deployment_and_version_rules()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation(); using var server = new TestInstallation { Deployment = "server" };
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 5, major: 1), useLimit: 10);
        Assert.Equal(ErrorCodes.ProductMismatch, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code, product: "other"), RequestSource.Local)));
        Assert.Equal(ErrorCodes.DeploymentMismatch, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(server, code), RequestSource.Local)));
        // major 2 released after updatesUntil (2028-01-01): not entitled; released inside the window: entitled forever
        Assert.Equal(ErrorCodes.VersionNotEntitled, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code, TestInstallation.Build(2, "2028-06-01")), RequestSource.Local)));
        var ok = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code, TestInstallation.Build(2, "2027-09-01")), RequestSource.Local);
        Assert.True((await Verify(h, ok.Entitlement)).Ok);
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Suspended_licence_refuses_activation_and_refresh_but_the_issued_entitlement_stays_valid()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation(); using var inst2 = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 3), useLimit: 5);
        var a = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);
        await h.Admin.SetStatusAsync(lic, "suspended", "tester");
        Assert.Equal(ErrorCodes.LicenceSuspended, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst2, code), RequestSource.Local)));
        var (rr, _) = await h.SignedRefreshAsync(inst, Guid.Parse(a.ActivationId));
        Assert.Equal(ErrorCodes.LicenceSuspended, await Code(() => h.Activation.RefreshAsync(Guid.Parse(a.ActivationId), rr, RequestSource.Local)));
        Assert.True((await Verify(h, a.Entitlement)).Ok);   // P-1/P-4: nothing central can invalidate an issued perpetual entitlement
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Limit_upgrade_is_served_on_the_next_refresh_and_old_entitlements_stay_valid()
    {
        await using var h = await Harness.CreateAsync(); using var a = new TestInstallation(); using var b = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 1, major: 1), useLimit: 5);
        var first = await h.Activation.ActivateAsync(await h.SignedActivationAsync(a, code), RequestSource.Local);
        Assert.Equal(ErrorCodes.ActivationLimitReached, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(b, code), RequestSource.Local)));
        Assert.Equal(ErrorCodes.LimitBelowActive, await Code(() => h.Admin.UpgradeAsync(lic, new LicenceUpgrade(MaxActivations: 1) with { MaxActivations = 0 }, "tester")));
        await h.Admin.UpgradeAsync(lic, new LicenceUpgrade(MaxActivations: 2, PermanentMajor: 2, MaxCompanies: 9), "tester");
        Assert.NotNull(await h.Activation.ActivateAsync(await h.SignedActivationAsync(b, code), RequestSource.Local));
        var (rr, _) = await h.SignedRefreshAsync(a, Guid.Parse(first.ActivationId));
        var refreshed = await h.Activation.RefreshAsync(Guid.Parse(first.ActivationId), rr, RequestSource.Local);
        var p = (await Verify(h, refreshed.Entitlement)).Payload!;
        Assert.Equal("2", p.PermanentMajor); Assert.Equal("9", p.MaxCompanies); Assert.Equal("2", p.Serial);
        Assert.Equal("1", (await Verify(h, first.Entitlement)).Payload!.PermanentMajor);   // the previously issued one is unchanged and valid
        Assert.Equal(2, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Transfer_release_frees_the_slot_for_a_new_installation_under_a_two_person_approved_case()
    {
        await using var h = await Harness.CreateAsync(); using var oldI = new TestInstallation(); using var newI = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 1), useLimit: 5);
        var act = await h.Activation.ActivateAsync(await h.SignedActivationAsync(oldI, code), RequestSource.Local);
        var aid = Guid.Parse(act.ActivationId);
        // no approved case: refused
        var caseId = await h.Admin.OpenTransferCaseAsync(lic, "support1");
        Assert.Equal(ErrorCodes.TransferCaseRequired, await Code(async () => await h.Activation.ReleaseAsync(aid, await h.SignedReleaseAsync(oldI, aid, caseId), RequestSource.Local)));
        Assert.Equal(ErrorCodes.TwoPersonRule, await Code(() => h.Admin.ApproveTransferCaseAsync(caseId, "support1")));
        await h.Admin.ApproveTransferCaseAsync(caseId, "admin1");
        // another installation key cannot release it
        Assert.Equal(ErrorCodes.ProofInvalid, await Code(async () =>
        {
            var ch = await h.Activation.CreateChallengeAsync(new ChallengeRequest(oldI.InstallationId), RequestSource.Local);
            var u = new ReleaseRequest("req-" + Guid.NewGuid().ToString("N")[..16], ch.ChallengeId, caseId.ToString(), "");
            await h.Activation.ReleaseAsync(aid, u with { Proof = newI.Sign(ProofMessages.Release(aid.ToString(), u, ch.Nonce)) }, RequestSource.Local);
        }));
        var rel = await h.Activation.ReleaseAsync(aid, await h.SignedReleaseAsync(oldI, aid, caseId), RequestSource.Local);
        Assert.StartsWith("HREL1.", rel.ReleaseReceipt);
        Assert.Equal(0, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        // the case is single use
        Assert.Equal(ErrorCodes.InvalidState, await Code(async () => await h.Activation.ReleaseAsync(aid, await h.SignedReleaseAsync(oldI, aid, caseId), RequestSource.Local)));
        Assert.NotNull(await h.Activation.ActivateAsync(await h.SignedActivationAsync(newI, code), RequestSource.Local));
        Assert.Equal(1, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        // the released installation can no longer refresh
        var (rr, _) = await h.SignedRefreshAsync(oldI, aid);
        Assert.Equal(ErrorCodes.ActivationRevoked, await Code(() => h.Activation.RefreshAsync(aid, rr, RequestSource.Local)));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Lost_activation_frees_the_slot_is_flagged_on_contact_and_keeps_its_entitlement_valid()
    {
        await using var h = await Harness.CreateAsync(); using var oldI = new TestInstallation(); using var newI = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 1), useLimit: 5);
        var act = await h.Activation.ActivateAsync(await h.SignedActivationAsync(oldI, code), RequestSource.Local);
        var aid = Guid.Parse(act.ActivationId);
        var c = await h.Admin.OpenTransferCaseAsync(lic, "support1");
        await Assert.ThrowsAsync<LicensingException>(() => h.Admin.MarkLostAsync(aid, c, "support1"));   // not yet approved
        await h.Admin.ApproveTransferCaseAsync(c, "admin1");
        await h.Admin.MarkLostAsync(aid, c, "admin1");
        Assert.NotNull(await h.Activation.ActivateAsync(await h.SignedActivationAsync(newI, code), RequestSource.Local));
        var (rr, _) = await h.SignedRefreshAsync(oldI, aid);
        Assert.Equal(ErrorCodes.ActivationLost, await Code(() => h.Activation.RefreshAsync(aid, rr, RequestSource.Local)));
        Assert.Equal(ErrorCodes.ActivationLost, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(oldI, code), RequestSource.Local)));
        Assert.True(await h.ScalarAsync<long>("SELECT count(*) FROM abuse_signal WHERE kind = 'lost_activation_contact'") >= 2);
        Assert.True((await Verify(h, act.Entitlement)).Ok);
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Compromised_code_is_invalidated_without_touching_issued_entitlements_and_a_replacement_works()
    {
        await using var h = await Harness.CreateAsync(); using var before = new TestInstallation(); using var after = new TestInstallation(); using var legit = new TestInstallation();
        var (lic, codeId, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 5), useLimit: 5);
        var a1 = await h.Activation.ActivateAsync(await h.SignedActivationAsync(before, code), RequestSource.Local);
        h.Clock.Advance(TimeSpan.FromHours(1));
        var compromisedAt = h.Clock.GetUtcNow().UtcDateTime;
        h.Clock.Advance(TimeSpan.FromHours(1));
        var a2 = await h.Activation.ActivateAsync(await h.SignedActivationAsync(after, code), RequestSource.Local);
        var (newCodeId, newCode) = await h.Admin.ReplaceCodeAsync(codeId, "admin1", compromisedAt);
        Assert.Equal(ErrorCodes.ActivationCodeRevoked, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(legit, code), RequestSource.Local)));
        Assert.NotEqual(newCodeId, codeId);
        Assert.NotNull(await h.Activation.ActivateAsync(await h.SignedActivationAsync(legit, newCode), RequestSource.Local));
        // both earlier activations and their entitlements are unaffected; the post-compromise one is listed for review
        Assert.True((await Verify(h, a1.Entitlement)).Ok); Assert.True((await Verify(h, a2.Entitlement)).Ok);
        var (rr, _) = await h.SignedRefreshAsync(before, Guid.Parse(a1.ActivationId));
        Assert.NotNull(await h.Activation.RefreshAsync(Guid.Parse(a1.ActivationId), rr, RequestSource.Local));
        var review = await h.Admin.InvalidateCodeAsync(codeId, "admin1", compromisedAt);
        Assert.Equal([Guid.Parse(a2.ActivationId)], review);
        // a retry of the same installation's activation with the invalidated code is also refused (new request), though its stored response stays retrievable by request id
        Assert.Equal(ErrorCodes.ActivationCodeRevoked, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(before, code), RequestSource.Local)));
        Assert.Equal(3, await h.ScalarAsync<int>("SELECT active_count FROM licence WHERE id = $1", lic));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Revoke_stops_refresh_but_never_invalidates_the_issued_perpetual_entitlement()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var a = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);
        var aid = Guid.Parse(a.ActivationId);
        await h.Admin.RevokeAsync(aid, "admin1");
        var (rr, _) = await h.SignedRefreshAsync(inst, aid);
        Assert.Equal(ErrorCodes.ActivationRevoked, await Code(() => h.Activation.RefreshAsync(aid, rr, RequestSource.Local)));
        Assert.True((await Verify(h, a.Entitlement)).Ok);
        Assert.Equal(0, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Subscription_gets_a_status_token_and_status_is_not_available_for_perpetual()
    {
        await using var h = await Harness.CreateAsync(); using var s = new TestInstallation(); using var p = new TestInstallation();
        var (_, _, scode) = await h.NewLicenceWithCodeAsync(Harness.Subscription());
        var resp = await h.Activation.ActivateAsync(await h.SignedActivationAsync(s, scode), RequestSource.Local);
        Assert.NotNull(resp.StatusToken);
        var keys = new StaticKeySet(await h.TrustedAsync());
        Assert.True(Envelopes.TryDecode(Envelopes.StatusPrefix, resp.StatusToken!, out var payload, out var keyId, out var sig));
        Assert.True(P256.Verify(keys.Find(keyId)!.Spki, Canon.Message(SigningDomains.Status, payload), sig));
        Assert.False(P256.Verify(keys.Find(keyId)!.Spki, Canon.Message(SigningDomains.Entitlement, payload), sig));   // domain separation
        var sub = (await Verify(h, resp.Entitlement)).Payload!;
        Assert.Equal("subscription", sub.Model); Assert.Equal("0", sub.PermanentMajor); Assert.Equal("30", sub.VerifyIntervalDays);
        var aid = Guid.Parse(resp.ActivationId);
        var (sr, _) = await h.SignedRefreshAsync(s, aid, "status");
        Assert.StartsWith("HSTS2.", (await h.Activation.StatusAsync(aid, sr, RequestSource.Local)).StatusToken);
        // a refresh-signed proof cannot be replayed as a status request (op is part of the signed bytes)
        var (rf, _) = await h.SignedRefreshAsync(s, aid, "refresh");
        Assert.Equal(ErrorCodes.ProofInvalid, await Code(() => h.Activation.StatusAsync(aid, rf, RequestSource.Local)));

        var (_, _, pcode) = await h.NewLicenceWithCodeAsync();
        var pa = await h.Activation.ActivateAsync(await h.SignedActivationAsync(p, pcode), RequestSource.Local);
        var (pr, _) = await h.SignedRefreshAsync(p, Guid.Parse(pa.ActivationId), "status");
        Assert.Equal(ErrorCodes.StatusNotApplicable, await Code(() => h.Activation.StatusAsync(Guid.Parse(pa.ActivationId), pr, RequestSource.Local)));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Expired_subscription_beyond_grace_is_not_activated()
    {
        await using var h = await Harness.CreateAsync(); using var s = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Subscription());
        h.Clock.Advance(TimeSpan.FromDays(366 + 31));
        Assert.Equal(ErrorCodes.LicenceSuspended, await Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(s, code), RequestSource.Local)));
    }

    [PgFact]
    public async Task Key_rotation_keeps_old_entitlements_valid_and_a_compromised_key_needs_the_allow_list()
    {
        await using var h = await Harness.CreateAsync(); using var a = new TestInstallation(); using var b = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 3), useLimit: 5);
        var old = await h.Activation.ActivateAsync(await h.SignedActivationAsync(a, code), RequestSource.Local);
        await h.RotateAsync("test-key-2");
        var fresh = await h.Activation.ActivateAsync(await h.SignedActivationAsync(b, code), RequestSource.Local);
        var vOld = await Verify(h, old.Entitlement); var vNew = await Verify(h, fresh.Entitlement);
        Assert.Equal("test-key-1", vOld.KeyId); Assert.Equal("test-key-2", vNew.KeyId);
        Assert.True(vOld.Ok && vNew.Ok);
        var states = (await h.TrustedAsync()).ToDictionary(k => k.KeyId, k => k.State);
        Assert.Equal(KeyState.Retired, states["test-key-1"]); Assert.Equal(KeyState.Active, states["test-key-2"]);
        await h.Keys.MarkCompromisedAsync("test-key-1", "owner");
        Assert.Equal("license_key_revoked", (await Verify(h, old.Entitlement)).Error);
        // the allow-list is the set of payload hashes the service really issued under that key
        var allow = await h.Keys.AllowListAsync("test-key-1");
        Assert.Single(allow);
        var exp = new EntitlementExpectation("HASM", "standard", "standalone", a.InstallationId, a.Thumbprint, old.ActivationId, 1, null);
        var trusted = await h.TrustedAsync();
        Assert.True(EntitlementVerifier.Verify(old.Entitlement, exp, trusted, h.Clock.GetUtcNow().UtcDateTime, allow).Ok);
        Assert.Equal("license_key_revoked", EntitlementVerifier.Verify(old.Entitlement, exp with { ActivationId = null }, trusted, h.Clock.GetUtcNow().UtcDateTime, allow).Code);   // never on first import
        // forged-file probe: same key, same activation id and serial, attacker installation, maximal rights
        var real = EntitlementVerifier.Verify(old.Entitlement, new StaticKeySet(trusted), x => allow.Contains(x)).Payload!;
        var forged = real with { InstallationId = "inst-attacker-0001", InstallationKey = new string('c', 64), Seats = "100000", MaxCompanies = "10000", PermanentMajor = "99" };
        var fbytes = forged.ToCanonicalBytes();
        var fsig = P256.NormalizeLowS(await h.Signer.SignAsync(Canon.Message(SigningDomains.Entitlement, fbytes), default));
        var forgedLine = Envelopes.Encode(Envelopes.EntitlementPrefix, fbytes, "test-key-1", fsig);
        Assert.Equal("license_key_revoked", EntitlementVerifier.Verify(forgedLine, exp with { InstallationId = "inst-attacker-0001", InstallationKeyThumbprint = new string('c', 64) }, trusted, h.Clock.GetUtcNow().UtcDateTime, allow).Code);
        // only one active signing key can exist
        await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE signing_key SET state = 'active' WHERE key_id = 'test-key-1'"));
    }

    [PgFact]
    public async Task Rate_limit_hook_refuses_before_any_state_is_touched()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        h.Options.AttemptsPerSource = 3; h.Options.AttemptsGlobal = 100;
        h.Limiter = new InMemoryRateLimiter(h.Clock, h.Options);
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var codes = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            try { await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, Codes.Generate()), RequestSource.Local); }
            catch (LicensingException e) { codes.Add(e.Code); }
        }
        Assert.Contains(ErrorCodes.RateLimited, codes);
        // the window moves on: allowed again
        h.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.NotNull(await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local));
        await AssertInvariants(h);
    }

    [PgFact]
    public async Task Hostile_input_gets_stable_client_errors_never_crashes()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var good = await h.SignedActivationAsync(inst, code);
        var hostile = new ActivationRequest?[]
        {
            null!, good with { RequestId = "x" }, good with { RequestId = new string('a', 500) }, good with { ChallengeId = "nope" }, good with { Product = "A B" },
            good with { ActivationCode = new string('X', 5000) }, good with { Installation = good.Installation with { InstallationId = "'; drop table licence;--" } },
            good with { Installation = good.Installation with { KeyProtection = "magic" } }, good with { Build = good.Build with { Version = new string('1', 100) } },
            good with { Build = good.Build with { Major = -4 } }, good with { Installation = good.Installation with { PublicKeySpki = new string('A', 20000) } }, good with { Proof = "!!!" },
        };
        foreach (var r in hostile)
        {
            var e = await Assert.ThrowsAsync<LicensingException>(() => h.Activation.ActivateAsync(r!, RequestSource.Local));
            Assert.Contains(e.Code, new[] { ErrorCodes.RequestInvalid, ErrorCodes.ProofInvalid });
        }
        Assert.Equal(ErrorCodes.RequestInvalid, await Code(() => h.Activation.CreateChallengeAsync(new ChallengeRequest("bad id!"), RequestSource.Local)));
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM licence"));   // nothing dropped
        Assert.NotNull(await h.Activation.ActivateAsync(good, RequestSource.Local));   // the genuine request still works
    }
}
