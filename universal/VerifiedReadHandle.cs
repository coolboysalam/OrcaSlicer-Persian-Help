using System;
using System.IO;

internal sealed class VerifiedReadHandle : IDisposable
{
    private readonly FileStream stream;
    private readonly string identity;

    // Read-only prototype. Parent directory races, ACL authorization,
    // reparse traversal and replacement operations require separate controls.
    internal VerifiedReadHandle(string path)
    {
        stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try { identity = HardLinkValidator.RequireSingleLink(stream.SafeFileHandle); }
        catch { stream.Dispose(); throw; }
    }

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
