using Hasm.Infrastructure.Licensing.Identity;
using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Core;
using C = Hasm.Licensing.Contracts;

namespace Hasm.Licensing.Service.Tests;

/// <summary>
/// Integrated tree: the APPLICATION-side L2 client (real file key store, real proof classes and signer) produces every proof; the REAL service (PostgreSQL) verifies it.
/// Field lists, canonical bytes, domain and LOW-S must agree byte for byte; the characters the JSON default encoder escapes are included on purpose.
/// </summary>
public sealed class ClientServiceRoundTripTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-rt-" + Guid.NewGuid().ToString("N"));
    public ClientServiceRoundTripTests() { Directory.CreateDirectory(root); }
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private sealed class FixedSource : IWrapSecretSource { public byte Id => 2; public byte[]? TryGet() => System.Text.Encoding.ASCII.GetBytes("round-trip-secret-0123456789"); }

    private IInstallationKeyHandle NewClientKey() => new LinuxFileKeyStore(Path.Combine(root, Guid.NewGuid().ToString("N")), [new FixedSource()]).GetOrCreate().Handle;

    private static string Sig(IInstallationKeyHandle k, ProofMessage m) => Canon.B64(InstallationProofSigner.Sign(k, m) ?? throw new Xunit.Sdk.XunitException("client refused to sign"));

    // characters the System.Text.Json default encoder escapes ('+', '<', '>', '&', apostrophe, non-ASCII): both sides must agree on the bytes
    private const string AwkwardVersion = "1.0.0+rc<1>&'é";

    [Fact]
    public void Escaper_sensitive_canonical_bytes_are_pinned_on_the_service_side()
    {
        var nonce = Canon.B64(new byte[32]);
        var m = ProofMessages.Refresh("refresh", "00000000-0000-0000-0000-000000000001", new RefreshRequest("req-12345678", "c1", 3, new C.BuildInfo("1+<'é", 1, "2026-06-01"), ""), nonce);
        var text = System.Text.Encoding.UTF8.GetString(m);
        Assert.Contains("\"buildVersion\":\"1\\u002B\\u003C\\u0027\\u00E9\"", text);
    }

    [PgFact]
    public async Task L2_client_proofs_for_every_operation_are_verified_by_the_service()
    {
        await using var h = await Harness.CreateAsync();
        using var key = NewClientKey();
        var spki = key.PublicKeySpki;
        var installationId = InstallationProofCodec.DeriveInstallationId(spki);
        var spkiB64 = Canon.B64(spki);
        const string ga = "2026-06-01";
        var protection = "file";

        // ---- activate (subscription licence so that status is available too)
        var (lic, _, code) = await h.NewLicenceWithCodeAsync(Harness.Subscription());
        var ch = await h.Activation.CreateChallengeAsync(new ChallengeRequest(installationId), RequestSource.Local);
        var reqId = "req-" + Guid.NewGuid().ToString("N")[..16];
        var proof = new ActivateProof(reqId, code, ch.ChallengeId, ch.Nonce, spki, installationId, protection, "standalone", "HASM", AwkwardVersion, 1, ga);
        var act = await h.Activation.ActivateAsync(new ActivationRequest(reqId, code, ch.ChallengeId, new InstallationInfo(spkiB64, installationId, protection, "standalone"), "HASM", new C.BuildInfo(AwkwardVersion, 1, ga), Sig(key, proof)), RequestSource.Local);
        var aid = Guid.Parse(act.ActivationId);

        // the entitlement verifies with the expectation the client builds from its own key
        var exp = new EntitlementExpectation("HASM", "standard", "standalone", installationId, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(spki)).ToLowerInvariant(), act.ActivationId, 1, null);
        Assert.True(EntitlementVerifier.Verify(act.Entitlement, exp, await h.TrustedAsync(), h.Clock.GetUtcNow().UtcDateTime).Ok);
        // ... and with the APPLICATION-side L1 verifier (what a real installation runs): same file, same expectation, same keys
        var appKeys = (await h.TrustedAsync()).Select(k => new Hasm.Infrastructure.Licensing.EntitlementPublicKey(k.KeyId, k.Spki, k.State == KeyState.Compromised)).ToList();
        var appExp = new Hasm.Infrastructure.Licensing.EntitlementExpectation("HASM", "standard", "standalone", installationId, exp.InstallationKeyThumbprint, act.ActivationId, 1, null);
        var appVerdict = Hasm.Infrastructure.Licensing.EntitlementVerifier.Verify(act.Entitlement, appExp, appKeys, new DateTimeOffset(h.Clock.GetUtcNow().UtcDateTime, TimeSpan.Zero));
        Assert.True(appVerdict.Valid, appVerdict.Code);
        Assert.Equal("subscription", appVerdict.Entitlement!.Model);
        Assert.Equal(act.StatusToken is not null, true);

        // ---- refresh and status (op tag is inside the signed bytes)
        foreach (var op in new[] { "refresh", "status" })
        {
            var c2 = await h.Activation.CreateChallengeAsync(new ChallengeRequest(installationId), RequestSource.Local);
            var rid = "req-" + Guid.NewGuid().ToString("N")[..16];
            var rp = new RefreshProof(op, aid.ToString(), rid, c2.ChallengeId, c2.Nonce, 1, AwkwardVersion, 1, ga);
            var req = new RefreshRequest(rid, c2.ChallengeId, 1, new C.BuildInfo(AwkwardVersion, 1, ga), Sig(key, rp));
            if (op == "refresh")
            {
                var refreshed = (await h.Activation.RefreshAsync(aid, req, RequestSource.Local)).Entitlement;
                Assert.Equal("2", EntitlementVerifier.Verify(refreshed, new StaticKeySet(await h.TrustedAsync())).Payload!.Serial);
                var v2 = Hasm.Infrastructure.Licensing.EntitlementVerifier.Verify(refreshed, appExp with { MinSerial = 2 }, appKeys, new DateTimeOffset(h.Clock.GetUtcNow().UtcDateTime, TimeSpan.Zero));
                Assert.True(v2.Valid, v2.Code);
                // anti-downgrade on the application side: the first entitlement is refused once serial 2 was accepted
                Assert.Equal("license_downgraded", Hasm.Infrastructure.Licensing.EntitlementVerifier.Verify(act.Entitlement, appExp with { MinSerial = 2 }, appKeys, new DateTimeOffset(h.Clock.GetUtcNow().UtcDateTime, TimeSpan.Zero)).Code);
            }
            else Assert.StartsWith("HSTS2.", (await h.Activation.StatusAsync(aid, req, RequestSource.Local)).StatusToken);
        }

        // a client proof for one operation is refused for another
        var c3 = await h.Activation.CreateChallengeAsync(new ChallengeRequest(installationId), RequestSource.Local);
        var rid3 = "req-" + Guid.NewGuid().ToString("N")[..16];
        var asRefresh = new RefreshRequest(rid3, c3.ChallengeId, 1, new C.BuildInfo(AwkwardVersion, 1, ga), Sig(key, new RefreshProof("refresh", aid.ToString(), rid3, c3.ChallengeId, c3.Nonce, 1, AwkwardVersion, 1, ga)));
        Assert.Equal(ErrorCodes.ProofInvalid, await ActivationTests.Code(() => h.Activation.StatusAsync(aid, asRefresh, RequestSource.Local)));

        // ---- release under an approved transfer case
        var tc = await h.Admin.OpenTransferCaseAsync(lic, "support1"); await h.Admin.ApproveTransferCaseAsync(tc, "admin1");
        var c4 = await h.Activation.CreateChallengeAsync(new ChallengeRequest(installationId), RequestSource.Local);
        var rid4 = "req-" + Guid.NewGuid().ToString("N")[..16];
        var rel = await h.Activation.ReleaseAsync(aid, new ReleaseRequest(rid4, c4.ChallengeId, tc.ToString(), Sig(key, new ReleaseProof(aid.ToString(), rid4, c4.ChallengeId, c4.Nonce, tc.ToString()))), RequestSource.Local);
        Assert.StartsWith("HREL1.", rel.ReleaseReceipt);
        await ActivationTests.AssertInvariants(h);
    }
}
