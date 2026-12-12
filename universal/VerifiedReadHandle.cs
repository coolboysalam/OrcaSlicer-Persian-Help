using System;
using System.IO;
using System.Runtime.InteropServices;
using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

internal sealed class VerifiedReadHandle : IDisposable
{
    private readonly FileStream stream;
    private readonly string identity;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    // Read-only prototype. Do not follow a final-component reparse point.
    // Parent traversal, ACL authorization and replacement remain separate controls.
    internal VerifiedReadHandle(string path)
    {
        SafeFileHandle handle = CreateFileW(path, 0x80000000u, 1u, IntPtr.Zero,
            3u, 0x00200000u, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (error == 2) throw new FileNotFoundException("File not found.", path);
            if (error == 3) throw new DirectoryNotFoundException("Parent directory not found.");
            throw new Win32Exception(error);
        }
        try
        {
            identity = HardLinkValidator.RequireSingleLink(handle);
            stream = new FileStream(handle, FileAccess.Read);
        }
        catch { handle.Dispose(); throw; }
    }

    internal string Identity { get { return identity; } }

    internal byte[] ReadVerified(int limit)
    {
        if (limit <= 0 || limit > 32 * 1024 * 1024)
            throw new ArgumentOutOfRangeException("limit");
        long length = stream.Length;
        if (length <= 0 || length > limit)
            throw new IOException("Invalid input length.");
        stream.Position = 0;
        byte[] bytes = new byte[(int)length];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int n = stream.Read(bytes, offset, bytes.Length - offset);
            if (n == 0) throw new EndOfStreamException();
            offset += n;
        }
        if (stream.ReadByte() != -1 || stream.Length != length ||
            HardLinkValidator.RequireSingleLink(stream.SafeFileHandle) != identity)
            throw new IOException("File identity or length changed.");
        return bytes;
    }

    public void Dispose() { stream.Dispose(); }
}
