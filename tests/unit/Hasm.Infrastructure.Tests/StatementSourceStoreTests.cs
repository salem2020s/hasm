using System.Reflection;
using System.Security.Cryptography;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Source;
using Hasm.Infrastructure.Security;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class StatementSourceStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-ss-" + Guid.NewGuid().ToString("N"));
    private readonly InMemoryKekRing ring = new("k1", RandomNumberGenerator.GetBytes(32));
    private readonly Guid companyA = Guid.NewGuid(), companyB = Guid.NewGuid();

    public StatementSourceStoreTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private EncryptedStatementSourceStore Store() => new(root, new EnvelopeEncryptor(ring), new EncryptionOptions { AllowInsecureFilePermissions = true });
    private static byte[] Bytes(string text = "date,amount\n2026-01-01,10.00\n") => System.Text.Encoding.UTF8.GetBytes(text);
    private static string Hash(byte[] b) => BankReconciliationService.FileHash(b);
    private string FileOf(Guid company, byte[] b) => Path.Combine(root, company.ToString("N"), EncryptedStatementSourceStore.FileNameOf(Hash(b)));

    [Fact]
    public async Task A_retained_original_round_trips_with_format_parser_version_and_a_recomputed_hash()
    {
        var s = Store(); var b = Bytes();
        Assert.Equal(Hash(b), await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default));
        var r = await s.RetrieveAsync(companyA, Hash(b), default);
        Assert.Equal(b, r.Bytes); Assert.Equal(SourceFormats.Csv, r.SourceFormat); Assert.Equal("canonical-csv-1", r.ParserVersion); Assert.Equal("k1", r.KeyId);
        Assert.Equal(StatementSourceStatus.Ok, (await s.VerifyAsync(companyA, Hash(b), default)).Status);
    }

    [Fact]
    public async Task The_file_on_disk_is_ciphertext_only_and_contains_no_plaintext()
    {
        var s = Store(); var b = Bytes("secret-iban-DE89370400440532013000\n");
        await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Mt940, "mt940-1", default);
        foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var content = File.ReadAllBytes(f);
            Assert.False(content.AsSpan().IndexOf(b.AsSpan(0, 12)) >= 0, "plaintext found on disk");
            Assert.False(f.EndsWith(".tmp", StringComparison.Ordinal) || f.Contains(".tmp-", StringComparison.Ordinal), "a temp file was left");
        }
        Assert.Single(Directory.EnumerateFiles(root, "*.enc", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_caller_hash_that_does_not_match_the_bytes_is_refused_and_nothing_is_written()
    {
        var s = Store(); var b = Bytes();
        var ex = await Assert.ThrowsAsync<StatementSourceException>(() => s.RetainAsync(companyA, Hash(Bytes("other")), b, SourceFormats.Csv, "canonical-csv-1", default));
        Assert.Equal("source_hash_mismatch", ex.Code);
        Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("company")] [InlineData("hash")] [InlineData("empty")] [InlineData("format")] [InlineData("version")]
    public async Task Invalid_inputs_are_refused_with_stable_codes(string what)
    {
        var s = Store(); var b = Bytes();
        var (code, task) = what switch
        {
            "company" => ("source_company_invalid", s.RetainAsync(Guid.Empty, Hash(b), b, 1, "v1", default)),
            "hash" => ("source_hash_invalid", s.RetainAsync(companyA, "ABC", b, 1, "v1", default)),
            "empty" => ("source_size_invalid", s.RetainAsync(companyA, Hash([]), [], 1, "v1", default)),
            "format" => ("source_format_invalid", s.RetainAsync(companyA, Hash(b), b, 9, "v1", default)),
            _ => ("source_parser_version_invalid", s.RetainAsync(companyA, Hash(b), b, 1, "bad version/../", default)),
        };
        Assert.Equal(code, (await Assert.ThrowsAsync<StatementSourceException>(() => task)).Code);
    }

    [Fact]
    public async Task Retaining_the_same_original_again_is_idempotent_and_a_conflicting_one_never_overwrites()
    {
        var s = Store(); var b = Bytes();
        await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default);
        var before = File.ReadAllBytes(FileOf(companyA, b));
        Assert.Equal(Hash(b), await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default));
        Assert.Equal(before, File.ReadAllBytes(FileOf(companyA, b)));                       // untouched
        var ex = await Assert.ThrowsAsync<StatementSourceException>(() => s.RetainAsync(companyA, Hash(b), b, SourceFormats.Mt940, "mt940-1", default));   // same hash, different claim
        Assert.Equal("source_conflict", ex.Code);
        Assert.Equal(before, File.ReadAllBytes(FileOf(companyA, b)));
    }

    [Fact]
    public async Task A_tampered_file_is_detected_on_retrieval_and_verification_and_not_overwritten_by_a_new_retain()
    {
        var s = Store(); var b = Bytes();
        await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default);
        var path = FileOf(companyA, b);
        var content = File.ReadAllBytes(path); content[^20] ^= 0x01; File.WriteAllBytes(path, content);
        Assert.Equal("source_tampered", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyA, Hash(b), default))).Code);
        Assert.Equal(StatementSourceStatus.Tampered, (await s.VerifyAsync(companyA, Hash(b), default)).Status);
        Assert.Equal("source_tampered", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default))).Code);
        Assert.Equal(content, File.ReadAllBytes(path));                                       // the damaged evidence is kept as found
    }

    [Fact]
    public async Task A_file_copied_into_another_company_folder_fails_authentication_and_other_companies_see_nothing()
    {
        var s = Store(); var b = Bytes();
        await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default);
        Assert.Equal("source_not_found", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyB, Hash(b), default))).Code);
        Assert.Equal(StatementSourceStatus.Missing, (await s.VerifyAsync(companyB, Hash(b), default)).Status);
        Directory.CreateDirectory(Path.Combine(root, companyB.ToString("N")));
        File.Copy(FileOf(companyA, b), FileOf(companyB, b));
        Assert.Equal("source_tampered", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyB, Hash(b), default))).Code);
        // the same original retained for B is a separate, valid file
        File.Delete(FileOf(companyB, b));
        await s.RetainAsync(companyB, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default);
        Assert.Equal(b, (await s.RetrieveAsync(companyB, Hash(b), default)).Bytes);
    }

    [Fact]
    public async Task A_renamed_file_under_another_hash_fails_authentication()
    {
        var s = Store(); var b1 = Bytes("one\n"); var b2 = Bytes("two\n");
        await s.RetainAsync(companyA, Hash(b1), b1, SourceFormats.Csv, "canonical-csv-1", default);
        File.Copy(FileOf(companyA, b1), FileOf(companyA, b2));
        Assert.Equal("source_tampered", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyA, Hash(b2), default))).Code);
    }

    [Fact]
    public async Task Key_rotation_keeps_old_files_readable_and_a_missing_key_is_reported_as_key_unavailable_not_tampering()
    {
        var s = Store(); var b = Bytes();
        await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default);
        ring.Add("k2", RandomNumberGenerator.GetBytes(32)); ring.Activate("k2");
        var b2 = Bytes("later\n");
        await s.RetainAsync(companyA, Hash(b2), b2, SourceFormats.Camt053, "camt053-1", default);
        Assert.Equal("k1", (await s.RetrieveAsync(companyA, Hash(b), default)).KeyId);       // retired key still opens its file
        Assert.Equal("k2", (await s.RetrieveAsync(companyA, Hash(b2), default)).KeyId);
        Assert.True(ring.Remove("k1"));
        var v = await s.VerifyAsync(companyA, Hash(b), default);
        Assert.Equal(StatementSourceStatus.KeyUnavailable, v.Status);
        Assert.Equal("source_key_unavailable", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyA, Hash(b), default))).Code);
        Assert.Equal(StatementSourceStatus.Ok, (await s.VerifyAsync(companyA, Hash(b2), default)).Status);
    }

    [Fact]
    public void A_non_absolute_or_traversing_root_is_refused()
    {
        var enc = new EnvelopeEncryptor(ring); var o = new EncryptionOptions { AllowInsecureFilePermissions = true };
        Assert.Equal("source_storage_not_configured", Assert.Throws<StatementSourceException>(() => new EncryptedStatementSourceStore("relative/dir", enc, o)).Code);
        Assert.Equal("source_storage_not_configured", Assert.Throws<StatementSourceException>(() => new EncryptedStatementSourceStore(Path.Combine(root, "..", "x"), enc, o)).Code);
        Assert.Equal("source_storage_not_configured", Assert.Throws<StatementSourceException>(() => new EncryptedStatementSourceStore("", enc, o)).Code);
    }

    [Fact]
    public async Task A_hash_cannot_address_a_path_outside_the_company_folder()
    {
        var s = Store();
        foreach (var bad in new[] { "../../etc/passwd", new string('a', 63) + "/", "..\\..\\x", new string('A', 64), "" })
            Assert.Equal("source_hash_invalid", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyA, bad, default))).Code);
        Assert.Matches("^[0-9a-f]{32}\\.enc$", EncryptedStatementSourceStore.FileNameOf(new string('a', 64)));
    }

    [Fact]
    public async Task A_company_folder_that_is_a_symbolic_link_is_refused_for_store_and_retrieval()
    {
        var elsewhere = Path.Combine(Path.GetTempPath(), "hasm-ss-target-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(elsewhere);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(root, companyA.ToString("N")), elsewhere);
            var s = Store(); var b = Bytes();
            Assert.Equal("source_path_unsafe", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default))).Code);
            Assert.Equal("source_path_unsafe", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyA, Hash(b), default))).Code);
            Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));                       // nothing written through the link
        }
        finally { try { Directory.Delete(elsewhere, true); } catch (IOException) { } }
    }

    [Fact]
    public async Task A_stored_file_replaced_by_a_symbolic_link_is_refused()
    {
        var s = Store(); var b = Bytes();
        await s.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default);
        var path = FileOf(companyA, b); var copy = path + ".copy";
        File.Move(path, copy); File.CreateSymbolicLink(path, copy);
        Assert.Equal("source_path_unsafe", (await Assert.ThrowsAsync<StatementSourceException>(() => s.RetrieveAsync(companyA, Hash(b), default))).Code);
    }

    [Fact]
    public void The_store_family_has_no_deletion_replacement_or_purge_member()
    {
        var banned = new[] { "Delete", "Remove", "Purge", "Replace", "Overwrite", "Truncate", "Expire", "Rewrap" };
        foreach (var t in typeof(EncryptedStatementSourceStore).Assembly.GetTypes().Where(t => t.Namespace == "Hasm.Infrastructure.BankReconciliation.Source"))
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                Assert.DoesNotContain(banned, b => m.Name.Contains(b, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(IStatementSourceStore).GetMethods(), m => banned.Any(b => m.Name.Contains(b, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Cancellation_before_any_work_writes_nothing()
    {
        var s = Store(); var b = Bytes(); using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.RetainAsync(companyA, Hash(b), b, 1, "v1", cts.Token));
        Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_file_whose_content_hash_differs_after_decryption_is_tampered_even_when_the_envelope_authenticates()
    {
        // LB-2 L-2 (mutant M8): the envelope is valid for the right context, but the framed bytes are not the original of that hash; only the hash recompute after decryption catches it
        var b = Bytes(); var other = Bytes("date,amount\n2026-02-02,99.00\n");
        var h = Hash(b);
        var frame = new List<byte>(System.Text.Encoding.ASCII.GetBytes("HSS1")) { (byte)SourceFormats.Csv, (byte)"canonical-csv-1".Length };
        frame.AddRange(System.Text.Encoding.ASCII.GetBytes("canonical-csv-1")); frame.AddRange(other);
        var envelope = new EnvelopeEncryptor(ring).Encrypt([.. frame], $"stmt-source|{companyA:N}|{h}|{SourceFormats.Csv}");
        Directory.CreateDirectory(Path.Combine(root, companyA.ToString("N")));
        File.WriteAllBytes(FileOf(companyA, b), envelope);
        Assert.Equal("source_tampered", (await Assert.ThrowsAsync<StatementSourceException>(() => Store().RetrieveAsync(companyA, h, default))).Code);
        Assert.Equal(StatementSourceStatus.Tampered, (await Store().VerifyAsync(companyA, h, default)).Status);
    }

    [Fact]
    public async Task A_directory_writable_by_others_is_a_stable_code_without_a_path_and_verify_still_returns_a_verdict()
    {
        // LB-2 L-1: AuditUnavailableException of the permission check must not escape (no path, no "checkpoint directory" text)
        if (OperatingSystem.IsWindows()) return;   // POSIX mode bits only; the Windows ACL check is not exercised here
        var dir = Path.Combine(root, companyA.ToString("N"));
        Directory.CreateDirectory(dir);
        File.SetUnixFileMode(dir, (UnixFileMode)0x1FF);   // 0777
        var strict = new EncryptedStatementSourceStore(root, new EnvelopeEncryptor(ring), new EncryptionOptions());
        var b = Bytes();
        var ex = await Assert.ThrowsAsync<StatementSourceException>(() => strict.RetainAsync(companyA, Hash(b), b, SourceFormats.Csv, "canonical-csv-1", default));
        Assert.Equal("source_path_unsafe", ex.Code);
        Assert.DoesNotContain(root, ex.Message); Assert.DoesNotContain("checkpoint", ex.Message, StringComparison.OrdinalIgnoreCase);
        var v = await strict.VerifyAsync(companyA, Hash(b), default);   // never throws: the damage is the verdict
        Assert.Equal(StatementSourceStatus.Unreadable, v.Status);
        Assert.Equal("source_path_unsafe", (await Assert.ThrowsAsync<StatementSourceException>(() => strict.RetrieveAsync(companyA, Hash(b), default))).Code);
    }
}
