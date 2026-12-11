using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Hasm.Infrastructure.Licensing.Identity;

// Phase 4.2 slice L2. INERT. Linux baseline adapter: an encrypted-at-rest key file in a private directory. See docs/PHASE-4.2-L2-NOTES.md for what it protects against and what it does not.

public sealed record FileFacts(bool Exists, bool IsRegular, bool IsDirectory, bool IsSymlink, uint OwnerUid, uint LinkCount, UnixFileMode Mode);

/// <summary>lstat-style facts (never follows a final symlink) and the effective uid. Injectable so tests can simulate a foreign owner.</summary>
public interface IFileProbe
{
    FileFacts Stat(string path);
    uint EffectiveUid { get; }
}

/// <summary>Real probe: statx(2) with AT_SYMLINK_NOFOLLOW (struct statx has an architecture-independent layout). Any failure to probe throws, which the store turns into a refusal.</summary>
public sealed class LinuxFileProbe : IFileProbe
{
    [DllImport("libc", SetLastError = true)] private static extern int statx(int dirfd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, byte[] buf);
    [DllImport("libc")] private static extern uint geteuid();
    public uint EffectiveUid => geteuid();

    public FileFacts Stat(string path)
    {
        var buf = new byte[256];
        var rc = statx(-100, path, 0x100 /* AT_SYMLINK_NOFOLLOW */, 0x7ff /* STATX_BASIC_STATS */, buf);
        if (rc != 0)
        {
            var errno = Marshal.GetLastWin32Error();
            if (errno == 2) return new FileFacts(false, false, false, false, 0, 0, 0);
            throw new KeyStoreException("key_store_unavailable");
        }
        var nlink = BitConverter.ToUInt32(buf, 16);
        var uid = BitConverter.ToUInt32(buf, 20);
        var mode = BitConverter.ToUInt16(buf, 28);
        var type = mode & 0xF000;
        return new FileFacts(true, type == 0x8000, type == 0x4000, type == 0xA000, uid, nlink, (UnixFileMode)(mode & 0xFFF));
    }
}

/// <summary>A source of secret material the key file is wrapped with. Id is stored in the header; a file wrapped by a source that is not available refuses to open.</summary>
public interface IWrapSecretSource
{
    byte Id { get; }
    /// <summary>The secret, or null when unavailable. Never logged.</summary>
    byte[]? TryGet();
}

/// <summary>systemd credential (LoadCredentialEncrypted=): systemd decrypts it with the host/TPM-bound key and exposes it under $CREDENTIALS_DIRECTORY for the service only. Strongest Linux baseline source.</summary>
public sealed class SystemdCredentialWrapSource(string? credentialsDirectory, string name = "hasm-key-wrap") : IWrapSecretSource
{
    public byte Id => 1;
    public byte[]? TryGet() => WrapSources.ReadSecretFile(credentialsDirectory is null ? null : Path.Combine(credentialsDirectory, name));
}

/// <summary>A mounted secret file (container secret). The file must be a regular file with no group/other access.</summary>
public sealed class MountedSecretWrapSource(string? path) : IWrapSecretSource
{
    public byte Id => 2;
    public byte[]? TryGet() => WrapSources.ReadSecretFile(path);
}

