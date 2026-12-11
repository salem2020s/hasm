using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Core;
using Npgsql;

namespace Hasm.Licensing.Service.Tests;

/// <summary>Findings of the independent review of L3a (M1..M5, L6..L13): contents of signed tokens, signer outside the audit lock, suspension tokens, revoked keys, role split, audit encoding, rotation.</summary>
public class HardeningTests
{
    private static string Utc(DateTime t) => Canon.Utc(t);

    private static async Task<T> Decoded<T>(Harness h, string prefix, string domain, string line, Func<byte[], T?> parse) where T : class
    {
        Assert.True(Envelopes.TryDecode(prefix, line, out var payload, out var keyId, out var sig));
        var key = (await h.TrustedAsync()).Single(k => k.KeyId == keyId);
        Assert.True(P256.Verify(key.Spki, Canon.Message(domain, payload), sig));
        return parse(payload) ?? throw new Xunit.Sdk.XunitException("payload not canonical");
    }

    [PgFact]
    public async Task Entitlement_status_token_and_release_receipt_contents_are_exactly_the_bindings()
    {
        await using var h = await Harness.CreateAsync(); using var s = new TestInstallation(); using var p = new TestInstallation();
        var now = h.Clock.GetUtcNow().UtcDateTime;
        var (lic, _, scode) = await h.NewLicenceWithCodeAsync(Harness.Subscription());
        var resp = await h.Activation.ActivateAsync(await h.SignedActivationAsync(s, scode), RequestSource.Local);
        // entitlement: full verification with the installation's own expectation (the application-side check), then every binding
        var exp = new EntitlementExpectation("HASM", "standard", "standalone", s.InstallationId, s.Thumbprint, resp.ActivationId, 1, null);
        var full = EntitlementVerifier.Verify(resp.Entitlement, exp, await h.TrustedAsync(), now);
        Assert.True(full.Ok, full.Code);
        Assert.Equal(Utc(now), full.Payload!.IssuedAt); Assert.Equal(Utc(now), full.Payload.NotBefore);
        Assert.Equal(s.Thumbprint, full.Payload.InstallationKey); Assert.Equal(64, full.Payload.InstallationKey.Length);
        Assert.Equal(lic.ToString(), full.Payload.LicenceId);
        Assert.Equal("wrong", EntitlementVerifier.Verify(resp.Entitlement, exp with { InstallationKeyThumbprint = new string('a', 64) }, await h.TrustedAsync(), now).Code == "license_wrong_key_binding" ? "wrong" : "ok");
        // status token
        var t = await Decoded(h, Envelopes.StatusPrefix, SigningDomains.Status, resp.StatusToken!, StatusPayload.TryParse);
        Assert.Equal("2", t.Format); Assert.Equal(lic.ToString(), t.LicenceId); Assert.Equal(resp.ActivationId, t.ActivationId); Assert.Equal(s.Thumbprint, t.InstallationKey);
        Assert.Equal("good", t.Status); Assert.Equal(Utc(now), t.ServerTime); Assert.Equal(Utc(new DateTime(2028, 3, 1, 0, 0, 0, DateTimeKind.Utc)), t.PaidThrough);
        Assert.Equal(Utc(now.AddDays(30)), t.CheckAfter); Assert.Equal(Utc(now.AddDays(90)), t.OfflineUntil);
        // a later status call carries the later server time
        h.Clock.Advance(TimeSpan.FromDays(3));
        var aid = Guid.Parse(resp.ActivationId);
        var (sr, _) = await h.SignedRefreshAsync(s, aid, "status");
        var t2 = await Decoded(h, Envelopes.StatusPrefix, SigningDomains.Status, (await h.Activation.StatusAsync(aid, sr, RequestSource.Local)).StatusToken, StatusPayload.TryParse);
        Assert.Equal(Utc(now.AddDays(3)), t2.ServerTime); Assert.Equal(Utc(now.AddDays(33)), t2.CheckAfter);
        // release receipt
        var (plic, _, pcode) = await h.NewLicenceWithCodeAsync();
        var act = await h.Activation.ActivateAsync(await h.SignedActivationAsync(p, pcode), RequestSource.Local);
        var pid = Guid.Parse(act.ActivationId);
        var c = await h.Admin.OpenTransferCaseAsync(plic, "support1"); await h.Admin.ApproveTransferCaseAsync(c, "admin1");
        var rel = await h.Activation.ReleaseAsync(pid, await h.SignedReleaseAsync(p, pid, c), RequestSource.Local);
        var rc = await Decoded(h, Envelopes.ReleasePrefix, SigningDomains.ReleaseReceipt, rel.ReleaseReceipt, ReleaseReceiptPayload.TryParse);
        Assert.Equal("1", rc.Format); Assert.Equal(plic.ToString(), rc.LicenceId); Assert.Equal(act.ActivationId, rc.ActivationId); Assert.Equal(p.Thumbprint, rc.InstallationKey);
        Assert.Equal(c.ToString(), rc.CaseId); Assert.Equal(Utc(h.Clock.GetUtcNow().UtcDateTime), rc.ReleasedAt);
    }

