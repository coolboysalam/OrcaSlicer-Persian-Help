using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static class RenameNativeDiagnostics
{
    private const uint GenericRead = 0x80000000;
    private const uint DeleteAccess = 0x00010000;
    private const uint FileTraverse = 0x20;
    private const uint ReadAttributes = 0x80;
    private const uint FileListDirectory = 0x1;
    private const uint FileAddFile = 0x2;
    private const uint ShareAll = 7;
    private const uint ShareDirectory = 3;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, IntPtr info, uint size);

    private static SafeFileHandle OpenDir(string path, uint access)
    {
        return CreateFile(path, access, ShareDirectory, IntPtr.Zero, OpenExisting,
            BackupSemantics | OpenReparsePoint, IntPtr.Zero);
    }

    private static bool Attempt(string label, string source, string destination, string targetDir,
        bool useRoot, uint dirAccess, bool fullPath, bool includeTerminator, bool includeFixedSize)
    {
        using (SafeFileHandle file = CreateFile(source, DeleteAccess | GenericRead, ShareAll,
            IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
        using (SafeFileHandle dir = useRoot ? OpenDir(targetDir, dirAccess) : null)
        {
            if (file.IsInvalid || (useRoot && dir.IsInvalid))
            {
                Console.WriteLine(label + ": OPEN_FAILED=" + Marshal.GetLastWin32Error());
                return false;
            }

            string nameText = fullPath ? destination : Path.GetFileName(destination);
            byte[] name = System.Text.Encoding.Unicode.GetBytes(nameText);
            int rootOffset = IntPtr.Size == 8 ? 8 : 4;
            int lengthOffset = rootOffset + IntPtr.Size;
            int nameOffset = lengthOffset + 4;
            int extra = includeTerminator ? 2 : 0;
            int size = (includeFixedSize ? (IntPtr.Size == 8 ? 24 : 16) : nameOffset) + name.Length + extra;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i++) Marshal.WriteByte(buffer, i, 0);
                Marshal.WriteInt32(buffer, 0, 0); // ReplaceIfExists=FALSE / Flags=0
                Marshal.WriteIntPtr(buffer, rootOffset, useRoot ? dir.DangerousGetHandle() : IntPtr.Zero);
                Marshal.WriteInt32(buffer, lengthOffset, name.Length);
                Marshal.Copy(name, 0, IntPtr.Add(buffer, nameOffset), name.Length);
                bool ok = SetFileInformationByHandle(file, 3, buffer, (uint)size);
                int error = ok ? 0 : Marshal.GetLastWin32Error();
                Console.WriteLine(label + ": " + (ok ? "PASS" : "FAIL=" + error) +
                    " size=" + size + " nameBytes=" + name.Length + " root=" + useRoot +
                    " dirAccess=0x" + dirAccess.ToString("X") + " fullPath=" + fullPath +
                    " terminator=" + includeTerminator + " fixedSize=" + includeFixedSize);
                return ok;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

 
    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        public IntPtr Status;
        public IntPtr Information;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtSetInformationFile(SafeFileHandle file, ref IoStatusBlock ioStatus,
        IntPtr information, uint length, int informationClass);

    private static void AttemptNt(string label, string source, string destination, string targetDir)
    {
        using (SafeFileHandle file = CreateFile(source, DeleteAccess | GenericRead, ShareAll,
            IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
        using (SafeFileHandle dir = OpenDir(targetDir, FileTraverse | ReadAttributes))
        {
            if (file.IsInvalid || dir.IsInvalid)
            {
                Console.WriteLine(label + ": OPEN_FAILED=" + Marshal.GetLastWin32Error());
                return;
            }
            byte[] name = System.Text.Encoding.Unicode.GetBytes(Path.GetFileName(destination));
            int rootOffset = IntPtr.Size == 8 ? 8 : 4;
            int lengthOffset = rootOffset + IntPtr.Size;
            int nameOffset = lengthOffset + 4;
            int size = (IntPtr.Size == 8 ? 24 : 16) + name.Length;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i++) Marshal.WriteByte(buffer, i, 0);
                Marshal.WriteInt32(buffer, 0, 0);
                Marshal.WriteIntPtr(buffer, rootOffset, dir.DangerousGetHandle());
                Marshal.WriteInt32(buffer, lengthOffset, name.Length);
                Marshal.Copy(name, 0, IntPtr.Add(buffer, nameOffset), name.Length);
                IoStatusBlock iosb = new IoStatusBlock();
                int status = NtSetInformationFile(file, ref iosb, buffer, (uint)size, 10);
                Console.WriteLine(label + ": NTSTATUS=0x" + status.ToString("X8") +
                    " IO_STATUS=0x" + iosb.Status.ToInt64().ToString("X") + " size=" + size);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    private static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "oph-rename-matrix-" + Guid.NewGuid().ToString("N"));
        string srcDir = Path.Combine(root, "src");
        string dstDir = Path.Combine(root, "dst");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(dstDir);
        try
        {
            int n = 0;
            Action<string, string, string, bool, uint, bool, bool, bool> run = (label, fromDir, toDir, useRoot, access, full, term, fixedSize) =>
            {
                string src = Path.Combine(fromDir, "source-" + (++n) + ".tmp");
                string dst = Path.Combine(toDir, "target-" + n + ".tmp");
                File.WriteAllText(src, "diagnostic");
                Attempt(label, src, dst, toDir, useRoot, access, full, term, fixedSize);
            };

            run("same-null-absolute", srcDir, srcDir, false, 0, true, false, true);
            run("same-null-leaf", srcDir, srcDir, false, 0, false, false, true);
            run("same-root-traverse-attrs", srcDir, srcDir, true, FileTraverse | ReadAttributes, false, false, true);
            run("same-root-list-add-traverse-attrs", srcDir, srcDir, true, FileListDirectory | FileAddFile | FileTraverse | ReadAttributes, false, false, true);
            run("cross-null-absolute", srcDir, dstDir, false, 0, true, false, true);
            run("cross-root-traverse-attrs", srcDir, dstDir, true, FileTraverse | ReadAttributes, false, false, true);
            run("cross-root-list-add-traverse-attrs", srcDir, dstDir, true, FileListDirectory | FileAddFile | FileTraverse | ReadAttributes, false, false, true);
            run("cross-root-fixed-plus-name", srcDir, dstDir, true, FileTraverse | ReadAttributes, false, false, false);
            run("cross-root-with-terminator", srcDir, dstDir, true, FileTraverse | ReadAttributes, false, true, true);
            string ntSource = Path.Combine(srcDir, "nt-source.tmp");
            string ntTarget = Path.Combine(dstDir, "nt-target.tmp");
            File.WriteAllText(ntSource, "native-nt-test");
            AttemptNt("nt-relative-root", ntSource, ntTarget, dstDir);
            return 0;
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
