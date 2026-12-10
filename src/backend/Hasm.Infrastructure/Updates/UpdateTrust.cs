using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Updates;

/// <summary>A refusal of the update package verifier (Phase 4.4, D-171 to D-173). The code is a stable identifier; no package text is echoed.</summary>
public sealed class UpdatePackageException(string code) : Exception("The update package was refused.")
{
    public string Code { get; } = code;
}

public enum UpdateKeyStatus { Active, Retired, Compromised }

/// <summary>One trusted PUBLISHER update key (<c>uk-</c> + 16 hex of SHA-256 over the SubjectPublicKeyInfo).</summary>
public sealed record TrustedUpdateKey(string KeyId, string PublicKeyPem, UpdateKeyStatus Status, DateTimeOffset? RetiredUtc = null);

/// <summary>The detached signature document of a package manifest (<c>update-manifest.json.sig</c>): version 1, key id, base64 IEEE-P1363 ECDSA P-256 signature.</summary>
public sealed record UpdateSignature(int Version, string KeyId, string Signature)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
    };
    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    public static UpdateSignature? Parse(byte[] bytes)
    {
        if (bytes.Length > 4096) return null;
        try
        {
            var s = JsonSerializer.Deserialize<UpdateSignature>(bytes, Json);
            return s is { Version: 1, KeyId: not null, Signature: { Length: > 0 and < 512 } } ? s : null;
        }
        catch (JsonException) { return null; }
    }
}

public static partial class UpdateSigningKeys
{
    [GeneratedRegex("^uk-[0-9a-f]{16}$", RegexOptions.CultureInvariant)] private static partial Regex UpdateId();
    [GeneratedRegex("^sk-[0-9a-f]{16}$", RegexOptions.CultureInvariant)] private static partial Regex BackupId();
    public static bool IsKeyId(string? id) => id is not null && UpdateId().IsMatch(id);
    public static bool IsBackupKeyId(string? id) => id is not null && BackupId().IsMatch(id);
    public static string KeyIdOf(ReadOnlySpan<byte> spki) => "uk-" + Convert.ToHexStringLower(SHA256.HashData(spki))[..16];

