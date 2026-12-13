using System;
using System.IO;
using System.Runtime.InteropServices;

internal static class HandleRelativeNamespaceTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateSymbolicLinkW")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool CreateSymbolicLink(string link, string target, uint flags);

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

    private static void TestTransactionStates()
    {
        string original = new string('A', 64);
        string next = new string('B', 64);
        Action<HandleRelativeTransactionState.State, HandleRelativeTransactionState.State, string> expect =
            (actual, expected, label) =>
            {
                if (actual != expected) throw new Exception("Transaction state mismatch: " + label + " got " + actual);
            };
        expect(HandleRelativeTransactionState.Classify(original,next,original,null,null,false,false,false),
            HandleRelativeTransactionState.State.NoTransaction,"no transaction");
        expect(HandleRelativeTransactionState.Classify(original,next,original,null,null,true,false,false),
            HandleRelativeTransactionState.State.JournaledNoStage,"journaled before stage");
        expect(HandleRelativeTransactionState.Classify(original,next,original,next,null,true,false,false),
            HandleRelativeTransactionState.State.Prepared,"prepared");
        expect(HandleRelativeTransactionState.Classify(original,next,null,next,original,true,false,false),
            HandleRelativeTransactionState.State.OriginalMoved,"original moved");
        expect(HandleRelativeTransactionState.Classify(original,next,next,null,original,true,false,false),
            HandleRelativeTransactionState.State.ReplacedNotCommitted,"replaced before commit");
        expect(HandleRelativeTransactionState.Classify(original,next,next,null,original,true,true,true),
            HandleRelativeTransactionState.State.CommittedCleanupPending,"committed cleanup pending");
        expect(HandleRelativeTransactionState.Classify(original,next,next,null,null,false,true,true),
            HandleRelativeTransactionState.State.CommittedClean,"committed clean");
        expect(HandleRelativeTransactionState.Classify(original,next,next,next,original,true,false,false),
            HandleRelativeTransactionState.State.Ambiguous,"unexpected sidecar");
        expect(HandleRelativeTransactionState.Classify(original,next,next,null,original,true,true,false),
            HandleRelativeTransactionState.State.Ambiguous,"invalid commit record");
        expect(HandleRelativeTransactionState.Classify(original,next,null,null,original,true,false,false),
            HandleRelativeTransactionState.State.Ambiguous,"missing stage after original moved");
        expect(HandleRelativeTransactionState.Classify(original,next,original,null,null,true,false,false),
            HandleRelativeTransactionState.State.Ambiguous,"journal without stage");
        expect(HandleRelativeTransactionState.Classify(original,original,original,null,null,false,false,false),
            HandleRelativeTransactionState.State.Ambiguous,"identical original and next");
        Console.WriteLine("HANDLE_RELATIVE_TRANSACTION_STATE_TESTS_PASS");
    }

    private static int Main()
    {
        TestTransactionStates();
        string root = Path.Combine(Path.GetTempPath(), "oph-handle-relative-" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(root, "source");
        string destinationDir = Path.Combine(root, "destination");
        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(destinationDir);
        try
        {
            string source = Path.Combine(sourceDir, "source.mo");
            string destination = Path.Combine(destinationDir, "renamed.mo");
            File.WriteAllText(source, "verified-catalog-content");
            string identity = HandleRelativeNamespace.GetFileIdentity(source);

            using (var ns = new HandleRelativeNamespace(sourceDir, destinationDir))
            {
                // Retained directory handles omit FILE_SHARE_DELETE, so the trusted
                // parent cannot be renamed while the namespace capability is alive.
                MustReject(() => Directory.Move(destinationDir, destinationDir + ".moved"),
                    "destination directory rename while handle is retained");
                Check(Directory.Exists(destinationDir), "Retained destination directory moved.");
                using (var firstLock = ns.AcquireExclusiveLock("transaction.lock"))
                {
                    MustReject(() => { using (var secondLock = ns.AcquireExclusiveLock("transaction.lock")) { } },
                        "concurrent transaction lock");
                }
                using (var reacquiredLock = ns.AcquireExclusiveLock("transaction.lock"))
                    Check(!reacquiredLock.IsInvalid, "Transaction lock was not released.");

                byte[] stagedBytes = System.Text.Encoding.UTF8.GetBytes("relative-create-write-flush-read");
                string stagedIdentity = ns.CreateNewFile("stage.tmp", stagedBytes);
                Check(stagedIdentity == ns.GetIdentity("stage.tmp"), "Created file identity mismatch.");
                Check(System.Text.Encoding.UTF8.GetString(ns.ReadFile("stage.tmp", 1024)) ==
                    "relative-create-write-flush-read", "Relative read-back mismatch.");
                MustReject(() => ns.CreateNewFile("stage.tmp", stagedBytes), "create must not overwrite an existing leaf");
                Check(System.Text.Encoding.UTF8.GetString(ns.ReadFile("stage.tmp", 1024)) ==
                    "relative-create-write-flush-read", "Create collision modified existing content.");
                ns.DeleteByIdentity("stage.tmp", stagedIdentity);
                Check(!File.Exists(Path.Combine(destinationDir, "stage.tmp")), "Relative create cleanup failed.");

                MustReject(() => ns.RenameNoReplace("source.mo", "renamed.mo", new string('0', 40)),
                    "wrong source identity");
                Check(File.Exists(source) && !File.Exists(destination), "Identity mismatch mutated namespace.");

                ns.RenameNoReplace("source.mo", "renamed.mo", identity);
                Check(!File.Exists(source) && File.ReadAllText(destination) == "verified-catalog-content",
                    "Handle-relative rename failed.");

                string collisionSource = Path.Combine(sourceDir, "collision-source.mo");
                string collisionTarget = Path.Combine(destinationDir, "collision-target.mo");
                File.WriteAllText(collisionSource, "source-collision-test");
                File.WriteAllText(collisionTarget, "existing-target");
                string collisionIdentity = HandleRelativeNamespace.GetFileIdentity(collisionSource);
                MustReject(() => ns.RenameNoReplace("collision-source.mo", "collision-target.mo", collisionIdentity),
                    "destination collision");
                Check(File.ReadAllText(collisionSource) == "source-collision-test" &&
                    File.ReadAllText(collisionTarget) == "existing-target", "Collision changed file contents.");

                MustReject(() => ns.DeleteByIdentity("collision-target.mo", identity), "wrong delete identity");
                Check(File.Exists(collisionTarget), "Identity mismatch deleted a file.");

                ns.DeleteByIdentity("renamed.mo", identity);
                Check(!File.Exists(destination), "Handle-relative delete failed.");

                MustReject(() => ns.RenameNoReplace("../outside.mo", "bad.mo", collisionIdentity),
                    "parent traversal");
                MustReject(() => ns.DeleteByIdentity("..", collisionIdentity), "dot path");
            }

            string hardlinkSource = Path.Combine(sourceDir, "hardlink-source.mo");
            string hardlinkAlias = Path.Combine(sourceDir, "hardlink-alias.mo");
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
