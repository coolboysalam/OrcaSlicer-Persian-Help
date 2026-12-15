using System;
using System.IO;
using System.Runtime.InteropServices;
using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

// Experimental Windows-only, handle-relative cross-directory namespace operations.
// Source and destination directories are retained independently; this is not
// connected to the privileged installer and is not production authorization.
internal sealed class HandleRelativeNamespace : IDisposable
{
    private const uint GenericRead = 0x80000000;
    private const uint DeleteAccess = 0x00010000;
    private const uint FileTraverse = 0x00000020;
    private const uint ReadAttributes = 0x00000080;
    private const uint ReadData = 0x00000001;
    private const uint Synchronize = 0x00100000;
    private const uint FileNonDirectory = 0x00000040;
    private const uint SynchronousIoNonAlert = 0x00000020;
    private const uint ObjectCaseInsensitive = 0x00000040;
    private const uint ShareRead = 0x00000001;
    private const uint ShareReadWrite = 0x00000003;
    private const uint ShareAll = 0x00000007;
    private const uint FileWriteData = 0x00000002;
    private const uint FileAttributesNormal = 0x00000080;
    private const uint FileCreate = 2;
    private const uint FileOpenIf = 3;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        public int Length;
        public IntPtr RootDirectory;
        public IntPtr ObjectName;
        public uint Attributes;
        public IntPtr SecurityDescriptor;
        public IntPtr SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        public IntPtr Status;
        public IntPtr Information;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtOpenFile(out SafeFileHandle file, uint desiredAccess,
        ref ObjectAttributes objectAttributes, ref IoStatusBlock ioStatus,
        uint shareAccess, uint openOptions);

    [DllImport("ntdll.dll")]
    private static extern int NtCreateFile(out SafeFileHandle file, uint desiredAccess,
        ref ObjectAttributes objectAttributes, ref IoStatusBlock ioStatus,
        IntPtr allocationSize, uint fileAttributes, uint shareAccess,
        uint createDisposition, uint createOptions, IntPtr eaBuffer, uint eaLength);

    // Native FileInformationClass.FileRenameInformation = 10.
    // The Win32 SetFileInformationByHandle wrapper rejects RootDirectory-relative
    // names on the tested Windows runner; NtSetInformationFile accepts the documented
    // relative-root form and returns the underlying NTSTATUS for fail-closed handling.
    [DllImport("ntdll.dll")]
    private static extern int NtSetInformationFile(SafeFileHandle file, ref IoStatusBlock ioStatus,
        IntPtr information, uint length, int informationClass);

    private readonly string sourceDirectoryPath;
    private readonly string destinationDirectoryPath;
    private readonly DirectoryProtection sourceAncestryProtection;
    private readonly DirectoryProtection destinationAncestryProtection;
    private readonly SafeFileHandle sourceDirectoryHandle;
    private readonly SafeFileHandle destinationDirectoryHandle;
    private readonly string sourceDirectoryIdentity;
    private readonly string destinationDirectoryIdentity;

    internal HandleRelativeNamespace(string trustedSourceDirectory, string trustedDestinationDirectory)
    {
        if (String.IsNullOrWhiteSpace(trustedSourceDirectory) || String.IsNullOrWhiteSpace(trustedDestinationDirectory))
            throw new ArgumentException("Trusted source and destination directories are required.");
        sourceDirectoryPath = Path.GetFullPath(trustedSourceDirectory);
        destinationDirectoryPath = Path.GetFullPath(trustedDestinationDirectory);

        sourceAncestryProtection = new DirectoryProtection(sourceDirectoryPath);
        try
        {
            destinationAncestryProtection = new DirectoryProtection(destinationDirectoryPath);
            sourceDirectoryHandle = OpenDirectory(sourceDirectoryPath);
            destinationDirectoryHandle = OpenDirectory(destinationDirectoryPath);
            sourceDirectoryIdentity = ReadDirectoryIdentity(sourceDirectoryHandle);
            destinationDirectoryIdentity = ReadDirectoryIdentity(destinationDirectoryHandle);
            RevalidateDirectories();
        }
        catch
        {
            if (destinationDirectoryHandle != null) destinationDirectoryHandle.Dispose();
            if (sourceDirectoryHandle != null) sourceDirectoryHandle.Dispose();
            if (destinationAncestryProtection != null) destinationAncestryProtection.Dispose();
            sourceAncestryProtection.Dispose();
            throw;
        }
    }

