using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Licensing.Identity;

// Phase 4.2 slice L2 (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 6.1, D-566). INERT: nothing registers, constructs or calls these types in production composition;
// no network, no endpoint, no table. Proof of possession for the activation request, plus a reference verifier (the CLS side is slice L3a; the convention is pinned here and in tests).
//
// signature = ECDSA P-256 over SHA-256 of ("HASM-ACT-PROOF-v1" 0x00 canonical JSON), IEEE P1363 fixed 64-byte r||s, LOW-S only (same convention as the licence verifier).
// canonical JSON = one object, all values strings, fixed property order per operation, Utf8JsonWriter default encoder; the field lists are IDENTICAL to ProofMessages in
// Hasm.Licensing.Contracts (feature/4.2-l3a-local, service side): op, then the 6.6 DTO fields. Every operation (activate, refresh, status, release) carries an "op" tag, so a proof for one operation can never be replayed as another.
// The offline HACTREQ1 variant (client nonce + timestamp instead of a challenge) is NOT defined here: tracker item for slice L6 (it must add an "op":"offline-activate" message with the same binding of every DTO field).

/// <summary>Where the private key lives. Reported to the service and may be required by a plan.</summary>
public enum KeyProtection { Tpm, Os, File }

/// <summary>
/// A message the installation key may sign. The set is closed (internal constructor): the key handle signs only these, each domain-separated and carrying an operation tag.
/// </summary>
public abstract class ProofMessage
{
    internal ProofMessage() { }
    public abstract string Operation { get; }
    public abstract string ChallengeId { get; }
    /// <summary>Challenge nonce, base64url of exactly 32 bytes.</summary>
    public abstract string Nonce { get; }
    internal abstract (string Name, string Value)[] Fields();

