using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Owner security direction (Phase 3.12 remainder): quarantined content is isolated from normal handling. Files refused at upload live in <c>_quarantine/</c> and are never a backup, restore or verification
/// storage name (the backup set is row-driven and accepts only <c>&lt;32 hex&gt;.att</c> names), and their retained bytes are counted by the file store so the quota can include them.
/// </summary>
public sealed class QuarantineIsolationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-qi-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    [Theory]
    [InlineData("20261201101010-0123456789abcdef0123456789abcdef.quarantine")]
    [InlineData("_quarantine/0123456789abcdef0123456789abcdef.att")]
    [InlineData("../_quarantine/0123456789abcdef0123456789abcdef.att")]
    [InlineData("_quarantine")]
    public void A_quarantine_file_or_path_is_never_a_backup_storage_name(string name) => Assert.False(BackupSet.IsStorageName(name));

    [Fact]
    public void The_file_store_counts_only_the_retained_quarantine_files_of_that_company()
    {
        var options = new AttachmentOptions { StorageDirectory = root };
        var store = new AttachmentFileStore(options, new EncryptionOptions { AllowInsecureFilePermissions = true });
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Equal(0, store.QuarantineBytes(a));                                         // nothing held yet
        store.Quarantine(a, Guid.NewGuid(), DateTime.UtcNow, new byte[10]);
        store.Quarantine(a, Guid.NewGuid(), DateTime.UtcNow, new byte[32]);
        store.Quarantine(b, Guid.NewGuid(), DateTime.UtcNow, new byte[100]);
        Assert.Equal(42, store.QuarantineBytes(a));
        Assert.Equal(100, store.QuarantineBytes(b));
        Assert.Equal(0, new AttachmentFileStore(new AttachmentOptions(), new EncryptionOptions()).QuarantineBytes(a));   // storage not configured
    }
}