    internal static string GetFileIdentity(string path)
    {
        using (SafeFileHandle handle = OpenRegularFile(path, GenericRead))
            return HardLinkValidator.RequireSingleLink(handle);
    }


    internal SafeFileHandle AcquireExclusiveLock(string leaf)
    {
        ValidateLeaf(leaf);
        RevalidateDirectories();
        SafeFileHandle handle = CreateRelativeFile(destinationDirectoryHandle, leaf,
            ReadData | FileWriteData | DeleteAccess | ReadAttributes | Synchronize, 0, FileOpenIf);
        RevalidateDirectories();
        return handle;
    }

    internal string CreateNewFile(string leaf, byte[] content)
    {
        ValidateLeaf(leaf);
        if (content == null || content.Length == 0) throw new InvalidDataException("A non-empty file payload is required.");
        RevalidateDirectories();
        SafeFileHandle handle = CreateRelativeFile(destinationDirectoryHandle, leaf,
            FileWriteData | DeleteAccess | ReadAttributes | Synchronize, ShareRead, FileCreate);
        try
        {
            string identity = HardLinkValidator.RequireSingleLink(handle);
            using (var stream = new FileStream(handle, FileAccess.Write, 4096, false))
            {
                stream.Write(content, 0, content.Length);
                stream.Flush(true);
                if (!String.Equals(identity, HardLinkValidator.RequireSingleLink(handle), StringComparison.Ordinal))
                    throw new IOException("Created file identity changed while writing.");
            }
            RevalidateDirectories();
            return identity;
        }
        catch
        {
            try { MarkForDeletion(handle); } catch { }
            throw;
        }
        finally { handle.Dispose(); }
    }

    internal byte[] ReadFile(string leaf, int maximumBytes)
    {
        string ignored;
        return ReadFile(leaf, maximumBytes, out ignored);
    }

    internal byte[] ReadFile(string leaf, int maximumBytes, out string identity)
    {
        ValidateLeaf(leaf);
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException("maximumBytes");
        RevalidateDirectories();
        using (SafeFileHandle handle = OpenRegularFileRelative(destinationDirectoryHandle, leaf,
            ReadData | ReadAttributes | Synchronize, ShareRead))
        using (var stream = new FileStream(handle, FileAccess.Read, 4096, false))
        {
            identity = HardLinkValidator.RequireSingleLink(handle);
            byte[] result = ReadBounded(stream, maximumBytes);
            if (!String.Equals(identity, HardLinkValidator.RequireSingleLink(handle), StringComparison.Ordinal))
                throw new IOException("Relative file identity changed during read.");
            RevalidateDirectories();
            return result;
        }
    }

    internal void WithVerifiedFile(string leaf, int maximumBytes,
        Func<byte[], string, bool> validator, Action whileOpen)
    {
        ValidateLeaf(leaf);
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException("maximumBytes");
        if (validator == null || whileOpen == null) throw new ArgumentNullException();
        RevalidateDirectories();
        using (SafeFileHandle handle = OpenRegularFileRelative(destinationDirectoryHandle, leaf,
            ReadData | ReadAttributes | Synchronize, ShareRead))
        using (var stream = new FileStream(handle, FileAccess.Read, 4096, false))
        {
            string identity = HardLinkValidator.RequireSingleLink(handle);
            byte[] bytes = ReadBounded(stream, maximumBytes);
            if (!String.Equals(identity, HardLinkValidator.RequireSingleLink(handle), StringComparison.Ordinal) ||
                !validator(bytes, identity))
                throw new IOException("File identity or content verification failed.");
            whileOpen();
            RevalidateDirectories();
        }
    }

    private static byte[] ReadBounded(FileStream stream, int maximumBytes)
    {
        if (stream.Length < 0 || stream.Length > maximumBytes)
            throw new InvalidDataException("Relative file exceeds the permitted size.");
        byte[] result = new byte[(int)stream.Length];
        int offset = 0;
        while (offset < result.Length)
        {
            int read = stream.Read(result, offset, result.Length - offset);
            if (read <= 0) throw new EndOfStreamException("Relative file changed during read.");
            offset += read;
        }
        return result;
    }

