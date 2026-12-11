using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Licensing.Identity;

// Phase 4.2 slice L2 (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 6.1, D-566). INERT: nothing registers, constructs or calls these types in production composition;
// no network, no endpoint, no table. Proof of possession for the activation request, plus a reference verifier (the CLS side is slice L3a; the convention is pinned here and in tests).
//
// signature = ECDSA P-256 over SHA-256 of ("HASM-ACT-PROOF-v1" 0x00 canonical(request)), IEEE P1363 fixed 64-byte r||s, LOW-S only (same convention as the licence verifier).
// canonical(request) = for each of the nine fields in the fixed order below: u8 nameLength, ASCII name, u32 big-endian valueLength, value bytes.

/// <summary>Where the private key lives. Reported to the service and may be required by a plan.</summary>
public enum KeyProtection { Tpm, Os, File }

/// <summary>The signed activation request fields (the proof covers all of them). Nonce is the raw 32 challenge bytes.</summary>
public sealed record ProofRequest(string RequestId, string ChallengeId, byte[] Nonce, string ActivationCode, string InstallationId, byte[] PublicKeySpki, string Product, string BuildVersion, string BuildMajor);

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

    /// <summary>Canonical bytes, or null when a field is out of bounds (empty, too long, wrong nonce length, non-ASCII control characters); fail closed.</summary>
    public static byte[]? Canonical(ProofRequest r)
    {
        if (r.Nonce is null || r.Nonce.Length != NonceLength || r.PublicKeySpki is null || r.PublicKeySpki.Length is 0 or > MaxSpkiLength) return null;
        var fields = new (string Name, byte[] Value)[]
        {
            ("requestId", Text(r.RequestId)!), ("challengeId", Text(r.ChallengeId)!), ("nonce", r.Nonce), ("activationCode", Text(r.ActivationCode)!),
            ("installationId", Text(r.InstallationId)!), ("spki", r.PublicKeySpki), ("product", Text(r.Product)!), ("buildVersion", Text(r.BuildVersion)!), ("buildMajor", Text(r.BuildMajor)!),
        };
        if (fields.Any(f => f.Value is null)) return null;
        using var ms = new MemoryStream();
        foreach (var (name, value) in fields)
        {
            var n = Encoding.ASCII.GetBytes(name);
            ms.WriteByte((byte)n.Length);
            ms.Write(n);
            Span<byte> len = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(len, (uint)value.Length);
            ms.Write(len);
            ms.Write(value);
        }
        return ms.ToArray();
    }

    private static byte[]? Text(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > MaxFieldLength) return null;
        foreach (var c in s) if (c < 0x20 || c == 0x7f) return null;
        return Encoding.UTF8.GetBytes(s);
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

/// <summary>Signs the activation request with the installation key. The only output is the 64-byte low-S signature.</summary>
public static class InstallationProofSigner
{
    /// <summary>Returns null (fail closed) when the request is malformed, the installation id does not match the handle's key, or signing fails. Never throws key material or exception text.</summary>
    public static byte[]? Sign(IInstallationKeyHandle key, ProofRequest request)
    {
        try
        {
            var spki = key.PublicKeySpki;
            if (!spki.AsSpan().SequenceEqual(request.PublicKeySpki) || request.InstallationId != InstallationProofCodec.DeriveInstallationId(spki)) return null;
            var canonical = InstallationProofCodec.Canonical(request);
            if (canonical is null) return null;
            var sig = key.SignLowS(InstallationProofCodec.SigningInput(canonical));
            return sig.Length == InstallationProofCodec.SignatureLength && InstallationProofCodec.IsLowS(sig) ? sig : null;
        }
        catch (Exception) { return null; }
    }
}

/// <summary>Single-use challenge ledger (the CLS consumes each challenge atomically; this in-memory form is the reference and test implementation).</summary>
public interface IChallengeLedger { bool TryConsume(string challengeId); }

public sealed class InMemoryChallengeLedger : IChallengeLedger
{
    private readonly ConcurrentDictionary<string, byte> _used = new(StringComparer.Ordinal);
    public bool TryConsume(string challengeId) => _used.TryAdd(challengeId, 0);
}

public sealed record ProofVerdict(bool Valid, string Code)
{
    public static ProofVerdict Refused(string code) => new(false, code);
}

/// <summary>Reference verifier of the proof (CLS-side convention). Order: shape, key, binding, signature, and only then the single-use challenge is consumed (an invalid proof never burns a challenge).</summary>
public static class InstallationProofVerifier
{
    public static ProofVerdict Verify(ProofRequest request, byte[] signature, IChallengeLedger ledger)
    {
        if (request is null || signature is null || ledger is null) return ProofVerdict.Refused("proof_invalid");
        if (signature.Length != InstallationProofCodec.SignatureLength) return ProofVerdict.Refused("proof_invalid");
        if (!InstallationProofCodec.IsLowS(signature)) return ProofVerdict.Refused("proof_invalid");
        var canonical = InstallationProofCodec.Canonical(request);
        if (canonical is null) return ProofVerdict.Refused("proof_invalid");
        using var key = InstallationProofCodec.ImportP256(request.PublicKeySpki);
        if (key is null) return ProofVerdict.Refused("proof_invalid");
        if (request.InstallationId != InstallationProofCodec.DeriveInstallationId(request.PublicKeySpki)) return ProofVerdict.Refused("proof_invalid");
        bool ok;
        try { ok = key.VerifyData(InstallationProofCodec.SigningInput(canonical), signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); }
        catch (CryptographicException) { ok = false; }
        if (!ok) return ProofVerdict.Refused("proof_invalid");
        return ledger.TryConsume(request.ChallengeId) ? new ProofVerdict(true, "ok") : ProofVerdict.Refused("challenge_invalid");
    }
}
