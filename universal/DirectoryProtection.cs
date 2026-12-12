using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal sealed class DirectoryProtection : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
    private readonly List<SafeFileHandle> handles = new List<SafeFileHandle>();

    // Prototype: retain directory handles without FILE_SHARE_DELETE.
    // Does not establish authorization or prevent all namespace races.
    internal DirectoryProtection(string directory)
    {
        ProtectedPathValidator.ValidateExistingPath(directory);
        string full = Path.GetFullPath(directory);
        string root = Path.GetPathRoot(full);
        string current = root;
        try
        {
            Hold(current);
            foreach (string part in full.Substring(root.Length).Split(new[] {'\\'}, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                Hold(current);
            }
        }
        catch { Dispose(); throw; }
    }

    private void Hold(string path)
    {
        // FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES: metadata-only access
        // may not participate in share-mode enforcement.
        var handle = CreateFile(path, 0x81, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new System.ComponentModel.Win32Exception(error);
        }
        handles.Add(handle);
        Info info;
        if (!GetFileInformationByHandle(handle, out info))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if ((info.Attributes & 0x10) == 0 || (info.Attributes & 0x400) != 0)
            throw new IOException("Non-directory or reparse point rejected.");
    }

    public void Dispose()
    {
        for (int i = handles.Count - 1; i >= 0; i--) handles[i].Dispose();
        handles.Clear();
    }
}
