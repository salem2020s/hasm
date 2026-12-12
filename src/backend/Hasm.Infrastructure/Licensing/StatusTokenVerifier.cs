using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hasm.Infrastructure.Licensing;

// Phase 4.2 L1 remainder (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 3.3, 6.3; D-566, D-569): verification of the signed subscription status token HSTS2. INERT: pure, DB-less, no I/O, nothing registered or called in production
// (pinned by the same wiring and reflection scans as the entitlement verifier). Migration-free. Fail closed: a refused token never changes anything and the caller keeps the previously verified token (or none).
//
// Line format (ASCII, no whitespace): "HSTS2." + b64url(payload) + "." + keyId + ":" + b64url(signature)   (one signature; max 8192 chars).
// payload   = canonical UTF-8 JSON, 9 string fields in fixed order: format ("2"), licenceId, activationId, installationKey, status, serverTime, paidThrough, checkAfter, offlineUntil (UTC second-precision times).
// signature = ECDSA P-256 over SHA-256 of ("HASM-STATUS-v2" 0x00 payload), IEEE P1363 64 bytes, LOW-S only. The domain differs from the entitlement domain: an entitlement signature never verifies a token and vice versa.
// A key marked compromised NEVER verifies a status token (engineering decision, D-048: a token is short-lived and re-fetched; the entitlement allow-list of 4.5 does not apply and no token allow-list exists), so a thief of a retired
// signing key cannot forge suspended/good tokens. The token is bound to the VERIFIED subscription entitlement (licence, activation and installation key), never to the clock.

/// <summary>The verified, canonical fields of an HSTS2 payload (all strings as signed; times parsed strictly).</summary>
public sealed record StatusTokenPayload(string LicenceId, string ActivationId, string InstallationKey, string Status, DateTimeOffset ServerTime, DateTimeOffset PaidThrough, DateTimeOffset CheckAfter, DateTimeOffset OfflineUntil);

public sealed record StatusTokenVerdict(bool Valid, string Code, StatusTokenInfo? Info, DateTimeOffset EffectiveTime)
{
    public static StatusTokenVerdict Refused(string code, DateTimeOffset tEff) => new(false, code, null, tEff);
}

public static class StatusTokenVerifier
{
    /// <summary>
    /// Upper bound by which a signed server time may exceed t_eff (D-580). The entitlement verifier refuses an issuedAt later than t_eff with no skew and notBefore with 60 s; a status token is fetched at the moment of use from the
    /// central service, so a modest allowance covers ordinary clock offset between the service and the installation while a token signed far ahead (a central clock fault or a stolen key) cannot push the persisted high-water
    /// (which only ever rises) into the future and lock every subscription of the installation read-only.
    /// </summary>
    public static readonly TimeSpan ServerTimeSkew = TimeSpan.FromHours(1);

    public const string Prefix = "HSTS2.";
    public const int MaxLength = EntitlementCodec.MaxFileLength;
    private static readonly byte[] Domain = Encoding.ASCII.GetBytes("HASM-STATUS-v2\0");
    private static readonly string[] Names = ["format", "licenceId", "activationId", "installationKey", "status", "serverTime", "paidThrough", "checkAfter", "offlineUntil"];
    private static readonly string[] Statuses = ["good", "suspended", "cancelled"];
    private const string P256Oid = "1.2.840.10045.3.1.7";

    public static byte[] SigningInput(byte[] payload) { var b = new byte[Domain.Length + payload.Length]; Domain.CopyTo(b, 0); payload.CopyTo(b, Domain.Length); return b; }

