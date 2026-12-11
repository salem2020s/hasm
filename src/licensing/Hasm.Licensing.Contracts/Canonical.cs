using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Hasm.Licensing.Contracts;

/// <summary>Signature domains (distinct per purpose; see docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 4.2 and 6.1).</summary>
public static class SigningDomains
{
    public const string Entitlement = "HASM-ENTITLEMENT-v2";
    public const string Status = "HASM-STATUS-v2";
    public const string ActivationProof = "HASM-ACT-PROOF-v1";
    public const string ReleaseReceipt = "HASM-RELEASE-v1";
}

/// <summary>Canonical JSON: fixed field order, every value a string, no whitespace; re-encoding a parsed document must reproduce the bytes.</summary>
public static class Canon
{
    public static byte[] Build(params (string Name, string Value)[] fields) => Build((IReadOnlyList<(string, string)>)fields);

    public static byte[] Build(IReadOnlyList<(string Name, string Value)> fields)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = false, SkipValidation = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Default }))
        {
            w.WriteStartObject();
            foreach (var (n, v) in fields) w.WriteString(n, v);
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <summary>Parses a canonical document: exactly the expected names in order, all values strings, byte-identical on re-encoding. Null when not canonical.</summary>
    public static string[]? TryParse(byte[] bytes, IReadOnlyList<string> names)
    {
        try
        {
            using var doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            var values = new List<string>();
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String) return null;
                values.Add(p.Value.GetString()!);
            }
            if (values.Count != names.Count) return null;
            var again = Build(names.Select((n, i) => (n, values[i])).ToArray());
            if (!again.AsSpan().SequenceEqual(bytes)) return null;
            return values.ToArray();
        }
        catch (JsonException) { return null; }
    }

    public static string B64(ReadOnlySpan<byte> data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Strict unpadded base64url: alphabet only, no padding, no impossible length, and re-encoding must reproduce the input (non-canonical trailing bits are refused).</summary>
    public static byte[]? TryFromB64(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 16384 || s.Length % 4 == 1) return null;
        foreach (var c in s) if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')) return null;
        var t = s.Replace('-', '+').Replace('_', '/');
        t = t.PadRight(t.Length + (4 - t.Length % 4) % 4, '=');
        try { var b = Convert.FromBase64String(t); return B64(b) == s ? b : null; } catch (FormatException) { return null; }
    }

    public static byte[] Message(string domain, byte[] payload)
    {
        var d = Encoding.ASCII.GetBytes(domain);
        var m = new byte[d.Length + 1 + payload.Length];
        d.CopyTo(m, 0);
        payload.CopyTo(m, d.Length + 1);
        return m;
    }

    public static string Utc(DateTime t) => t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>ECDSA P-256 helpers: IEEE P1363 r||s, LOW-S only.</summary>
public static class P256
{
    private static readonly System.Numerics.BigInteger N = System.Numerics.BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber);

    public static bool IsLowS(ReadOnlySpan<byte> sig)
    {
        if (sig.Length != 64) return false;
        var s = new System.Numerics.BigInteger(sig[32..], isUnsigned: true, isBigEndian: true);
        return s <= N / 2;
    }

    /// <summary>Normalises s to low-S (a managed signer such as Key Vault does not guarantee it).</summary>
    public static byte[] NormalizeLowS(byte[] sig)
    {
        if (sig.Length != 64) throw new ArgumentException("A P1363 P-256 signature has 64 bytes.");
        var s = new System.Numerics.BigInteger(sig.AsSpan(32), isUnsigned: true, isBigEndian: true);
        if (s <= N / 2) return sig;
        var low = N - s;
        var res = (byte[])sig.Clone();
        var b = low.ToByteArray(isUnsigned: true, isBigEndian: true);
        Array.Clear(res, 32, 32);
        b.CopyTo(res, 64 - b.Length);
        return res;
    }

    /// <summary>Imports a P-256 SPKI; null when it is not a valid P-256 public key.</summary>
    public static ECDsa? TryImportSpki(byte[] spki)
    {
        if (spki.Length is < 60 or > 200) return null;
        var key = ECDsa.Create();
        try
        {
            key.ImportSubjectPublicKeyInfo(spki, out var read);
            if (read != spki.Length) { key.Dispose(); return null; }
            var p = key.ExportParameters(false);
            if (p.Curve.Oid.Value != "1.2.840.10045.3.1.7" && p.Curve.Oid.FriendlyName != "nistP256") { key.Dispose(); return null; }
            return key;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException) { key.Dispose(); return null; }
    }

    public static bool Verify(byte[] spki, byte[] message, byte[] sig, bool requireLowS = true)
    {
        if (sig.Length != 64 || (requireLowS && !IsLowS(sig))) return false;
        using var k = TryImportSpki(spki);
        return k is not null && k.VerifyData(message, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    public static byte[] Thumbprint(byte[] spki) => SHA256.HashData(spki);

    /// <summary>The wire form of the installation key binding: lower-case hex SHA-256 of the SPKI (same as the application-side verifier).</summary>
    public static string ThumbprintHex(byte[] spki) => Convert.ToHexString(SHA256.HashData(spki)).ToLowerInvariant();
}
