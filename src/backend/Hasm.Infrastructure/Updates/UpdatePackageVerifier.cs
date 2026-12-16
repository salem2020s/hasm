using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Updates;

public sealed record UpdateVersionRange(string Min, string Max);
public sealed record UpdateMigration(string Database, string Name, string Checksum);
public sealed record UpdateDatabaseLevels(int SystemLevel, int CompanyLevel, IReadOnlyList<UpdateMigration> Migrations);
public sealed record UpdateApiCompatibility(int Level, UpdateVersionRange DesktopClients);
public sealed record UpdateEntry(string Path, long Size, string Sha256, string Platform);
public sealed record UpdateManifestTrust(int Version, IReadOnlyList<TrustedUpdateKey> Keys);

/// <summary>The signed update manifest (format version 1, D-171). Parsed only AFTER its signature verified.</summary>
public sealed record UpdateManifest(
    int FormatVersion, string Product, string Version, string BuildId, DateTimeOffset CreatedUtc, string SigningKeyId, UpdateVersionRange UpgradeFrom,
    IReadOnlyList<string> Platforms, UpdateDatabaseLevels Database, IReadOnlyList<int> PostgresMajorVersions, UpdateApiCompatibility ApiCompatibility,
    UpdateManifestTrust Trust, IReadOnlyList<UpdateEntry> Entries)
{
    public const int CurrentFormat = 1;
}

/// <summary>What the operator states about the installation for the compatibility checks; every null field is skipped and reported as not checked.</summary>
public sealed record UpdateEnvironment(string? InstalledVersion = null, string? Platform = null, int? PostgresMajor = null, int? SystemLevel = null, int? CompanyLevel = null, string? DesktopClientVersion = null, int? ApiCompatibilityLevel = null);

public sealed record UpdateVerifyResult(UpdateManifest Manifest, string SigningKeyId, IReadOnlyList<string> ChecksPerformed, IReadOnlyList<string> ChecksSkipped);

/// <summary>
/// Independent parse of the ZIP end-of-central-directory and central-directory headers (never trusts the .NET reader for these rules): entry-count cap, encrypted flag, compression method
/// other than stored (0) or deflate (8), and symbolic links (Unix mode in the external attributes, or the DOS reparse-point attribute). ZIP64 archives are refused.
/// </summary>
internal static class CentralDirectory
{
    public const int MaxEntries = 10000;

    /// <summary>One central-directory record as read by this independent parser.</summary>
    internal sealed record Record(byte[] Name, ushort Flags, ushort Method, uint External, uint CompressedSize, uint Size);