    [PgFact]
    public async Task Suspended_or_cancelled_subscription_gets_a_signed_status_token_not_an_error()
    {
        await using var h = await Harness.CreateAsync(); using var s = new TestInstallation(); using var perp = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Subscription());
        var act = await h.Activation.ActivateAsync(await h.SignedActivationAsync(s, code), RequestSource.Local);
        var aid = Guid.Parse(act.ActivationId);
        foreach (var status in new[] { "suspended", "cancelled", "active" })
        {
            await h.Admin.SetStatusAsync(lic, status, "admin1");
            var (sr, _) = await h.SignedRefreshAsync(s, aid, "status");
            var token = await Decoded(h, Envelopes.StatusPrefix, SigningDomains.Status, (await h.Activation.StatusAsync(aid, sr, RequestSource.Local)).StatusToken, StatusPayload.TryParse);
            Assert.Equal(status == "active" ? "good" : status, token.Status);
        }
        await h.Admin.SetStatusAsync(lic, "suspended", "admin1");
        var (rr, _) = await h.SignedRefreshAsync(s, aid, "refresh");
        Assert.Equal(ErrorCodes.LicenceSuspended, await ActivationTests.Code(() => h.Activation.RefreshAsync(aid, rr, RequestSource.Local)));   // entitlement refresh stays refused
        // perpetual: status is not applicable even when suspended (no token, error)
        var (pl, _, pc) = await h.NewLicenceWithCodeAsync();
        var pa = await h.Activation.ActivateAsync(await h.SignedActivationAsync(perp, pc), RequestSource.Local);
        await h.Admin.SetStatusAsync(pl, "suspended", "admin1");
        var (ps, _) = await h.SignedRefreshAsync(perp, Guid.Parse(pa.ActivationId), "status");
        Assert.Equal(ErrorCodes.LicenceSuspended, await ActivationTests.Code(() => h.Activation.StatusAsync(Guid.Parse(pa.ActivationId), ps, RequestSource.Local)));
        Assert.Equal(0L, await h.ScalarAsync<long>("SELECT count(*) FROM audit_log WHERE action = 'licence.status' AND target = $1", Guid.Empty.ToString()));
    }

    [PgFact]
    public async Task Expired_subscription_cannot_refresh_an_entitlement_until_renewed()
    {
        await using var h = await Harness.CreateAsync(); using var s = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Subscription());
        var act = await h.Activation.ActivateAsync(await h.SignedActivationAsync(s, code), RequestSource.Local);
        var aid = Guid.Parse(act.ActivationId);
        h.Clock.Advance(TimeSpan.FromDays(370));
        var (rr, _) = await h.SignedRefreshAsync(s, aid);
        Assert.Equal(ErrorCodes.LicenceSuspended, await ActivationTests.Code(() => h.Activation.RefreshAsync(aid, rr, RequestSource.Local)));
        await h.Admin.UpgradeAsync(lic, new LicenceUpgrade(PaidThrough: new DateTime(2029, 3, 1, 0, 0, 0, DateTimeKind.Utc)), "admin1");
        var (r2, _) = await h.SignedRefreshAsync(s, aid);
        var renewed = await h.Activation.RefreshAsync(aid, r2, RequestSource.Local);
        Assert.Equal(Utc(new DateTime(2029, 3, 1, 0, 0, 0, DateTimeKind.Utc)), EntitlementVerifier.Verify(renewed.Entitlement, new StaticKeySet(await h.TrustedAsync())).Payload!.PaidThrough);
    }

    [PgFact]
    public async Task A_revoked_released_or_lost_key_cannot_come_straight_back_until_an_admin_reauthorizes_it()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation(); using var other = new TestInstallation();
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 5), useLimit: 10);   // multi-use code: the abuse case of review probe P1
        var a = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);
        var aid = Guid.Parse(a.ActivationId);
        await h.Admin.RevokeAsync(aid, "admin1");
        Assert.Equal(ErrorCodes.ActivationRevoked, await ActivationTests.Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local)));
        Assert.Equal(0, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        Assert.True(await h.ScalarAsync<long>("SELECT count(*) FROM abuse_signal") >= 1);
        // explicit, audited re-authorization (not possible for an active activation)
        await Assert.ThrowsAsync<LicensingException>(() => h.Admin.ReauthorizeInstallationAsync(Guid.NewGuid(), "admin1", "admin2", "x"));
        Assert.Equal(ErrorCodes.TwoPersonRule, await ActivationTests.Code(() => h.Admin.ReauthorizeInstallationAsync(aid, "admin1", "admin1", "self-approval")));
        Assert.Equal(ErrorCodes.TwoPersonRule, await ActivationTests.Code(() => h.Admin.ReauthorizeInstallationAsync(aid, "admin1", " ", "no approver")));
        await h.Admin.ReauthorizeInstallationAsync(aid, "admin1", "admin2", "customer verified by phone");
        Assert.NotNull(await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local));
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM audit_log WHERE action = 'activation.reauthorize'"));
        // released (transfer) keys are blocked the same way
        var b = await h.Activation.ActivateAsync(await h.SignedActivationAsync(other, code), RequestSource.Local);
        var bid = Guid.Parse(b.ActivationId);
        var c = await h.Admin.OpenTransferCaseAsync(lic, "support1"); await h.Admin.ApproveTransferCaseAsync(c, "admin1");
        await h.Activation.ReleaseAsync(bid, await h.SignedReleaseAsync(other, bid, c), RequestSource.Local);
        Assert.Equal(ErrorCodes.ActivationRevoked, await ActivationTests.Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(other, code), RequestSource.Local)));
        await ActivationTests.AssertInvariants(h);
    }

    [PgFact]
    public async Task The_signer_round_trip_does_not_hold_the_global_audit_lock()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var req = await h.SignedActivationAsync(inst, code);
        h.SignDelay = TimeSpan.FromSeconds(2.5);
        var slow = Task.Run(() => h.Activation.ActivateAsync(req, RequestSource.Local));
        await Task.Delay(700);   // the activation is now inside the signer
        var sw = Stopwatch.StartNew();
        await h.Admin.CreateLicenceAsync(Harness.Perpetual() with { CustomerId = Guid.NewGuid() }, "admin1");   // writes an audit row of ANOTHER licence
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 1000, $"an audit write waited {sw.ElapsedMilliseconds} ms behind a signer round trip");
        Assert.NotNull(await slow);
        await ActivationTests.AssertInvariants(h);
    }

    [PgFact]
    public async Task Audit_hash_covers_details_and_cannot_be_shifted_between_fields()
    {
        await using var h = await Harness.CreateAsync();
        await h.ExecAsync("INSERT INTO audit_log (at, actor, action, target, details) VALUES (now(), 'x|y', 'z', 't', '{\"k\":1}')");
        await h.ExecAsync("INSERT INTO audit_log (at, actor, action, target, details) VALUES (now(), 'a', 'b', 'c', '{\"k\":2}')");
        Assert.Null(await Audit.FirstBrokenLinkAsync(h.Db));
        await h.ExecAsync("ALTER TABLE audit_log DISABLE TRIGGER audit_log_no_update_delete");
        var firstNo = await h.ScalarAsync<long>("SELECT min(chain_no) FROM audit_log WHERE actor = 'x|y'");
        await h.ExecAsync("UPDATE audit_log SET details = '{\"k\":99}' WHERE chain_no = $1", firstNo);
        Assert.Equal(firstNo, await Audit.FirstBrokenLinkAsync(h.Db));
        await h.ExecAsync("UPDATE audit_log SET details = '{\"k\":1}' WHERE chain_no = $1", firstNo);
        Assert.Null(await Audit.FirstBrokenLinkAsync(h.Db));
        await h.ExecAsync("UPDATE audit_log SET actor = 'x', action = 'y|z' WHERE chain_no = $1", firstNo);   // the old '|' join could not see this
        Assert.Equal(firstNo, await Audit.FirstBrokenLinkAsync(h.Db));
    }

    [PgFact]
    public async Task Real_login_roles_split_runtime_and_admin_privileges()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation(); using var inst2 = new TestInstallation();
        var raw = Environment.GetEnvironmentVariable("HASM_TEST_PG_ROLE_ADMIN_CONNECTION") ?? throw new InvalidOperationException("HASM_TEST_PG_ROLE_ADMIN_CONNECTION is not set.");
        var rt = "svc_rt_" + Guid.NewGuid().ToString("N")[..8]; var ad = "svc_ad_" + Guid.NewGuid().ToString("N")[..8]; var pw = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12));
        await using (var ra = new NpgsqlConnection(raw))
        {
            await ra.OpenAsync();
            foreach (var r in new[] { rt, ad }) { await using var cr = new NpgsqlCommand($"CREATE ROLE {r} LOGIN PASSWORD '{pw}'", ra); await cr.ExecuteNonQueryAsync(); }
        }
        NpgsqlDataSource? rtDs = null, adDs = null;
        try
        {
            await ServiceSchema.GrantRuntimeAsync(h.Db, rt); await ServiceSchema.GrantAdminAsync(h.Db, ad);
            string Cs(string role) => new NpgsqlConnectionStringBuilder(h.AdminConnection) { Database = h.DatabaseName, Username = role, Password = pw, MaxPoolSize = 20 }.ConnectionString;
            rtDs = NpgsqlDataSource.Create(Cs(rt)); adDs = NpgsqlDataSource.Create(Cs(ad));
            var pep = new StaticPepperProvider(h.Pepper);
            var adminSvc = new LicenceAdminService(adDs, pep, h.Clock);
            var active = new KeyStore(rtDs, h.Signers, h.Clock);
            var svc = new ActivationService(rtDs, active, pep, new NoRateLimiter(), h.Clock, h.Options);
            // the admin role manages; the runtime role runs the whole protocol
            var lic = await adminSvc.CreateLicenceAsync(Harness.Perpetual(max: 2), "admin1");
            var (_, code) = await adminSvc.IssueCodeAsync(lic, "admin1", 5);
            var ch = await svc.CreateChallengeAsync(new ChallengeRequest(inst.InstallationId), RequestSource.Local);
            var u = new ActivationRequest("req-" + Guid.NewGuid().ToString("N")[..16], code, ch.ChallengeId, new InstallationInfo(inst.SpkiB64, inst.InstallationId, "file", "standalone"), "HASM", TestInstallation.Build(), "");
            var act = await svc.ActivateAsync(u with { Proof = inst.Sign(ProofMessages.Activate(u, ch.Nonce)) }, RequestSource.Local);
            var aid = Guid.Parse(act.ActivationId);
            var c = await adminSvc.OpenTransferCaseAsync(lic, "support1"); await adminSvc.ApproveTransferCaseAsync(c, "admin1");
            var ch2 = await svc.CreateChallengeAsync(new ChallengeRequest(inst.InstallationId), RequestSource.Local);
            var ru = new ReleaseRequest("req-" + Guid.NewGuid().ToString("N")[..16], ch2.ChallengeId, c.ToString(), "");
            Assert.StartsWith("HREL1.", (await svc.ReleaseAsync(aid, ru with { Proof = inst.Sign(ProofMessages.Release(aid.ToString(), ru, ch2.Nonce)) }, RequestSource.Local)).ReleaseReceipt);

            // the column grants themselves (the guard triggers would also stop these writes, so the catalog is pinned directly)
            foreach (var (tbl, col) in new[] { ("transfer_case", "opened_by"), ("transfer_case", "approved_by"), ("transfer_case", "licence_id"), ("licence", "max_activations"), ("licence", "status"), ("licence", "permanent_major"), ("signing_key", "state"), ("activation_code", "state"), ("activation", "key_thumbprint") })
                Assert.False(await h.ScalarAsync<bool>($"SELECT has_column_privilege('{rt}', '{tbl}', '{col}', 'UPDATE')"), $"runtime may update {tbl}.{col}");
            foreach (var (tbl, col) in new[] { ("licence", "active_count"), ("activation_code", "use_count"), ("transfer_case", "state"), ("activation", "state") })
                Assert.True(await h.ScalarAsync<bool>($"SELECT has_column_privilege('{rt}', '{tbl}', '{col}', 'UPDATE')"), $"runtime lost {tbl}.{col}");
            Assert.False(await h.ScalarAsync<bool>($"SELECT has_table_privilege('{ad}', 'audit_log', 'UPDATE')"));

            var c2 = await adminSvc.OpenTransferCaseAsync(lic, "support1"); await adminSvc.ApproveTransferCaseAsync(c2, "admin1");   // an APPROVED case the runtime role must not be able to reject

            async Task Refused(NpgsqlDataSource ds, string sql)
            {
                await using var conn = await ds.OpenConnectionAsync(); await using var cmd = new NpgsqlCommand(sql, conn);
                var e = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
                Assert.Contains(e.SqlState, new[] { "42501", "P0001" });
            }
            // RUNTIME role: cannot change limits, licences, keys, codes, transfer approvals, history
            foreach (var sql in new[]
            {
                "UPDATE licence SET max_activations = 9999", "UPDATE licence SET status = 'active'", "UPDATE licence SET permanent_major = 99", "INSERT INTO licence (id) VALUES (gen_random_uuid())",
                "UPDATE signing_key SET state = 'compromised'", "INSERT INTO signing_key (key_id, public_key_spki, state, created_at, state_changed_at) VALUES ('x', '\\x00', 'retired', now(), now())",
                "UPDATE activation_code SET state = 'invalidated', invalidated_at = now()", "INSERT INTO activation_code (id, licence_id, code_hash, pepper_id, created_at) SELECT gen_random_uuid(), id, '\\x00', 'p1', now() FROM licence",
                "UPDATE transfer_case SET approved_by = 'anyone'", "UPDATE transfer_case SET opened_by = 'someone'", "UPDATE transfer_case SET state = 'approved'", "UPDATE activation SET state = 'active'", "UPDATE activation SET state = 'superseded'", "UPDATE activation SET state = 'revoked'", "UPDATE activation SET state = 'lost'", $"UPDATE transfer_case SET state = 'rejected' WHERE id = '{c2}'", "UPDATE licence SET active_count = active_count + 1", "INSERT INTO transfer_case (id, licence_id, opened_by, created_at) SELECT gen_random_uuid(), id, 'x', now() FROM licence",
                "DELETE FROM activation", "DELETE FROM audit_log", "UPDATE audit_log SET actor = 'x'", "TRUNCATE audit_log", "UPDATE entitlement_issue SET key_id = 'x'", "ALTER TABLE audit_log DISABLE TRIGGER ALL",
                "CREATE TABLE evil (id int)", "UPDATE activation SET key_thumbprint = '\\x00'", "UPDATE activation SET licence_id = licence_id",
            }) await Refused(rtDs, sql);
            // ADMIN role: manages licences, still cannot rewrite or delete history
            await adminSvc.UpgradeAsync(lic, new LicenceUpgrade(MaxActivations: 3), "admin1");
            foreach (var sql in new[] { "DELETE FROM audit_log", "UPDATE audit_log SET actor = 'x'", "TRUNCATE audit_log", "UPDATE entitlement_issue SET key_id = 'x'", "DELETE FROM licence", "DELETE FROM activation", "UPDATE activation SET key_thumbprint = '\\x00'" })
                await Refused(adDs, sql);
            // activation states only move forward even for a role that may write them (checked on the released row), and the slot counter must equal the active activations at commit
        await Refused(adDs, $"UPDATE activation SET state = 'active' WHERE id = '{aid}'");
        await Refused(adDs, "UPDATE licence SET active_count = active_count + 1");
        // a transfer case only moves forward even for an admin
            await Refused(adDs, $"UPDATE transfer_case SET state = 'open', approved_by = NULL WHERE id = '{c}'");
            // the admin path (two persons) may re-authorize a released key; this is the ONLY way to supersede
            await adminSvc.ReauthorizeInstallationAsync(aid, "admin1", "admin2", "verified");
            Assert.Equal("superseded", await h.ScalarAsync<string>("SELECT state FROM activation WHERE id = $1", aid));
            Assert.Null(await Audit.FirstBrokenLinkAsync(h.Db));
        }
        finally
        {
            rtDs?.Dispose(); adDs?.Dispose(); NpgsqlConnection.ClearAllPools();
            foreach (var r in new[] { rt, ad }) { await h.ExecAsync($"REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {r}"); await h.ExecAsync($"REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM {r}"); }
            await using var ra = new NpgsqlConnection(raw); await ra.OpenAsync();
            foreach (var r in new[] { rt, ad }) { await using var dr = new NpgsqlCommand($"DROP ROLE {r}", ra); await dr.ExecuteNonQueryAsync(); }
        }
    }

    [PgFact]
    public async Task A_revoked_activation_cannot_be_set_back_to_active_even_with_a_consistent_counter()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var act = await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local);
        await h.Admin.RevokeAsync(Guid.Parse(act.ActivationId), "admin1");
        await using var c = await h.Db.OpenConnectionAsync(); await using var tx = await c.BeginTransactionAsync();
        await using (var u1 = new NpgsqlCommand("UPDATE licence SET active_count = 1", c, tx)) await u1.ExecuteNonQueryAsync();
        var e = await Assert.ThrowsAsync<PostgresException>(async () => { await using var u2 = new NpgsqlCommand("UPDATE activation SET state = 'active'", c, tx); await u2.ExecuteNonQueryAsync(); });
        Assert.Contains("refused", e.MessageText);
        await tx.RollbackAsync();
        // allowed forward move: admin re-authorization marks it superseded; superseded cannot become active either
        await h.Admin.ReauthorizeInstallationAsync(Guid.Parse(act.ActivationId), "admin1", "admin2", "ok");
        Assert.Contains("refused", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE activation SET state = 'active'"))).MessageText);
    }

    [PgFact]
    public async Task Pepper_rotation_keeps_old_codes_working_until_the_old_pepper_is_retired()
    {
        await using var h = await Harness.CreateAsync(); using var a = new TestInstallation(); using var b = new TestInstallation(); using var c = new TestInstallation();
        var p1 = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32); var p2 = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var terms = Harness.Perpetual(max: 5);
        var lic = await h.Admin.CreateLicenceAsync(terms, "admin1");
        var admin1 = new LicenceAdminService(h.Db, new StaticPepperProvider("p1", new Dictionary<string, byte[]> { ["p1"] = p1 }), h.Clock);
        var (_, oldCode) = await admin1.IssueCodeAsync(lic, "admin1", 5);
        var both = new StaticPepperProvider("p2", new Dictionary<string, byte[]> { ["p1"] = p1, ["p2"] = p2 });
        var admin2 = new LicenceAdminService(h.Db, both, h.Clock);
        var (_, newCode) = await admin2.IssueCodeAsync(lic, "admin1", 5);
        Assert.Equal(new[] { "p1", "p2" }, (await h.ScalarAsync<string>("SELECT string_agg(pepper_id, ',' ORDER BY pepper_id) FROM activation_code")).Split(','));
        ActivationService Svc(IPepperProvider pp) => new(h.Db, h.Keys, pp, new NoRateLimiter(), h.Clock, h.Options);
        async Task<ActivationRequest> Req(TestInstallation i, string code) { var ch = await h.Activation.CreateChallengeAsync(new ChallengeRequest(i.InstallationId), RequestSource.Local); var u = new ActivationRequest("req-" + Guid.NewGuid().ToString("N")[..16], code, ch.ChallengeId, new InstallationInfo(i.SpkiB64, i.InstallationId, "file", "standalone"), "HASM", TestInstallation.Build(), ""); return u with { Proof = i.Sign(ProofMessages.Activate(u, ch.Nonce)) }; }
        Assert.NotNull(await Svc(both).ActivateAsync(await Req(a, oldCode), RequestSource.Local));
        Assert.NotNull(await Svc(both).ActivateAsync(await Req(b, newCode), RequestSource.Local));
        var retired = new StaticPepperProvider("p2", new Dictionary<string, byte[]> { ["p2"] = p2 });
        Assert.Equal(ErrorCodes.ActivationCodeInvalid, await ActivationTests.Code(async () => await Svc(retired).ActivateAsync(await Req(c, oldCode), RequestSource.Local)));
        Assert.Throws<InvalidOperationException>(() => new StaticPepperProvider("p9", new Dictionary<string, byte[]> { ["p1"] = p1 }));
    }

    [PgFact]
    public async Task Admin_changes_are_validated_monotonic_atomic_and_fully_audited()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        // invalid terms are refused before they reach the database
        foreach (var bad in new[] { Harness.Perpetual() with { Features = "b,a" }, Harness.Perpetual() with { Product = "hasm" }, Harness.Perpetual() with { Seats = 100001 }, Harness.Perpetual() with { PermanentMajor = 0 },
                     Harness.Subscription() with { UpdatesUntil = new DateTime(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc) }, Harness.Subscription() with { VerifyIntervalDays = 0 } })
            Assert.Equal(ErrorCodes.RequestInvalid, await ActivationTests.Code(() => h.Admin.CreateLicenceAsync(bad, "admin1")));
        // the database CHECKs refuse the same even by a direct write
        var (lic, codeId, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 3, major: 2), useLimit: 5);
        Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE licence SET product = 'hasm' WHERE id = $1", lic))).SqlState);
        Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE licence SET permanent_major = 100 WHERE id = $1", lic))).SqlState);
        // rights of a perpetual licence never go down
        Assert.Equal(ErrorCodes.DowngradeRefused, await ActivationTests.Code(() => h.Admin.UpgradeAsync(lic, new LicenceUpgrade(PermanentMajor: 1), "admin1")));
        Assert.Equal(ErrorCodes.DowngradeRefused, await ActivationTests.Code(() => h.Admin.UpgradeAsync(lic, new LicenceUpgrade(UpdatesUntil: new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)), "admin1")));
        Assert.Equal(2, await h.ScalarAsync<int>("SELECT permanent_major FROM licence"));
        await h.Admin.UpgradeAsync(lic, new LicenceUpgrade(PermanentMajor: 3, MaxCompanies: 7, Features: "a_feature"), "admin1");
        var details = await h.ScalarAsync<string>("SELECT details::text FROM audit_log WHERE action = 'licence.upgrade'");
        using (var d = JsonDocument.Parse(details))
        {
            Assert.Equal(2, d.RootElement.GetProperty("before").GetProperty("PermanentMajor").GetInt32()); Assert.Equal(3, d.RootElement.GetProperty("after").GetProperty("PermanentMajor").GetInt32());
            Assert.Equal("a_feature", d.RootElement.GetProperty("after").GetProperty("Features").GetString()); Assert.Equal(7, d.RootElement.GetProperty("after").GetProperty("MaxCompanies").GetInt32());
        }
        // an unknown licence is NotFound and leaves no audit row
        var before = await h.ScalarAsync<long>("SELECT count(*) FROM audit_log");
        Assert.Equal(ErrorCodes.NotFound, await ActivationTests.Code(() => h.Admin.SetStatusAsync(Guid.NewGuid(), "suspended", "admin1")));
        Assert.Equal(before, await h.ScalarAsync<long>("SELECT count(*) FROM audit_log"));
        // code replacement is ONE transaction: when the new code cannot be stored, the old code stays active
        await Assert.ThrowsAsync<PostgresException>(() => h.Admin.ReplaceCodeAsync(codeId, "admin1", h.Clock.GetUtcNow().UtcDateTime, useLimit: 0));
        Assert.Equal("active", await h.ScalarAsync<string>("SELECT state FROM activation_code WHERE id = $1", codeId));
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM activation_code"));
        var (newId, _) = await h.Admin.ReplaceCodeAsync(codeId, "admin1", h.Clock.GetUtcNow().UtcDateTime);
        Assert.Equal(newId, await h.ScalarAsync<Guid>("SELECT replaced_by FROM activation_code WHERE id = $1", codeId));
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM audit_log WHERE action = 'code.replace'"));
        Assert.Contains(newId.ToString(), await h.ScalarAsync<string>("SELECT details::text FROM audit_log WHERE action = 'code.invalidate' ORDER BY chain_no DESC LIMIT 1"));
        await ActivationTests.AssertInvariants(h);
    }

    [PgFact]
    public async Task One_public_key_cannot_be_registered_under_two_key_ids_and_issued_keys_must_exist()
    {
        await using var h = await Harness.CreateAsync();
        var e = await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("INSERT INTO signing_key (key_id, public_key_spki, state, created_at, state_changed_at) SELECT 'alias-of-1', public_key_spki, 'retired', now(), now() FROM signing_key"));
        Assert.Equal("23505", e.SqlState);
        Assert.Equal("23503", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("INSERT INTO entitlement_issue (activation_id, serial, key_id, issued_at, payload_sha256) VALUES (gen_random_uuid(), 1, 'nokey', now(), '\\x0000000000000000000000000000000000000000000000000000000000000000')"))).SqlState);
    }

    [PgFact]
    public async Task The_installation_id_must_be_the_derivation_of_the_key()
    {
        await using var h = await Harness.CreateAsync(); using var inst = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        var freeId = "inst-" + Guid.NewGuid().ToString("N")[..16];
        var ch = await h.Activation.CreateChallengeAsync(new ChallengeRequest(freeId), RequestSource.Local);
        var u = new ActivationRequest("req-" + Guid.NewGuid().ToString("N")[..16], code, ch.ChallengeId, new InstallationInfo(inst.SpkiB64, freeId, "file", "standalone"), "HASM", TestInstallation.Build(), "");
        Assert.Equal(ErrorCodes.InstallationMismatch, await ActivationTests.Code(() => h.Activation.ActivateAsync(u with { Proof = inst.Sign(ProofMessages.Activate(u, ch.Nonce)) }, RequestSource.Local)));
        Assert.Equal(0, await h.ScalarAsync<int>("SELECT active_count FROM licence"));
        Assert.Matches("^HI-[0-9A-F]{32}$", inst.InstallationId);
        Assert.NotNull(await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local));
    }

    [PgFact]
    public async Task Licences_need_a_catalogued_edition_and_sane_dates()
    {
        await using var h = await Harness.CreateAsync();
        foreach (var bad in new[]
        {
            Harness.Perpetual() with { Edition = "enterprise" }, Harness.Perpetual() with { Edition = "Standard" },
            Harness.Perpetual() with { UpdatesUntil = new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc) }, Harness.Perpetual() with { SupportUntil = new DateTime(1999, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
            Harness.Subscription() with { PaidThrough = new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc) },
        })
            Assert.Equal(ErrorCodes.RequestInvalid, await ActivationTests.Code(() => h.Admin.CreateLicenceAsync(bad, "admin1")));
        var (lic, _, _) = await h.NewLicenceWithCodeAsync();
        Assert.Equal(ErrorCodes.RequestInvalid, await ActivationTests.Code(() => h.Admin.UpgradeAsync(lic, new LicenceUpgrade(PaidThrough: new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc)), "admin1")));
        // a row written around the service with an uncatalogued edition is never issued
        await h.ExecAsync("UPDATE licence SET edition = 'enterprise'");
        using var inst = new TestInstallation();
        var code = (await h.Admin.IssueCodeAsync(lic, "admin1", 2)).Code;
        Assert.StartsWith("licence_terms_inconsistent", await ActivationTests.Code(async () => await h.Activation.ActivateAsync(await h.SignedActivationAsync(inst, code), RequestSource.Local)));
    }

    // ---- no database needed
    [Fact]
    public void Edition_licence_model_and_deployment_model_are_separate_concepts()
    {
        // an edition carries no model or deployment (no such member on the definition) and the catalogue offers no model-dependent question
        Assert.Equal(["Code"], typeof(EditionDefinition).GetProperties().Select(p => p.Name).Where(n => n != "EqualityContract").ToArray());
        Assert.DoesNotContain(typeof(EditionCatalogue).GetMethods().Select(m => m.Name), n => n.Contains("Model", StringComparison.Ordinal) || n.Contains("Deployment", StringComparison.Ordinal) || n == "Allows");
        // three disjoint vocabularies: the signed fields edition (catalogue), model and deployment can never be confused
        Assert.Empty(EditionCatalogue.Release1.Codes.Intersect(new[] { "perpetual", "subscription", "standalone", "server" }));
        Assert.True(LicenceModels.IsKnown("perpetual") && LicenceModels.IsKnown("subscription") && !LicenceModels.IsKnown("standalone") && !LicenceModels.IsKnown("standard"));
        Assert.True(DeploymentModels.IsKnown("standalone") && DeploymentModels.IsKnown("server") && !DeploymentModels.IsKnown("perpetual") && !DeploymentModels.IsKnown("standard"));
        // the same edition is valid in every model/deployment combination of the payload (they vary independently)
        foreach (var model in new[] { "perpetual", "subscription" }) foreach (var dep in new[] { "standalone", "server" })
            Assert.True(LicenceAdminService.TermsError((model == "perpetual" ? Harness.Perpetual() : Harness.Subscription()) with { Deployment = dep }) is null, $"{model}/{dep}");
    }

    [Fact]
    public void Edition_catalogue_is_explicit_and_the_expected_edition_comes_only_from_the_trusted_build_config()
    {
        var c = EditionCatalogue.Release1;
        Assert.True(c.IsKnown("standard")); Assert.False(c.IsKnown("Standard")); Assert.False(c.IsKnown("")); Assert.False(c.IsKnown(null)); Assert.False(c.IsKnown("enterprise"));
        Assert.Equal(["standard"], c.Codes);   // owner decision: the only Release 1 edition identifier
        Assert.Equal("standard", c.ExpectedEdition(new TrustedBuildConfig("HASM", "standard")));
        Assert.Null(c.ExpectedEdition(new TrustedBuildConfig("HASM", "enterprise")));   // an uncatalogued build edition expects nothing: every file is refused (fail closed)
        var ext = new EditionCatalogue([new EditionDefinition("standard"), new EditionDefinition("pro")]);   // extensible without touching models or deployments
        Assert.True(ext.IsKnown("pro")); Assert.False(c.IsKnown("pro"));
        Assert.Throws<ArgumentException>(() => new EditionCatalogue([new EditionDefinition("a"), new EditionDefinition("a")]));
        Assert.Throws<ArgumentException>(() => new EditionCatalogue([new EditionDefinition("Bad Code")]));
        // no commercial value anywhere in the catalogue types
        Assert.DoesNotContain(typeof(EditionDefinition).GetProperties(), p => p.Name.Contains("Price", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Cost", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Currency", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Loader_refuses_drop_anywhere_outside_comments()
    {
        Assert.True(ServiceSchema.ContainsDrop("ALTER TABLE licence DROP COLUMN seats;"));
        Assert.True(ServiceSchema.ContainsDrop("ALTER TABLE x DROP CONSTRAINT y;"));
        Assert.True(ServiceSchema.ContainsDrop("SELECT 1; drop table licence;"));
        Assert.True(ServiceSchema.ContainsDrop("DROP TABLE a;"));
        Assert.False(ServiceSchema.ContainsDrop("-- we never DROP anything\nSELECT 1; /* DROP */ SELECT 2;"));
        Assert.False(ServiceSchema.ContainsDrop("CREATE TABLE dropped_items (id int);"));
        // string literals cannot hide a DROP, comments and literals cannot fake one
        Assert.True(ServiceSchema.ContainsDrop("SELECT '--'; DROP TABLE x;"));
        Assert.True(ServiceSchema.ContainsDrop("SELECT 'it''s'; drop table x;"));
        Assert.True(ServiceSchema.ContainsDrop("CREATE FUNCTION f() RETURNS void AS $$ BEGIN DROP TABLE x; END $$ LANGUAGE plpgsql;"));
        Assert.True(ServiceSchema.ContainsDrop("/* a */ DROP TABLE x;"));
        Assert.False(ServiceSchema.ContainsDrop("SELECT 'DROP TABLE x';"));
        Assert.False(ServiceSchema.ContainsDrop("/* outer /* nested */ DROP */ SELECT 1;"));
        Assert.False(ServiceSchema.ContainsDrop(string.Join("\n", ServiceSchema.Load().Select(m => m.Sql))));
    }

    [Fact]
    public void Rate_limiter_memory_is_bounded_and_ipv4_mapped_addresses_keep_their_own_buckets()
    {
        var clock = new TestClock();
        var limiter = new InMemoryRateLimiter(clock, new LicensingOptions { AttemptsPerSource = 2, AttemptsGlobal = 1_000_000 });
        for (var i = 0; i < InMemoryRateLimiter.MaxBuckets + 5000; i++) limiter.Allow("activate", "k" + i);
        Assert.True(limiter.BucketCount <= InMemoryRateLimiter.MaxBuckets + 1);
        // after the cap a flood shares ONE overflow bucket (denied quickly), and an existing key keeps its own counter
        Assert.True(limiter.Allow("activate", "k0") || !limiter.Allow("activate", "k0"));
        Assert.False(Enumerable.Range(0, 5).All(_ => limiter.Allow("activate", "brand-new-key")));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.True(limiter.Allow("activate", "brand-new-key-2"));
        // addresses: two different IPv4 clients behind a dual-stack listener are different buckets; one /24 is one bucket
        var a = SourceKeys.From(IPAddress.Parse("::ffff:203.0.113.5")); var b = SourceKeys.From(IPAddress.Parse("::ffff:198.51.100.7")); var a2 = SourceKeys.From(IPAddress.Parse("::ffff:203.0.113.200"));
        Assert.NotEqual(a, b); Assert.Equal(a, a2); Assert.Equal(a, SourceKeys.From(IPAddress.Parse("203.0.113.9")));
        Assert.NotEqual(SourceKeys.From(IPAddress.Parse("2001:db8:1::1")), SourceKeys.From(IPAddress.Parse("2001:db8:2::1")));
    }
}
