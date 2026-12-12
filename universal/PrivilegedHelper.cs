using System;
using System.IO;
using System.Security.Principal;

internal static class PrivilegedHelper
{
    internal const int InvalidCommand = 2, AccessDenied = 5, NotReady = 50;
    internal static bool ValidOperation(string[] args)
    {
        return args != null && args.Length == 2 &&
            (args[0] == "install" || args[0] == "restore") &&
            args[1] == "desktop-default";
    }

    // Read-only preflight; never authorizes a subsequent path-based write.
    internal static byte[] Preflight(string[] args)
    {
        if (!ValidOperation(args)) throw new ArgumentException("Invalid command.");
        var installation = SecureInstallationResolver.Resolve();
        using (var directories = new DirectoryProtection(Path.GetDirectoryName(installation.Catalog)))
        {
            SecureWriteBoundary.Screen(installation);
            using (var catalog = new VerifiedReadHandle(installation.Catalog))
                catalog.ReadVerified(32 * 1024 * 1024);
            if (args[0] == "install")
                return TrustedManifestResolver.Resolve(installation.Version);
            else
            {
                string backup = installation.Catalog + ".universal-" + installation.Version + ".previous";
                string checksum = backup + ".sha256";
                foreach (string path in new[] {backup, checksum})
                {
                    ProtectedPathValidator.ValidateExistingPath(path);
                    ProtectedAclValidator.ScreenExistingObject(path);
                }
                using (var b = new VerifiedReadHandle(backup))
                using (var h = new VerifiedReadHandle(checksum))
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    byte[] previous = b.ReadVerified(32 * 1024 * 1024);
                    string actual = BitConverter.ToString(sha.ComputeHash(previous)).Replace("-", "");
                    string expected = System.Text.Encoding.ASCII.GetString(h.ReadVerified(128)).Trim();
                    if (!String.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Backup integrity failure.");
                    return previous;
                }
            }
        }
    }

    private static int Main(string[] args)
    {
        if (!ValidOperation(args)) return InvalidCommand;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            if (!new WindowsPrincipal(identity).IsInRole(
                WindowsBuiltInRole.Administrator)) return AccessDenied;
        }
        // Deliberately fail closed until the complete authorization and
        // replacement boundary is implemented and independently tested.
        return NotReady;
    }
}
