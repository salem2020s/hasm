using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Hasm.Infrastructure.Licensing.Identity;

// Phase 4.2 slice L2. INERT. Windows adapter. NOT VERIFIED on Windows: written to compile on every OS (all CNG and DPAPI calls are behind runtime IsWindows checks and
// [SupportedOSPlatform("windows")]) but never executed in the Linux build or tests. Native Windows evidence (including the CNG curve OID of an exported public key) is a separate release item.

/// <summary>
/// Non-exportable CNG machine key (ExportPolicy None) plus a 256-bit sub-key secret protected with DPAPI machine scope (CRYPTPROTECT_LOCAL_MACHINE) in a file beside it.
/// Provider "Microsoft Platform Crypto Provider" gives a TPM 2.0 key (KeyProtection.Tpm); "Microsoft Software Key Storage Provider" gives an OS-protected software key (KeyProtection.Os).
/// Creation is serialised across processes with a named mutex; the secret is written before the key so a crash between them heals on retry.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCngKeyStore : IProtectedKeyStore
{
    public const string PlatformProvider = "Microsoft Platform Crypto Provider";
    public const string SoftwareProvider = "Microsoft Software Key Storage Provider";
    private readonly string _provider, _keyName, _dir;
    public KeyProtection Protection { get; }

    public WindowsCngKeyStore(bool tpm, string directory, string keyName = "HASM-Installation-Key-v1")
    {
        _provider = tpm ? PlatformProvider : SoftwareProvider; Protection = tpm ? KeyProtection.Tpm : KeyProtection.Os;
        _dir = Path.GetFullPath(directory); _keyName = keyName;
    }

    /// <summary>True when the TPM provider can create a P-256 key (probe key, deleted at once).</summary>
    public static bool PlatformProviderUsable()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var name = "HASM-Probe-" + Guid.NewGuid().ToString("N");
            using var k = CngKey.Create(CngAlgorithm.ECDsaP256, name, new CngKeyCreationParameters { Provider = new CngProvider(PlatformProvider), KeyCreationOptions = CngKeyCreationOptions.MachineKey });
            k.Delete();
            return true;
        }
        catch (Exception) { return false; }
    }

    private string SecretPath => Path.Combine(_dir, "installation-secret.dpapi");
    private CngProvider Provider => new(_provider);

    public IInstallationKeyHandle? TryOpen()
    {
        try
        {
            if (!CngKey.Exists(_keyName, Provider, CngKeyOpenOptions.MachineKey)) return null;
            return OpenExisting();
        }
        catch (KeyStoreException) { throw; }
        catch (Exception) { throw new KeyStoreException("key_store_unavailable"); }
    }

    private IInstallationKeyHandle OpenExisting()
    {
        var key = CngKey.Open(_keyName, Provider, CngKeyOpenOptions.MachineKey);
        try
        {
            if (key.Algorithm != CngAlgorithm.ECDsaP256 || key.ExportPolicy != CngExportPolicies.None) throw new KeyStoreException("key_store_corrupt");
            if (!File.Exists(SecretPath)) throw new KeyStoreException("key_store_corrupt");
            var secret = Dpapi.Unprotect(File.ReadAllBytes(SecretPath));
            return new CngKeyHandle(Protection, key, secret);
        }
        catch { key.Dispose(); throw; }
    }

    public IInstallationKeyHandle GetOrCreate()
    {
        if (TryOpen() is { } existing) return existing;
        try
        {
            using var mutex = new Mutex(false, "Global\\HASM-KeyStore-" + _keyName);
            if (!mutex.WaitOne(TimeSpan.FromSeconds(30))) throw new KeyStoreException("key_store_unavailable");
            try
            {
                if (TryOpen() is { } raced) return raced;
                Directory.CreateDirectory(_dir);
                if (!File.Exists(SecretPath))
                {
                    var secret = RandomNumberGenerator.GetBytes(32);
                    var tmp = SecretPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllBytes(tmp, Dpapi.Protect(secret));
                    File.Move(tmp, SecretPath, overwrite: false);
                    CryptographicOperations.ZeroMemory(secret);
                }
                using (CngKey.Create(CngAlgorithm.ECDsaP256, _keyName, new CngKeyCreationParameters
                {
                    Provider = Provider,
                    KeyCreationOptions = CngKeyCreationOptions.MachineKey,
                    ExportPolicy = CngExportPolicies.None,
                    KeyUsage = CngKeyUsages.Signing,
                })) { }
                return OpenExisting();
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch (KeyStoreException) { throw; }
        catch (Exception) { throw new KeyStoreException("key_store_unavailable"); }
    }
}

[SupportedOSPlatform("windows")]
internal sealed class CngKeyHandle : IInstallationKeyHandle
{
    private readonly CngKey _key;
    private readonly ECDsaCng _ecdsa;
    private readonly byte[] _secret;
    public KeyProtection Protection { get; }
    public CngKeyHandle(KeyProtection protection, CngKey key, byte[] secret)
    {
        if (secret.Length != 32) throw new KeyStoreException("key_store_corrupt");
        Protection = protection; _key = key; _secret = secret; _ecdsa = new ECDsaCng(key);
    }
    public byte[] PublicKeySpki => _ecdsa.ExportSubjectPublicKeyInfo();
    public byte[] SignLowS(ReadOnlySpan<byte> message) =>
        InstallationProofCodec.NormalizeLowS(_ecdsa.SignData(message, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    public byte[] DeriveSubKey(string purpose) => KeyDerivation.Derive(_secret, purpose);
    public void Dispose() { _ecdsa.Dispose(); _key.Dispose(); CryptographicOperations.ZeroMemory(_secret); }
}

/// <summary>DPAPI via crypt32 (no extra package). Machine scope: any process on this machine running as a principal that may read the file can unprotect; the file ACL is the control (installer/service account), see the notes.</summary>
[SupportedOSPlatform("windows")]
internal static class Dpapi
{
    private const uint LocalMachine = 0x4, UiForbidden = 0x1;
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Size; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true)] private static extern bool CryptProtectData(ref Blob inp, string? desc, ref Blob entropy, IntPtr r, IntPtr p, uint flags, out Blob outp);
    [DllImport("crypt32.dll", SetLastError = true)] private static extern bool CryptUnprotectData(ref Blob inp, IntPtr desc, ref Blob entropy, IntPtr r, IntPtr p, uint flags, out Blob outp);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr h);
    private static readonly byte[] Entropy = "HASM-INSTALLATION-SECRET-v1"u8.ToArray();

    public static byte[] Protect(byte[] data) => Run(data, protect: true);
    public static byte[] Unprotect(byte[] data) => Run(data, protect: false);

    private static byte[] Run(byte[] data, bool protect)
    {
        var inH = GCHandle.Alloc(data, GCHandleType.Pinned); var enH = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            var inp = new Blob { Size = data.Length, Data = inH.AddrOfPinnedObject() };
            var ent = new Blob { Size = Entropy.Length, Data = enH.AddrOfPinnedObject() };
            Blob outp;
            var ok = protect ? CryptProtectData(ref inp, null, ref ent, IntPtr.Zero, IntPtr.Zero, LocalMachine | UiForbidden, out outp)
                             : CryptUnprotectData(ref inp, IntPtr.Zero, ref ent, IntPtr.Zero, IntPtr.Zero, UiForbidden, out outp);
            if (!ok) throw new KeyStoreException(protect ? "key_store_unavailable" : "key_store_corrupt");
            try { var r = new byte[outp.Size]; Marshal.Copy(outp.Data, r, 0, outp.Size); return r; }
            finally { LocalFree(outp.Data); }
        }
        finally { inH.Free(); enH.Free(); }
    }
}