    /// <summary>Publisher-side and test helper: a new key pair in memory only; this class never writes a private key anywhere.</summary>
    public static (string KeyId, ECDsa Key, string PublicKeyPem) Generate()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var spki = key.ExportSubjectPublicKeyInfo();
        return (KeyIdOf(spki), key, PemEncoding.WriteString("PUBLIC KEY", spki));
    }

    public static UpdateSignature Sign(ECDsa key, string keyId, ReadOnlySpan<byte> content) =>
        new(1, keyId, Convert.ToBase64String(key.SignData(content, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
}

/// <summary>
/// The INSTALLED update trust (D-172): publisher public keys with a list version. It is SEPARATE from the backup signing trust and refuses <c>sk-</c> keys. A compromised key never verifies;
/// a retired key verifies only a package whose signed <c>createdUtc</c> is before the retirement date held here.
/// </summary>
public sealed class UpdateTrust
{
    private readonly Dictionary<string, (TrustedUpdateKey Entry, ECDsa Key)> keys = new(StringComparer.Ordinal);
    public int Version { get; }
    public IReadOnlyCollection<TrustedUpdateKey> Entries => keys.Values.Select(v => v.Entry).ToList();

    public UpdateTrust(int version, IEnumerable<TrustedUpdateKey> entries)
    {
        if (version < 1) throw new UpdatePackageException("trust_list_invalid");
        Version = version;
        foreach (var e in entries)
        {
            if (e is null || !Enum.IsDefined(e.Status)) throw new UpdatePackageException("trust_list_invalid");
            if (UpdateSigningKeys.IsBackupKeyId(e.KeyId)) throw new UpdatePackageException("signing_key_wrong_purpose");
            if (!UpdateSigningKeys.IsKeyId(e.KeyId) || keys.ContainsKey(e.KeyId)) throw new UpdatePackageException("trust_list_invalid");
            if (e.Status == UpdateKeyStatus.Retired && e.RetiredUtc is null) throw new UpdatePackageException("trust_list_invalid");
            var key = ECDsa.Create();
            try
            {
                var fields = PemEncoding.Find(e.PublicKeyPem);
                if (e.PublicKeyPem[fields.Label] is not "PUBLIC KEY") throw new UpdatePackageException("trust_list_invalid");
                var der = Convert.FromBase64String(e.PublicKeyPem[fields.Base64Data]);
                key.ImportSubjectPublicKeyInfo(der, out var read);
                if (read != der.Length || key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value
                    || UpdateSigningKeys.KeyIdOf(key.ExportSubjectPublicKeyInfo()) != e.KeyId) throw new UpdatePackageException("trust_list_invalid");
            }
            catch (Exception ex) when (ex is not UpdatePackageException) { key.Dispose(); throw new UpdatePackageException("trust_list_invalid"); }
            keys[e.KeyId] = (e, key);
        }
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    /// <summary>The serializer options every update JSON document uses: no integer enum values, no unknown members, no duplicate keys.</summary>
    internal static JsonSerializerOptions StrictOptions => Json;

    /// <summary>Parses a trust file <c>{"version":n,"keys":[{"keyId","publicKeyPem","status","retiredUtc"}]}</c>; <c>trust_list_invalid</c> when malformed or empty.</summary>
    public static UpdateTrust Parse(byte[] bytes)
    {
        if (bytes.Length > 1024 * 1024) throw new UpdatePackageException("trust_list_invalid");
        try
        {
            var doc = JsonSerializer.Deserialize<TrustDocument>(bytes, Json) ?? throw new UpdatePackageException("trust_list_invalid");
            if (doc.Keys is null or { Count: 0 }) throw new UpdatePackageException("trust_list_invalid");
            return new UpdateTrust(doc.Version, doc.Keys);
        }
        catch (JsonException) { throw new UpdatePackageException("trust_list_invalid"); }
    }

    internal sealed record TrustDocument(int Version, List<TrustedUpdateKey>? Keys);

    public TrustedUpdateKey Verify(ReadOnlySpan<byte> content, UpdateSignature? signature)
    {
        if (signature is null) throw new UpdatePackageException("signature_missing");
        if (UpdateSigningKeys.IsBackupKeyId(signature.KeyId)) throw new UpdatePackageException("signing_key_wrong_purpose");
        if (!keys.TryGetValue(signature.KeyId, out var k)) throw new UpdatePackageException("signing_key_unknown");
        if (k.Entry.Status == UpdateKeyStatus.Compromised) throw new UpdatePackageException("signing_key_compromised");
        byte[] sig;
        try { sig = Convert.FromBase64String(signature.Signature); }
        catch (FormatException) { throw new UpdatePackageException("signature_invalid"); }
        if (!k.Key.VerifyData(content, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw new UpdatePackageException("signature_invalid");
        return k.Entry;
    }

    public static void EnsureValidAt(TrustedUpdateKey key, DateTimeOffset signedCreatedUtc)
    {
        if (key.Status == UpdateKeyStatus.Compromised) throw new UpdatePackageException("signing_key_compromised");
        if (key.Status == UpdateKeyStatus.Retired && signedCreatedUtc >= key.RetiredUtc) throw new UpdatePackageException("signing_key_retired");
    }

    /// <summary>
    /// The one-way rule (D-172): the candidate list version is STRICTLY greater; no key is removed or changed; a status only gets stricter (active to retired or compromised,
    /// retired to compromised, compromised never changes); a retirement date never moves later. <c>trust_list_regression</c> otherwise.
    /// </summary>
    public void EnsureSuccessorIsNotRegression(UpdateTrust candidate)
    {
        if (candidate.Version <= Version) throw new UpdatePackageException("trust_list_regression");
        foreach (var (id, (old, _)) in keys)
        {
            if (!candidate.keys.TryGetValue(id, out var next)) throw new UpdatePackageException("trust_list_regression");
            if (!string.Equals(old.PublicKeyPem.Trim(), next.Entry.PublicKeyPem.Trim(), StringComparison.Ordinal)) throw new UpdatePackageException("trust_list_regression");
            if (next.Entry.Status < old.Status) throw new UpdatePackageException("trust_list_regression");
            if (old.Status == UpdateKeyStatus.Retired && next.Entry.Status == UpdateKeyStatus.Retired && next.Entry.RetiredUtc > old.RetiredUtc) throw new UpdatePackageException("trust_list_regression");
        }
    }
}
