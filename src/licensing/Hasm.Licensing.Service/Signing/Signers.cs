using System.Security.Cryptography;

namespace Hasm.Licensing.Service.Signing;

/// <summary>Signing abstraction (architecture 2, 4.5). The signer returns a raw P1363 ECDSA P-256 signature over SHA-256 of the message; the service normalises LOW-S and verifies the result locally before issuing.</summary>
public interface IEntitlementSigner
{
    string KeyId { get; }
    byte[] PublicKeySpki { get; }
    Task<byte[]> SignAsync(byte[] message, CancellationToken ct);
}

/// <summary>
/// TEST signer: generates a fresh NON-PRODUCTION key pair in memory at construction. It never loads a key from disk or configuration and the private key cannot be exported.
/// Never use outside tests and local development.
/// </summary>
public sealed class LocalTestSigner : IEntitlementSigner, IDisposable
{
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public LocalTestSigner(string keyId) { KeyId = keyId; PublicKeySpki = key.ExportSubjectPublicKeyInfo(); }
    public string KeyId { get; }
    public byte[] PublicKeySpki { get; }
    public Task<byte[]> SignAsync(byte[] message, CancellationToken ct) => Task.FromResult(key.SignData(message, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    public void Dispose() => key.Dispose();
}

/// <summary>
/// Key Vault adapter: INTERFACE STUB ONLY in slice L3a (no Azure SDK, no credentials, no network). Production wiring (managed signing, non-exportable EC-HSM key, pinned key version,
/// <c>keys/sign</c> on the SHA-256 digest) is a later, separately authorized slice.
/// </summary>
public sealed class KeyVaultSignerStub(string keyId, byte[] publicKeySpki) : IEntitlementSigner
{
    public string KeyId { get; } = keyId;
    public byte[] PublicKeySpki { get; } = publicKeySpki;
    public Task<byte[]> SignAsync(byte[] message, CancellationToken ct) => throw new NotSupportedException("The Key Vault signer is not implemented in slice L3a.");
}

public sealed class SignerRegistry(IEnumerable<IEntitlementSigner> signers)
{
    private readonly Dictionary<string, IEntitlementSigner> map = signers.ToDictionary(s => s.KeyId, StringComparer.Ordinal);
    public IEntitlementSigner? Find(string keyId) => map.GetValueOrDefault(keyId);
    public IEnumerable<IEntitlementSigner> All => map.Values;
}
