using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.Security;
using Microsoft.Extensions.Configuration;

namespace Hasm.Infrastructure.Tests;

// Security audit 5.2 SA-12: the storage root and the company folder must not be symbolic links or junctions.
public class AttachmentStorageLinkTests : IDisposable
{
    private readonly string _work = Path.Combine(Path.GetTempPath(), "hasm-link-" + Guid.NewGuid().ToString("N"));
    public AttachmentStorageLinkTests() => Directory.CreateDirectory(_work);
    public void Dispose() { try { Directory.Delete(_work, true); } catch (IOException) { } }

    private static AttachmentFileStore Store(string root) =>
        new(AttachmentOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Hasm:Attachments:StorageDirectory"] = root }).Build()),
            new EncryptionOptions { AllowInsecureFilePermissions = true });

    [Fact]
    public void A_real_folder_still_works()
    {
        var root = Path.Combine(_work, "store");
        var s = Store(root);
        var id = Guid.NewGuid(); var name = AttachmentFileStore.NewName();
        s.Create(id, name, [1, 2, 3]);
        Assert.Equal(new byte[] { 1, 2, 3 }, s.Read(id, name));
    }

    [Fact]
    public void A_symlinked_root_is_refused_and_nothing_is_written_through_it()
    {
        var target = Directory.CreateDirectory(Path.Combine(_work, "elsewhere")).FullName;
        var root = Path.Combine(_work, "store");
        Directory.CreateSymbolicLink(root, target);
        var ex = Assert.Throws<EncryptionUnavailableException>(() => Store(root).Create(Guid.NewGuid(), AttachmentFileStore.NewName(), [1]));
        Assert.Equal("attachment_storage_link_refused", ex.Code);
        Assert.Empty(Directory.GetFileSystemEntries(target, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_symlinked_company_folder_is_refused_for_write_and_for_the_read_only_scan()
    {
        var target = Directory.CreateDirectory(Path.Combine(_work, "elsewhere")).FullName;
        var root = Directory.CreateDirectory(Path.Combine(_work, "store")).FullName;
        var id = Guid.NewGuid();
        Directory.CreateSymbolicLink(Path.Combine(root, id.ToString("N")), target);
        var s = Store(root);
        var ex = Assert.Throws<EncryptionUnavailableException>(() => s.Create(id, AttachmentFileStore.NewName(), [1]));
        Assert.Equal("attachment_storage_link_refused", ex.Code);
        Assert.Throws<EncryptionUnavailableException>(() => s.ReadWithoutCreating(id, AttachmentFileStore.NewName()));
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }
}
