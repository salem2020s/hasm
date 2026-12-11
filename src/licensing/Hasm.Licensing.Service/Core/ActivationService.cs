using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hasm.Licensing.Contracts;
using Npgsql;

namespace Hasm.Licensing.Service.Core;

/// <summary>
/// The /v1 activation protocol (architecture 6). Correctness comes from the DATABASE: row lock on the licence, conditional slot update, CHECK and unique constraints, single-use challenge,
/// request-id idempotency. No in-process lock or "one instance" assumption exists (several service instances may run).
/// </summary>
public sealed class ActivationService(NpgsqlDataSource db, KeyStore keys, IPepperProvider pepper, IRateLimiter limiter, TimeProvider clock, LicensingOptions options)
{
    private static readonly Regex RequestIdRx = new("^[A-Za-z0-9-]{8,64}$", RegexOptions.Compiled);
    private static readonly Regex InstallationIdRx = new("^[A-Za-z0-9-]{8,64}$", RegexOptions.Compiled);
    private static readonly Regex ProductRx = new("^[A-Za-z][A-Za-z0-9_-]{0,31}$", RegexOptions.Compiled);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ---------------------------------------------------------------- challenge
    public async Task<ChallengeResponse> CreateChallengeAsync(ChallengeRequest req, RequestSource src, CancellationToken ct = default)
    {
        if (!limiter.Allow("challenge", src.Key) || !limiter.Allow("challenge-global", "*")) throw new LicensingException(ErrorCodes.RateLimited, 429);
        if (req.InstallationId is null || !InstallationIdRx.IsMatch(req.InstallationId)) throw new LicensingException(ErrorCodes.RequestInvalid);
        var id = Guid.NewGuid(); var nonce = RandomNumberGenerator.GetBytes(32); var now = Now; var exp = now + options.ChallengeLifetime;
        await using var c = await db.OpenConnectionAsync(ct);
        await c.Exec(null, "INSERT INTO challenge (id, installation_id, nonce, created_at, expires_at) VALUES ($1,$2,$3,$4,$5)", id, req.InstallationId, nonce, now, exp);
        return new ChallengeResponse(id.ToString(), Canon.B64(nonce), Canon.Utc(exp));
    }

    // ---------------------------------------------------------------- activation
    public async Task<ActivationResponse> ActivateAsync(ActivationRequest r, RequestSource src, CancellationToken ct = default)
    {
        Validate(r);
        if (!limiter.Allow("activate", src.Key) || !limiter.Allow("activate-global", "*")) throw new LicensingException(ErrorCodes.RateLimited, 429);
        var hash = RequestHash(r);
        if (await TryStoredAsync<ActivationResponse>(r.RequestId, hash, ct) is { } stored) return stored;

        var spki = Canon.TryFromB64(r.Installation.PublicKeySpki)!;
        var challengeId = Guid.Parse(r.ChallengeId);
        await VerifyProofAsync(challengeId, r.Installation.InstallationId, spki, r.Proof, nonce => ProofMessages.Activate(r, nonce), ct);

        try
        {
            return await IdempotentAsync(r.RequestId, hash, async (c, tx, audit) =>
            {
                await ConsumeChallengeAsync(c, tx, challengeId);
                return await ActivateCoreAsync(c, tx, audit, r, spki, ct);
            }, ct);
        }
        catch (LicensingException e) when (e.Code != ErrorCodes.RequestConflict)
        {
            await BurnChallengeAsync(challengeId);   // a refused attempt never leaves a reusable challenge behind
            throw;
        }
    }