    public static List<Record> Check(Stream s)
    {
        try
        {
            var len = s.Length;
            var tailLen = (int)Math.Min(len, 22 + 65535);
            if (tailLen < 22) throw new UpdatePackageException("package_malformed");
            var tail = new byte[tailLen];
            s.Position = len - tailLen;
            s.ReadExactly(tail);
            var eocd = -1;
            for (var i = tailLen - 22; i >= 0; i--)
                if (tail[i] == 0x50 && tail[i + 1] == 0x4b && tail[i + 2] == 5 && tail[i + 3] == 6 && i + 22 + BitConverter.ToUInt16(tail, i + 20) == tailLen) { eocd = i; break; }
            if (eocd < 0) throw new UpdatePackageException("package_malformed");
            int count = BitConverter.ToUInt16(tail, eocd + 10);
            uint cdSize = BitConverter.ToUInt32(tail, eocd + 12), cdOffset = BitConverter.ToUInt32(tail, eocd + 16);
            // single-disk archives only: a disk-number sentinel or a split archive lets a ZIP64 record point the .NET reader at a different central directory
            if (BitConverter.ToUInt16(tail, eocd + 4) != 0 || BitConverter.ToUInt16(tail, eocd + 6) != 0 || BitConverter.ToUInt16(tail, eocd + 8) != count) throw new UpdatePackageException("package_zip64_unsupported");
            var eocdAbsolute = len - tailLen + eocd;
            if (eocdAbsolute >= 20)
            {
                var loc = new byte[4];
                s.Position = eocdAbsolute - 20;
                s.ReadExactly(loc);
                if (BitConverter.ToUInt32(loc, 0) == 0x07064b50) throw new UpdatePackageException("package_zip64_unsupported");
            }
            if (count == 0xFFFF || cdSize == 0xFFFFFFFF || cdOffset == 0xFFFFFFFF) throw new UpdatePackageException("package_zip64_unsupported");
            if (count > MaxEntries) throw new UpdatePackageException("package_too_many_entries");
            if ((long)cdOffset + cdSize > len || cdSize > 64 * 1024 * 1024) throw new UpdatePackageException("package_malformed");
            var cd = new byte[cdSize];
            s.Position = cdOffset;
            s.ReadExactly(cd);
            var pos = 0;
            var records = new List<Record>();
            for (var n = 0; n < count; n++)
            {
                if (pos + 46 > cd.Length || BitConverter.ToUInt32(cd, pos) != 0x02014b50) throw new UpdatePackageException("package_malformed");
                var madeByHost = cd[pos + 5];
                var flags = BitConverter.ToUInt16(cd, pos + 8);
                var method = BitConverter.ToUInt16(cd, pos + 10);
                var nameLen = BitConverter.ToUInt16(cd, pos + 28);
                var extraLen = BitConverter.ToUInt16(cd, pos + 30);
                var commentLen = BitConverter.ToUInt16(cd, pos + 32);
                var external = BitConverter.ToUInt32(cd, pos + 38);
                if ((flags & 0x0001) != 0 || (flags & 0x0040) != 0 || (flags & 0x2000) != 0) throw new UpdatePackageException("package_entry_unsupported"); // encrypted (incl. strong encryption)
                if (method is not (0 or 8)) throw new UpdatePackageException("package_entry_unsupported");
                // every host type: a Unix link mode in the high 16 bits (host 3, 19 and any other) or the DOS/NTFS reparse-point attribute (host 0, 10, 11 and any other)
                if (((external >> 16) & 0xF000) == 0xA000 || (external & 0x400) != 0) throw new UpdatePackageException("package_entry_symlink");
                if (pos + 46 + nameLen > cd.Length) throw new UpdatePackageException("package_malformed");
                records.Add(new Record(cd.AsSpan(pos + 46, nameLen).ToArray(), flags, method, external, BitConverter.ToUInt32(cd, pos + 20), BitConverter.ToUInt32(cd, pos + 24)));
                pos += 46 + nameLen + extraLen + commentLen;
                if (pos > cd.Length) throw new UpdatePackageException("package_malformed");
            }
            return records;
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException) { throw new UpdatePackageException("package_malformed"); }
    }

