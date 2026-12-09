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
}
