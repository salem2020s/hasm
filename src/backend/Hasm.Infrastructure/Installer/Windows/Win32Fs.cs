using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Production file seam over kernel32. Every open uses FILE_FLAG_OPEN_REPARSE_POINT (a link is opened itself, never followed) and FILE_FLAG_BACKUP_SEMANTICS (directories can be opened); facts, final path and deletion are all taken from the OPEN
/// handle, so there is no check-then-use gap between a probe and the operation. Exercised only by the Windows-guarded test; NOT VERIFIED on other hosts, and on Windows only to the extent that test ran.
/// </summary>
public sealed class Win32Fs : IWinFs
{
    private const uint ReadControl = 0x00020000, WriteDac = 0x00040000, WriteOwner = 0x00080000;
    private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, Delete = 0x00010000, ReadAttributes = 0x80;
    private const uint FileFlagBackupSemantics = 0x02000000, FileFlagOpenReparsePoint = 0x00200000;
    private const uint ShareAll = 7, CreateNewDisposition = 1, OpenExistingDisposition = 3;
    internal const uint FileAttributeDirectory = 0x10, FileAttributeReparsePoint = 0x400;

    public (WinStatus Status, IWinFileHandle? Handle) Open(string path, WinAccess access, WinOpenMode mode)
    {
        if (!OperatingSystem.IsWindows()) return (WinStatus.Other, null);
        uint a = ReadAttributes;
        if ((access & WinAccess.Read) != 0) a |= GenericRead;
        if ((access & WinAccess.Write) != 0) a |= GenericWrite;
        if ((access & WinAccess.Delete) != 0) a |= Delete;
        if ((access & WinAccess.ReadSecurity) != 0) a |= ReadControl;
        if ((access & WinAccess.WriteSecurity) != 0) a |= WriteDac | WriteOwner;
        var create = mode == WinOpenMode.CreateNew;
        // a new file is created without sharing (nobody reads half a file); BACKUP_SEMANTICS is not set for create-new so that a directory name can never be "opened" instead
        var h = Native.CreateFileW(path, a, create ? 0u : ShareAll, IntPtr.Zero, create ? CreateNewDisposition : OpenExistingDisposition,
            FileFlagOpenReparsePoint | (create ? 0u : FileFlagBackupSemantics), IntPtr.Zero);
        if (h.IsInvalid) { var err = Marshal.GetLastWin32Error(); h.Dispose(); return (Map(err), null); }
        return (WinStatus.Ok, new Handle(h));
    }

    public WinStatus CreateDirectory(string path)
    {
        if (!OperatingSystem.IsWindows()) return WinStatus.Other;
        if (Native.CreateDirectoryW(path, IntPtr.Zero)) return WinStatus.Ok;
        return Map(Marshal.GetLastWin32Error());
    }