    public static byte[] Encode(StatusTokenPayload p)
    {
        string[] v = ["2", p.LicenceId, p.ActivationId, p.InstallationKey, p.Status, EntitlementCodec.FormatTime(p.ServerTime), EntitlementCodec.FormatTime(p.PaidThrough), EntitlementCodec.FormatTime(p.CheckAfter), EntitlementCodec.FormatTime(p.OfflineUntil)];
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = JavaScriptEncoder.Default, Indented = false }))
        {
            w.WriteStartObject();
            for (var i = 0; i < Names.Length; i++) w.WriteString(Names[i], v[i]);
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    public static string Assemble(byte[] payload, string keyId, byte[] signature) => Prefix + EntitlementCodec.Base64UrlEncode(payload) + "." + keyId + ":" + EntitlementCodec.Base64UrlEncode(signature);

    /// <summary>Strict parse: exactly the 9 string properties in canonical order, strict times, and re-encoding must reproduce the bytes. Semantic validity (ids, status) is checked by the verifier.</summary>
    public static bool TryDecode(byte[] bytes, out StatusTokenPayload payload, out string format)
    {
        payload = null!; format = "";
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var v = new string[Names.Length]; var i = 0;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (i >= Names.Length || prop.Name != Names[i] || prop.Value.ValueKind != JsonValueKind.String) return false;
                v[i++] = prop.Value.GetString()!;
            }
            if (i != Names.Length || v[0] != "2") return false;
            if (!EntitlementCodec.TryTime(v[5], out var st) || !EntitlementCodec.TryTime(v[6], out var pt) || !EntitlementCodec.TryTime(v[7], out var ca) || !EntitlementCodec.TryTime(v[8], out var ou)) return false;
            var p = new StatusTokenPayload(v[1], v[2], v[3], v[4], st, pt, ca, ou);
            if (!Encode(p).AsSpan().SequenceEqual(bytes)) return false;
            payload = p; format = v[0]; return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    /// <param name="entitlement">The ALREADY VERIFIED subscription entitlement the token must belong to (a perpetual entitlement never has a token).</param>
    /// <param name="previous">The stored verified token (null when none): an OLDER token is refused <c>status_token_stale</c> (replay of a former "good" token after a "suspended" one); the same signed time is accepted ONLY for identical content (idempotent re-import), never to replace a different token signed in the same second.</param>
    /// <param name="highWater">The persisted t_eff high-water.</param>
    public static StatusTokenVerdict Verify(string? token, EntitlementPayload? entitlement, IReadOnlyList<EntitlementPublicKey> keys, DateTimeOffset now, StatusTokenInfo? previous = null,
        DateTimeOffset? highWater = null, IReadOnlyCollection<string>? reservedKeyFingerprints = null)
    {
        var tEff = EffectiveTimeSafe(now, highWater);
        StatusTokenVerdict Refuse(string code) => StatusTokenVerdict.Refused(code, tEff);
        try
        {
            if (keys is null || entitlement is null) return Refuse("status_token_verification_error");
            if (entitlement.Model != "subscription") return Refuse("status_token_not_applicable");
            if (token is null || token.Length == 0 || token.Length > MaxLength || !token.StartsWith(Prefix, StringComparison.Ordinal)) return Refuse("status_token_malformed");
            var parts = token[Prefix.Length..].Split('.');
            if (parts.Length != 2) return Refuse("status_token_malformed");
            if (!EntitlementCodec.TryBase64UrlDecode(parts[0], out var payloadBytes) || !TryDecode(payloadBytes, out var p, out _)) return Refuse("status_token_malformed");
            var c = parts[1].IndexOf(':');
            if (c <= 0 || !EntitlementCodec.IsKeyId(parts[1][..c]) || !EntitlementCodec.TryBase64UrlDecode(parts[1][(c + 1)..], out var sig) || sig.Length != EntitlementCodec.SignatureLength) return Refuse("status_token_malformed");
            var id = parts[1][..c];
            if (!EntitlementCodec.IsLowS(sig)) return Refuse("status_token_signature_invalid");
            if (keys.Any(k => k is null || !EntitlementCodec.IsKeyId(k.KeyId ?? "")) || keys.Select(k => k.KeyId).Distinct(StringComparer.Ordinal).Count() != keys.Count) return Refuse("status_token_key_invalid");
            var reg = keys.FirstOrDefault(k => string.Equals(k.KeyId, id, StringComparison.Ordinal));
            if (reg is null) return Refuse("status_token_unknown_key");
            using var ecdsa = ImportP256(reg.SubjectPublicKeyInfo);
            if (ecdsa is null) return Refuse("status_token_key_invalid");
            if (reservedKeyFingerprints is not null && reservedKeyFingerprints.Contains(EntitlementCodec.PublicKeyFingerprint(ecdsa), StringComparer.OrdinalIgnoreCase)) return Refuse("status_token_key_invalid");
            if (!ecdsa.VerifyData(SigningInput(payloadBytes), sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return Refuse("status_token_signature_invalid");
            if (reg.Compromised) return Refuse("status_token_key_revoked");

            // semantic checks only after authenticity; every binding compares a SIGNED field with the verified entitlement
            // an AUTHENTIC, bound token with an unknown status (a future server status) is NOT ignored: it fails closed to Suspended through the state machine (design 3.3 / D-569); only an empty or overlong value is malformed
            if (p.Status.Length is 0 or > 32) return Refuse("status_token_malformed");
            if (!IsId(p.LicenceId) || !IsId(p.ActivationId) || !IsThumbprint(p.InstallationKey)) return Refuse("status_token_malformed");
            if (p.LicenceId != entitlement.LicenceId) return Refuse("status_token_wrong_licence");
            if (p.ActivationId != entitlement.ActivationId) return Refuse("status_token_wrong_activation");
            if (p.InstallationKey != entitlement.InstallationKey) return Refuse("status_token_wrong_key_binding");
            // the real issuer always produces issuedAt <= serverTime <= checkAfter <= offlineUntil (L3a IssueStatusTokenAsync); anything else is refused, and a future server time beyond the skew never reaches the high-water (D-580)
            if (!(p.ServerTime <= p.CheckAfter && p.CheckAfter <= p.OfflineUntil && p.ServerTime >= entitlement.IssuedAt)) return Refuse("status_token_window_invalid");
            if (p.ServerTime > tEff + ServerTimeSkew) return Refuse("status_token_not_yet_valid");
            var info = new StatusTokenInfo(p.ServerTime, p.PaidThrough, p.CheckAfter, p.OfflineUntil, p.Status, p.LicenceId, p.ActivationId, p.InstallationKey);
            if (previous is not null && !PersistedOrderOk(previous, info)) return Refuse("status_token_stale");
            // t_eff includes the latest SIGNED server time (design 3): a verified token can raise it, never lower it
            var eff = p.ServerTime > tEff ? p.ServerTime : tEff;
            return new StatusTokenVerdict(true, "status_token_valid", info, eff);
        }
        catch (Exception) { return Refuse("status_token_verification_error"); }
    }

    /// <summary>A candidate may replace the stored token only when its signed time is later, or equal with identical content (D-580).</summary>
    public static bool PersistedOrderOk(StatusTokenInfo stored, StatusTokenInfo candidate) =>
        candidate.ServerTime > stored.ServerTime || (candidate.ServerTime == stored.ServerTime && candidate == stored);

    private static DateTimeOffset EffectiveTimeSafe(DateTimeOffset now, DateTimeOffset? hw) => EffectiveTime.Compute(now, hw);

    private static bool IsThumbprint(string s) => s.Length == 64 && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool IsId(string s) => s.Length is >= 8 and <= 64 && s.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');

    private static ECDsa? ImportP256(byte[] spki)
    {
        ECDsa? e = null;
        try
        {
            e = ECDsa.Create();
            e.ImportSubjectPublicKeyInfo(spki, out var read);
            if (read != spki.Length || e.ExportParameters(false).Curve.Oid?.Value != P256Oid) { e.Dispose(); return null; }
            return e;
        }
        catch (CryptographicException) { e?.Dispose(); return null; }
        catch (ArgumentException) { e?.Dispose(); return null; }
    }
}