    private async Task<ActivationResponse> ActivateCoreAsync(NpgsqlConnection c, NpgsqlTransaction tx, Audit.Pending audit, ActivationRequest r, byte[] spki, CancellationToken ct)
    {
        var now = Now;
        var normalized = Codes.Normalize(r.ActivationCode);
        // Always compute the HMACs (uniform cost, one per configured pepper id), whatever the format result.
        var hashes = pepper.Ids.Select(id => Codes.Hash(pepper.Get(id), normalized ?? "invalid")).ToArray();
        if (normalized is null) throw new LicensingException(ErrorCodes.ActivationCodeInvalid);

        Guid licenceId, codeId;
        await using (var cmd = c.Cmd(tx, "SELECT licence_id, id FROM activation_code WHERE code_hash = ANY($1)", (object)hashes))
        await using (var rd0 = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await rd0.ReadAsync(ct)) throw new LicensingException(ErrorCodes.ActivationCodeInvalid);
            licenceId = rd0.GetGuid(0); codeId = rd0.GetGuid(1);
        }
        var lic = await LicenceRow.LoadAsync(c, tx, licenceId, forUpdate: true) ?? throw new LicensingException(ErrorCodes.ActivationCodeInvalid);   // the licence row lock serialises everything below
        string codeState; int useLimit, useCount;
        await using (var cmd = c.Cmd(tx, "SELECT state, use_limit, use_count FROM activation_code WHERE id = $1", codeId))
        await using (var rd = await cmd.ExecuteReaderAsync(ct))
        {
            await rd.ReadAsync(ct);
            codeState = rd.GetString(0); useLimit = rd.GetInt32(1); useCount = rd.GetInt32(2);
        }

        if (!string.Equals(r.Product, lic.Product, StringComparison.Ordinal)) throw new LicensingException(ErrorCodes.ProductMismatch);
        if (!string.Equals(r.Installation.Deployment, lic.Deployment, StringComparison.Ordinal)) throw new LicensingException(ErrorCodes.DeploymentMismatch);
        if (lic.Status != "active") throw new LicensingException(ErrorCodes.LicenceSuspended);
        if (lic.Model == "subscription" && lic.PaidThrough!.Value.AddDays(lic.ExpiryGraceDays!.Value) <= now) throw new LicensingException(ErrorCodes.LicenceSuspended);
        if (!BuildEntitled(lic, r.Build)) throw new LicensingException(ErrorCodes.VersionNotEntitled);

        var thumb = P256.Thumbprint(spki);
        ActivationRow? existing = null;
        await using (var cmd = c.Cmd(tx, $"SELECT {ActivationRow.Columns} FROM activation WHERE licence_id = $1 AND key_thumbprint = $2 AND state = 'active'", licenceId, thumb))
        await using (var rd = await cmd.ExecuteReaderAsync(ct))
            if (await rd.ReadAsync(ct)) existing = ActivationRow.Read(rd);

        if (existing is not null)
        {
            // Same installation key: retry, reinstall keeping the key, restore on the same machine. No slot, no code use.
            if (!string.Equals(existing.InstallationId, r.Installation.InstallationId, StringComparison.Ordinal)) throw new LicensingException(ErrorCodes.InstallationMismatch);
            await c.Exec(tx, "UPDATE activation SET last_seen = $2, build_version = $3 WHERE id = $1", existing.Id, now, r.Build.Version);
            if (codeState != "active") throw new LicensingException(ErrorCodes.ActivationCodeRevoked);
            audit.Add("installation:" + existing.Id.ToString("N")[..8], "activation.reuse", existing.Id.ToString());
            return await IssueResponseAsync(c, tx, lic, existing, ct);
        }

        // A key whose activation was LOST, REVOKED or RELEASED never comes straight back (clone / "revoke is ineffective" abuse): the vendor is told and an admin must re-authorize it explicitly (ReauthorizeInstallationAsync).
        var prior = await c.Scalar(tx, "SELECT state FROM activation WHERE licence_id = $1 AND key_thumbprint = $2 AND state IN ('lost','revoked','released') ORDER BY state_changed_at DESC LIMIT 1", licenceId, thumb) as string;
        if (prior is not null)
        {
            await SignalAsync("lost_activation_contact", licenceId, null);
            throw new LicensingException(prior == "lost" ? ErrorCodes.ActivationLost : ErrorCodes.ActivationRevoked);
        }

