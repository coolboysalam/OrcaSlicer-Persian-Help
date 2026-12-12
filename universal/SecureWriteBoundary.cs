using System;
using System.IO;

internal static class SecureWriteBoundary
{
    // Screening only. Does not authorize writes: directory handles and
    // race-resistant replacement must be implemented before activation.
    internal static void Screen(SecureInstallationResolver.Installation installation)
    {
        if (installation == null) throw new ArgumentNullException("installation");
        string target = ProtectedPathValidator.GetDefaultCatalog();
        if (!String.Equals(target, installation.Catalog, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Unexpected destination.");
        if (Array.IndexOf(new[] {"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"}, installation.Version) < 0)
            throw new IOException("Unsupported version.");
        string directory = Path.GetDirectoryName(target);
        ProtectedPathValidator.ValidateExistingPath(directory);
        ProtectedAclValidator.ScreenExistingObject(directory);
        ScreenFile(target, false);
        string backup = target + ".universal-" + installation.Version + ".previous";
        bool b = ScreenFile(backup, true);
        bool h = ScreenFile(backup + ".sha256", true);
        if (b != h) throw new IOException("Incomplete backup pair.");
        ScreenFile(target + ".universal.lock", true);
        if (ScreenFile(target + ".universal.journal", true))
            throw new IOException("Unresolved transaction journal.");
        foreach (string path in Directory.EnumerateFileSystemEntries(directory, "OrcaSlicer.mo.*"))
        {
            if (path.EndsWith(".stage", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".rollback", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Unresolved transaction residue.");
        }
    }

    private static bool ScreenFile(string path, bool optional)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { if (optional) return false; throw; }
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Unexpected sidecar type.");
        ProtectedPathValidator.ValidateExistingPath(path);
        ProtectedAclValidator.ScreenExistingObject(path);
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            HardLinkValidator.RequireSingleLink(stream.SafeFileHandle);
        return true;
    }
}
