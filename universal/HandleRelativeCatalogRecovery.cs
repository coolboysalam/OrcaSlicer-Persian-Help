using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Experimental recovery executor. It uses only retained-directory relative
// operations. The caller must provide a verifier backed by the local DPAPI key.
internal static class HandleRelativeCatalogRecovery
{
    internal enum Result
    {
        NoPendingTransaction,
        JournaledNoStageCleared,
        PreparedCleared,
        OriginalRestored,
        ReplacedRolledBack,
        CommittedCleanupCompleted
    }

    private const int MaximumCatalogBytes = 32 * 1024 * 1024;

    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }

    private static byte[] ReadOptional(HandleRelativeNamespace ns, string leaf, int limit, out string identity)
    {
        try { return ns.ReadFile(leaf, limit, out identity); }
        catch (FileNotFoundException) { identity = null; return null; }
    }

    private static void DeleteIfPresent(HandleRelativeNamespace ns, string leaf, string expectedHash)
    {
        string identity;
        byte[] bytes = ReadOptional(ns, leaf, MaximumCatalogBytes, out identity);
        if (bytes == null) return;
        if (!String.Equals(Hash(bytes), expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Recovery sidecar hash mismatch; preserving evidence: " + leaf);
        string expectedHash = Hash(bytes);
        ns.DeleteVerifiedFile(leaf, identity, MaximumCatalogBytes,
            current => String.Equals(Hash(current), expectedHash, StringComparison.OrdinalIgnoreCase));
    }

    private static void DeleteJournal(HandleRelativeNamespace ns, string leaf, string identity, byte[] journal)
    {
        string expectedHash = Hash(journal);
        ns.DeleteVerifiedFile(leaf, identity, 1024,
            current => String.Equals(Hash(current), expectedHash, StringComparison.OrdinalIgnoreCase));
    }

    internal static Result Recover(string directory, string targetLeaf, string version,
        Func<byte[], string, string, string, string, string, bool> verifyRecord,
        Action<string> fault = null)
    {
        if (verifyRecord == null) throw new ArgumentNullException("verifyRecord");
        if (String.IsNullOrWhiteSpace(directory) || String.IsNullOrWhiteSpace(targetLeaf) ||
            targetLeaf.IndexOfAny(new[] {'\\','/',':'}) >= 0 || Path.GetFileName(targetLeaf) != targetLeaf)
            throw new InvalidDataException("Invalid recovery target.");
        if (Array.IndexOf(new[] {"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"}, version) < 0)
            throw new InvalidDataException("Unsupported recovery version.");

        using (var ns = new HandleRelativeNamespace(directory, directory))
        using (SafeFileHandle gate = ns.AcquireExclusiveLock(targetLeaf + ".universal.lock"))
        {
            string journalIdentity;
            byte[] journal = ReadOptional(ns, targetLeaf + ".universal.journal", 1024, out journalIdentity);
            if (journal == null) return Result.NoPendingTransaction;

            string[] jf = AuthenticatedTransactionRecord.DecodeFields(journal);
            if (jf[1] != "JOURNAL" || jf[3] != version ||
                !verifyRecord(journal, "JOURNAL", jf[3], jf[4], jf[5], jf[6]))
                throw new InvalidDataException("Journal authentication or binding failed; preserving evidence.");

            string token = jf[4], originalHash = jf[5], nextHash = jf[6];
            string stageLeaf = targetLeaf + "." + token + ".stage";
            string rollbackLeaf = targetLeaf + "." + token + ".rollback";
            string commitLeaf = targetLeaf + "." + token + ".commit";

            string targetIdentity, stageIdentity, rollbackIdentity, commitIdentity;
            byte[] target = ReadOptional(ns, targetLeaf, MaximumCatalogBytes, out targetIdentity);
            byte[] stage = ReadOptional(ns, stageLeaf, MaximumCatalogBytes, out stageIdentity);
            byte[] rollback = ReadOptional(ns, rollbackLeaf, MaximumCatalogBytes, out rollbackIdentity);
            byte[] commit = ReadOptional(ns, commitLeaf, 1024, out commitIdentity);

            string targetHash = target == null ? null : Hash(target);
            string stageHash = stage == null ? null : Hash(stage);
            string rollbackHash = rollback == null ? null : Hash(rollback);
            bool commitValid = false;
            if (commit != null)
            {
                string[] cf = AuthenticatedTransactionRecord.DecodeFields(commit);
                commitValid = cf[1] == "COMMIT" && cf[3] == version && cf[4] == token &&
                    String.Equals(cf[5], originalHash, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(cf[6], nextHash, StringComparison.OrdinalIgnoreCase) &&
                    verifyRecord(commit, "COMMIT", version, token, originalHash, nextHash);
                if (!commitValid)
                    throw new InvalidDataException("Commit record authentication or binding failed; preserving evidence.");
            }

            HandleRelativeTransactionState.State state = HandleRelativeTransactionState.Classify(
                originalHash, nextHash, targetHash, stageHash, rollbackHash, true, commit != null, commitValid);

            switch (state)
            {
                case HandleRelativeTransactionState.State.JournaledNoStage:
                    if (!String.Equals(targetHash, originalHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Original catalog mismatch; preserving journal.");
                    DeleteJournal(ns, targetLeaf + ".universal.journal", journalIdentity, journal);
                    if (fault != null) fault("after-journaled-no-stage-cleanup");
                    return Result.JournaledNoStageCleared;

                case HandleRelativeTransactionState.State.Prepared:
                    if (!String.Equals(targetHash, originalHash, StringComparison.OrdinalIgnoreCase) ||
                        !String.Equals(stageHash, nextHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Prepared state hashes changed.");
                    ns.DeleteVerifiedFile(stageLeaf, stageIdentity, MaximumCatalogBytes,
                        bytes => String.Equals(Hash(bytes), nextHash, StringComparison.OrdinalIgnoreCase));
                    if (fault != null) fault("after-prepared-stage-cleanup");
                    DeleteJournal(ns, targetLeaf + ".universal.journal", journalIdentity, journal);
                    return Result.PreparedCleared;

                case HandleRelativeTransactionState.State.OriginalMoved:
                    if (!String.Equals(rollbackHash, originalHash, StringComparison.OrdinalIgnoreCase) ||
                        !String.Equals(stageHash, nextHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Original-moved evidence mismatch.");
                    ns.RenameNoReplaceVerified(rollbackLeaf, targetLeaf, rollbackIdentity, MaximumCatalogBytes,
                        bytes => String.Equals(Hash(bytes), originalHash, StringComparison.OrdinalIgnoreCase));
                    if (fault != null) fault("after-original-restore");
                    VerifyTarget(ns, targetLeaf, originalHash);
                    DeleteIfPresent(ns, stageLeaf, nextHash);
                    DeleteJournal(ns, targetLeaf + ".universal.journal", journalIdentity, journal);
                    return Result.OriginalRestored;

                case HandleRelativeTransactionState.State.TargetRemovedForRollback:
                    if (!String.Equals(rollbackHash, originalHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Rollback evidence mismatch after target removal.");
                    ns.RenameNoReplaceVerified(rollbackLeaf, targetLeaf, rollbackIdentity, MaximumCatalogBytes,
                        bytes => String.Equals(Hash(bytes), originalHash, StringComparison.OrdinalIgnoreCase));
                    if (fault != null) fault("after-original-restore");
                    VerifyTarget(ns, targetLeaf, originalHash);
                    DeleteJournal(ns, targetLeaf + ".universal.journal", journalIdentity, journal);
                    return Result.OriginalRestored;

                case HandleRelativeTransactionState.State.ReplacedNotCommitted:
                    if (!String.Equals(targetHash, nextHash, StringComparison.OrdinalIgnoreCase) ||
                        !String.Equals(rollbackHash, originalHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Uncommitted replacement evidence mismatch.");
                    ns.DeleteVerifiedFile(targetLeaf, targetIdentity, MaximumCatalogBytes,
                        bytes => String.Equals(Hash(bytes), nextHash, StringComparison.OrdinalIgnoreCase));
                    if (fault != null) fault("after-uncommitted-target-delete");
                    ns.RenameNoReplaceVerified(rollbackLeaf, targetLeaf, rollbackIdentity, MaximumCatalogBytes,
                        bytes => String.Equals(Hash(bytes), originalHash, StringComparison.OrdinalIgnoreCase));
                    if (fault != null) fault("after-original-restore");
                    VerifyTarget(ns, targetLeaf, originalHash);
                    DeleteJournal(ns, targetLeaf + ".universal.journal", journalIdentity, journal);
                    return Result.ReplacedRolledBack;

                case HandleRelativeTransactionState.State.CommittedCleanupPending:
                    if (!String.Equals(targetHash, nextHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Committed target does not match authenticated commit record.");
                    if (rollback != null)
                    {
                        if (!String.Equals(rollbackHash, originalHash, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Committed rollback evidence mismatch.");
                        ns.DeleteVerifiedFile(rollbackLeaf, rollbackIdentity, MaximumCatalogBytes,
                            bytes => String.Equals(Hash(bytes), originalHash, StringComparison.OrdinalIgnoreCase));
                        if (fault != null) fault("after-committed-rollback-cleanup");
                    }
                    ns.DeleteByIdentity(targetLeaf + ".universal.journal", journalIdentity);
                    if (fault != null) fault("after-committed-journal-cleanup");
                    return Result.CommittedCleanupCompleted;

                default:
                    throw new InvalidDataException("Ambiguous transaction state; preserving all evidence.");
            }
        }
    }

    private static void VerifyTarget(HandleRelativeNamespace ns, string targetLeaf, string expectedHash)
    {
        byte[] target = ns.ReadFile(targetLeaf, MaximumCatalogBytes);
        if (!String.Equals(Hash(target), expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Recovered original catalog failed hash verification.");
    }
}
