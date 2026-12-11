using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Signing;
using Npgsql;

namespace Hasm.Licensing.Service.Core;

/// <summary>Key id registry and rotation (architecture 4.5). Public keys of retired keys stay listed forever: old perpetual entitlements keep verifying.</summary>
public sealed class KeyStore(NpgsqlDataSource db, SignerRegistry signers, TimeProvider clock) : IPublicKeySet
{
    public async Task RegisterActiveAsync(IEntitlementSigner signer, string actor)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        await c.Exec(tx, "UPDATE signing_key SET state = 'retired', state_changed_at = $1 WHERE state = 'active'", now);
        await c.Exec(tx, "INSERT INTO signing_key (key_id, public_key_spki, state, created_at, state_changed_at) VALUES ($1,$2,'active',$3,$3)", signer.KeyId, signer.PublicKeySpki, now);
        await Audit.Append(c, tx, now, actor, "key.rotate", signer.KeyId);
        await tx.CommitAsync();
    }

    public async Task MarkCompromisedAsync(string keyId, string actor)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        var n = await c.Exec(tx, "UPDATE signing_key SET state = 'compromised', state_changed_at = $2 WHERE key_id = $1", keyId, clock.GetUtcNow().UtcDateTime);
        if (n == 0) throw new LicensingException(ErrorCodes.NotFound, 404);
        await Audit.Append(c, tx, clock.GetUtcNow().UtcDateTime, actor, "key.compromised", keyId);
        await tx.CommitAsync();
    }

    /// <summary>
    /// The allow-list of a compromised key (architecture 4.5, amended in docs/PHASE-4.2-L3A-NOTES.md): the SHA-256 (lower-case hex) of the exact canonical payload of EVERY entitlement legitimately issued under that key.
    /// Clients accept a compromised-key file only if its payload hash is in this set (and never on first import).
    /// </summary>
    public async Task<IReadOnlySet<string>> AllowListAsync(string keyId)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var cmd = c.Cmd(null, "SELECT payload_sha256 FROM entitlement_issue WHERE key_id = $1", keyId);
        await using var r = await cmd.ExecuteReaderAsync();
        var set = new HashSet<string>(StringComparer.Ordinal);
        while (await r.ReadAsync()) set.Add(Convert.ToHexString((byte[])r[0]).ToLowerInvariant());
        return set;
    }

    public async Task<IReadOnlyList<TrustedKey>> ListAsync()
    {
        await using var c = await db.OpenConnectionAsync();
        await using var cmd = c.Cmd(null, "SELECT key_id, public_key_spki, state FROM signing_key ORDER BY created_at, key_id");
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<TrustedKey>();
        while (await r.ReadAsync()) list.Add(new TrustedKey(r.GetString(0), (byte[])r[1], r.GetString(2) switch { "active" => KeyState.Active, "retired" => KeyState.Retired, _ => KeyState.Compromised }));
        return list;
    }

    // Synchronous set view for verifiers (loaded on demand; the set is tiny).
    public TrustedKey? Find(string keyId) => ListAsync().GetAwaiter().GetResult().FirstOrDefault(k => k.KeyId == keyId);

    internal async Task<(IEntitlementSigner Signer, TrustedKey Key)> ActiveSignerAsync(NpgsqlConnection c, NpgsqlTransaction tx)
    {
        await using var cmd = c.Cmd(tx, "SELECT key_id, public_key_spki FROM signing_key WHERE state = 'active'");
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) throw new LicensingException("no_active_signing_key", 503);
        var id = r.GetString(0); var spki = (byte[])r[1];
        var s = signers.Find(id) ?? throw new LicensingException("no_active_signing_key", 503);
        return (s, new TrustedKey(id, spki, KeyState.Active));
    }

    /// <summary>Signs, normalises LOW-S and verifies locally against the registered public key before anything is issued.</summary>
    internal async Task<string> SignEnvelopeAsync(NpgsqlConnection c, NpgsqlTransaction tx, string prefix, string domain, byte[] payload, CancellationToken ct)
    {
        var (signer, key) = await ActiveSignerAsync(c, tx);
        var message = Canon.Message(domain, payload);
        var sig = P256.NormalizeLowS(await signer.SignAsync(message, ct));
        if (!P256.Verify(key.Spki, message, sig)) throw new LicensingException("signing_failed", 500);
        return Envelopes.Encode(prefix, payload, key.KeyId, sig);
    }
}
