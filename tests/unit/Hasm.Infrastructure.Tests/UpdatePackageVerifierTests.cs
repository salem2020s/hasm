using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.4 package verifier (D-171 to D-173): signature, tamper, trust-purpose, ZIP rules, one-way trust list and stated compatibility. READ-ONLY: there is no apply path.</summary>
public sealed class UpdatePackageVerifierTests : IDisposable
{
    private static readonly DateTimeOffset Created = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly (string Id, ECDsa Key, string Pem) publisher = UpdateSigningKeys.Generate();
    private readonly List<IDisposable> disposables = [];
    public void Dispose() { publisher.Key.Dispose(); foreach (var d in disposables) d.Dispose(); }

    private UpdateTrust InstalledTrust(UpdateKeyStatus status = UpdateKeyStatus.Active, DateTimeOffset? retired = null, int version = 1)
    {
        var t = new UpdateTrust(version, [new TrustedUpdateKey(publisher.Id, publisher.Pem, status, retired)]);
        return t;
    }

    private static readonly byte[] PayloadA = Encoding.UTF8.GetBytes("backend-binary-bytes");
    private static readonly byte[] NotesEn = Encoding.UTF8.GetBytes("# Notes");

    private object ManifestObject(Action<Dictionary<string, object>>? tweak = null, IEnumerable<(string Path, byte[] Bytes)>? files = null, int trustVersion = 2, string? keyId = null)
    {
        files ??= [("payload/win-x64/api.bin", PayloadA), ("notes/release-notes.en.md", NotesEn)];
        var m = new Dictionary<string, object>
        {
            ["formatVersion"] = 1, ["product"] = "hasm", ["version"] = "1.2.0", ["buildId"] = "b1", ["createdUtc"] = Created, ["signingKeyId"] = keyId ?? publisher.Id,
            ["upgradeFrom"] = new { min = "1.0.0", max = "1.1.9" }, ["platforms"] = new[] { "win-x64" },
            ["database"] = new { systemLevel = 1, companyLevel = 2, migrations = new[] { new { database = "system", name = "s1", checksum = "aa" }, new { database = "company", name = "c1", checksum = "bb" }, new { database = "company", name = "c2", checksum = "cc" } } },
            ["postgresMajorVersions"] = new[] { 16, 17 },
            ["apiCompatibility"] = new { level = 3, desktopClients = new { min = "1.0.0", max = "1.2.0" } },
            ["trust"] = new { version = trustVersion, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } },
            ["entries"] = files.Select(f => new { path = f.Path, size = (long)f.Bytes.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(f.Bytes)), platform = f.Path.StartsWith("notes/") ? "any" : "win-x64" }).ToArray(),
        };
        tweak?.Invoke(m);
        return m;
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Builds a package. <paramref name="manifestBytes"/> are signed as given; <paramref name="signedBytes"/> lets a test sign other bytes than it ships (tamper).</summary>
    private MemoryStream Package(object? manifest = null, IEnumerable<(string Path, byte[] Bytes)>? files = null, byte[]? signedBytes = null, string? sigKeyId = null, ECDsa? signer = null,
        Action<ZipArchive>? extra = null, bool omitSignature = false)
    {
        files ??= [("payload/win-x64/api.bin", PayloadA), ("notes/release-notes.en.md", NotesEn)];
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest ?? ManifestObject(files: files), Json);
        var sig = UpdateSigningKeys.Sign(signer ?? publisher.Key, sigKeyId ?? publisher.Id, signedBytes ?? manifestBytes);
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, UpdatePackageVerifier.ManifestName, manifestBytes);
            if (!omitSignature) Add(zip, UpdatePackageVerifier.SignatureName, sig.ToBytes());
            foreach (var f in files) Add(zip, f.Path, f.Bytes);
            extra?.Invoke(zip);
        }
        ms.Position = 0;
        disposables.Add(ms);
        return ms;
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        var e = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = e.Open();
        s.Write(bytes);
    }

    private static string Refusal(Action a) => Assert.Throws<UpdatePackageException>(a).Code;

    [Fact]
    public void A_correctly_signed_package_verifies_and_reports_what_was_not_checked()
    {
        var r = UpdatePackageVerifier.Verify(Package(), InstalledTrust());
        Assert.Equal("1.2.0", r.Manifest.Version);
        Assert.Equal(publisher.Id, r.SigningKeyId);
        Assert.Contains("signature", r.ChecksPerformed);
        Assert.Contains("version_range", r.ChecksSkipped);   // no installation facts were stated
    }

    [Fact]
    public void A_tampered_manifest_is_refused_before_it_is_parsed()
    {
        var good = JsonSerializer.SerializeToUtf8Bytes(ManifestObject(), Json);
        var tampered = Encoding.UTF8.GetBytes("not json at all {{{");
        // signed bytes differ from the shipped bytes: the signature fails, never manifest_invalid (nothing unauthenticated is interpreted)
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, UpdatePackageVerifier.ManifestName, tampered);
            Add(zip, UpdatePackageVerifier.SignatureName, UpdateSigningKeys.Sign(publisher.Key, publisher.Id, good).ToBytes());
        }
        ms.Position = 0;
        Assert.Equal("signature_invalid", Refusal(() => UpdatePackageVerifier.Verify(ms, InstalledTrust())));
    }

    [Fact]
    public void A_tampered_payload_byte_is_a_digest_mismatch()
    {
        var files = new (string, byte[])[] { ("payload/win-x64/api.bin", [.. PayloadA.Take(PayloadA.Length - 1), (byte)'X']), ("notes/release-notes.en.md", NotesEn) };
        var pkg = Package(ManifestObject(), files);   // manifest declares the ORIGINAL digest
        Assert.Equal("package_digest_mismatch", Refusal(() => UpdatePackageVerifier.Verify(pkg, InstalledTrust())));
    }

    [Fact]
    public void An_entry_longer_than_declared_a_missing_entry_and_an_unlisted_entry_are_each_refused()
    {
        var longer = new (string, byte[])[] { ("payload/win-x64/api.bin", [.. PayloadA, 1, 2, 3]), ("notes/release-notes.en.md", NotesEn) };
        Assert.Equal("package_digest_mismatch", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(), longer), InstalledTrust())));

        var missing = new (string, byte[])[] { ("payload/win-x64/api.bin", PayloadA) };
        Assert.Equal("package_entry_missing", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(), missing), InstalledTrust())));

        Assert.Equal("package_entry_unlisted", Refusal(() => UpdatePackageVerifier.Verify(Package(extra: z => Add(z, "payload/win-x64/extra.dll", [1])), InstalledTrust())));
    }

    [Fact]
    public void A_swapped_entry_is_refused()
    {
        var swapped = new (string, byte[])[] { ("payload/win-x64/api.bin", NotesEn), ("notes/release-notes.en.md", PayloadA) };
        Assert.Equal("package_digest_mismatch", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(), swapped), InstalledTrust())));
    }

    [Fact]
    public void A_missing_signature_a_wrong_key_an_unknown_key_and_the_backup_key_purpose_are_refused()
    {
        Assert.Equal("package_entry_missing", Refusal(() => UpdatePackageVerifier.Verify(Package(omitSignature: true), InstalledTrust())));

        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Equal("signature_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(signer: other), InstalledTrust())));

        var (otherId, otherKey, _) = UpdateSigningKeys.Generate();
        using (otherKey) Assert.Equal("signing_key_unknown", Refusal(() => UpdatePackageVerifier.Verify(Package(signer: otherKey, sigKeyId: otherId, manifest: ManifestObject(keyId: otherId)), InstalledTrust())));

        // an sk- (backup) key id is refused for packages, and cannot even enter the update trust
        Assert.Equal("signing_key_wrong_purpose", Refusal(() => UpdatePackageVerifier.Verify(Package(sigKeyId: "sk-0123456789abcdef"), InstalledTrust())));
        Assert.Equal("signing_key_wrong_purpose", Refusal(() => new UpdateTrust(1, [new TrustedUpdateKey("sk-0123456789abcdef", publisher.Pem, UpdateKeyStatus.Active)])));
    }

    [Fact]
    public void The_manifest_must_name_the_key_that_signed_it()
    {
        var (otherId, otherKey, otherPem) = UpdateSigningKeys.Generate();
        using (otherKey)
        {
            var trust = new UpdateTrust(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Active), new TrustedUpdateKey(otherId, otherPem, UpdateKeyStatus.Active)]);
            Assert.Equal("signing_key_mismatch", Refusal(() => UpdatePackageVerifier.Verify(Package(signer: otherKey, sigKeyId: otherId), trust)));
        }
    }

    [Fact]
    public void A_compromised_key_is_refused_and_a_retired_key_only_verifies_packages_created_before_its_retirement()
    {
        Assert.Equal("signing_key_compromised", Refusal(() => UpdatePackageVerifier.Verify(Package(), InstalledTrust(UpdateKeyStatus.Compromised))));
        Assert.Equal("signing_key_retired", Refusal(() => UpdatePackageVerifier.Verify(Package(), InstalledTrust(UpdateKeyStatus.Retired, Created.AddDays(-1)))));
        var retiredLater = Created.AddDays(1);   // the carried list must keep the retirement (a package may not revive the key)
        UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["trust"] = new { version = 2, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "retired", retiredUtc = retiredLater } } })),
            InstalledTrust(UpdateKeyStatus.Retired, retiredLater));
        Assert.Equal("trust_list_regression", Refusal(() => UpdatePackageVerifier.Verify(Package(), InstalledTrust(UpdateKeyStatus.Retired, retiredLater))));   // a package that revives it
    }

    [Fact]
    public void The_carried_trust_list_must_be_a_strict_one_way_successor_of_the_installed_one()
    {
        Assert.Equal("trust_list_regression", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(trustVersion: 1)), InstalledTrust(version: 1))));   // not strictly greater
        Assert.Equal("trust_list_regression", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(trustVersion: 2)), InstalledTrust(version: 5))));

        // a key removed
        var (oid, okey, opem) = UpdateSigningKeys.Generate();
        using (okey)
        {
            var two = new UpdateTrust(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Active), new TrustedUpdateKey(oid, opem, UpdateKeyStatus.Active)]);
            Assert.Equal("trust_list_regression", Refusal(() => UpdatePackageVerifier.Verify(Package(), two)));
        }

        // statuses only get stricter; a compromise mark is never cleared; a retirement never moves later
        var compromised = new UpdateTrust(2, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Compromised)]);
        var active = new UpdateTrust(3, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Active)]);
        Assert.Equal("trust_list_regression", Refusal(() => compromised.EnsureSuccessorIsNotRegression(active)));
        var retired1 = new UpdateTrust(2, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Retired, Created)]);
        var retired2 = new UpdateTrust(3, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Retired, Created.AddDays(9))]);
        Assert.Equal("trust_list_regression", Refusal(() => retired1.EnsureSuccessorIsNotRegression(retired2)));
        Assert.Equal("trust_list_regression", Refusal(() => retired1.EnsureSuccessorIsNotRegression(active)));
        InstalledTrust().EnsureSuccessorIsNotRegression(compromised);   // tightening is fine
    }

    [Fact]
    public void Zip_rules_refuse_duplicates_unsafe_paths_and_non_zip_input()
    {
        Assert.Equal("package_entry_duplicate", Refusal(() => UpdatePackageVerifier.Verify(Package(extra: z => Add(z, "PAYLOAD/win-x64/API.bin", PayloadA)), InstalledTrust())));
        Assert.Equal("package_path_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(extra: z => Add(z, "../evil.dll", [1])), InstalledTrust())));
        Assert.Equal("package_path_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(extra: z => Add(z, "/abs/evil.dll", [1])), InstalledTrust())));
        Assert.Equal("package_path_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(extra: z => Add(z, "C:/evil.dll", [1])), InstalledTrust())));
        Assert.Equal("package_malformed", Refusal(() => UpdatePackageVerifier.Verify(new MemoryStream(Encoding.UTF8.GetBytes("this is not a zip archive")), InstalledTrust())));
        Assert.Equal("package_missing", Refusal(() => UpdatePackageVerifier.VerifyFile(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N") + ".hup"), InstalledTrust())));
    }

    [Fact]
    public void A_highly_compressed_large_entry_is_refused_as_a_zip_bomb()
    {
        var bomb = new byte[8 * 1024 * 1024];   // zeros: compresses far beyond the fixed ratio
        var files = new (string, byte[])[] { ("payload/win-x64/api.bin", bomb) };
        Assert.Equal("package_too_large", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(files: files), files), InstalledTrust())));
    }

    [Fact]
    public void An_unknown_format_an_unknown_field_and_inconsistent_database_levels_are_refused()
    {
        Assert.Equal("manifest_format_unknown", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["formatVersion"] = 2)), InstalledTrust())));
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["surprise"] = 1)), InstalledTrust())));
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["product"] = "other")), InstalledTrust())));
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["version"] = "1.2")), InstalledTrust())));
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["database"] = new { systemLevel = 9, companyLevel = 2, migrations = new[] { new { database = "system", name = "s1", checksum = "aa" } } })), InstalledTrust())));
    }

    [Fact]
    public void Stated_compatibility_facts_are_checked_and_unstated_ones_are_reported_not_checked()
    {
        var ok = new UpdateEnvironment("1.1.0", "win-x64", 16, 1, 2, "1.1.0", 3);
        var r = UpdatePackageVerifier.Verify(Package(), InstalledTrust(), ok);
        Assert.Empty(r.ChecksSkipped);
        Assert.Contains("database_levels", r.ChecksPerformed);

        string Code(UpdateEnvironment e) => Refusal(() => UpdatePackageVerifier.Verify(Package(), InstalledTrust(), e));
        Assert.Equal("version_out_of_range", Code(ok with { InstalledVersion = "0.9.0" }));
        Assert.Equal("version_out_of_range", Code(ok with { InstalledVersion = "1.2.0" }));
        Assert.Equal("platform_unsupported", Code(ok with { Platform = "linux-x64" }));
        Assert.Equal("postgres_unsupported", Code(ok with { PostgresMajor = 14 }));
        Assert.Equal("database_level_downgrade", Code(ok with { SystemLevel = 2 }));
        Assert.Equal("database_level_downgrade", Code(ok with { CompanyLevel = 3 }));
        Assert.Equal("desktop_client_unsupported", Code(ok with { DesktopClientVersion = "0.9.0" }));
        Assert.Equal("api_compatibility_downgrade", Code(ok with { ApiCompatibilityLevel = 4 }));
        Assert.Equal("environment_invalid", Code(ok with { InstalledVersion = "banana" }));
    }

    [Fact]
    public void A_trust_file_parses_and_a_malformed_or_empty_one_is_refused()
    {
        var json = $$"""{"version":2,"keys":[{"keyId":"{{publisher.Id}}","publicKeyPem":{{JsonSerializer.Serialize(publisher.Pem)}},"status":"retired","retiredUtc":"2026-12-31T00:00:00Z"}]}""";
        var t = UpdateTrust.Parse(Encoding.UTF8.GetBytes(json));
        Assert.Equal(2, t.Version);
        Assert.Equal(UpdateKeyStatus.Retired, Assert.Single(t.Entries).Status);
        Assert.Equal("trust_list_invalid", Refusal(() => UpdateTrust.Parse(Encoding.UTF8.GetBytes("""{"version":1,"keys":[]}"""))));
        Assert.Equal("trust_list_invalid", Refusal(() => UpdateTrust.Parse(Encoding.UTF8.GetBytes("nope"))));
        Assert.Equal("trust_list_invalid", Refusal(() => new UpdateTrust(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Retired)])));   // retired without a date
        Assert.Equal("trust_list_invalid", Refusal(() => new UpdateTrust(1, [new TrustedUpdateKey("uk-0000000000000000", publisher.Pem, UpdateKeyStatus.Active)])));   // id not derived from the key
    }

    [Fact]
    public void The_verifier_has_no_apply_path_it_never_writes_anything_next_to_the_package()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hasm-upd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "hasm-update-1.2.0.hup");
            File.WriteAllBytes(path, Package().ToArray());
            var before = Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories);
            UpdatePackageVerifier.VerifyFile(path, InstalledTrust());
            Assert.Equal(before, Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- review of PR 694: H1, M1 to M3, L1 to L4 ------------------------------------------------

    /// <summary>Patches the central-directory header of the entry called <paramref name="name"/> in a built package.</summary>
    private static MemoryStream Patched(MemoryStream built, string name, Action<byte[], int> patch)
    {
        var bytes = built.ToArray();
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var found = false;
        for (var i = 0; i + 46 <= bytes.Length; i++)
        {
            if (BitConverter.ToUInt32(bytes, i) != 0x02014b50) continue;
            var nl = BitConverter.ToUInt16(bytes, i + 28);
            if (nl == nameBytes.Length && bytes.AsSpan(i + 46, nl).SequenceEqual(nameBytes)) { patch(bytes, i); found = true; break; }
        }
        Assert.True(found);
        return new MemoryStream(bytes);
    }

    private object TrustWithStatus(object status) => new { version = 2, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status } } };

    [Fact]
    public void H1_integer_and_undefined_key_statuses_are_refused_everywhere()
    {
        // a carried list may not turn an installed compromised key into status 5 (or 0), numerically or as a numeric string
        var (oid, okey, opem) = UpdateSigningKeys.Generate();
        using (okey)
        {
            var installed = new UpdateTrust(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Active), new TrustedUpdateKey(oid, opem, UpdateKeyStatus.Compromised)]);
            foreach (var status in new object[] { 5, 0, 2, "5", "bogus" })
                Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["trust"] = new { version = 2, keys = new object[] {
                    new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" }, new { keyId = oid, publicKeyPem = opem, status } } })), installed)));
        }
        // the programmatic installed list refuses an undefined enum value, so it can never be treated as active
        Assert.Equal("trust_list_invalid", Refusal(() => new UpdateTrust(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, (UpdateKeyStatus)5)])));
        // an operator trust file with a numeric or unknown status is refused
        foreach (var status in new[] { "7", "\"7\"", "\"bogus\"", "1" })
            Assert.Equal("trust_list_invalid", Refusal(() => UpdateTrust.Parse(Encoding.UTF8.GetBytes($$"""{"version":1,"keys":[{"keyId":"{{publisher.Id}}","publicKeyPem":{{JsonSerializer.Serialize(publisher.Pem)}},"status":{{status}},"retiredUtc":"2026-12-31T00:00:00Z"}]}"""))));
    }

    [Fact]
    public void M1_symbolic_link_entries_are_refused()
    {
        var unix = Patched(Package(), "payload/win-x64/api.bin", (b, i) => { b[i + 5] = 3; BitConverter.GetBytes(0xA1FFu << 16).CopyTo(b, i + 38); });
        Assert.Equal("package_entry_symlink", Refusal(() => UpdatePackageVerifier.Verify(unix, InstalledTrust())));
        var dos = Patched(Package(), "payload/win-x64/api.bin", (b, i) => { b[i + 5] = 0; BitConverter.GetBytes(0x400u).CopyTo(b, i + 38); });
        Assert.Equal("package_entry_symlink", Refusal(() => UpdatePackageVerifier.Verify(dos, InstalledTrust())));
        UpdatePackageVerifier.Verify(Patched(Package(), "payload/win-x64/api.bin", (b, i) => { b[i + 5] = 3; BitConverter.GetBytes(0x81A4u << 16).CopyTo(b, i + 38); }), InstalledTrust());   // a regular file is fine
    }

    [Fact]
    public void M2_encrypted_entries_and_other_compression_methods_are_refused_by_the_header_parse()
    {
        Assert.Equal("package_entry_unsupported", Refusal(() => UpdatePackageVerifier.Verify(Patched(Package(), "payload/win-x64/api.bin", (b, i) => b[i + 8] |= 1), InstalledTrust())));
        Assert.Equal("package_entry_unsupported", Refusal(() => UpdatePackageVerifier.Verify(Patched(Package(), "payload/win-x64/api.bin", (b, i) => b[i + 8] |= 0x40), InstalledTrust())));
        Assert.Equal("package_entry_unsupported", Refusal(() => UpdatePackageVerifier.Verify(Patched(Package(), "payload/win-x64/api.bin", (b, i) => b[i + 10] = 9), InstalledTrust())));   // Deflate64
        Assert.Equal("package_entry_unsupported", Refusal(() => UpdatePackageVerifier.Verify(Patched(Package(), "payload/win-x64/api.bin", (b, i) => b[i + 10] = 12), InstalledTrust())));  // bzip2
        UpdatePackageVerifier.Verify(Package(), InstalledTrust());   // stored/deflate packages still verify
    }

    [Fact]
    public void M3_directory_markers_obey_the_path_rule()
    {
        foreach (var name in new[] { "../../evil/", "/abs/", "C:/x/", "a/../b/" })
            Assert.Equal("package_path_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(extra: z => z.CreateEntry(name)), InstalledTrust())));
        UpdatePackageVerifier.Verify(Package(extra: z => z.CreateEntry("payload/")), InstalledTrust());   // a harmless marker is still allowed
    }

    [Fact]
    public void L1_null_array_elements_give_stable_codes()
    {
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["entries"] = new object?[] { null })), InstalledTrust())));
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["platforms"] = new string?[] { null })), InstalledTrust())));
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["trust"] = new { version = 2, keys = new object?[] { null } })), InstalledTrust())));
        Assert.Equal("manifest_invalid", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["database"] = new { systemLevel = 0, companyLevel = 0, migrations = new object?[] { null } })), InstalledTrust())));
        Assert.Equal("trust_list_invalid", Refusal(() => UpdateTrust.Parse(Encoding.UTF8.GetBytes("""{"version":1,"keys":[null]}"""))));
    }

    [Fact]
    public void L2_a_package_may_not_revoke_its_own_signer()
    {
        Assert.Equal("signing_key_revoked_by_own_list", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["trust"] = TrustWithStatus("compromised"))), InstalledTrust())));
        Assert.Equal("signing_key_revoked_by_own_list", Refusal(() => UpdatePackageVerifier.Verify(Package(ManifestObject(m => m["trust"] = new { version = 2, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "retired", retiredUtc = Created.AddDays(-1) } } })), InstalledTrust())));
    }

    [Fact]
    public void L3_an_oversized_central_directory_entry_count_is_refused()
    {
        var bytes = Package().ToArray();
        var eocd = bytes.Length - 22;
        Assert.Equal(0x06054b50u, BitConverter.ToUInt32(bytes, eocd));
        BitConverter.GetBytes((ushort)(CentralDirectoryCap + 1)).CopyTo(bytes, eocd + 8);
        BitConverter.GetBytes((ushort)(CentralDirectoryCap + 1)).CopyTo(bytes, eocd + 10);
        Assert.Equal("package_too_many_entries", Refusal(() => UpdatePackageVerifier.Verify(new MemoryStream(bytes), InstalledTrust())));
    }

    private const int CentralDirectoryCap = 10000;

    [Fact]
    public void L4_duplicate_keys_and_unknown_members_are_refused_in_the_trust_file_and_the_signature_document()
    {
        var pem = JsonSerializer.Serialize(publisher.Pem);
        Assert.Equal("trust_list_invalid", Refusal(() => UpdateTrust.Parse(Encoding.UTF8.GetBytes($$"""{"version":1,"version":9,"keys":[{"keyId":"{{publisher.Id}}","publicKeyPem":{{pem}},"status":"active"}]}"""))));
        Assert.Equal("trust_list_invalid", Refusal(() => UpdateTrust.Parse(Encoding.UTF8.GetBytes($$"""{"version":1,"extra":true,"keys":[{"keyId":"{{publisher.Id}}","publicKeyPem":{{pem}},"status":"active"}]}"""))));
        Assert.Equal("trust_list_invalid", Refusal(() => UpdateTrust.Parse(Encoding.UTF8.GetBytes($$"""{"version":1,"keys":[{"keyId":"{{publisher.Id}}","publicKeyPem":{{pem}},"status":"active","note":"x"}]}"""))));
        var good = UpdateSigningKeys.Sign(publisher.Key, publisher.Id, [1]);
        Assert.NotNull(UpdateSignature.Parse(good.ToBytes()));
        Assert.Null(UpdateSignature.Parse(Encoding.UTF8.GetBytes($$"""{"version":1,"keyId":"{{publisher.Id}}","signature":"{{good.Signature}}","extra":1}""")));
        Assert.Null(UpdateSignature.Parse(Encoding.UTF8.GetBytes($$"""{"version":1,"keyId":"{{publisher.Id}}","keyId":"sk-0123456789abcdef","signature":"{{good.Signature}}"}""")));
    }

    // ---- round 2 of the review of PR 694: N1 to N3 ------------------------------------------------

    /// <summary>
    /// The crafted archive of N1: the classic end record (disk fields set to 0xFFFF, counts and offsets valid) describes a CLEAN central directory A, while a ZIP64 locator and end record
    /// make the .NET reader use a second directory B whose payload entry carries a symlink mode.
    /// </summary>
    private MemoryStream TwoDirectoryArchive(bool diskSentinel, bool includeLocator)
    {
        var bytes = Package().ToArray();
        var eocd = bytes.Length - 22;
        var cdOffset = BitConverter.ToUInt32(bytes, eocd + 16);
        var cdSize = BitConverter.ToUInt32(bytes, eocd + 12);
        var count = BitConverter.ToUInt16(bytes, eocd + 10);
        var cdA = bytes.AsSpan((int)cdOffset, (int)cdSize).ToArray();
        var cdB = (byte[])cdA.Clone();
        var payloadName = Encoding.UTF8.GetBytes("payload/win-x64/api.bin");
        for (var i = 0; i + 46 <= cdB.Length; i++)
        {
            if (BitConverter.ToUInt32(cdB, i) != 0x02014b50) continue;
            var nl = BitConverter.ToUInt16(cdB, i + 28);
            if (cdB.AsSpan(i + 46, nl).SequenceEqual(payloadName)) { cdB[i + 5] = 3; BitConverter.GetBytes(0xA1FFu << 16).CopyTo(cdB, i + 38); }
        }
        using var ms = new MemoryStream();
        ms.Write(bytes, 0, (int)cdOffset + (int)cdSize);   // data + directory A
        var offsetB = ms.Position;
        ms.Write(cdB);
        var zip64Offset = ms.Position;
        var z = new byte[56];
        BitConverter.GetBytes(0x06064b50u).CopyTo(z, 0); BitConverter.GetBytes(44UL).CopyTo(z, 4); BitConverter.GetBytes((ushort)45).CopyTo(z, 12); BitConverter.GetBytes((ushort)45).CopyTo(z, 14);
        BitConverter.GetBytes((ulong)count).CopyTo(z, 24); BitConverter.GetBytes((ulong)count).CopyTo(z, 32); BitConverter.GetBytes((ulong)cdB.Length).CopyTo(z, 40); BitConverter.GetBytes((ulong)offsetB).CopyTo(z, 48);
        ms.Write(z);
        if (includeLocator)
        {
            var l = new byte[20];
            BitConverter.GetBytes(0x07064b50u).CopyTo(l, 0); BitConverter.GetBytes((ulong)zip64Offset).CopyTo(l, 8); BitConverter.GetBytes(1u).CopyTo(l, 16);
            ms.Write(l);
        }
        var end = new byte[22];
        BitConverter.GetBytes(0x06054b50u).CopyTo(end, 0);
        BitConverter.GetBytes((ushort)(diskSentinel ? 0xFFFF : 0)).CopyTo(end, 4); BitConverter.GetBytes((ushort)(diskSentinel ? 0xFFFF : 0)).CopyTo(end, 6);
        BitConverter.GetBytes(count).CopyTo(end, 8); BitConverter.GetBytes(count).CopyTo(end, 10);
        BitConverter.GetBytes(cdSize).CopyTo(end, 12); BitConverter.GetBytes(cdOffset).CopyTo(end, 16);
        ms.Write(end);
        return new MemoryStream(ms.ToArray());
    }

    [Fact]
    public void N1_a_second_zip64_central_directory_with_a_symlink_is_not_accepted()
    {
        var crafted = TwoDirectoryArchive(diskSentinel: true, includeLocator: true);
        var code = Refusal(() => UpdatePackageVerifier.Verify(crafted, InstalledTrust()));
        Assert.True(code is "package_zip64_unsupported" or "package_malformed" or "package_entry_symlink", code);
        // the plain archive without the second directory still verifies
        UpdatePackageVerifier.Verify(Package(), InstalledTrust());
    }

    [Fact]
    public void N1_premise_the_dotnet_reader_really_follows_the_zip64_record_to_the_second_directory()
    {
        var crafted = TwoDirectoryArchive(diskSentinel: true, includeLocator: true).ToArray();
        using var ms = new MemoryStream(crafted);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var entry = zip.Entries.Single(e => e.FullName == "payload/win-x64/api.bin");
        Assert.Equal(0xA1FF, (entry.ExternalAttributes >> 16) & 0xFFFF);   // .NET really reads directory B: the premise of N1
    }

    [Fact]
    public void N1_disk_number_fields_and_a_zip64_locator_are_refused_on_their_own()
    {
        Assert.Equal("package_zip64_unsupported", Refusal(() => UpdatePackageVerifier.Verify(TwoDirectoryArchive(diskSentinel: true, includeLocator: false), InstalledTrust())));
        Assert.Equal("package_zip64_unsupported", Refusal(() => UpdatePackageVerifier.Verify(TwoDirectoryArchive(diskSentinel: false, includeLocator: true), InstalledTrust())));
    }

    [Fact]
    public void N3_symlink_modes_are_detected_for_every_host_type()
    {
        foreach (var host in new byte[] { 0, 3, 10, 11, 19, 7 })
            Assert.Equal("package_entry_symlink", Refusal(() => UpdatePackageVerifier.Verify(Patched(Package(), "payload/win-x64/api.bin", (b, i) => { b[i + 5] = host; BitConverter.GetBytes(0xA1FFu << 16).CopyTo(b, i + 38); }), InstalledTrust())));
        foreach (var host in new byte[] { 0, 3, 10, 11, 19 })
            Assert.Equal("package_entry_symlink", Refusal(() => UpdatePackageVerifier.Verify(Patched(Package(), "payload/win-x64/api.bin", (b, i) => { b[i + 5] = host; BitConverter.GetBytes(0x400u).CopyTo(b, i + 38); }), InstalledTrust())));
    }

    [Fact]
    public void N2_a_lazily_thrown_reader_failure_is_a_stable_code()
    {
        // a central-directory record whose compressed size no longer matches what the reader sees must be package_malformed, never an unhandled exception
        var bytes = Package().ToArray();
        for (var i = 0; i + 46 <= bytes.Length; i++)
            if (BitConverter.ToUInt32(bytes, i) == 0x02014b50) { bytes[i + 31] = 0xFF; break; }   // extra-field length high byte: the directory no longer parses
        var code = Refusal(() => UpdatePackageVerifier.Verify(new MemoryStream(bytes), InstalledTrust()));
        Assert.Equal("package_malformed", code);
    }

    /// <summary>
    /// An end record hidden in the comment of the real one: the independent parser requires the comment length to match and uses the real record (clean directory A), while the .NET
    /// reader finds the hidden record first and reads directory B, whose payload entry carries a symlink mode. Only the cross-check catches this (the disk and locator rules do not apply).
    /// </summary>
    [Fact]
    public void N1_a_hidden_second_end_record_is_caught_by_the_cross_check()
    {
        var bytes = Package().ToArray();
        var eocd = bytes.Length - 22;
        var cdOffset = BitConverter.ToUInt32(bytes, eocd + 16);
        var cdSize = BitConverter.ToUInt32(bytes, eocd + 12);
        var count = BitConverter.ToUInt16(bytes, eocd + 10);
        var cdB = bytes.AsSpan((int)cdOffset, (int)cdSize).ToArray();
        var payloadName = Encoding.UTF8.GetBytes("payload/win-x64/api.bin");
        for (var i = 0; i + 46 <= cdB.Length; i++)
            if (BitConverter.ToUInt32(cdB, i) == 0x02014b50 && cdB.AsSpan(i + 46, BitConverter.ToUInt16(cdB, i + 28)).SequenceEqual(payloadName)) { cdB[i + 5] = 3; BitConverter.GetBytes(0xA1FFu << 16).CopyTo(cdB, i + 38); }
        using var ms = new MemoryStream();
        ms.Write(bytes, 0, (int)cdOffset + (int)cdSize);   // data + directory A
        var offsetB = (uint)ms.Position;
        ms.Write(cdB);
        byte[] End(uint size, uint offset, ushort commentLength)
        {
            var e = new byte[22];
            BitConverter.GetBytes(0x06054b50u).CopyTo(e, 0); BitConverter.GetBytes(count).CopyTo(e, 8); BitConverter.GetBytes(count).CopyTo(e, 10);
            BitConverter.GetBytes(size).CopyTo(e, 12); BitConverter.GetBytes(offset).CopyTo(e, 16); BitConverter.GetBytes(commentLength).CopyTo(e, 20);
            return e;
        }
        var hidden = End((uint)cdB.Length, offsetB, 0);
        ms.Write(End(cdSize, cdOffset, (ushort)(hidden.Length + 3)));   // the real record, with a comment that contains the hidden record plus 3 bytes
        ms.Write(hidden);
        ms.Write([1, 2, 3]);
        var crafted = ms.ToArray();
        using (var probe = new ZipArchive(new MemoryStream(crafted), ZipArchiveMode.Read))
            Assert.Equal(0xA1FF, (probe.Entries.Single(e => e.FullName == "payload/win-x64/api.bin").ExternalAttributes >> 16) & 0xFFFF);   // premise: .NET reads directory B
        Assert.Equal("package_malformed", Refusal(() => UpdatePackageVerifier.Verify(new MemoryStream(crafted), InstalledTrust())));
    }
}