    public IReadOnlyList<WinDirEntry>? List(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var o = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false, ReturnSpecialDirectories = false };
            return [.. new DirectoryInfo(path).EnumerateFileSystemInfos("*", o).Select(e => new WinDirEntry(e.Name, (e.Attributes & FileAttributes.Directory) != 0, (e.Attributes & FileAttributes.ReparsePoint) != 0))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    internal static WinStatus Map(int err) => err switch
    {
        0 => WinStatus.Ok,
        2 => WinStatus.NotFound,
        3 => WinStatus.PathNotFound,
        5 => WinStatus.AccessDenied,
        32 or 33 => WinStatus.SharingViolation,
        80 or 183 => WinStatus.AlreadyExists,
        145 => WinStatus.DirectoryNotEmpty,
        _ => WinStatus.Other,
    };

    private sealed class Handle(SafeFileHandle h) : IWinFileHandle
    {
        public WinHandleFacts? Facts()
        {
            if (!Native.GetFileInformationByHandleEx(h, 9 /* FileAttributeTagInfo */, out var info, (uint)Marshal.SizeOf<AttributeTagInfo>())) return null;
            return new((info.FileAttributes & FileAttributeDirectory) != 0, (info.FileAttributes & FileAttributeReparsePoint) != 0);
        }

        public string? FinalPath()
        {
            var sb = new System.Text.StringBuilder(512);
            var n = Native.GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
            if (n == 0 || n >= sb.Capacity) return null;
            return sb.ToString();
        }

        public long? Length() { try { return RandomAccess.GetLength(h); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { return null; } }

        public WinStatus Write(byte[] bytes)
        {
            try { RandomAccess.Write(h, bytes, 0); return WinStatus.Ok; }
            catch (UnauthorizedAccessException) { return WinStatus.AccessDenied; }
            catch (IOException) { return WinStatus.Other; }
        }

        public WinStatus WriteAt(long offset, byte[] bytes)
        {
            try { RandomAccess.Write(h, bytes, offset); return WinStatus.Ok; }
            catch (UnauthorizedAccessException) { return WinStatus.AccessDenied; }
            catch (IOException) { return WinStatus.Other; }
        }

        public WinStatus SetLength(long length)
        {
            try { RandomAccess.SetLength(h, length); return WinStatus.Ok; }
            catch (UnauthorizedAccessException) { return WinStatus.AccessDenied; }
            catch (IOException) { return WinStatus.Other; }
        }

        public byte[]? ReadSecurity()
        {
            var r = Native.GetSecurityInfo(h, 1 /* SE_FILE_OBJECT */, 1 | 4 /* OWNER | DACL */, out _, out _, out _, out _, out var sd);
            if (r != 0 || sd == IntPtr.Zero) return null;
            try
            {
                var len = (int)Native.GetSecurityDescriptorLength(sd);
                if (len <= 0 || len > 1 << 20) return null;
                var bytes = new byte[len]; Marshal.Copy(sd, bytes, 0, len); return bytes;
            }
            finally { Native.LocalFree(sd); }
        }

        public WinStatus WriteSecurity(byte[] ownerSid, byte[] dacl)
        {
            var o = GCHandle.Alloc(ownerSid, GCHandleType.Pinned); var d = GCHandle.Alloc(dacl, GCHandleType.Pinned);
            try
            {
                var r = Native.SetSecurityInfo(h, 1 /* SE_FILE_OBJECT */, 1 | 4 | 0x80000000 /* OWNER | DACL | PROTECTED_DACL */, o.AddrOfPinnedObject(), IntPtr.Zero, d.AddrOfPinnedObject(), IntPtr.Zero);
                return r == 0 ? WinStatus.Ok : Map((int)r);
            }
            finally { o.Free(); d.Free(); }
        }

        public WinStatus Flush()
        {
            try { RandomAccess.FlushToDisk(h); return WinStatus.Ok; }
            catch (UnauthorizedAccessException) { return WinStatus.AccessDenied; }
            catch (IOException) { return WinStatus.Other; }
        }

        public byte[]? ReadAll(int maxBytes)
        {
            try
            {
                var len = RandomAccess.GetLength(h);
                if (len < 0 || len > maxBytes) return null;
                var buf = new byte[len]; var off = 0;
                while (off < buf.Length)
                {
                    var r = RandomAccess.Read(h, buf.AsSpan(off), off);
                    if (r <= 0) return null;
                    off += r;
                }
                return buf;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
        }

        internal SafeFileHandle Raw => h;

        public WinStatus RenameReplace(string normalizedTarget, IWinFileHandle? verifiedParent = null)
        {
            if (verifiedParent is Handle parent)
            {
                var leaf = normalizedTarget[(normalizedTarget.LastIndexOf('\\') + 1)..];
                var leafBytes = System.Text.Encoding.Unicode.GetBytes(leaf);
                var off = IntPtr.Size == 8 ? 20 : 12;
                var rel = new byte[off + leafBytes.Length + 2];
                rel[0] = 1;
                var rootAt = IntPtr.Size == 8 ? 8 : 4;
                var rootBytes = IntPtr.Size == 8 ? BitConverter.GetBytes(parent.Raw.DangerousGetHandle().ToInt64()) : BitConverter.GetBytes(parent.Raw.DangerousGetHandle().ToInt32());
                rootBytes.CopyTo(rel, rootAt);
                BitConverter.GetBytes(leafBytes.Length).CopyTo(rel, IntPtr.Size == 8 ? 16 : 8);
                leafBytes.CopyTo(rel, off);
                if (Native.SetFileInformationByHandle(h, 3 /* FileRenameInfo */, ref rel[0], (uint)rel.Length)) return WinStatus.Ok;
                return Map(Marshal.GetLastWin32Error());
            }
            // FILE_RENAME_INFO: BOOLEAN ReplaceIfExists (padded to the pointer size), HANDLE RootDirectory, DWORD FileNameLength, WCHAR FileName[]; the name is the full NT-style path (\\?\ prefix is kept as given by WinPaths).
            var name = normalizedTarget; var nameBytes = System.Text.Encoding.Unicode.GetBytes(name);
            var offset = IntPtr.Size == 8 ? 20 : 12;                                // offset of FileName: 8 (flag+pad) + 8 (root) + 4 (length) on x64
            var buf = new byte[offset + nameBytes.Length + 2];
            buf[0] = 1;
            BitConverter.GetBytes(nameBytes.Length).CopyTo(buf, IntPtr.Size == 8 ? 16 : 8);
            nameBytes.CopyTo(buf, offset);
            if (Native.SetFileInformationByHandle(h, 3 /* FileRenameInfo */, ref buf[0], (uint)buf.Length)) return WinStatus.Ok;
            return Map(Marshal.GetLastWin32Error());
        }

        public WinStatus MarkDelete()
        {
            byte one = 1;       // FILE_DISPOSITION_INFO { BOOLEAN DeleteFile }
            if (Native.SetFileInformationByHandle(h, 4 /* FileDispositionInfo */, ref one, 1)) return WinStatus.Ok;
            return Map(Marshal.GetLastWin32Error());
        }

        public void Dispose() => h.Dispose();
    }

    /// <summary>FILE_ATTRIBUTE_TAG_INFO (8 bytes); the size is pinned by a unit test that runs on every host.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct AttributeTagInfo { public uint FileAttributes; public uint ReparseTag; }

    private static class Native
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFileW(string fileName, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out AttributeTagInfo info, uint size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, System.Text.StringBuilder path, uint size, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateDirectoryW(string path, IntPtr security);

        [DllImport("advapi32.dll")]
        internal static extern uint GetSecurityInfo(SafeFileHandle handle, int objectType, uint info, out IntPtr owner, out IntPtr group, out IntPtr dacl, out IntPtr sacl, out IntPtr descriptor);

        [DllImport("advapi32.dll")]
        internal static extern uint SetSecurityInfo(SafeFileHandle handle, int objectType, uint info, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);

        [DllImport("advapi32.dll")]
        internal static extern uint GetSecurityDescriptorLength(IntPtr descriptor);

        [DllImport("kernel32.dll")]
        internal static extern IntPtr LocalFree(IntPtr mem);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte info, uint size);
    }
}