    /// <summary>Canonical JSON bytes, or null when any field is out of bounds (empty, too long, control characters, unpaired surrogates, non-canonical nonce); fail closed.</summary>
    public byte[]? Canonical()
    {
        var f = Fields();
        if (InstallationProofCodec.DecodeNonce(Nonce) is null) return null;
        using var ms = new MemoryStream();
        using (var w = new System.Text.Json.Utf8JsonWriter(ms, new System.Text.Json.JsonWriterOptions { Indented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Default }))
        {
            w.WriteStartObject();
            foreach (var (n, v) in f)
            {
                if (!InstallationProofCodec.ValidText(v)) return null;
                w.WriteString(n, v);
            }
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    public byte[]? SigningInput() => Canonical() is { } c ? InstallationProofCodec.SigningInput(c) : null;

    internal static string Int(int v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>POST /activations proof (design 6.6): every field of the request DTO except the proof itself.</summary>
public sealed class ActivateProof(string requestId, string activationCode, string challengeId, string nonce, byte[] publicKeySpki, string installationId, string keyProtection, string deployment, string product, string buildVersion, int buildMajor, string buildMajorGaDate) : ProofMessage
{
    public override string Operation => "activate";
    public override string ChallengeId => challengeId;
    public override string Nonce => nonce;
    public byte[] PublicKeySpki { get; } = (byte[])publicKeySpki.Clone();
    public string InstallationId => installationId;
    internal override (string, string)[] Fields() =>
    [
        ("op", Operation), ("requestId", requestId), ("challengeId", challengeId), ("nonce", nonce), ("activationCode", activationCode),
        ("publicKeySpki", InstallationProofCodec.B64(PublicKeySpki)), ("installationId", installationId), ("keyProtection", keyProtection),
        ("deployment", deployment), ("product", product), ("buildVersion", buildVersion), ("buildMajor", Int(buildMajor)), ("buildMajorGaDate", buildMajorGaDate),
    ];
}

/// <summary>POST /activations/{id}/refresh and /status (op "refresh" or "status").</summary>
public sealed class RefreshProof(string operation, string activationId, string requestId, string challengeId, string nonce, int entitlementSerial, string buildVersion, int buildMajor, string buildMajorGaDate) : ProofMessage
{
    public override string Operation => operation is "refresh" or "status" ? operation : "invalid";
    public override string ChallengeId => challengeId;
    public override string Nonce => nonce;
    internal override (string, string)[] Fields() =>
    [
        ("op", Operation), ("activationId", activationId), ("requestId", requestId), ("challengeId", challengeId), ("nonce", nonce),
        ("entitlementSerial", Int(entitlementSerial)), ("buildVersion", buildVersion), ("buildMajor", Int(buildMajor)), ("buildMajorGaDate", buildMajorGaDate),
    ];
}

/// <summary>POST /activations/{id}/release.</summary>
public sealed class ReleaseProof(string activationId, string requestId, string challengeId, string nonce, string caseId) : ProofMessage
{
    public override string Operation => "release";
    public override string ChallengeId => challengeId;
    public override string Nonce => nonce;
    internal override (string, string)[] Fields() =>
    [
        ("op", Operation), ("activationId", activationId), ("requestId", requestId), ("challengeId", challengeId), ("nonce", nonce), ("caseId", caseId),
    ];
}

public static class InstallationProofCodec
{
    public const string DomainText = "HASM-ACT-PROOF-v1";
    public const int NonceLength = 32;
    public const int SignatureLength = 64;
    public const int MaxFieldLength = 512;
    public const int MaxSpkiLength = 256;
    private static readonly byte[] Domain = Encoding.ASCII.GetBytes(DomainText + "\0");
    // (n-1)/2 of the P-256 group order; an s above it is the "high" twin of a valid signature.
    private static readonly byte[] HalfOrder = Convert.FromHexString("7FFFFFFF800000007FFFFFFFFFFFFFFFDE737D56D38BCF4279DCE5617E3192A8");
    private static readonly byte[] Order = Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551");

    public const string P256Oid = "1.2.840.10045.3.1.7";

    public static string B64(ReadOnlySpan<byte> b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>The 32 nonce bytes of a canonical base64url string, else null.</summary>
    public static byte[]? DecodeNonce(string? s)
    {
        if (s is null || s.Length != 43) return null;
        foreach (var c in s) if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')) return null;
        try
        {
            var b = Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/') + "=");
            return b.Length == NonceLength && B64(b) == s ? b : null;
        }
        catch (FormatException) { return null; }
    }

    private static readonly UTF8Encoding Strict = new(false, throwOnInvalidBytes: true);

    /// <summary>1..512 chars, no C0/C1 controls or DEL, no unpaired surrogates (strict UTF-8 round trip).</summary>
    public static bool ValidText(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > MaxFieldLength) return false;
        foreach (var c in s) if (c < 0x20 || c is >= (char)0x7f and <= (char)0x9f) return false;
        try { return Strict.GetString(Strict.GetBytes(s)) == s; }
        catch (Exception e) when (e is EncoderFallbackException or ArgumentException) { return false; }
    }

    public static byte[] SigningInput(byte[] canonical) { var b = new byte[Domain.Length + canonical.Length]; Domain.CopyTo(b, 0); canonical.CopyTo(b, Domain.Length); return b; }

    public static bool IsLowS(ReadOnlySpan<byte> sig) => sig.Length == SignatureLength && sig[32..].SequenceCompareTo(HalfOrder) <= 0;

    /// <summary>Replaces a high s by n - s (r||s, 64 bytes). Input must be 64 bytes.</summary>
    public static byte[] NormalizeLowS(byte[] sig)
    {
        if (sig.Length != SignatureLength) throw new CryptographicException("signature length");
        if (IsLowS(sig)) return sig;
        var s = sig.AsSpan(32, 32);
        var res = new byte[SignatureLength];
        sig.AsSpan(0, 32).CopyTo(res);
        var borrow = 0;
        for (var i = 31; i >= 0; i--)
        {
            var d = Order[i] - s[i] - borrow;
            borrow = d < 0 ? 1 : 0;
            res[32 + i] = (byte)(d & 0xFF);
        }
        return res;
    }

    /// <summary>Stable installation id: "HI-" + first 32 hex characters (128 bits) of SHA-256("HASM-INSTALLATION-ID-v1" 0x00 SPKI). Derived, so it cannot be chosen independently of the key.</summary>
    public static string DeriveInstallationId(ReadOnlySpan<byte> spki)
    {
        var prefix = Encoding.ASCII.GetBytes("HASM-INSTALLATION-ID-v1\0");
        var b = new byte[prefix.Length + spki.Length];
        prefix.CopyTo(b, 0); spki.CopyTo(b.AsSpan(prefix.Length));
        return "HI-" + Convert.ToHexString(SHA256.HashData(b))[..32];
    }

    /// <summary>Canonical P-256 SPKI import: exact DER round trip (no trailing bytes, no alternative encodings) and curve nistP256 only.</summary>
    internal static ECDsa? ImportP256(byte[] spki)
    {
        if (spki is null || spki.Length is 0 or > MaxSpkiLength) return null;
        var k = ECDsa.Create();
        try
        {
            k.ImportSubjectPublicKeyInfo(spki, out var read);
            if (read != spki.Length) { k.Dispose(); return null; }
            var p = k.ExportParameters(false);
            if (p.Curve.Oid?.Value != P256Oid && p.Curve.Oid?.FriendlyName != "nistP256") { k.Dispose(); return null; }
            if (!k.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(spki)) { k.Dispose(); return null; }
            return k;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException) { k.Dispose(); return null; }
    }
}

/// <summary>Signs a proof message with the installation key.</summary>
public static class InstallationProofSigner
{
    /// <summary>Returns null (fail closed) when the message is malformed, an activation message names another key or an id not derived from this key, or signing fails. Never throws key material or exception text.</summary>
    public static byte[]? Sign(IInstallationKeyHandle key, ProofMessage message)
    {
        try
        {
            if (message is ActivateProof a)
            {
                var spki = key.PublicKeySpki;
                if (!spki.AsSpan().SequenceEqual(a.PublicKeySpki) || a.InstallationId != InstallationProofCodec.DeriveInstallationId(spki)) return null;
            }
            if (message.Operation == "invalid" || message.Canonical() is null) return null;
            var sig = key.SignProof(message);
            return sig.Length == InstallationProofCodec.SignatureLength && InstallationProofCodec.IsLowS(sig) ? sig : null;
        }
        catch (Exception) { return null; }
    }
}

public sealed record IssuedChallenge(string ChallengeId, byte[] Nonce, DateTimeOffset ExpiresAt);

/// <summary>Single-use challenge ledger (the CLS consumes each challenge atomically; the in-memory form is the reference and test implementation of the contract).</summary>
public interface IChallengeLedger
{
    /// <summary>True only when the challenge exists, was issued to THIS installation id, carries exactly this nonce, has not expired and was not used; then it is marked used atomically. A mismatch never consumes it.</summary>
    bool TryConsume(string challengeId, byte[] nonce, string installationId, DateTimeOffset now);
}

public sealed class InMemoryChallengeLedger : IChallengeLedger
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private sealed record Entry(string InstallationId, byte[] Nonce, DateTimeOffset Expires, bool Used);
    private readonly Dictionary<string, Entry> _items = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    /// <summary>POST /challenges {installationId}: 256-bit random id and 32-byte nonce.</summary>
    public IssuedChallenge Issue(string installationId, DateTimeOffset now)
    {
        var id = InstallationProofCodec.B64(RandomNumberGenerator.GetBytes(16));
        var nonce = RandomNumberGenerator.GetBytes(InstallationProofCodec.NonceLength);
        var exp = now + Lifetime;
        lock (_gate) _items[id] = new Entry(installationId, nonce, exp, false);
        return new IssuedChallenge(id, nonce, exp);
    }

    public bool TryConsume(string challengeId, byte[] nonce, string installationId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(challengeId, out var e) || e.Used || now > e.Expires) return false;
            if (!string.Equals(e.InstallationId, installationId, StringComparison.Ordinal) || !CryptographicOperations.FixedTimeEquals(e.Nonce, nonce)) return false;
            _items[challengeId] = e with { Used = true };
            return true;
        }
    }
}

public sealed record ProofVerdict(bool Valid, string Code)
{
    public static ProofVerdict Refused(string code) => new(false, code);
}

/// <summary>Reference verifier of the proof (CLS-side convention). Order: shape, key, binding, signature, and only then the single-use challenge is consumed (an invalid proof never burns a challenge).</summary>
public static class InstallationProofVerifier
{
    /// <param name="registeredSpki">The installation public key: for activation the one in the request, otherwise the key stored with the activation.</param>
    public static ProofVerdict Verify(ProofMessage message, byte[] registeredSpki, byte[] signature, IChallengeLedger ledger, DateTimeOffset now)
    {
        if (message is null || registeredSpki is null || signature is null || ledger is null) return ProofVerdict.Refused("proof_invalid");
        if (signature.Length != InstallationProofCodec.SignatureLength || !InstallationProofCodec.IsLowS(signature)) return ProofVerdict.Refused("proof_invalid");
        if (message.Operation == "invalid") return ProofVerdict.Refused("proof_invalid");
        var input = message.SigningInput();
        var nonce = InstallationProofCodec.DecodeNonce(message.Nonce);
        if (input is null || nonce is null) return ProofVerdict.Refused("proof_invalid");
        using var key = InstallationProofCodec.ImportP256(registeredSpki);
        if (key is null) return ProofVerdict.Refused("proof_invalid");
        var derivedId = InstallationProofCodec.DeriveInstallationId(registeredSpki);
        if (message is ActivateProof a && (!a.PublicKeySpki.AsSpan().SequenceEqual(registeredSpki) || a.InstallationId != derivedId)) return ProofVerdict.Refused("proof_invalid");
        bool ok;
        try { ok = key.VerifyData(input, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); }
        catch (CryptographicException) { ok = false; }
        if (!ok) return ProofVerdict.Refused("proof_invalid");
        return ledger.TryConsume(message.ChallengeId, nonce, derivedId, now) ? new ProofVerdict(true, "ok") : ProofVerdict.Refused("challenge_invalid");
    }
}
