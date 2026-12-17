using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Production file seam over kernel32. Every open uses FILE_FLAG_OPEN_REPARSE_POINT (a link is opened itself, never followed) and FILE_FLAG_BACKUP_SEMANTICS (directories can be opened); facts, final path and deletion are all taken from the OPEN
/// handle, so there is no check-then-use gap between a probe and the operation. Exercised only by the Windows-guarded test; NOT VERIFIED on other hosts, and on Windows only to the extent that test ran.
/// </summary>
public sealed class Win32Fs : IWinFs
{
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
        var create = mode == WinOpenMode.CreateNew;
        // a new file is created without sharing (nobody reads half a file); BACKUP_SEMANTICS is not set for create-new so that a directory name can never be "opened" instead
        var h = Native.CreateFileW(path, a, create ? 0u : ShareAll, IntPtr.Zero, create ? CreateNewDisposition : OpenExistingDisposition,
            FileFlagOpenReparsePoint | (create ? 0u : FileFlagBackupSemantics), IntPtr.Zero);
        if (h.IsInvalid) { var err = Marshal.GetLastWin32Error(); h.Dispose(); return (Map(err), null); }
        return (WinStatus.Ok, new Handle(h));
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

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte info, uint size);
    }
}