    /// <summary>The directory the .NET reader uses must be the one this parser checked: same count and, per entry, name, sizes, encryption and external attributes (<c>package_malformed</c> otherwise).</summary>
    public static void CrossCheck(List<Record> records, ZipArchive zip)
    {
        try
        {
            var entries = zip.Entries;
            if (entries.Count != records.Count) throw new UpdatePackageException("package_malformed");
            for (var i = 0; i < records.Count; i++)
            {
                var e = entries[i];
                var r = records[i];
                if (!r.Name.AsSpan().SequenceEqual(System.Text.Encoding.UTF8.GetBytes(e.FullName)) || e.Length != r.Size || e.CompressedLength != r.CompressedSize
                    || (uint)e.ExternalAttributes != r.External || e.IsEncrypted != ((r.Flags & 1) != 0)) throw new UpdatePackageException("package_malformed");
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException) { throw new UpdatePackageException("package_malformed"); }
    }
}

/// <summary>
/// READ-ONLY verification of a <c>.hup</c> update package (Phase 4.4, D-171 to D-173): the signature over the exact manifest bytes under the publisher trust, BEFORE the manifest is parsed; every
/// other entry streamed and hashed (never extracted, never executed; there is NO apply path here); ZIP safety rules; the one-way trust-list rule; and, for the facts the operator states, the version
/// range, platform, PostgreSQL major and database-level compatibility. Every refusal is a stable <see cref="UpdatePackageException.Code"/>.
/// </summary>
public static partial class UpdatePackageVerifier
{
    public const string ManifestName = "update-manifest.json", SignatureName = "update-manifest.json.sig";
    public const int MaxMetaBytes = 1024 * 1024;
    public const int MaxCompressionRatio = 1000;
    [GeneratedRegex(@"^\d{1,9}\.\d{1,9}\.\d{1,9}$", RegexOptions.CultureInvariant)] private static partial Regex SemVer();
    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)] private static partial Regex Sha256Hex();

    private static readonly JsonSerializerOptions Json = UpdateTrust.StrictOptions;

    public static UpdateVerifyResult VerifyFile(string packagePath, UpdateTrust installedTrust, UpdateEnvironment? environment = null)
    {
        if (!File.Exists(packagePath)) throw new UpdatePackageException("package_missing");
        FileStream fs;
        try { fs = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdatePackageException("package_unreadable"); }
        using (fs) return Verify(fs, installedTrust, environment);
    }

    public static UpdateVerifyResult Verify(Stream package, UpdateTrust installedTrust, UpdateEnvironment? environment = null)
    {
        if (!package.CanSeek) throw new UpdatePackageException("package_malformed");
        var records = CentralDirectory.Check(package);
        package.Position = 0;
        ZipArchive zip;
        try { zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException) { throw new UpdatePackageException("package_malformed"); }
        using (zip)
        {
            CentralDirectory.CrossCheck(records, zip);
            Dictionary<string, ZipArchiveEntry> entries;
            try { entries = IndexEntries(zip); }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException) { throw new UpdatePackageException("package_malformed"); }
            if (!entries.TryGetValue(ManifestName, out var manifestEntry) || !entries.TryGetValue(SignatureName, out var sigEntry)) throw new UpdatePackageException("package_entry_missing");
            var manifestBytes = ReadBounded(manifestEntry);
            var sigBytes = ReadBounded(sigEntry);

            // 1. signature BEFORE anything is parsed (D-116)
            var signature = UpdateSignature.Parse(sigBytes);
            var key = installedTrust.Verify(manifestBytes, signature);

            // 2. only now the manifest
            var manifest = ParseManifest(manifestBytes);
            if (manifest.SigningKeyId != key.KeyId) throw new UpdatePackageException("signing_key_mismatch");
            UpdateTrust.EnsureValidAt(key, manifest.CreatedUtc);
            ValidateManifestShape(manifest);

            // 3. the carried trust list may only tighten the installed one
            var carried = new UpdateTrust(manifest.Trust.Version, manifest.Trust.Keys);
            installedTrust.EnsureSuccessorIsNotRegression(carried);
            // a package may not revoke its own signer (fail closed): its list must not mark the signing key compromised or retired at or before its own creation time
            var self = carried.Entries.FirstOrDefault(k => k.KeyId == key.KeyId);
            if (self is null || self.Status == UpdateKeyStatus.Compromised || (self.Status == UpdateKeyStatus.Retired && self.RetiredUtc <= manifest.CreatedUtc)) throw new UpdatePackageException("signing_key_revoked_by_own_list");

            // 4. every other entry: listed, hashed, size-bounded (cut at size + 1)
            VerifyEntries(manifest, entries);

            var done = new List<string> { "signature", "trust_list_one_way", "entries_sha256", "zip_rules" };
            var skipped = new List<string>();
            CheckCompatibility(manifest, environment ?? new UpdateEnvironment(), done, skipped);
            return new UpdateVerifyResult(manifest, key.KeyId, done, skipped);
        }
    }

    private static Dictionary<string, ZipArchiveEntry> IndexEntries(ZipArchive zip)
    {
        var map = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var e in zip.Entries)
        {
            var isDirectory = e.FullName.EndsWith('/') && e.Length == 0;
            if (!IsSafeName(isDirectory ? e.FullName[..^1] : e.FullName)) throw new UpdatePackageException("package_path_invalid"); // directory markers obey the path rule too
            if (isDirectory) continue; // marker only; nothing is read from it
            if (!map.TryAdd(e.FullName, e)) throw new UpdatePackageException("package_entry_duplicate");
            if (e.CompressedLength > 0 && e.Length / (double)e.CompressedLength > MaxCompressionRatio && e.Length > 1024 * 1024) throw new UpdatePackageException("package_too_large");
            total += e.Length;
        }
        if (total > 16L * 1024 * 1024 * 1024) throw new UpdatePackageException("package_too_large");
        return map;
    }

    private static bool IsSafeName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 260 || name.Contains('\\') || name.Contains('\0') || name.StartsWith('/') || name.Contains(':')) return false;
        foreach (var part in name.Split('/'))
            if (part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.')) return false;
        return true;
    }

    private static byte[] ReadBounded(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxMetaBytes) throw new UpdatePackageException("package_metadata_too_large");
        try
        {
            using var s = entry.Open();
            var buf = new byte[entry.Length + 1];
            var n = 0;
            int r;
            while (n < buf.Length && (r = s.Read(buf, n, buf.Length - n)) > 0) n += r;
            if (n != entry.Length) throw new UpdatePackageException("package_entry_unsupported");
            return buf.AsSpan(0, n).ToArray();
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException) { throw new UpdatePackageException("package_entry_unsupported"); }
    }

    /// <summary>The raw signed manifest and its signature of a package (for the persisted commit candidate); the signature is verified later against the installed trust, never trusted here.</summary>
    internal static (byte[] Manifest, byte[] Signature) ReadSignedManifest(string packagePath)
    {
        try
        {
            using var fs = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var m = zip.GetEntry(ManifestName) ?? throw new UpdatePackageException("package_entry_missing");
            var g = zip.GetEntry(SignatureName) ?? throw new UpdatePackageException("package_entry_missing");
            return (ReadBounded(m), ReadBounded(g));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { throw new UpdatePackageException("package_unreadable"); }
    }

    /// <summary>Parses manifest bytes whose signature the CALLER already verified (the commit re-verifies the persisted candidate).</summary>
    internal static UpdateManifest ParseManifestBytes(byte[] bytes) => ParseManifest(bytes);

    private static UpdateManifest ParseManifest(byte[] bytes)
    {
        try
        {
            var m = JsonSerializer.Deserialize<UpdateManifest>(bytes, Json) ?? throw new UpdatePackageException("manifest_invalid");
            if (m.FormatVersion != UpdateManifest.CurrentFormat) throw new UpdatePackageException("manifest_format_unknown");
            if (m.Product != "hasm" || m.UpgradeFrom is null || m.Database is null || m.ApiCompatibility is null || m.Trust is null || m.Entries is null || m.Platforms is null
                || m.PostgresMajorVersions is null || m.Trust.Keys is null || m.Database.Migrations is null || m.ApiCompatibility.DesktopClients is null
                || m.Platforms.Any(x => x is null) || m.Database.Migrations.Any(x => x is null) || m.Entries.Any(x => x is null) || m.Trust.Keys.Any(x => x is null)) throw new UpdatePackageException("manifest_invalid");
            return m;
        }
        catch (JsonException) { throw new UpdatePackageException("manifest_invalid"); }
    }

    private static void ValidateManifestShape(UpdateManifest m)
    {
        foreach (var v in new[] { m.Version, m.UpgradeFrom.Min, m.UpgradeFrom.Max, m.ApiCompatibility.DesktopClients.Min, m.ApiCompatibility.DesktopClients.Max })
            if (!SemVer().IsMatch(v ?? "")) throw new UpdatePackageException("manifest_invalid");
        if (Compare(m.UpgradeFrom.Min, m.UpgradeFrom.Max) > 0 || Compare(m.ApiCompatibility.DesktopClients.Min, m.ApiCompatibility.DesktopClients.Max) > 0) throw new UpdatePackageException("manifest_invalid");
        if (m.Platforms.Count == 0 || m.Database.SystemLevel < 0 || m.Database.CompanyLevel < 0) throw new UpdatePackageException("manifest_invalid");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in m.Entries)
        {
            if (e.Path is null || !IsSafeName(e.Path) || e.Path is ManifestName or SignatureName || e.Size < 0 || !Sha256Hex().IsMatch(e.Sha256 ?? "") || string.IsNullOrEmpty(e.Platform)) throw new UpdatePackageException("manifest_invalid");
            if (!seen.Add(e.Path)) throw new UpdatePackageException("package_entry_duplicate");
        }
    }

    private static void VerifyEntries(UpdateManifest manifest, Dictionary<string, ZipArchiveEntry> entries)
    {
        var listed = manifest.Entries.ToDictionary(e => e.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var name in entries.Keys)
            if (name is not (ManifestName or SignatureName) && !listed.ContainsKey(name)) throw new UpdatePackageException("package_entry_unlisted");
        long declared = 0;
        foreach (var e in manifest.Entries) declared += e.Size;
        foreach (var e in manifest.Entries)
        {
            if (!entries.TryGetValue(e.Path, out var z)) throw new UpdatePackageException("package_entry_missing");
            if (z.Length != e.Size) throw new UpdatePackageException("package_digest_mismatch");
            try
            {
                using var s = z.Open();
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buf = new byte[81920];
                long read = 0;
                int n;
                while ((n = s.Read(buf, 0, (int)Math.Min(buf.Length, e.Size + 1 - read))) > 0)
                {
                    hash.AppendData(buf, 0, n);
                    read += n;
                    if (read > e.Size) throw new UpdatePackageException("package_digest_mismatch"); // longer than declared: cut at size + 1
                }
                if (read != e.Size || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), e.Sha256, StringComparison.Ordinal)) throw new UpdatePackageException("package_digest_mismatch");
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException) { throw new UpdatePackageException("package_entry_unsupported"); }
        }
    }

    private static void CheckCompatibility(UpdateManifest m, UpdateEnvironment env, List<string> done, List<string> skipped)
    {
        void Mark(string name, bool checkedIt) => (checkedIt ? done : skipped).Add(name);

        Mark("version_range", env.InstalledVersion is not null);
        if (env.InstalledVersion is { } iv)
        {
            if (!SemVer().IsMatch(iv)) throw new UpdatePackageException("environment_invalid");
            if (Compare(iv, m.UpgradeFrom.Min) < 0 || Compare(iv, m.UpgradeFrom.Max) > 0) throw new UpdatePackageException("version_out_of_range");
            if (Compare(m.Version, iv) <= 0) throw new UpdatePackageException("version_not_newer");
        }
        Mark("platform", env.Platform is not null);
        if (env.Platform is { } p && !m.Platforms.Contains(p, StringComparer.OrdinalIgnoreCase)) throw new UpdatePackageException("platform_unsupported");
        Mark("postgres_major", env.PostgresMajor is not null);
        if (env.PostgresMajor is { } pg && !m.PostgresMajorVersions.Contains(pg)) throw new UpdatePackageException("postgres_unsupported");
        Mark("database_levels", env.SystemLevel is not null && env.CompanyLevel is not null);
        if (env.SystemLevel is { } sl && sl > m.Database.SystemLevel) throw new UpdatePackageException("database_level_downgrade");
        if (env.CompanyLevel is { } cl && cl > m.Database.CompanyLevel) throw new UpdatePackageException("database_level_downgrade");
        if (m.Database.Migrations.Count(x => x.Database == "system") != m.Database.SystemLevel || m.Database.Migrations.Count(x => x.Database == "company") != m.Database.CompanyLevel)
            throw new UpdatePackageException("manifest_invalid"); // the declared levels must equal the listed migrations
        Mark("desktop_client_range", env.DesktopClientVersion is not null);
        if (env.DesktopClientVersion is { } dv)
        {
            if (!SemVer().IsMatch(dv)) throw new UpdatePackageException("environment_invalid");
            var r = m.ApiCompatibility.DesktopClients;
            if (Compare(dv, r.Min) < 0 || Compare(dv, r.Max) > 0) throw new UpdatePackageException("desktop_client_unsupported");
        }
        Mark("api_compatibility_level", env.ApiCompatibilityLevel is not null);
        if (env.ApiCompatibilityLevel is { } al && m.ApiCompatibility.Level < al) throw new UpdatePackageException("api_compatibility_downgrade");
    }

    /// <summary>Compares two strict <c>major.minor.patch</c> versions numerically.</summary>
    public static int Compare(string a, string b)
    {
        var x = a.Split('.').Select(int.Parse).ToArray();
        var y = b.Split('.').Select(int.Parse).ToArray();
        for (var i = 0; i < 3; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
        return 0;
    }
}
