using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;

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
        expect(HandleRelativeTransactionState.Classify(original,next,null,null,original,true,false,false),
            HandleRelativeTransactionState.State.TargetRemovedForRollback,"target removed before rollback restore");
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
            HandleRelativeTransactionState.State.TargetRemovedForRollback,"missing stage after original moved");
        expect(HandleRelativeTransactionState.Classify(original,next,original,null,null,true,false,false),
            HandleRelativeTransactionState.State.JournaledNoStage,"journal without stage");
        expect(HandleRelativeTransactionState.Classify(original,original,original,null,null,false,false,false),
            HandleRelativeTransactionState.State.Ambiguous,"identical original and next");
        Console.WriteLine("HANDLE_RELATIVE_TRANSACTION_STATE_TESTS_PASS");
    }


    private static string HashText(string value)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(value))).Replace("-", "");
    }

    private static readonly byte[] TestSecret = new byte[] {
        1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,
        17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32
    };
    private const string TestKeyId = "0123456789abcdef0123456789abcdef";

    private static byte[] TestRecord(string type, string version, string token, string originalHash, string nextHash)
    {
        return AuthenticatedTransactionRecord.Encode(type, TestKeyId, version, token,
            originalHash, nextHash, TestSecret);
    }

    private static bool VerifyTestRecord(byte[] record, string type, string version,
        string token, string originalHash, string nextHash)
    {
        return AuthenticatedTransactionRecord.Verify(record, type, TestKeyId, version,
            token, originalHash, nextHash, TestSecret);
    }

    private static string[] FilesWithSuffix(string directory, string suffix)
    {
        string[] all = Directory.GetFiles(directory);
        var selected = new System.Collections.Generic.List<string>();
        foreach (string path in all) if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) selected.Add(path);
        return selected.ToArray();
    }

    private static void TestHandleRelativeTransaction()
    {
        string root = Path.Combine(Path.GetTempPath(), "oph-transaction-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string target = "catalog.mo";
            string original = "original catalog bytes";
            string next = "new verified catalog bytes";
            bool injected = false;
            File.WriteAllText(Path.Combine(root, target), original);
            HandleRelativeCatalogTransaction.Execute(root, target, "2.5.3",
                System.Text.Encoding.UTF8.GetBytes(next), TestRecord);
            Check(File.ReadAllText(Path.Combine(root, target)) == next, "Transaction did not install the new catalog.");
            Check(File.ReadAllText(Path.Combine(root, target + ".universal-2.5.3.previous")) == original,
                "Transaction did not preserve the original backup.");
            Check(!File.Exists(Path.Combine(root, target + ".universal.journal")),
                "Successful transaction left an active journal.");
            Check(FilesWithSuffix(root, ".rollback").Length == 0 &&
                FilesWithSuffix(root, ".stage").Length == 0, "Successful transaction left staging residue.");
            Check(FilesWithSuffix(root, ".commit").Length == 1, "Successful transaction omitted commit evidence.");


            string backupRoot = Path.Combine(root, "crash-after-backup");
            Directory.CreateDirectory(backupRoot);
            File.WriteAllText(Path.Combine(backupRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(backupRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-backup") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(backupRoot, target)) == original &&
                File.Exists(Path.Combine(backupRoot, target + ".universal-2.5.3.previous")) &&
                !File.Exists(Path.Combine(backupRoot, target + ".universal-2.5.3.previous.sha256")),
                "Backup-only crash state is incorrect.");
            HandleRelativeCatalogTransaction.Execute(backupRoot, target, "2.5.3",
                System.Text.Encoding.UTF8.GetBytes(next), TestRecord);
            Check(File.ReadAllText(Path.Combine(backupRoot, target)) == next &&
                File.Exists(Path.Combine(backupRoot, target + ".universal-2.5.3.previous.sha256")),
                "Incomplete backup pair was not safely repaired.");

            string journalRoot = Path.Combine(root, "crash-after-journal");
            Directory.CreateDirectory(journalRoot);
            File.WriteAllText(Path.Combine(journalRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(journalRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-journal") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(journalRoot, target)) == original &&
                File.Exists(Path.Combine(journalRoot, target + ".universal.journal")) &&
                FilesWithSuffix(journalRoot, ".stage").Length == 0,
                "Journal-before-stage crash state is incorrect.");
            Check(HandleRelativeTransactionState.Classify(HashText(original), HashText(next), HashText(original),
                null, null, true, false, false) == HandleRelativeTransactionState.State.JournaledNoStage,
                "Journal-before-stage state classification failed.");

            string stageRoot = Path.Combine(root, "crash-after-stage");
            Directory.CreateDirectory(stageRoot);
            File.WriteAllText(Path.Combine(stageRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(stageRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-stage-flush") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(stageRoot, target)) == original &&
                FilesWithSuffix(stageRoot, ".stage").Length == 1 &&
                File.Exists(Path.Combine(stageRoot, target + ".universal.journal")),
                "Stage-flushed crash state is incorrect.");
            Check(HandleRelativeTransactionState.Classify(HashText(original), HashText(next), HashText(original),
                HashText(next), null, true, false, false) == HandleRelativeTransactionState.State.Prepared,
                "Prepared state classification failed.");

            string crashRoot = Path.Combine(root, "crash-after-move");
            Directory.CreateDirectory(crashRoot);
            File.WriteAllText(Path.Combine(crashRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(crashRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-original-to-rollback") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected, "Fault injection did not stop after original-to-rollback.");
            string[] movedRollback = FilesWithSuffix(crashRoot, ".rollback");
            string[] movedStage = FilesWithSuffix(crashRoot, ".stage");
            Check(!File.Exists(Path.Combine(crashRoot, target)) && movedRollback.Length == 1 &&
                movedStage.Length == 1 && File.Exists(Path.Combine(crashRoot, target + ".universal.journal")),
                "Original-moved crash evidence is incomplete.");
            Check(HandleRelativeTransactionState.Classify(HashText(original), HashText(next), null,
                HashText(next), HashText(original), true, false, false) ==
                HandleRelativeTransactionState.State.OriginalMoved, "Original-moved crash state was not classified.");

            string replacedRoot = Path.Combine(root, "crash-after-replace");
            Directory.CreateDirectory(replacedRoot);
            File.WriteAllText(Path.Combine(replacedRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(replacedRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-stage-to-target") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(replacedRoot, target)) == next &&
                FilesWithSuffix(replacedRoot, ".rollback").Length == 1 &&
                File.Exists(Path.Combine(replacedRoot, target + ".universal.journal")),
                "Replaced-before-commit crash evidence is incomplete.");
            Check(HandleRelativeTransactionState.Classify(HashText(original), HashText(next), HashText(next),
                null, HashText(original), true, false, false) ==
                HandleRelativeTransactionState.State.ReplacedNotCommitted, "Replaced crash state was not classified.");

            string committedRoot = Path.Combine(root, "crash-after-commit");
            Directory.CreateDirectory(committedRoot);
            File.WriteAllText(Path.Combine(committedRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(committedRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-commit-record") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(committedRoot, target)) == next &&
                FilesWithSuffix(committedRoot, ".rollback").Length == 1 &&
                FilesWithSuffix(committedRoot, ".commit").Length == 1 &&
                File.Exists(Path.Combine(committedRoot, target + ".universal.journal")),
                "Committed-cleanup-pending evidence is incomplete.");
            Check(HandleRelativeTransactionState.Classify(HashText(original), HashText(next), HashText(next),
                null, HashText(original), true, true, true) ==
                HandleRelativeTransactionState.State.CommittedCleanupPending,
                "Committed cleanup-pending state was not classified.");

            string cleanupRoot = Path.Combine(root, "crash-after-rollback-cleanup");
            Directory.CreateDirectory(cleanupRoot);
            File.WriteAllText(Path.Combine(cleanupRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(cleanupRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-rollback-cleanup") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(cleanupRoot, target)) == next &&
                FilesWithSuffix(cleanupRoot, ".rollback").Length == 0 &&
                FilesWithSuffix(cleanupRoot, ".commit").Length == 1 &&
                File.Exists(Path.Combine(cleanupRoot, target + ".universal.journal")),
                "Post-rollback-cleanup crash evidence is incorrect.");
            Check(HandleRelativeTransactionState.Classify(HashText(original), HashText(next), HashText(next),
                null, null, true, true, true) ==
                HandleRelativeTransactionState.State.CommittedCleanupPending,
                "Committed state without rollback was not classified.");

            string cleanRoot = Path.Combine(root, "crash-after-journal-cleanup");
            Directory.CreateDirectory(cleanRoot);
            File.WriteAllText(Path.Combine(cleanRoot, target), original);
            injected = false;
            try
            {
                HandleRelativeCatalogTransaction.Execute(cleanRoot, target, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next), TestRecord,
                    point => { if (point == "after-journal-cleanup") throw new IOException("simulated crash"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(cleanRoot, target)) == next &&
                !File.Exists(Path.Combine(cleanRoot, target + ".universal.journal")) &&
                FilesWithSuffix(cleanRoot, ".commit").Length == 1 &&
                FilesWithSuffix(cleanRoot, ".rollback").Length == 0,
                "Post-journal-cleanup state is incorrect.");
            Check(HandleRelativeTransactionState.Classify(HashText(original), HashText(next), HashText(next),
                null, null, false, true, true) ==
                HandleRelativeTransactionState.State.CommittedClean,
                "Clean committed state was not classified.");

            Check(HandleRelativeCatalogRecovery.Recover(journalRoot, target, "2.5.3", VerifyTestRecord) ==
                HandleRelativeCatalogRecovery.Result.JournaledNoStageCleared &&
                File.ReadAllText(Path.Combine(journalRoot, target)) == original &&
                !File.Exists(Path.Combine(journalRoot, target + ".universal.journal")),
                "Journaled-no-stage recovery failed.");

            Check(HandleRelativeCatalogRecovery.Recover(stageRoot, target, "2.5.3", VerifyTestRecord) ==
                HandleRelativeCatalogRecovery.Result.PreparedCleared &&
                File.ReadAllText(Path.Combine(stageRoot, target)) == original &&
                FilesWithSuffix(stageRoot, ".stage").Length == 0 &&
                !File.Exists(Path.Combine(stageRoot, target + ".universal.journal")),
                "Prepared-state recovery failed.");

            Check(HandleRelativeCatalogRecovery.Recover(crashRoot, target, "2.5.3", VerifyTestRecord) ==
                HandleRelativeCatalogRecovery.Result.OriginalRestored &&
                File.ReadAllText(Path.Combine(crashRoot, target)) == original &&
                FilesWithSuffix(crashRoot, ".rollback").Length == 0 &&
                FilesWithSuffix(crashRoot, ".stage").Length == 0,
                "Original-moved recovery failed.");

            bool recoveryInterrupted = false;
            try
            {
                HandleRelativeCatalogRecovery.Recover(replacedRoot, target, "2.5.3", VerifyTestRecord,
                    point => { if (point == "after-uncommitted-target-delete") throw new IOException("simulated recovery crash"); });
            }
            catch (IOException) { recoveryInterrupted = true; }
            Check(recoveryInterrupted && !File.Exists(Path.Combine(replacedRoot, target)) &&
                FilesWithSuffix(replacedRoot, ".rollback").Length == 1,
                "Recovery target-delete fault injection failed.");
            Check(HandleRelativeCatalogRecovery.Recover(replacedRoot, target, "2.5.3", VerifyTestRecord) ==
                HandleRelativeCatalogRecovery.Result.OriginalRestored &&
                File.ReadAllText(Path.Combine(replacedRoot, target)) == original &&
                !File.Exists(Path.Combine(replacedRoot, target + ".universal.journal")),
                "Idempotent recovery after target deletion failed.");

            Check(HandleRelativeCatalogRecovery.Recover(committedRoot, target, "2.5.3", VerifyTestRecord) ==
                HandleRelativeCatalogRecovery.Result.CommittedCleanupCompleted &&
                File.ReadAllText(Path.Combine(committedRoot, target)) == next &&
                FilesWithSuffix(committedRoot, ".rollback").Length == 0 &&
                !File.Exists(Path.Combine(committedRoot, target + ".universal.journal")),
                "Committed cleanup recovery failed.");

            Check(HandleRelativeCatalogRecovery.Recover(cleanupRoot, target, "2.5.3", VerifyTestRecord) ==
                HandleRelativeCatalogRecovery.Result.CommittedCleanupCompleted &&
                File.ReadAllText(Path.Combine(cleanupRoot, target)) == next &&
                !File.Exists(Path.Combine(cleanupRoot, target + ".universal.journal")),
                "Committed cleanup without rollback recovery failed.");

            Check(HandleRelativeCatalogRecovery.Recover(cleanRoot, target, "2.5.3", VerifyTestRecord) ==
                HandleRelativeCatalogRecovery.Result.NoPendingTransaction &&
                File.ReadAllText(Path.Combine(cleanRoot, target)) == next,
                "Clean-state recovery should be idempotent.");
            Console.WriteLine("HANDLE_RELATIVE_TRANSACTION_EXECUTION_TESTS_PASS");
            Console.WriteLine("HANDLE_RELATIVE_TRANSACTION_RECOVERY_TESTS_PASS");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }


    private static void TestLocalDpapiAdapter()
    {
        Check(LocalAuthenticatedTransactionAdapter.SelfTest(),
            "DPAPI-backed authenticated record adapter failed its HMAC test.");
        string root = Path.Combine(Path.GetTempPath(), "oph-dpapi-adapter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            const string leaf = "catalog.mo";
            const string original = "DPAPI adapter original";
            const string next = "DPAPI adapter replacement";
            File.WriteAllText(Path.Combine(root, leaf), original);
            bool injected = false;
            try
            {
                LocalAuthenticatedTransactionAdapter.Execute(root, leaf, "2.5.3",
                    System.Text.Encoding.UTF8.GetBytes(next),
                    point => { if (point == "after-stage-flush") throw new IOException("simulated interruption"); });
            }
            catch (IOException) { injected = true; }
            Check(injected && File.ReadAllText(Path.Combine(root, leaf)) == original,
                "DPAPI adapter did not preserve original catalog before mutation.");
            Check(LocalAuthenticatedTransactionAdapter.Recover(root, leaf, "2.5.3") ==
                HandleRelativeCatalogRecovery.Result.PreparedCleared &&
                File.ReadAllText(Path.Combine(root, leaf)) == original,
                "DPAPI adapter could not authenticate and recover a prepared transaction.");

            LocalAuthenticatedTransactionAdapter.Execute(root, leaf, "2.5.3",
                System.Text.Encoding.UTF8.GetBytes(next));
            Check(File.ReadAllText(Path.Combine(root, leaf)) == next,
                "DPAPI adapter did not install the verified test payload.");
            Check(LocalAuthenticatedTransactionAdapter.Recover(root, leaf, "2.5.3") ==
                HandleRelativeCatalogRecovery.Result.NoPendingTransaction,
                "DPAPI adapter clean-state recovery was not idempotent.");
            Console.WriteLine("LOCAL_DPAPI_HMAC_ADAPTER_TESTS_PASS");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }


    private static int RunDpapiProbe(string[] args)
    {
        if (args == null || args.Length == 0) return -1;
        if (args.Length != 2) return 2;
        string shared = Path.GetFullPath(args[1]);
        string fixture = Path.Combine(shared, "current-user-key.dpapi");
        byte[] entropy = System.Text.Encoding.UTF8.GetBytes("OrcaSlicerPersianHelp|LocalTransactionKey|v1");

        if (args[0] == "--same-user-profile-probe")
        {
            using (var key = LocalTransactionKeyStore.LoadOrCreate(null))
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string data = "UserSid=" + identity.User.Value + Environment.NewLine +
                    "UserProfile=" + profile + Environment.NewLine +
                    "LocalAppData=" + local + Environment.NewLine +
                    "KeyId=" + key.KeyId + Environment.NewLine;
                File.WriteAllText(fixture, data, new System.Text.UTF8Encoding(false));
            }
            return 0;
        }
        if (args[0] == "--cross-user-prepare")
        {
            using (var key = LocalTransactionKeyStore.LoadOrCreate(null)) { }
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OrcaSlicerPersianHelp", "Security");
            File.Copy(Path.Combine(root, "transaction-key.dpapi"), fixture, true);
            return 0;
        }
        if (args[0] == "--same-user-probe")
        {
            using (var key = LocalTransactionKeyStore.LoadExisting(null))
            {
                byte[] protectedBytes = File.ReadAllBytes(fixture);
                byte[] secret = ProtectedData.Unprotect(protectedBytes, entropy, DataProtectionScope.CurrentUser);
                try
                {
                    using (var sha = SHA256.Create())
                    {
                        string id = BitConverter.ToString(sha.ComputeHash(secret), 0, 16).Replace("-", "").ToLowerInvariant();
                        if (!String.Equals(id, key.KeyId, StringComparison.Ordinal)) return 3;
                    }
                }
                finally
                {
                    Array.Clear(protectedBytes, 0, protectedBytes.Length);
                    Array.Clear(secret, 0, secret.Length);
                }
            }
            return 0;
        }
        if (args[0] == "--cross-user-probe")
        {
            byte[] protectedBytes = File.ReadAllBytes(fixture);
            try
            {
                byte[] secret = ProtectedData.Unprotect(protectedBytes, entropy, DataProtectionScope.CurrentUser);
                Array.Clear(secret, 0, secret.Length);
                return 4;
            }
            catch (CryptographicException) { return 0; }
            finally { Array.Clear(protectedBytes, 0, protectedBytes.Length); }
        }
        return -1;
    }

    private static int Main(string[] args)
    {
        int probe = RunDpapiProbe(args);
        if (probe >= 0) return probe;
        TestTransactionStates();
        TestHandleRelativeTransaction();
        TestLocalDpapiAdapter();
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
                MustReject(() => ns.RenameNoReplaceVerified("stage.tmp", "bad-stage.tmp", stagedIdentity,
                    1024, bytes => false), "rename content validator");
                MustReject(() => ns.DeleteVerifiedFile("stage.tmp", stagedIdentity, 1024,
                    bytes => false), "delete content validator");
                Check(File.Exists(Path.Combine(destinationDir, "stage.tmp")),
                    "Failed content validation mutated the stage file.");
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