/// <summary>/etc/machine-id: binds the file to this machine image only (a copied key file does not open elsewhere); it is NOT a secret, so it does not stop a reader of the host. Weakest source.</summary>
public sealed class MachineIdWrapSource(string path = "/etc/machine-id") : IWrapSecretSource
{
    public byte Id => 3;
    public byte[]? TryGet()
    {
        try
        {
            var t = File.ReadAllText(path).Trim();
            return t.Length is >= 16 and <= 64 ? System.Text.Encoding.ASCII.GetBytes("machine-id:" + t) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}

internal static class WrapSources
{
    public static byte[]? ReadSecretFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists || fi.LinkTarget is not null || fi.Length is < 16 or > 4096) return null;
            if ((File.GetUnixFileMode(path) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0) return null;
            return File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>
/// Key file format: "HKS1" | sourceId(1) | nonce(12) | tag(16) | ciphertext. AES-256-GCM, key = HKDF-SHA256(source secret, salt "HASM-KEYWRAP-v1", info header); AAD = header.
/// Plaintext: version(1)=1 | pkcs8Length(u16 BE) | PKCS#8 | secret(32). First-run creation is serialised by an advisory lock file and published by an atomic no-overwrite rename: exactly one key is ever created.
/// </summary>
public sealed class LinuxFileKeyStore : IProtectedKeyStore
{
    private const string FileName = "installation-key.hks";
    private const string LockName = "installation-key.lock";
    private const int MaxFile = 2048;
    private static readonly byte[] Magic = "HKS1"u8.ToArray();
    private readonly string _dir;
    private readonly IReadOnlyList<IWrapSecretSource> _sources;
    private readonly IFileProbe _probe;
    private readonly bool _allowMachineIdSource;
    private readonly bool _useRenameNoReplace;
    /// <summary>Test seam: skips the advisory creation lock so the kernel-level no-replace publication can be proven on its own.</summary>
    internal bool SkipCreationLockForTests { get; init; }

    /// <param name="sources">In order of preference for NEW keys; an existing file is opened with the source named in its header.</param>
    /// <param name="allowMachineIdSource">The machine-id source (id 3) offers no secrecy. Default false: creating or opening a key wrapped only by it fails closed (key_store_weak_wrap_source) unless the configuration explicitly allows it.</param>
    /// <param name="useRenameNoReplace">Test seam: false forces the link() publication fallback.</param>
    public LinuxFileKeyStore(string directory, IReadOnlyList<IWrapSecretSource> sources, IFileProbe? probe = null, bool allowMachineIdSource = false, bool useRenameNoReplace = true)
    {
        _dir = Path.GetFullPath(directory); _sources = sources; _probe = probe ?? new LinuxFileProbe(); _allowMachineIdSource = allowMachineIdSource; _useRenameNoReplace = useRenameNoReplace;
    }

    [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)] private static extern int RenameAt2(int olddirfd, [MarshalAs(UnmanagedType.LPUTF8Str)] string oldpath, int newdirfd, [MarshalAs(UnmanagedType.LPUTF8Str)] string newpath, uint flags);
    [DllImport("libc", EntryPoint = "link", SetLastError = true)] private static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string oldpath, [MarshalAs(UnmanagedType.LPUTF8Str)] string newpath);
    [DllImport("libc", EntryPoint = "unlink")] private static extern int Unlink([MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    /// <summary>Atomic publication that never replaces an existing file (kernel-enforced, independent of any lock): renameat2(RENAME_NOREPLACE), else link() + unlink(). True = this caller published; false = the target already existed.</summary>
    private bool PublishNoReplace(string tmp, string target)
    {
        var renameAvailable = _useRenameNoReplace;
        if (renameAvailable)
        {
            try
            {
                if (RenameAt2(-100, tmp, -100, target, 1 /* RENAME_NOREPLACE */) == 0) return true;
                var err = Marshal.GetLastWin32Error();
                if (err == 17 /* EEXIST */) return false;
                if (err is not (22 /* EINVAL */ or 38 /* ENOSYS */ or 95 /* EOPNOTSUPP */)) throw new KeyStoreException("key_store_unavailable");
            }
            // libc without renameat2 (glibc older than 2.28) or no libc at all: a typed fallback, never a raw exception
            catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { }
        }
        // Fallback: link() + unlink(). Crash recovery: a crash between link() and unlink() leaves BOTH names (link count 2). TryOpen then refuses with key_store_permissions (fail closed, hard-link check);
        // the key itself is intact and complete (it was fully written and fsynced before publication). Recovery is support-assisted: delete the leftover "installation-key.<guid>.tmp" name, after which the store opens normally.
        // A concurrent unlocked TryOpen can also see the transient link count of 2 and refuse once (key_store_permissions); a retry succeeds.
        try
        {
            if (Link(tmp, target) == 0) { Unlink(tmp); return true; }
            if (Marshal.GetLastWin32Error() == 17) return false;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { }
        throw new KeyStoreException("key_store_unavailable");
    }

    public KeyProtection Protection => KeyProtection.File;

    private string KeyPath => Path.Combine(_dir, FileName);

    public IInstallationKeyHandle? TryOpen()
    {
        CheckDirectory(create: false, out var dirExists);
        if (!dirExists) return null;
        var f = _probe.Stat(KeyPath);
        if (!f.Exists) return null;
        CheckFile(f);
        byte[] raw;
        try
        {
            using var fs = new FileStream(KeyPath, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, Options = FileOptions.None });
            if (fs.Length is < 40 or > MaxFile) throw new KeyStoreException("key_store_corrupt");
            raw = new byte[fs.Length];
            fs.ReadExactly(raw);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new KeyStoreException("key_store_unavailable"); }
        return Decrypt(raw);
    }

    public KeyCreation GetOrCreate()
    {
        if (TryOpen() is { } existing) return new KeyCreation(existing, false);
        CheckDirectory(create: true, out _);
        using var lk = AcquireLock();  // null only under the test seam
        if (TryOpen() is { } raced) return new KeyCreation(raced, false);   // another thread or process created it while we waited
        var source = _sources.FirstOrDefault(x => x.TryGet() is not null) ?? throw new KeyStoreException("key_store_no_wrap_source");
        if (source.Id == 3 && !_allowMachineIdSource) throw new KeyStoreException("key_store_weak_wrap_source");
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var secret = RandomNumberGenerator.GetBytes(32);
        var pkcs8 = ec.ExportPkcs8PrivateKey();
        var blob = Encrypt(source, pkcs8, secret);
        CryptographicOperations.ZeroMemory(pkcs8);
        var tmp = Path.Combine(_dir, "installation-key." + Guid.NewGuid().ToString("N") + ".tmp");
        bool published;
        try
        {
            using (var fs = new FileStream(tmp, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
            {
                fs.Write(blob);
                fs.Flush(true);
            }
            published = PublishNoReplace(tmp, KeyPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new KeyStoreException("key_store_unavailable"); }
        finally { try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        // The loser of a race (only possible when the advisory lock does not work) opens the winner's key and reports Created = false.
        var handle = TryOpen() ?? throw new KeyStoreException("key_store_unavailable");
        return new KeyCreation(handle, published);
    }

    private FileStream? AcquireLock()
    {
        if (SkipCreationLockForTests) return null;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        var lockPath = Path.Combine(_dir, LockName);
        while (true)
        {
            var f = _probe.Stat(lockPath);
            if (f.Exists && (f.IsSymlink || !f.IsRegular || f.OwnerUid != _probe.EffectiveUid)) throw new KeyStoreException("key_store_permissions");
            try { return new FileStream(lockPath, new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }); }
            catch (IOException) when (DateTime.UtcNow < deadline) { Thread.Sleep(20); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new KeyStoreException("key_store_unavailable"); }
        }
    }

    private void CheckDirectory(bool create, out bool exists)
    {
        var f = _probe.Stat(_dir);
        if (!f.Exists)
        {
            exists = false;
            if (!create) return;
            try { Directory.CreateDirectory(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new KeyStoreException("key_store_unavailable"); }
            f = _probe.Stat(_dir);
        }
        exists = true;
        CheckAncestors();
        if (f.IsSymlink || !f.IsDirectory || f.OwnerUid != _probe.EffectiveUid || (f.Mode & (UnixFileMode)0x3F) != 0) throw new KeyStoreException("key_store_permissions");
    }

    /// <summary>Every parent component must be a directory that only root or the service user can alter (not group/other writable unless sticky); a symlink component is accepted only when root-owned (for example /var/run).</summary>
    private void CheckAncestors()
    {
        var p = Path.GetDirectoryName(_dir);
        while (!string.IsNullOrEmpty(p))
        {
            var f = _probe.Stat(p);
            if (!f.Exists) throw new KeyStoreException("key_store_permissions");
            if (f.IsSymlink) { if (f.OwnerUid != 0) throw new KeyStoreException("key_store_permissions"); }
            else
            {
                var writable = (f.Mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0 && (f.Mode & UnixFileMode.StickyBit) == 0;
                if (!f.IsDirectory || writable || (f.OwnerUid != 0 && f.OwnerUid != _probe.EffectiveUid)) throw new KeyStoreException("key_store_permissions");
            }
            p = Path.GetDirectoryName(p);
        }
    }

    private void CheckFile(FileFacts f)
    {
        if (f.IsSymlink || !f.IsRegular || f.LinkCount != 1 || f.OwnerUid != _probe.EffectiveUid || (f.Mode & (UnixFileMode)0x3F) != 0 || (f.Mode & (UnixFileMode.UserExecute | UnixFileMode.SetUser | UnixFileMode.SetGroup | UnixFileMode.StickyBit)) != 0)
            throw new KeyStoreException("key_store_permissions");
    }

    private static byte[] Header(byte sourceId) { var h = new byte[5]; Magic.CopyTo(h, 0); h[4] = sourceId; return h; }

    private static byte[] WrapKey(byte[] secret, byte[] header) => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, salt: "HASM-KEYWRAP-v1"u8.ToArray(), info: header);

    private static byte[] Encrypt(IWrapSecretSource source, byte[] pkcs8, byte[] secret)
    {
        var plain = new byte[1 + 2 + pkcs8.Length + 32];
        plain[0] = 1; plain[1] = (byte)(pkcs8.Length >> 8); plain[2] = (byte)pkcs8.Length;
        pkcs8.CopyTo(plain, 3); secret.CopyTo(plain, 3 + pkcs8.Length);
        var header = Header(source.Id);
        var wrap = WrapKey(source.TryGet() ?? throw new KeyStoreException("key_store_no_wrap_source"), header);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var ct = new byte[plain.Length];
        using (var gcm = new AesGcm(wrap, 16)) gcm.Encrypt(nonce, plain, ct, tag, header);
        CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(wrap);
        var blob = new byte[header.Length + 12 + 16 + ct.Length];
        header.CopyTo(blob, 0); nonce.CopyTo(blob, header.Length); tag.CopyTo(blob, header.Length + 12); ct.CopyTo(blob, header.Length + 28);
        return blob;
    }

    private IInstallationKeyHandle Decrypt(byte[] raw)
    {
        if (raw.Length < 5 + 28 + 36 || !raw.AsSpan(0, 4).SequenceEqual(Magic)) throw new KeyStoreException("key_store_corrupt");
        var header = raw[..5];
        var source = _sources.FirstOrDefault(s => s.Id == raw[4]) ?? throw new KeyStoreException("key_store_wrap_source_unavailable");
        if (source.Id == 3 && !_allowMachineIdSource) throw new KeyStoreException("key_store_weak_wrap_source");
        var secret = source.TryGet() ?? throw new KeyStoreException("key_store_wrap_source_unavailable");
        var wrap = WrapKey(secret, header);
        var plain = new byte[raw.Length - 33];
        try
        {
            using var gcm = new AesGcm(wrap, 16);
            gcm.Decrypt(raw.AsSpan(5, 12), raw.AsSpan(33), raw.AsSpan(17, 16), plain, header);
        }
        catch (CryptographicException) { throw new KeyStoreException("key_store_corrupt"); }
        finally { CryptographicOperations.ZeroMemory(wrap); }
        try
        {
            if (plain[0] != 1) throw new KeyStoreException("key_store_corrupt");
            var len = (plain[1] << 8) | plain[2];
            if (len == 0 || plain.Length != 3 + len + 32) throw new KeyStoreException("key_store_corrupt");
            var ec = ECDsa.Create();
            try
            {
                ec.ImportPkcs8PrivateKey(plain.AsSpan(3, len), out var read);
                if (read != len || ec.ExportParameters(false).Curve.Oid?.Value != InstallationProofCodec.P256Oid) throw new KeyStoreException("key_store_corrupt");
                return new SoftwareKeyHandle(KeyProtection.File, ec, plain[(3 + len)..], "file:" + (source.Id switch { 1 => "systemd-credential", 2 => "mounted-secret", _ => "machine-id" }));
            }
            catch (Exception e) when (e is CryptographicException or ArgumentException) { ec.Dispose(); throw new KeyStoreException("key_store_corrupt"); }
            catch (KeyStoreException) { ec.Dispose(); throw; }
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
