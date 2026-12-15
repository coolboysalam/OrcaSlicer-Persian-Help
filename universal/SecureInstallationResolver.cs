using System;
using System.IO;
using Microsoft.Win32;
using System.Text.RegularExpressions;

internal static class SecureInstallationResolver
{
    internal sealed class Installation
    {
        internal readonly string Catalog, Version;
        internal Installation(string catalog, string version) { Catalog = catalog; Version = version; }
    }

    // Read-only screening prototype; not an authorization boundary.
    internal static Installation Resolve()
    {
        if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
            throw new InvalidOperationException("Native architecture helper required.");
        string catalog = ProtectedPathValidator.GetDefaultCatalog();
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OrcaSlicer");
        string exe = Path.Combine(root, "orca-slicer.exe");
        ProtectedPathValidator.ValidateExistingPath(exe);
        string current = catalog;
        string programFiles = Directory.GetParent(root).FullName;
        while (true)
        {
            ProtectedAclValidator.ScreenExistingObject(current);
            if (String.Equals(current, programFiles, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current);
            if (String.IsNullOrEmpty(current)) throw new IOException("Unexpected installation ancestry.");
        }
        ProtectedAclValidator.ScreenExistingObject(exe);
        string version = null;
        foreach (RegistryView view in new[] {RegistryView.Registry64, RegistryView.Registry32})
        {
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var uninstall = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
            {
                if (uninstall == null) continue;
                foreach (string name in uninstall.GetSubKeyNames())
                using (var key = uninstall.OpenSubKey(name))
                {
                    if (key == null || !Object.Equals(key.GetValue("DisplayName"), "OrcaSlicer")) continue;
                    string location = key.GetValue("InstallLocation") as string;
                    if (String.IsNullOrWhiteSpace(location))
                    {
                        string command = key.GetValue("UninstallString") as string ?? "";
                        var match = Regex.Match(command, "^\\s*\"([^\"]+)\"\\s*$");
                        if (!match.Success || !String.Equals(Path.GetFileName(match.Groups[1].Value), "Uninstall.exe", StringComparison.OrdinalIgnoreCase)) continue;
                        location = Path.GetDirectoryName(match.Groups[1].Value);
                    }
                    if (!Path.IsPathRooted(location) || !String.Equals(Path.GetFullPath(location).TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase)) continue;
                    string candidate = key.GetValue("DisplayVersion") as string;
                    if (Array.IndexOf(new[] {"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"}, candidate) < 0)
                        throw new IOException("Unsupported registry version.");
                    if (version != null && version != candidate) throw new IOException("Conflicting machine versions.");
                    version = candidate;
                }
            }
        }
        if (version == null) throw new IOException("No matching machine installation.");
        return new Installation(catalog, version);
    }
}
