using System;
using System.IO;
using System.Security.Cryptography;

internal static class TrustedManifestResolver
{
    // Production pin must be embedded by a trusted release build.
    // No production signing identity has been provisioned.
    private const string ProductionManifestSha256 = "";

    internal static byte[] VerifyPinned(Stream manifest, Stream payload, string version, string trustedPin)
    {
        if (trustedPin == null || !System.Text.RegularExpressions.Regex.IsMatch(trustedPin, @"\A[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("Trusted manifest pin unavailable.");
        byte[] bytes;
        using (var buffer = new MemoryStream())
        {
            byte[] chunk = new byte[8192];
            int n;
            while ((n = manifest.Read(chunk, 0, chunk.Length)) != 0)
            {
                if (buffer.Length + n > 262144) throw new InvalidDataException("Manifest too large.");
                buffer.Write(chunk, 0, n);
            }
            bytes = buffer.ToArray();
        }
        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            if (!String.Equals(actual, trustedPin, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Manifest pin mismatch.");
        }
        using (var verifiedManifest = new MemoryStream(bytes, false))
            return PayloadIntegrityValidator.Verify(verifiedManifest, payload, version, false);
    }

    // Fixed local layout only. Remains disabled until release pin provisioning
    // and complete protected-path authorization are implemented.
    internal static byte[] Resolve(string version)
    {
        if (ProductionManifestSha256.Length != 64)
            throw new InvalidOperationException("Production trust not provisioned.");
        if (Array.IndexOf(new[] {"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"}, version) < 0)
            throw new InvalidDataException("Unsupported version.");
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "OrcaPersianHelpUniversal");
        string manifest = Path.Combine(root, "manifest.json");
        string payload = Path.Combine(root, "payloads", version, "OrcaSlicer.mo");
        // Hold both directory chains during the protected read. The embedded
        // pin remains mandatory; no environment or command-line override.
        using (var manifestDirectories = new DirectoryProtection(root))
        using (var payloadDirectories = new DirectoryProtection(Path.GetDirectoryName(payload)))
        {
        foreach (string path in new[] {manifest, payload})
        {
            ProtectedPathValidator.ValidateExistingPath(path);
            string current = path;
            while (true)
            {
                ProtectedAclValidator.ScreenExistingObject(current);
                if (String.Equals(current, root, StringComparison.OrdinalIgnoreCase)) break;
                current = Path.GetDirectoryName(current);
                if (String.IsNullOrEmpty(current)) throw new IOException("Unexpected ancestry.");
            }
        }
        using (var m = new VerifiedReadHandle(manifest))
        using (var p = new VerifiedReadHandle(payload))
        using (var ms = new MemoryStream(m.ReadVerified(262144), false))
        using (var ps = new MemoryStream(p.ReadVerified(32 * 1024 * 1024), false))
            return VerifyPinned(ms, ps, version, ProductionManifestSha256);
        }
    }
}
