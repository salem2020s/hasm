using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Licensing.Identity;

// Phase 4.2 slice L2. INERT (see InstallationProof.cs). The private key never leaves a handle: there is no member that returns it, an ECDsa, PKCS#8 or ECParameters.

public sealed class KeyStoreException(string code) : Exception(code)
{
    /// <summary>Stable, secret-free code (for example key_store_permissions, key_store_corrupt, key_store_unavailable).</summary>
    public string Code { get; } = code;
}

/// <summary>An opened installation key. Signing and sub-key derivation only.</summary>
public interface IInstallationKeyHandle : IDisposable
{
    KeyProtection Protection { get; }
    /// <summary>SubjectPublicKeyInfo DER of the P-256 public key (a copy).</summary>
    byte[] PublicKeySpki { get; }
    /// <summary>What exactly protects the key, for reporting (for example "file:systemd-credential", "file:machine-id", "cng:tpm").</summary>
    string ProtectionDetail { get; }
    /// <summary>Signs the domain-separated canonical form of one of the closed set of proof messages (ECDSA P-256 / SHA-256, P1363 64 bytes, always low-S). There is no general signing entry point.</summary>
    byte[] SignProof(ProofMessage message);
    /// <summary>32 bytes derived with HMAC-SHA256 from a 256-bit secret that lives inside the same protected store (for the local state MAC). Purpose is a short ASCII label.</summary>
    byte[] DeriveSubKey(string purpose);
}

public interface IProtectedKeyStore
{
    KeyProtection Protection { get; }
    /// <summary>The existing key, or null when none exists. Any damaged, foreign or unsafe state throws KeyStoreException (never creates a replacement silently).</summary>
    IInstallationKeyHandle? TryOpen();
    /// <summary>Opens the key, creating it exactly once if absent (safe under concurrent threads and processes). Created is true only for the caller whose creation was published.</summary>
    KeyCreation GetOrCreate();
}

/// <summary>Result of GetOrCreate. Created is the ONLY basis on which first-use state may be initialised (InstallationBootstrap).</summary>
public sealed record KeyCreation(IInstallationKeyHandle Handle, bool Created);

/// <summary>Handle over an in-process software key. Used by the file store after decryption and by test fakes; the key never leaves it.</summary>
public sealed class SoftwareKeyHandle : IInstallationKeyHandle
{
    private readonly ECDsa _key;
    private readonly byte[] _secret;
    private readonly byte[] _spki;
    public KeyProtection Protection { get; }
    public string ProtectionDetail { get; }

    public SoftwareKeyHandle(KeyProtection protection, ECDsa key, byte[] secret, string protectionDetail = "software")
    {
        ProtectionDetail = protectionDetail;
        if (secret.Length != 32) throw new KeyStoreException("key_store_corrupt");
        Protection = protection; _key = key; _secret = (byte[])secret.Clone(); _spki = key.ExportSubjectPublicKeyInfo();
        if (InstallationProofCodec.ImportP256(_spki) is not { } check) throw new KeyStoreException("key_store_corrupt");
        check.Dispose();
    }

    public byte[] PublicKeySpki => (byte[])_spki.Clone();

    public byte[] SignProof(ProofMessage message) =>
        InstallationProofCodec.NormalizeLowS(_key.SignData(message.SigningInput() ?? throw new KeyStoreException("proof_message_invalid"), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

    public byte[] DeriveSubKey(string purpose) => KeyDerivation.Derive(_secret, purpose);

    public void Dispose() { _key.Dispose(); CryptographicOperations.ZeroMemory(_secret); }
}

internal static class KeyDerivation
{
    public static byte[] Derive(byte[] secret, string purpose)
    {
        if (string.IsNullOrEmpty(purpose) || purpose.Length > 64 || purpose.Any(c => c is < ' ' or > '~')) throw new KeyStoreException("key_store_invalid_purpose");
        return HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes("HASM-SUBKEY-v1\0" + purpose));
    }
}

/// <summary>What the host reports; replaceable by a fake in tests.</summary>
public interface IPlatformInfo
{
    bool IsWindows { get; }
    bool IsLinux { get; }
    /// <summary>Windows: the Microsoft Platform Crypto Provider (TPM 2.0) is usable. Probed lazily by the real implementation.</summary>
    bool WindowsTpmAvailable { get; }
}

public sealed class RuntimePlatformInfo : IPlatformInfo
{
    public bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    public bool IsLinux => RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
    public bool WindowsTpmAvailable => IsWindows && WindowsCngKeyStore.PlatformProviderUsable();
}

/// <summary>Selects the adapter for the platform. Unsupported platforms refuse (no silent in-memory or plaintext fallback). Factories are injected so tests run on Linux with a fake OS.</summary>
public static class ProtectedKeyStoreSelector
{
    public static IProtectedKeyStore Select(IPlatformInfo platform, Func<IProtectedKeyStore> windowsFactory, Func<IProtectedKeyStore> linuxFactory)
    {
        if (platform.IsWindows) return windowsFactory();
        if (platform.IsLinux) return linuxFactory();
        throw new KeyStoreException("key_store_unsupported_platform");
    }
}
