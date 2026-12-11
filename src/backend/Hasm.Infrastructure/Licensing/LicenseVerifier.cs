using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hasm.Infrastructure.Licensing;

// Phase 4.2 slice S1 (migration-free, pure, DB-less; docs/PHASE-4.2.md section "S0 design note", D-560).
// INERT: nothing registers, constructs or calls these types in production; no endpoint, no table, no persistence. Existing Trial/licence behaviour is unchanged.
//
// Licence file (one line, ASCII): "HLIC1." + b64url(payload) + "." + keyId + ":" + b64url(signature)   (exactly one signature)
// payload   = canonical UTF-8 JSON from LicenseCodec.Encode (fixed property order, all values strings, no whitespace, UTC second-precision times).
// signature = ECDSA P-256 over SHA-256 of ("HASM-LICENSE-v1" 0x00 payload bytes), IEEE P1363 fixed 64-byte r||s, LOW-S only.

/// <summary>The signed fields. Kind is "subscription" (annual; SubscriptionEnd set, MaintenanceEnd empty, OwnedMajor 0) or "perpetual" (MaintenanceEnd set, SubscriptionEnd empty, OwnedMajor 1..99). Empty string = not applicable.</summary>
public sealed record LicensePayload(string Product, string Edition, string Kind, string SeatMode, int Seats, string InstallationId, long Serial, int OwnedMajor,
    DateTimeOffset IssuedAt, DateTimeOffset NotBefore, DateTimeOffset? SubscriptionEnd, DateTimeOffset? MaintenanceEnd);

/// <summary>A registered licence verification public key (SubjectPublicKeyInfo DER, ECDSA P-256). Never log the bytes.</summary>
public sealed record LicensePublicKey(string KeyId, byte[] SubjectPublicKeyInfo);

/// <summary>
/// What the running installation requires; EVERY part is bound by a signed field or a signed-value policy: Product, Edition and InstallationId by equality; MinSerial (anti-downgrade, the highest serial ever accepted) against Serial;
/// HighWater (the latest time ever observed) against the clock; AppMajor against OwnedMajor/MaintenanceEnd.
/// </summary>
public sealed record LicenseExpectation(string Product, string Edition, string InstallationId, long MinSerial, DateTimeOffset? HighWater, int AppMajor);

public interface ILicenseAuditSink
{
    /// <summary>Codes, a sanitised serial and key id only; never the file, payload text or key material.</summary>
    void Record(string outcomeCode, string? serial, string? keyId);
}

public sealed record LicenseVerdict(bool Valid, string Code, LicensePayload? License)
{
    public static LicenseVerdict Refused(string code) => new(false, code, null);
}

public static class LicenseCodec
{
    public const string Prefix = "HLIC1.";
    public const int MaxFileLength = 4096;
    public const int SignatureLength = 64;
    public const int MaxSeats = 100000;
    public const string ProductName = "HASM";
    private static readonly byte[] Domain = Encoding.ASCII.GetBytes("HASM-LICENSE-v1\0");
    private static readonly byte[] HalfOrder = Convert.FromHexString("7FFFFFFF800000007FFFFFFFFFFFFFFFDE737D56D38BCF4279DCE5617E3192A8");
    public static readonly string[] Kinds = ["subscription", "perpetual"];
    public static readonly string[] SeatModes = ["named", "concurrent"];
    private static readonly string[] Names = ["product", "edition", "kind", "seatMode", "seats", "installationId", "serial", "ownedMajor", "issuedAt", "notBefore", "subscriptionEnd", "maintenanceEnd"];

    public static byte[] SigningInput(byte[] payload) { var b = new byte[Domain.Length + payload.Length]; Domain.CopyTo(b, 0); payload.CopyTo(b, Domain.Length); return b; }

