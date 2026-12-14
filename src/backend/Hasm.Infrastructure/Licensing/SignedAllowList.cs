using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Licensing;

public sealed record SignedAllowListVerdict(bool Valid, string Code, IReadOnlySet<string> PayloadHashes, long Serial)
{
    public static SignedAllowListVerdict Refused(string code) => new(false, code, new HashSet<string>(), 0);
}

/// <summary>
/// Pure verifier of the SIGNED payload-hash allow-list of a compromised entitlement key (D-569 L4; architecture 4.5). INERT: no distribution mechanism, no I/O, no key custody, nothing is wired.
/// Format: "HSAL1." + base64url(payload) + "." + signerKeyId + ":" + base64url(64-byte low-S P-256 signature over Domain || payload).
/// Payload (UTF-8, LF lines, no CR): "HSAL1", "key=&lt;compromised key id&gt;", "serial=&lt;n&gt;", then 0..MaxEntries (an empty list is valid: a higher serial that admits nothing supersedes an older list) strictly ascending unique lower-case 64-hex SHA-256 payload hashes.
/// Fail closed: the signer must be a key of the trusted set that is NOT marked compromised, is NOT the compromised key it vouches for and is not a reserved-purpose key; the list is bound to exactly one compromised key id that must be marked compromised in the set; a serial below the expected minimum (rollback) is refused.
/// A refusal returns an EMPTY set, which the entitlement verifier treats as "no payload admitted" for a compromised key. Never trust a caller-supplied unsigned set once this is wired (wiring condition).
/// </summary>
public static class SignedAllowList
{
    public const string Prefix = "HSAL1.";
    public const int MaxEntries = 100_000;
    /// <summary>Sized so MaxEntries is reachable: 100 000 canonical entries encode to about 8.67 million characters.</summary>
    public const int MaxFileLength = 9_000_000;
    private static readonly byte[] Domain = Encoding.ASCII.GetBytes("HASM-ENTITLEMENT-ALLOWLIST-V1\0");

    public static byte[] SigningInput(byte[] payload) { var b = new byte[Domain.Length + payload.Length]; Domain.CopyTo(b, 0); payload.CopyTo(b, Domain.Length); return b; }