    internal string GetIdentity(string leaf)
    {
        ValidateLeaf(leaf);
        RevalidateDirectories();
        using (SafeFileHandle handle = OpenRegularFileRelative(destinationDirectoryHandle, leaf,
            ReadAttributes | Synchronize, ShareRead))
            return HardLinkValidator.RequireSingleLink(handle);
    }

    internal void RenameNoReplace(string sourceLeaf, string destinationLeaf, string expectedIdentity)
    {
        RenameNoReplaceVerified(sourceLeaf, destinationLeaf, expectedIdentity, 32 * 1024 * 1024, null);
    }

    internal void RenameNoReplaceVerified(string sourceLeaf, string destinationLeaf, string expectedIdentity,
        int maximumBytes, Func<byte[], bool> contentValidator)
    {
        ValidateLeaf(sourceLeaf);
        ValidateLeaf(destinationLeaf);
        if (String.IsNullOrEmpty(expectedIdentity)) throw new ArgumentException("Expected file identity is required.", "expectedIdentity");
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException("maximumBytes");
        RevalidateDirectories();
        using (SafeFileHandle file = OpenRegularFileRelative(sourceDirectoryHandle, sourceLeaf,
            DeleteAccess | ReadData | ReadAttributes | Synchronize, ShareRead))
        using (var stream = new FileStream(file, FileAccess.Read, 4096, false))
        {
            string actualIdentity = HardLinkValidator.RequireSingleLink(file);
            byte[] bytes = ReadBounded(stream, maximumBytes);
            if (!String.Equals(actualIdentity, expectedIdentity, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(actualIdentity, HardLinkValidator.RequireSingleLink(file), StringComparison.Ordinal) ||
                (contentValidator != null && !contentValidator(bytes)))
                throw new IOException("Source identity or content changed before rename.");

            byte[] name = System.Text.Encoding.Unicode.GetBytes(destinationLeaf);
            int rootOffset = IntPtr.Size == 8 ? 8 : 4;
            int lengthOffset = rootOffset + IntPtr.Size;
            int nameOffset = lengthOffset + 4;
            int total = (IntPtr.Size == 8 ? 24 : 16) + name.Length;
            IntPtr buffer = Marshal.AllocHGlobal(total);
            try
            {
                for (int i = 0; i < total; i++) Marshal.WriteByte(buffer, i, 0);
                Marshal.WriteByte(buffer, 0, 0);
                Marshal.WriteIntPtr(buffer, rootOffset, destinationDirectoryHandle.DangerousGetHandle());
                Marshal.WriteInt32(buffer, lengthOffset, name.Length);
                Marshal.Copy(name, 0, IntPtr.Add(buffer, nameOffset), name.Length);
                IoStatusBlock ioStatus = new IoStatusBlock();
                int status = NtSetInformationFile(file, ref ioStatus, buffer, (uint)total, 10);
                if (status < 0)
                    throw new IOException("Handle-relative rename failed with NTSTATUS 0x" +
                        status.ToString("X8") + " (I/O status 0x" +
                        ioStatus.Status.ToInt64().ToString("X") + ").");
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        RevalidateDirectories();
    }

    internal void DeleteByIdentity(string destinationLeaf, string expectedIdentity)
    {
        DeleteVerifiedFile(destinationLeaf, expectedIdentity, 32 * 1024 * 1024, null);
    }

    internal void DeleteVerifiedFile(string destinationLeaf, string expectedIdentity,
        int maximumBytes, Func<byte[], bool> contentValidator)
    {
        ValidateLeaf(destinationLeaf);
        if (String.IsNullOrEmpty(expectedIdentity)) throw new ArgumentException("Expected file identity is required.", "expectedIdentity");
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException("maximumBytes");
        RevalidateDirectories();
        using (SafeFileHandle file = OpenRegularFileRelative(destinationDirectoryHandle, destinationLeaf,
            DeleteAccess | ReadData | ReadAttributes | Synchronize, ShareRead))
        using (var stream = new FileStream(file, FileAccess.Read, 4096, false))
        {
            string actualIdentity = HardLinkValidator.RequireSingleLink(file);
            byte[] bytes = ReadBounded(stream, maximumBytes);
            if (!String.Equals(actualIdentity, expectedIdentity, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(actualIdentity, HardLinkValidator.RequireSingleLink(file), StringComparison.Ordinal) ||
                (contentValidator != null && !contentValidator(bytes)))
                throw new IOException("File identity or content changed before delete.");

            IntPtr flag = Marshal.AllocHGlobal(1);
            try
            {
                Marshal.WriteByte(flag, 0, 1);
                if (!SetFileInformationByHandle(file, FileDispositionInfo, flag, 1))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeHGlobal(flag); }
        }
        RevalidateDirectories();
    }

    private static SafeFileHandle OpenRegularFileRelative(SafeFileHandle directory, string leaf, uint desiredAccess, uint shareAccess)
    {
        ValidateLeaf(leaf);
        IntPtr nameBuffer = Marshal.StringToHGlobalUni(leaf);
        IntPtr unicodeStringBuffer = IntPtr.Zero;
        try
        {
            UnicodeString name = new UnicodeString();
            name.Length = checked((ushort)System.Text.Encoding.Unicode.GetByteCount(leaf));
            name.MaximumLength = checked((ushort)(name.Length + 2));
            name.Buffer = nameBuffer;
            unicodeStringBuffer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeString)));
            Marshal.StructureToPtr(name, unicodeStringBuffer, false);

            ObjectAttributes attributes = new ObjectAttributes();
            attributes.Length = Marshal.SizeOf(typeof(ObjectAttributes));
            attributes.RootDirectory = directory.DangerousGetHandle();
            attributes.ObjectName = unicodeStringBuffer;
            attributes.Attributes = ObjectCaseInsensitive;

            IoStatusBlock ioStatus = new IoStatusBlock();
            SafeFileHandle handle;
            int status = NtOpenFile(out handle, desiredAccess, ref attributes, ref ioStatus,
                shareAccess, FileNonDirectory | OpenReparsePoint | SynchronousIoNonAlert);
            if (status == unchecked((int)0xC0000034))
                throw new FileNotFoundException("Relative file leaf was not found.", leaf);
            if (status == unchecked((int)0xC000003A))
                throw new DirectoryNotFoundException("Relative parent directory was not found.");
            if (status == unchecked((int)0xC0000022))
                throw new UnauthorizedAccessException("Access denied while opening a relative file.");
            if (status < 0)
                throw new IOException("Handle-relative file open failed with NTSTATUS 0x" +
                    status.ToString("X8") + " (I/O status 0x" +
                    ioStatus.Status.ToInt64().ToString("X") + ").");
            if (handle == null || handle.IsInvalid)
                throw new IOException("Handle-relative file open returned an invalid handle.");
            try
            {
                HardLinkValidator.RequireSingleLink(handle);
                return handle;
            }
            catch { handle.Dispose(); throw; }
        }
        finally
        {
            if (unicodeStringBuffer != IntPtr.Zero) Marshal.FreeHGlobal(unicodeStringBuffer);
            Marshal.FreeHGlobal(nameBuffer);
        }
    }


    private static SafeFileHandle CreateRelativeFile(SafeFileHandle directory, string leaf,
        uint desiredAccess, uint shareAccess, uint disposition)
    {
        ValidateLeaf(leaf);
        IntPtr nameBuffer = Marshal.StringToHGlobalUni(leaf);
        IntPtr unicodeStringBuffer = IntPtr.Zero;
        try
        {
            UnicodeString name = new UnicodeString();
            name.Length = checked((ushort)System.Text.Encoding.Unicode.GetByteCount(leaf));
            name.MaximumLength = checked((ushort)(name.Length + 2));
            name.Buffer = nameBuffer;
            unicodeStringBuffer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeString)));
            Marshal.StructureToPtr(name, unicodeStringBuffer, false);
            ObjectAttributes attributes = new ObjectAttributes();
            attributes.Length = Marshal.SizeOf(typeof(ObjectAttributes));
            attributes.RootDirectory = directory.DangerousGetHandle();
            attributes.ObjectName = unicodeStringBuffer;
            attributes.Attributes = ObjectCaseInsensitive;
            IoStatusBlock ioStatus = new IoStatusBlock();
            SafeFileHandle handle;
            int status = NtCreateFile(out handle, desiredAccess, ref attributes, ref ioStatus,
                IntPtr.Zero, FileAttributesNormal, shareAccess, disposition,
                FileNonDirectory | OpenReparsePoint | SynchronousIoNonAlert, IntPtr.Zero, 0);
            if (status < 0)
                throw new IOException("Handle-relative create failed with NTSTATUS 0x" +
                    status.ToString("X8") + " (I/O status 0x" + ioStatus.Status.ToInt64().ToString("X") + ").");
            if (handle == null || handle.IsInvalid || handle.IsClosed)
                throw new IOException("NtCreateFile returned invalid SafeFileHandle: status=0x" +
                    status.ToString("X8") + ", ioStatus=0x" + ioStatus.Status.ToInt64().ToString("X") +
                    ", handle=" + (handle == null ? "<null>" : handle.DangerousGetHandle().ToString()) + ".");
            try { HardLinkValidator.RequireSingleLink(handle); return handle; }
            catch { handle.Dispose(); throw; }
        }
        finally
        {
            if (unicodeStringBuffer != IntPtr.Zero) Marshal.FreeHGlobal(unicodeStringBuffer);
            Marshal.FreeHGlobal(nameBuffer);
        }
    }

    private static void MarkForDeletion(SafeFileHandle handle)
    {
        IntPtr flag = Marshal.AllocHGlobal(1);
        try
        {
            Marshal.WriteByte(flag, 0, 1);
            if (!SetFileInformationByHandle(handle, FileDispositionInfo, flag, 1))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { Marshal.FreeHGlobal(flag); }
    }

    private static SafeFileHandle OpenDirectory(string path)
    {
        // Traverse + read-attributes is the documented minimal directory-handle
        // access pattern for resolving a relative rename target.
        SafeFileHandle handle = CreateFile(path, FileTraverse | ReadAttributes, ShareReadWrite,
            IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error);
        }
        try { ReadDirectoryIdentity(handle); return handle; }
        catch { handle.Dispose(); throw; }
    }

    private static SafeFileHandle OpenRegularFile(string path, uint access)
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
        try { HardLinkValidator.RequireSingleLink(handle); return handle; }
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

    private void RevalidateDirectories()
    {
        sourceAncestryProtection.Revalidate();
        destinationAncestryProtection.Revalidate();
        if (sourceDirectoryHandle == null || sourceDirectoryHandle.IsInvalid || sourceDirectoryHandle.IsClosed ||
            destinationDirectoryHandle == null || destinationDirectoryHandle.IsInvalid || destinationDirectoryHandle.IsClosed)
            throw new IOException("Directory handles are not active.");
        if (!String.Equals(ReadDirectoryIdentity(sourceDirectoryHandle), sourceDirectoryIdentity, StringComparison.Ordinal) ||
            !String.Equals(ReadDirectoryIdentity(destinationDirectoryHandle), destinationDirectoryIdentity, StringComparison.Ordinal))
            throw new IOException("Retained directory identity changed.");

        using (SafeFileHandle sourceNow = OpenDirectory(sourceDirectoryPath))
            if (!String.Equals(ReadDirectoryIdentity(sourceNow), sourceDirectoryIdentity, StringComparison.Ordinal))
                throw new IOException("Source directory path identity changed.");
        using (SafeFileHandle destinationNow = OpenDirectory(destinationDirectoryPath))
            if (!String.Equals(ReadDirectoryIdentity(destinationNow), destinationDirectoryIdentity, StringComparison.Ordinal))
                throw new IOException("Destination directory path identity changed.");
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
        if (destinationDirectoryHandle != null) destinationDirectoryHandle.Dispose();
        if (sourceDirectoryHandle != null) sourceDirectoryHandle.Dispose();
        if (destinationAncestryProtection != null) destinationAncestryProtection.Dispose();
        if (sourceAncestryProtection != null) sourceAncestryProtection.Dispose();
    }
}