    public static string AuditSafe(string? s) => s is null ? "" : new string(s.Take(32).Select(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-' ? c : '?').ToArray());

    public static string FormatTime(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static byte[] Encode(LicensePayload p)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = JavaScriptEncoder.Default, Indented = false }))
        {
            w.WriteStartObject();
            w.WriteString("product", p.Product);
            w.WriteString("edition", p.Edition);
            w.WriteString("kind", p.Kind);
            w.WriteString("seatMode", p.SeatMode);
            w.WriteString("seats", p.Seats.ToString(CultureInfo.InvariantCulture));
            w.WriteString("installationId", p.InstallationId);
            w.WriteString("serial", p.Serial.ToString(CultureInfo.InvariantCulture));
            w.WriteString("ownedMajor", p.OwnedMajor.ToString(CultureInfo.InvariantCulture));
            w.WriteString("issuedAt", FormatTime(p.IssuedAt));
            w.WriteString("notBefore", FormatTime(p.NotBefore));
            w.WriteString("subscriptionEnd", p.SubscriptionEnd is { } s ? FormatTime(s) : "");
            w.WriteString("maintenanceEnd", p.MaintenanceEnd is { } m ? FormatTime(m) : "");
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <summary>Strict parse: exactly the twelve string properties in canonical order; re-encoding must reproduce the input bytes (so duplicates, whitespace, escapes, reordering, leading zeros, odd times are refused).</summary>
    public static bool TryDecode(byte[] bytes, out LicensePayload payload)
    {
        payload = null!;
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var v = new string[Names.Length];
            var i = 0;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (i >= Names.Length || prop.Name != Names[i] || prop.Value.ValueKind != JsonValueKind.String) return false;
                v[i++] = prop.Value.GetString()!;
            }
            if (i != Names.Length) return false;
            if (!int.TryParse(v[4], NumberStyles.None, CultureInfo.InvariantCulture, out var seats)) return false;
            if (!long.TryParse(v[6], NumberStyles.None, CultureInfo.InvariantCulture, out var serial)) return false;
            if (!int.TryParse(v[7], NumberStyles.None, CultureInfo.InvariantCulture, out var major)) return false;
            if (!TryTime(v[8], out var iss) || !TryTime(v[9], out var nb)) return false;
            DateTimeOffset? sub = null, mnt = null;
            if (v[10].Length > 0) { if (!TryTime(v[10], out var t)) return false; sub = t; }
            if (v[11].Length > 0) { if (!TryTime(v[11], out var t)) return false; mnt = t; }
            var p = new LicensePayload(v[0], v[1], v[2], v[3], seats, v[5], serial, major, iss, nb, sub, mnt);
            if (!Encode(p).AsSpan().SequenceEqual(bytes)) return false;
            payload = p;
            return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static bool TryTime(string s, out DateTimeOffset t)
    {
        t = default;
        if (s.Length != 20 || !DateTimeOffset.TryParseExact(s, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return false;
        return FormatTime(t) == s;
    }

    public static string Base64UrlEncode(ReadOnlySpan<byte> b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool TryBase64UrlDecode(string s, out byte[] bytes)
    {
        bytes = [];
        if (s.Length == 0 || s.Length % 4 == 1) return false;
        foreach (var c in s) if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')) return false;
        var padded = s.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        try { bytes = Convert.FromBase64String(padded); } catch (FormatException) { return false; }
        return Base64UrlEncode(bytes) == s;
    }

    public static bool IsKeyId(string s) => s.Length is >= 1 and <= 64 && s.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '.');

    /// <summary>True when s of r||s is in the lower half of the group order (unique signature, no (r, n-s) twin).</summary>
    public static bool IsLowS(ReadOnlySpan<byte> signature) => signature.Length == SignatureLength && signature[32..].SequenceCompareTo(HalfOrder) <= 0;

    public static string Assemble(byte[] payload, string keyId, byte[] signature) => Prefix + Base64UrlEncode(payload) + "." + keyId + ":" + Base64UrlEncode(signature);

    public static string PublicKeyFingerprint(ECDsa k) => Convert.ToHexString(SHA256.HashData(k.ExportSubjectPublicKeyInfo()));
}

/// <summary>
/// Pure verifier of a signed licence file. Fail closed: any malformed element, unknown key, invalid signature or failed binding refuses the file; the caller (LicenseEvaluator) then applies Trial limits, never unlimited.
/// No state, no I/O, no exception text or key material in any result.
/// </summary>
public static class LicenseVerifier
{
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);
    private const string P256Oid = "1.2.840.10045.3.1.7";

    /// <param name="reservedKeyFingerprints">Fingerprints (hex SHA-256 of the SPKI) of keys of OTHER purposes (e.g. DR custodian keys); a licence verification key equal to one of them is refused (distinct keys per purpose).</param>
    public static LicenseVerdict Verify(string? file, LicenseExpectation expectation, IReadOnlyList<LicensePublicKey> keys, DateTimeOffset now, IReadOnlyCollection<string>? reservedKeyFingerprints = null, ILicenseAuditSink? audit = null)
    {
        string? serial = null, keyId = null;
        LicenseVerdict Done(LicenseVerdict v) { audit?.Record(v.Code, serial, keyId); return v; }
        LicenseVerdict Refuse(string code) => Done(LicenseVerdict.Refused(code));
        try
        {
            if (file is null || file.Length == 0 || file.Length > LicenseCodec.MaxFileLength || !file.StartsWith(LicenseCodec.Prefix, StringComparison.Ordinal)) return Refuse("license_malformed");
            var parts = file[LicenseCodec.Prefix.Length..].Split('.');
            if (parts.Length != 2) return Refuse("license_malformed");
            if (!LicenseCodec.TryBase64UrlDecode(parts[0], out var payloadBytes) || !LicenseCodec.TryDecode(payloadBytes, out var p)) return Refuse("license_malformed");
            var c = parts[1].IndexOf(':');
            if (c <= 0 || !LicenseCodec.IsKeyId(parts[1][..c]) || !LicenseCodec.TryBase64UrlDecode(parts[1][(c + 1)..], out var sig) || sig.Length != LicenseCodec.SignatureLength) return Refuse("license_malformed");
            var id = parts[1][..c];
            if (!LicenseCodec.IsLowS(sig)) return Refuse("license_signature_invalid");

            var reg = keys.FirstOrDefault(k => string.Equals(k.KeyId, id, StringComparison.Ordinal));
            if (reg is null) return Refuse("license_unknown_key");
            using var ecdsa = ImportP256(reg.SubjectPublicKeyInfo);
            if (ecdsa is null) return Refuse("license_key_invalid");
            if (reservedKeyFingerprints is not null && reservedKeyFingerprints.Contains(LicenseCodec.PublicKeyFingerprint(ecdsa), StringComparer.OrdinalIgnoreCase)) return Refuse("license_key_invalid");
            if (!ecdsa.VerifyData(LicenseCodec.SigningInput(payloadBytes), sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return Refuse("license_signature_invalid");
            keyId = id; serial = LicenseCodec.AuditSafe(p.Serial.ToString(CultureInfo.InvariantCulture)); // authenticated from here on

            // Semantic checks, only after authenticity.
            if (p.Product != LicenseCodec.ProductName || p.Product != expectation.Product) return Refuse("license_wrong_product");
            if (p.Edition.Length is 0 or > 32 || p.Edition != expectation.Edition) return Refuse("license_wrong_edition");
            if (p.InstallationId.Length == 0 || p.InstallationId != expectation.InstallationId) return Refuse("license_wrong_installation");
            if (!LicenseCodec.Kinds.Contains(p.Kind) || !LicenseCodec.SeatModes.Contains(p.SeatMode) || p.Seats is < 1 or > LicenseCodec.MaxSeats || p.Serial < 1) return Refuse("license_malformed");
            var shapeOk = p.Kind == "subscription"
                ? p.SubscriptionEnd is not null && p.MaintenanceEnd is null && p.OwnedMajor == 0
                : p.SubscriptionEnd is null && p.MaintenanceEnd is not null && p.OwnedMajor is >= 1 and <= 99;
            if (!shapeOk) return Refuse("license_malformed");
            var end = p.SubscriptionEnd ?? p.MaintenanceEnd!.Value;
            if (!(p.IssuedAt <= p.NotBefore && p.NotBefore < end)) return Refuse("license_window_invalid");
            if (p.Serial < expectation.MinSerial) return Refuse("license_downgraded");
            if (expectation.HighWater is { } hw && now < hw - ClockSkew) return Refuse("license_clock_regression");
            if (p.IssuedAt > now || p.NotBefore > now + ClockSkew) return Refuse("license_not_yet_valid");
            return Done(new LicenseVerdict(true, "license_valid", p));
        }
        catch (Exception) { return Refuse("license_verification_error"); }
    }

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