    /// <summary>PRODUCER/TEST helper only (no production producer exists yet, see the D-number of the HSAL1 design decision). Validates its inputs and throws ArgumentException, so it can never emit a list the verifier would refuse for a format reason.</summary>
    public static byte[] EncodePayload(string compromisedKeyId, long serial, IEnumerable<string> hashes)
    {
        if (!EntitlementCodec.IsKeyId(compromisedKeyId ?? "")) throw new ArgumentException("key id", nameof(compromisedKeyId));
        if (serial < 0) throw new ArgumentException("serial", nameof(serial));
        var list = hashes?.ToList() ?? throw new ArgumentNullException(nameof(hashes));
        if (list.Count > MaxEntries || list.Any(h => h is null || h.Length != 64 || !h.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f')) || list.Distinct(StringComparer.Ordinal).Count() != list.Count) throw new ArgumentException("hashes", nameof(hashes));
        hashes = list;
        var sb = new StringBuilder("HSAL1\nkey=").Append(compromisedKeyId).Append("\nserial=").Append(serial.ToString(CultureInfo.InvariantCulture));
        foreach (var h in hashes.OrderBy(x => x, StringComparer.Ordinal)) sb.Append('\n').Append(h);
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public static string Assemble(byte[] payload, string signerKeyId, byte[] signature) => Prefix + EntitlementCodec.Base64UrlEncode(payload) + "." + signerKeyId + ":" + EntitlementCodec.Base64UrlEncode(signature);

    public static SignedAllowListVerdict Verify(string? file, string compromisedKeyId, IReadOnlyList<EntitlementPublicKey> keys, long minSerial = 0, IReadOnlyCollection<string>? reservedKeyFingerprints = null)
    {
        try
        {
            if (keys is null || !EntitlementCodec.IsKeyId(compromisedKeyId ?? "") || minSerial < 0) return SignedAllowListVerdict.Refused("allowlist_invalid");
            if (file is null || file.Length == 0 || file.Length > MaxFileLength || !file.StartsWith(Prefix, StringComparison.Ordinal)) return SignedAllowListVerdict.Refused("allowlist_malformed");
            var parts = file[Prefix.Length..].Split('.');
            if (parts.Length != 2) return SignedAllowListVerdict.Refused("allowlist_malformed");
            if (!EntitlementCodec.TryBase64UrlDecode(parts[0], out var payload)) return SignedAllowListVerdict.Refused("allowlist_malformed");
            var c = parts[1].IndexOf(':');
            if (c <= 0 || !EntitlementCodec.IsKeyId(parts[1][..c]) || !EntitlementCodec.TryBase64UrlDecode(parts[1][(c + 1)..], out var sig) || sig.Length != EntitlementCodec.SignatureLength) return SignedAllowListVerdict.Refused("allowlist_malformed");
            var signerId = parts[1][..c];
            if (!EntitlementCodec.IsLowS(sig)) return SignedAllowListVerdict.Refused("allowlist_signature_invalid");
            if (keys.Any(k => k is null || !EntitlementCodec.IsKeyId(k.KeyId ?? "")) || keys.Select(k => k.KeyId).Distinct(StringComparer.Ordinal).Count() != keys.Count) return SignedAllowListVerdict.Refused("allowlist_invalid");

            var target = keys.FirstOrDefault(k => k.KeyId == compromisedKeyId);
            if (target is null || !target.Compromised) return SignedAllowListVerdict.Refused("allowlist_key_not_compromised");
            var signer = keys.FirstOrDefault(k => k.KeyId == signerId);
            if (signer is null) return SignedAllowListVerdict.Refused("allowlist_unknown_signer");
            if (signer.Compromised || signerId == compromisedKeyId) return SignedAllowListVerdict.Refused("allowlist_signer_untrusted");
            using var ecdsa = ECDsa.Create();
            try { ecdsa.ImportSubjectPublicKeyInfo(signer.SubjectPublicKeyInfo, out var read); if (read != signer.SubjectPublicKeyInfo.Length || ecdsa.ExportParameters(false).Curve.Oid?.Value != "1.2.840.10045.3.1.7") return SignedAllowListVerdict.Refused("allowlist_invalid"); }
            catch (Exception e) when (e is CryptographicException or ArgumentException) { return SignedAllowListVerdict.Refused("allowlist_invalid"); }
            var fp = EntitlementCodec.PublicKeyFingerprint(ecdsa);
            if (reservedKeyFingerprints is not null && reservedKeyFingerprints.Contains(fp, StringComparer.OrdinalIgnoreCase)) return SignedAllowListVerdict.Refused("allowlist_signer_untrusted");
            // The compromised key's own material must never also be the signer's material (same key registered under two ids).
            if (target.SubjectPublicKeyInfo.AsSpan().SequenceEqual(signer.SubjectPublicKeyInfo)) return SignedAllowListVerdict.Refused("allowlist_signer_untrusted");
            if (!ecdsa.VerifyData(SigningInput(payload), sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return SignedAllowListVerdict.Refused("allowlist_signature_invalid");

            // Authenticated from here on: strict canonical parse.
            string text;
            try { text = new UTF8Encoding(false, true).GetString(payload); } catch (ArgumentException) { return SignedAllowListVerdict.Refused("allowlist_malformed"); }
            if (text.Contains('\r')) return SignedAllowListVerdict.Refused("allowlist_malformed");
            var lines = text.Split('\n');
            if (lines.Length < 3 || lines.Length - 3 > MaxEntries || lines[0] != "HSAL1" || !lines[1].StartsWith("key=", StringComparison.Ordinal)) return SignedAllowListVerdict.Refused("allowlist_malformed");
            if (lines[1] != "key=" + compromisedKeyId) return SignedAllowListVerdict.Refused("allowlist_wrong_key");
            if (!lines[2].StartsWith("serial=", StringComparison.Ordinal) || !long.TryParse(lines[2][7..], NumberStyles.None, CultureInfo.InvariantCulture, out var serial) || serial.ToString(CultureInfo.InvariantCulture) != lines[2][7..]) return SignedAllowListVerdict.Refused("allowlist_malformed");
            if (serial < minSerial) return SignedAllowListVerdict.Refused("allowlist_downgraded");
            var set = new HashSet<string>(StringComparer.Ordinal); string? prev = null;
            foreach (var h in lines.Skip(3))
            {
                if (h.Length != 64 || !h.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f')) return SignedAllowListVerdict.Refused("allowlist_malformed");
                if (prev is not null && string.CompareOrdinal(prev, h) >= 0) return SignedAllowListVerdict.Refused("allowlist_malformed");
                prev = h; set.Add(h);
            }
            return new SignedAllowListVerdict(true, "allowlist_valid", set, serial);
        }
        catch (Exception) { return SignedAllowListVerdict.Refused("allowlist_verification_error"); }
    }
}
