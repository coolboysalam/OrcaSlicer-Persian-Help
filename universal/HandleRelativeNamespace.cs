using System;
using System.IO;
using System.Runtime.InteropServices;
using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

// Experimental Windows-only namespace operations.
// The operation is relative to a retained directory HANDLE and acts on an
// already-open file HANDLE. It is not wired to the privileged installer.
internal sealed class HandleRelativeNamespace : IDisposable
{
    private const uint GenericRead = 0x80000000;
    private const uint DeleteAccess = 0x00010000;
    private const uint FileListDirectory = 0x00000001;
    private const uint FileAddFile = 0x00000002;
    private const uint FileTraverse = 0x00000020;
    private const uint ReadAttributes = 0x00000080;
    private const uint ShareReadWrite = 0x00000003;
    private const uint ShareAll = 0x00000007;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;
    private const int FileRenameInfo = 3;
    private const int FileDispositionInfo = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfo info);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int informationClass,
        IntPtr information, uint size);

    private readonly string directoryPath;
    private readonly SafeFileHandle directoryHandle;
    private readonly string directoryIdentity;

    internal HandleRelativeNamespace(string trustedDirectory)
    {
        if (String.IsNullOrWhiteSpace(trustedDirectory))
            throw new ArgumentException("A trusted directory is required.", "trustedDirectory");
        directoryPath = Path.GetFullPath(trustedDirectory);
        // FILE_ADD_FILE is required by FileRenameInfo when RootDirectory is supplied.
        // Omitting FILE_SHARE_DELETE prevents the held directory itself being renamed/deleted.
        directoryHandle = CreateFile(directoryPath, FileListDirectory | FileAddFile | FileTraverse | ReadAttributes,
            ShareReadWrite, IntPtr.Zero, OpenExisting,
            BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (directoryHandle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            directoryHandle.Dispose();
            throw new Win32Exception(error);
        }

        try
        {
            directoryIdentity = ReadDirectoryIdentity(directoryHandle);
            RevalidateDirectory();
        }
        catch
        {
            directoryHandle.Dispose();
            throw;
        }
    }

    internal static string GetFileIdentity(string path)
    {
        using (SafeFileHandle handle = OpenRegularFile(path))
            return HardLinkValidator.RequireSingleLink(handle);
    }

    internal void RenameNoReplace(string sourceLeaf, string destinationLeaf, string expectedIdentity)
    {
        ValidateLeaf(sourceLeaf);
        ValidateLeaf(destinationLeaf);
        if (String.Equals(sourceLeaf, destinationLeaf, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Source and destination names are identical.");
        if (String.IsNullOrEmpty(expectedIdentity))
            throw new ArgumentException("Expected file identity is required.", "expectedIdentity");

        RevalidateDirectory();
        using (SafeFileHandle file = OpenRegularFile(Path.Combine(directoryPath, sourceLeaf), DeleteAccess | GenericRead))
        {
            string actualIdentity = HardLinkValidator.RequireSingleLink(file);
            if (!String.Equals(actualIdentity, expectedIdentity, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Source file identity changed before rename.");

            // For a same-directory rename, the Windows file-system contract requires RootDirectory=NULL.
            // The held directory handle pins this directory against rename/delete while the
            // destination is expressed as its canonical absolute path.
            byte[] name = System.Text.Encoding.Unicode.GetBytes(Path.Combine(directoryPath, destinationLeaf));
            int rootOffset = IntPtr.Size == 8 ? 8 : 4;
            int lengthOffset = rootOffset + IntPtr.Size;
            int nameOffset = lengthOffset + 4;
            int total = nameOffset + name.Length;
            IntPtr buffer = Marshal.AllocHGlobal(total);
            try
            {
                for (int i = 0; i < total; i++) Marshal.WriteByte(buffer, i, 0);
                // FILE_RENAME_INFO: ReplaceIfExists=FALSE, RootDirectory=NULL for same-directory rename;
                // FileNameLength is in bytes, followed by the absolute UTF-16 destination path.
                Marshal.WriteByte(buffer, 0, 0);
                Marshal.WriteIntPtr(buffer, rootOffset, IntPtr.Zero);
                Marshal.WriteInt32(buffer, lengthOffset, name.Length);
                Marshal.Copy(name, 0, IntPtr.Add(buffer, nameOffset), name.Length);
                if (!SetFileInformationByHandle(file, FileRenameInfo, buffer, (uint)total))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        RevalidateDirectory();
    }

    internal void DeleteByIdentity(string leaf, string expectedIdentity)
    {
        ValidateLeaf(leaf);
        if (String.IsNullOrEmpty(expectedIdentity))
            throw new ArgumentException("Expected file identity is required.", "expectedIdentity");

        RevalidateDirectory();
        using (SafeFileHandle file = OpenRegularFile(Path.Combine(directoryPath, leaf), DeleteAccess | GenericRead))
        {
            string actualIdentity = HardLinkValidator.RequireSingleLink(file);
            if (!String.Equals(actualIdentity, expectedIdentity, StringComparison.OrdinalIgnoreCase))
                throw new IOException("File identity changed before delete.");

            // FILE_DISPOSITION_INFO (class 4): BOOLEAN DeleteFile = TRUE.
            IntPtr flag = Marshal.AllocHGlobal(1);
            try
            {
                Marshal.WriteByte(flag, 0, 1);
                if (!SetFileInformationByHandle(file, FileDispositionInfo, flag, 1))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeHGlobal(flag); }
        }
        RevalidateDirectory();
    }

    private static SafeFileHandle OpenRegularFile(string path, uint access = GenericRead)
    {
        SafeFileHandle handle = CreateFile(path, access, ShareAll, IntPtr.Zero,
            OpenExisting, OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (error == 2) throw new FileNotFoundException("File not found.", path);
            if (error == 3) throw new DirectoryNotFoundException();
            throw new Win32Exception(error);
        }

        try
        {
            HardLinkValidator.RequireSingleLink(handle);
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    private static string ReadDirectoryIdentity(SafeFileHandle handle)
    {
        FileInfo info;
        if (!GetFileInformationByHandle(handle, out info))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if ((info.Attributes & (uint)FileAttributes.Directory) == 0 ||
            (info.Attributes & (uint)FileAttributes.ReparsePoint) != 0)
            throw new IOException("Expected a non-reparse directory.");
        return String.Format("{0:X8}:{1:X8}{2:X8}", info.Volume, info.IndexHigh, info.IndexLow);
    }

    private void RevalidateDirectory()
    {
        if (directoryHandle == null || directoryHandle.IsInvalid || directoryHandle.IsClosed)
            throw new IOException("Directory handle is not active.");
        if (!String.Equals(ReadDirectoryIdentity(directoryHandle), directoryIdentity, StringComparison.Ordinal))
            throw new IOException("Retained directory identity changed.");

        using (SafeFileHandle current = CreateFile(directoryPath, FileListDirectory | FileAddFile | ReadAttributes,
            ShareReadWrite, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero))
        {
            if (current.IsInvalid)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!String.Equals(ReadDirectoryIdentity(current), directoryIdentity, StringComparison.Ordinal))
                throw new IOException("Directory path no longer identifies the retained directory.");
        }
    }

    private static void ValidateLeaf(string leaf)
    {
        if (String.IsNullOrWhiteSpace(leaf) || leaf == "." || leaf == ".." ||
            leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            leaf.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 ||
            Path.GetFileName(leaf) != leaf)
            throw new IOException("Only a single ordinary file name is allowed.");
    }

    public void Dispose()
    {
        if (directoryHandle != null) directoryHandle.Dispose();
    }
}