        if (codeState != "active") throw new LicensingException(ErrorCodes.ActivationCodeRevoked);
        // One-time / limited-use code: counted per distinct installation, enforced by a conditional update and the CHECK constraint.
        if (await c.Exec(tx, "UPDATE activation_code SET use_count = use_count + 1 WHERE id = $1 AND state = 'active' AND use_count < use_limit", codeId) != 1)
            throw new LicensingException(ErrorCodes.ActivationCodeInvalid);
        // Atomic slot accounting: conditional update under the licence row lock; the licence_slots CHECK is the last line of defence.
        if (await c.Exec(tx, "UPDATE licence SET active_count = active_count + 1 WHERE id = $1 AND active_count < max_activations", licenceId) != 1)
            throw new LicensingException(ErrorCodes.ActivationLimitReached);

        var id = Guid.NewGuid();
        await c.Exec(tx,
            "INSERT INTO activation (id, licence_id, code_id, installation_id, key_thumbprint, public_key_spki, key_protection, deployment, state, serial_counter, build_version, first_seen, last_seen, state_changed_at) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,'active',0,$9,$10,$10,$10)",
            id, licenceId, codeId, r.Installation.InstallationId, thumb, spki, r.Installation.KeyProtection, r.Installation.Deployment, r.Build.Version, now);
        var created = new ActivationRow(id, licenceId, codeId, r.Installation.InstallationId, thumb, spki, r.Installation.KeyProtection, r.Installation.Deployment, "active", 0);
        audit.Add("installation:" + id.ToString("N")[..8], "activation.create", id.ToString(), $"{{\"licence\":\"{licenceId}\"}}");
        return await IssueResponseAsync(c, tx, lic, created, ct);
    }

    // ---------------------------------------------------------------- refresh / status / release
    public Task<ActivationResponse> RefreshAsync(Guid activationId, RefreshRequest r, RequestSource src, CancellationToken ct = default) =>
        RefreshOrStatusAsync<ActivationResponse>("refresh", activationId, r, src, async (c, tx, lic, act) => await IssueResponseAsync(c, tx, lic, act, ct), ct);

    public Task<StatusResponse> StatusAsync(Guid activationId, RefreshRequest r, RequestSource src, CancellationToken ct = default) =>
        RefreshOrStatusAsync<StatusResponse>("status", activationId, r, src, async (c, tx, lic, act) =>
        {
            if (lic.Model != "subscription") throw new LicensingException(ErrorCodes.StatusNotApplicable);
            return new StatusResponse(await IssueStatusTokenAsync(c, tx, lic, act, ct));
        }, ct);

    private async Task<T> RefreshOrStatusAsync<T>(string op, Guid activationId, RefreshRequest r, RequestSource src, Func<NpgsqlConnection, NpgsqlTransaction, LicenceRow, ActivationRow, Task<T>> work, CancellationToken ct) where T : class
    {
        if (r is null || !RequestIdRx.IsMatch(r.RequestId ?? "") || !Guid.TryParse(r.ChallengeId, out var challengeId) || r.Build is null || !ValidBuild(r.Build) || r.EntitlementSerial < 0) throw new LicensingException(ErrorCodes.RequestInvalid);
        var proof = Canon.TryFromB64(r.Proof ?? "");
        if (proof is not { Length: 64 }) throw new LicensingException(ErrorCodes.RequestInvalid);
        if (!limiter.Allow(op, src.Key) || !limiter.Allow(op + "-global", "*")) throw new LicensingException(ErrorCodes.RateLimited, 429);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { op, activationId, r }));
        if (await TryStoredAsync<T>(r.RequestId, hash, ct) is { } stored) return stored;

        ActivationRow act;
        await using (var c0 = await db.OpenConnectionAsync(ct))
            act = await ActivationRow.LoadAsync(c0, null, activationId, false) ?? throw new LicensingException(ErrorCodes.NotFound, 404);
        await VerifyProofAsync(challengeId, act.InstallationId, act.Spki, r.Proof!, nonce => ProofMessages.Refresh(op, activationId.ToString(), r, nonce), ct);
        try
        {
            return await IdempotentAsync(r.RequestId, hash, async (c, tx, audit) =>
            {
                await ConsumeChallengeAsync(c, tx, challengeId);
                var lic = (await LicenceRow.LoadAsync(c, tx, act.LicenceId, forUpdate: true))!;
                var cur = (await ActivationRow.LoadAsync(c, tx, activationId, forUpdate: true))!;
                switch (cur.State)
                {
                    case "lost": await SignalAsync("lost_activation_contact", cur.LicenceId, cur.Id); throw new LicensingException(ErrorCodes.ActivationLost);
                    case "active": break;
                    default: throw new LicensingException(ErrorCodes.ActivationRevoked);
                }
                // A suspended/cancelled SUBSCRIPTION gets a SIGNED status token with that status (design 3.3/5.3: the client turns read-only from it); every other refusal stays an error.
                if (lic.Status != "active" && !(op == "status" && lic.Model == "subscription")) throw new LicensingException(ErrorCodes.LicenceSuspended);
                await c.Exec(tx, "UPDATE activation SET last_seen = $2, build_version = $3 WHERE id = $1", cur.Id, Now, r.Build.Version);
                return await work(c, tx, lic, cur);
            }, ct);
        }
        catch (LicensingException e) when (e.Code != ErrorCodes.RequestConflict)
        {
            await BurnChallengeAsync(challengeId);
            throw;
        }
    }

    public async Task<ReleaseResponse> ReleaseAsync(Guid activationId, ReleaseRequest r, RequestSource src, CancellationToken ct = default)
    {
        if (r is null || !RequestIdRx.IsMatch(r.RequestId ?? "") || !Guid.TryParse(r.ChallengeId, out var challengeId) || !Guid.TryParse(r.CaseId, out var caseId)) throw new LicensingException(ErrorCodes.RequestInvalid);
        if (Canon.TryFromB64(r.Proof ?? "") is not { Length: 64 }) throw new LicensingException(ErrorCodes.RequestInvalid);
        if (!limiter.Allow("release", src.Key) || !limiter.Allow("release-global", "*")) throw new LicensingException(ErrorCodes.RateLimited, 429);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { op = "release", activationId, r }));
        if (await TryStoredAsync<ReleaseResponse>(r.RequestId, hash, ct) is { } stored) return stored;
        ActivationRow act;
        await using (var c0 = await db.OpenConnectionAsync(ct))
            act = await ActivationRow.LoadAsync(c0, null, activationId, false) ?? throw new LicensingException(ErrorCodes.NotFound, 404);
        await VerifyProofAsync(challengeId, act.InstallationId, act.Spki, r.Proof, nonce => ProofMessages.Release(activationId.ToString(), r, nonce), ct);
        try
        {
            return await IdempotentAsync(r.RequestId, hash, async (c, tx, audit) =>
            {
                await ConsumeChallengeAsync(c, tx, challengeId);
                var lic = (await LicenceRow.LoadAsync(c, tx, act.LicenceId, forUpdate: true))!;
                var cur = (await ActivationRow.LoadAsync(c, tx, activationId, forUpdate: true))!;
                if (cur.State != "active") throw new LicensingException(ErrorCodes.InvalidState);
                // A release is only valid under an APPROVED transfer case of this licence (two-person rule is a table constraint).
                if (await c.Exec(tx, "UPDATE transfer_case SET state = 'completed', resolved_at = $3 WHERE id = $1 AND licence_id = $2 AND state = 'approved'", caseId, cur.LicenceId, Now) != 1)
                    throw new LicensingException(ErrorCodes.TransferCaseRequired);
                await FreeSlotAsync(c, tx, cur, "released");
                var payload = new ReleaseReceiptPayload("1", lic.Id.ToString(), cur.Id.ToString(), P256.ThumbprintHex(cur.Spki), caseId.ToString(), Canon.Utc(Now)).ToCanonicalBytes();
                var receipt = await keys.SignEnvelopeAsync(c, tx, Envelopes.ReleasePrefix, SigningDomains.ReleaseReceipt, payload, ct);
                audit.Add("installation:" + cur.Id.ToString("N")[..8], "activation.release", cur.Id.ToString(), $"{{\"case\":\"{caseId}\"}}");
                return new ReleaseResponse(receipt);
            }, ct);
        }
        catch (LicensingException e) when (e.Code != ErrorCodes.RequestConflict)
        {
            await BurnChallengeAsync(challengeId);
            throw;
        }
    }

    internal static async Task FreeSlotAsync(NpgsqlConnection c, NpgsqlTransaction tx, ActivationRow act, string newState)
    {
        // The state guard makes freeing exactly-once: only an ACTIVE activation frees a slot.
        if (await c.Exec(tx, "UPDATE activation SET state = $2, state_changed_at = now() WHERE id = $1 AND state = 'active'", act.Id, newState) != 1) throw new LicensingException(ErrorCodes.InvalidState);
        await c.Exec(tx, "UPDATE licence SET active_count = active_count - 1 WHERE id = $1", act.LicenceId);
    }

    // ---------------------------------------------------------------- issuance
    private async Task<ActivationResponse> IssueResponseAsync(NpgsqlConnection c, NpgsqlTransaction tx, LicenceRow lic, ActivationRow act, CancellationToken ct)
    {
        var now = Now;
        // A subscription past its paid-through date needs a renewal first (an entitlement with notBefore >= paidThrough would be refused by every verifier).
        if (lic.Model == "subscription" && lic.PaidThrough!.Value <= now) throw new LicensingException(ErrorCodes.LicenceSuspended);
        var serial = (int)(await c.Scalar(tx, "UPDATE activation SET serial_counter = serial_counter + 1 WHERE id = $1 RETURNING serial_counter", act.Id))!;
        var payload = new EntitlementPayload(
            "2", lic.Product, lic.Id.ToString(), act.Id.ToString(), serial.ToString(CultureInfo.InvariantCulture), lic.Model, lic.Deployment, act.InstallationId, P256.ThumbprintHex(act.Spki),
            lic.Edition, lic.Features, lic.MaxCompanies.ToString(CultureInfo.InvariantCulture), lic.SeatMode, lic.Seats.ToString(CultureInfo.InvariantCulture), lic.ClientActivation,
            lic.PermanentMajor.ToString(CultureInfo.InvariantCulture), Date(lic.UpdatesUntil), Date(lic.SupportUntil), Date(lic.PaidThrough),
            Num(lic.ExpiryGraceDays), Num(lic.VerifyIntervalDays), Num(lic.OfflineGraceDays), Num(lic.RenewalNoticeDays), Canon.Utc(now), Canon.Utc(now));
        if (!EditionCatalogue.Release1.Allows(lic.Edition, lic.Model)) throw new LicensingException("licence_terms_inconsistent:edition", 500);   // never issue an uncatalogued edition
        if (payload.ConsistencyError() is { } bad) throw new LicensingException("licence_terms_inconsistent:" + bad, 500);   // S-6: the service refuses to issue incomplete terms
        var bytes = payload.ToCanonicalBytes();
        var line = await keys.SignEnvelopeAsync(c, tx, Envelopes.EntitlementPrefix, SigningDomains.Entitlement, bytes, ct);
        Envelopes.TryDecode(Envelopes.EntitlementPrefix, line, out _, out var keyId, out _);
        await c.Exec(tx, "INSERT INTO entitlement_issue (activation_id, serial, key_id, issued_at, payload_sha256) VALUES ($1,$2,$3,$4,$5)", act.Id, serial, keyId, now, SHA256.HashData(bytes));
        string? token = lic.Model == "subscription" ? await IssueStatusTokenAsync(c, tx, lic, act, ct) : null;
        return new ActivationResponse(act.Id.ToString(), lic.Id.ToString(), line, token, Canon.Utc(now));
    }

    private async Task<string> IssueStatusTokenAsync(NpgsqlConnection c, NpgsqlTransaction tx, LicenceRow lic, ActivationRow act, CancellationToken ct)
    {
        var now = Now;
        var check = now.AddDays(lic.VerifyIntervalDays!.Value);
        var p = new StatusPayload("2", lic.Id.ToString(), act.Id.ToString(), P256.ThumbprintHex(act.Spki), lic.Status == "active" ? "good" : lic.Status,
            Canon.Utc(now), Canon.Utc(lic.PaidThrough!.Value), Canon.Utc(check), Canon.Utc(check.AddDays(lic.OfflineGraceDays!.Value)));
        return await keys.SignEnvelopeAsync(c, tx, Envelopes.StatusPrefix, SigningDomains.Status, p.ToCanonicalBytes(), ct);
    }

    private static string Date(DateTime? d) => d is null ? "" : Canon.Utc(d.Value);
    private static string Num(int? n) => n is null ? "" : n.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Architecture 4.4: the build is entitled iff major &lt;= permanentMajor OR majorGaDate &lt;= updatesUntil (subscription: any build while the subscription is in force).</summary>
    internal static bool BuildEntitled(LicenceRow lic, BuildInfo b)
    {
        if (lic.Model == "subscription") return true;
        if (b.Major <= lic.PermanentMajor) return true;
        return DateTime.TryParse(b.MajorGaDate, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var ga) && ga <= lic.UpdatesUntil;
    }

    // ---------------------------------------------------------------- proof of possession, challenge, idempotency
    private async Task VerifyProofAsync(Guid challengeId, string installationId, byte[] spki, string proofB64, Func<string, byte[]> canonical, CancellationToken ct)
    {
        byte[] nonce; string chInstall; DateTime expires;
        await using (var c = await db.OpenConnectionAsync(ct))
        await using (var cmd = c.Cmd(null, "SELECT nonce, installation_id, expires_at FROM challenge WHERE id = $1", challengeId))
        await using (var rd = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await rd.ReadAsync(ct)) throw new LicensingException(ErrorCodes.ChallengeInvalid);
            nonce = (byte[])rd[0]; chInstall = rd.GetString(1); expires = rd.GetDateTime(2);
        }
        // A consumed challenge is NOT refused here: the single-use decision is the atomic UPDATE inside the transaction (a duplicate delivery of an already answered request must reach the stored response).
        if (expires <= Now || !string.Equals(chInstall, installationId, StringComparison.Ordinal)) throw new LicensingException(ErrorCodes.ChallengeInvalid);
        var sig = Canon.TryFromB64(proofB64);
        if (sig is not { Length: 64 }) throw new LicensingException(ErrorCodes.ProofInvalid);
        var message = Canon.Message(SigningDomains.ActivationProof, canonical(Canon.B64(nonce)));
        if (!P256.Verify(spki, message, sig, requireLowS: false)) throw new LicensingException(ErrorCodes.ProofInvalid);   // proofs are single-use, so signature malleability is harmless; signed documents stay LOW-S only
    }

    private async Task ConsumeChallengeAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid challengeId)
    {
        // Single use, atomic: of two concurrent consumers exactly one gets the row.
        if (await c.Exec(tx, "UPDATE challenge SET consumed_at = $2 WHERE id = $1 AND consumed_at IS NULL AND expires_at > $2", challengeId, Now) != 1)
            throw new LicensingException(ErrorCodes.ChallengeInvalid);
    }

    private async Task BurnChallengeAsync(Guid challengeId)
    {
        await using var c = await db.OpenConnectionAsync();
        await c.Exec(null, "UPDATE challenge SET consumed_at = $2 WHERE id = $1 AND consumed_at IS NULL", challengeId, Now);
    }

    private async Task SignalAsync(string kind, Guid licenceId, Guid? activationId)
    {
        await using var c = await db.OpenConnectionAsync();
        await c.Exec(null, "INSERT INTO abuse_signal (kind, licence_id, activation_id, at) VALUES ($1,$2,$3,$4)", kind, licenceId, activationId, Now);
    }

    private async Task<T?> TryStoredAsync<T>(string requestId, byte[] hash, CancellationToken ct) where T : class
    {
        await using var c = await db.OpenConnectionAsync(ct);
        await using var cmd = c.Cmd(null, "SELECT request_hash, response::text FROM request_log WHERE request_id = $1 AND response IS NOT NULL", requestId);
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        if (!await rd.ReadAsync(ct)) return null;
        if (!((byte[])rd[0]).AsSpan().SequenceEqual(hash)) throw new LicensingException(ErrorCodes.RequestConflict, 409);
        return JsonSerializer.Deserialize<T>(rd.GetString(1), Json_);
    }

    private static readonly JsonSerializerOptions Json_ = new(JsonSerializerDefaults.Web);

    private async Task<T> IdempotentAsync<T>(string requestId, byte[] hash, Func<NpgsqlConnection, NpgsqlTransaction, Audit.Pending, Task<T>> work, CancellationToken ct) where T : class
    {
        await using var c = await db.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        // The unique request id is claimed FIRST: a concurrent duplicate waits here for the winner and then reads the stored response (or proceeds if the winner was refused).
        var claimed = await c.Exec(tx, "INSERT INTO request_log (request_id, request_hash, created_at) VALUES ($1,$2,$3) ON CONFLICT (request_id) DO NOTHING", requestId, hash, Now);
        if (claimed == 0)
        {
            await using var cmd = c.Cmd(tx, "SELECT request_hash, response::text FROM request_log WHERE request_id = $1", requestId);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            await rd.ReadAsync(ct);
            if (!((byte[])rd[0]).AsSpan().SequenceEqual(hash)) throw new LicensingException(ErrorCodes.RequestConflict, 409);
            if (rd.IsDBNull(1)) throw new LicensingException(ErrorCodes.InvalidState, 409);
            return JsonSerializer.Deserialize<T>(rd.GetString(1), Json_)!;
        }
        var audit = new Audit.Pending();
        var result = await work(c, tx, audit);
        await c.Exec(tx, "UPDATE request_log SET response = $2 WHERE request_id = $1", requestId, new Json(JsonSerializer.Serialize(result, Json_)));
        await audit.FlushAsync(c, tx, Now);   // LAST: the audit chain lock is held only from here to commit, never across the signer
        await tx.CommitAsync(ct);
        return result;
    }

    // ---------------------------------------------------------------- validation (hostile input, T-20)
    private static bool ValidBuild(BuildInfo b) => b.Version is { Length: >= 1 and <= 32 } && b.Major is >= 0 and <= 1000 && b.MajorGaDate is { Length: >= 8 and <= 32 };

    private static void Validate(ActivationRequest r)
    {
        if (r is null || r.Installation is null || r.Build is null || r.RequestId is null || r.ActivationCode is null || r.ChallengeId is null || r.Product is null || r.Proof is null)
            throw new LicensingException(ErrorCodes.RequestInvalid);
        if (!RequestIdRx.IsMatch(r.RequestId) || !Guid.TryParse(r.ChallengeId, out _) || !ProductRx.IsMatch(r.Product) || r.ActivationCode.Length > 64
            || r.Installation.InstallationId is null || !InstallationIdRx.IsMatch(r.Installation.InstallationId)
            || r.Installation.KeyProtection is not ("tpm" or "os" or "file") || r.Installation.Deployment is not ("standalone" or "server") || !ValidBuild(r.Build))
            throw new LicensingException(ErrorCodes.RequestInvalid);
        var spki = Canon.TryFromB64(r.Installation.PublicKeySpki ?? "");
        if (spki is null) throw new LicensingException(ErrorCodes.RequestInvalid);
        using var key = P256.TryImportSpki(spki);
        if (key is null) throw new LicensingException(ErrorCodes.ProofInvalid);
        // the installation id is DERIVED from the key (HI- + 32 hex of SHA-256 over a domain and the SPKI): no free-form id can be registered for a key (identity cannot drift from the key)
        if (!string.Equals(r.Installation.InstallationId, InstallationIds.Derive(spki), StringComparison.Ordinal)) throw new LicensingException(ErrorCodes.InstallationMismatch);
        if (Canon.TryFromB64(r.Proof) is not { Length: 64 }) throw new LicensingException(ErrorCodes.ProofInvalid);
    }

    private static byte[] RequestHash(ActivationRequest r) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(r));
}
