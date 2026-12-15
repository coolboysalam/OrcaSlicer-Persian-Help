using System;
using System.IO;

internal static class ProtectedPathValidator
{
    // Preliminary read-only checks. Not an authorization boundary:
    // ACL, ownership, hard links and handle-based race protection remain required.
    internal static string GetDefaultCatalog()
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (String.IsNullOrEmpty(programFiles) || !Path.IsPathRooted(programFiles))
            throw new InvalidOperationException("Program Files unavailable.");
        string root = Path.GetFullPath(Path.Combine(programFiles, "OrcaSlicer"));
        string catalog = Path.Combine(root, @"resources\i18n\en\OrcaSlicer.mo");
        ValidateExistingPath(catalog);
        if ((File.GetAttributes(catalog) & FileAttributes.Directory) != 0)
            throw new IOException("Catalog is not a file.");
        return catalog;
    }

    internal static void ValidateExistingPath(string path)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full);
        if (String.IsNullOrEmpty(root) || root.Length != 3 || root[1] != ':')
            throw new IOException("Only local drive paths are supported.");
        if (new DriveInfo(root).DriveType != DriveType.Fixed)
            throw new IOException("Fixed drive required.");
        string current = root;
        CheckAttributes(current, true);
        string[] parts = full.Substring(root.Length).Split(
            new char[] { Path.DirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].IndexOf(':') >= 0)
                throw new IOException("Alternate data streams are not supported.");
            current = Path.Combine(current, parts[i]);
            CheckAttributes(current, i < parts.Length - 1);
        }
    }

    private static void CheckAttributes(string path, bool directoryRequired)
    {
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Reparse point rejected: " + path);
        if (directoryRequired && (attributes & FileAttributes.Directory) == 0)
            throw new IOException("Expected directory: " + path);
    }
}
