using System;
using System.IO;
using System.Runtime.InteropServices;

internal static class HandleRelativeNamespaceTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateHardLinkW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string link, string existing, IntPtr reserved);

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    private static void MustReject(Action action, string message)
    {
        try { action(); }
        catch (Exception) { return; }
        throw new Exception("Expected rejection: " + message);
    }

    private static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "oph-handle-relative-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "source.mo");
            string destination = Path.Combine(root, "renamed.mo");
            File.WriteAllText(source, "verified-catalog-content");
            string identity = HandleRelativeNamespace.GetFileIdentity(source);

            using (var ns = new HandleRelativeNamespace(root))
            {
                MustReject(() => ns.RenameNoReplace("source.mo", "renamed.mo", new string('0', 40)),
                    "wrong source identity");
                Check(File.Exists(source) && !File.Exists(destination), "Identity mismatch mutated namespace.");

                ns.RenameNoReplace("source.mo", "renamed.mo", identity);
                Check(!File.Exists(source) && File.ReadAllText(destination) == "verified-catalog-content",
                    "Handle-relative rename failed.");

                string second = Path.Combine(root, "second.mo");
                File.WriteAllText(second, "collision");
                string secondIdentity = HandleRelativeNamespace.GetFileIdentity(second);
                MustReject(() => ns.RenameNoReplace("renamed.mo", "second.mo", identity),
                    "destination collision");
                Check(File.ReadAllText(destination) == "verified-catalog-content" &&
                    File.ReadAllText(second) == "collision", "Collision changed file contents.");

                MustReject(() => ns.DeleteByIdentity("second.mo", identity), "wrong delete identity");
                Check(File.Exists(second), "Identity mismatch deleted a file.");

                ns.DeleteByIdentity("renamed.mo", identity);
                Check(!File.Exists(destination), "Handle-relative delete failed.");

                MustReject(() => ns.RenameNoReplace("../outside.mo", "bad.mo", secondIdentity),
                    "parent traversal");
                MustReject(() => ns.DeleteByIdentity("..", secondIdentity), "dot path");
            }

            // Multiple hard links are rejected before namespace mutation.
            string hardlinkSource = Path.Combine(root, "hardlink-source.mo");
            string hardlinkAlias = Path.Combine(root, "hardlink-alias.mo");
            File.WriteAllText(hardlinkSource, "do-not-rename");
            if (CreateHardLink(hardlinkAlias, hardlinkSource, IntPtr.Zero))
            {
                MustReject(() => HandleRelativeNamespace.GetFileIdentity(hardlinkSource),
                    "multiply-linked file");
                Check(File.Exists(hardlinkSource) && File.Exists(hardlinkAlias),
                    "Hard-link rejection changed namespace.");
            }
            Console.WriteLine("HANDLE_RELATIVE_NAMESPACE_TESTS_PASS");
            return 0;
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
