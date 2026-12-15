using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;

internal static class HardLinkValidator
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint VolumeSerial, SizeHigh, SizeLow, NumberOfLinks, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);

    // Caller must hold the same handle for subsequent I/O. This is a
    // snapshot check, not a complete path-race or authorization defense.
    internal static string RequireSingleLink(SafeFileHandle handle)
    {
        if (handle == null || handle.IsInvalid || handle.IsClosed)
            throw new IOException("Invalid file handle.");
        FileInformation info;
        if (!GetFileInformationByHandle(handle, out info))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if ((info.Attributes & (uint)(FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Unexpected file type.");
        if (info.NumberOfLinks != 1)
            throw new IOException("Multiple or invalid hard links rejected.");
        return String.Format("{0:X8}:{1:X8}{2:X8}", info.VolumeSerial, info.IndexHigh, info.IndexLow);
    }
}
