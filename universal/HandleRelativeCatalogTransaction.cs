using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Experimental path-free transaction engine. It intentionally leaves evidence
// after any interrupted step; recovery is a separate, not-yet-integrated stage.
internal static class HandleRelativeCatalogTransaction
{
    private const int MaximumCatalogBytes = 32 * 1024 * 1024;

    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }

    private static byte[] ReadOptional(HandleRelativeNamespace ns, string leaf, int limit)
    {
        try { return ns.ReadFile(leaf, limit); }
        catch (FileNotFoundException) { return null; }
    }

    private static void Fault(Action<string> fault, string point)
    {
        if (fault != null) fault(point);
    }

    internal static void Execute(string directory, string targetLeaf, string version,
        byte[] verifiedPayload,
        Func<string, string, string, string, string, byte[]> recordFactory,
        Action<string> fault = null)
    {
        if (String.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Directory is required.");
        if (String.IsNullOrWhiteSpace(targetLeaf) || targetLeaf.IndexOfAny(new[] {'\\','/',':'}) >= 0 ||
            Path.GetFileName(targetLeaf) != targetLeaf || targetLeaf == "." || targetLeaf == "..")
            throw new InvalidDataException("A single target leaf is required.");
        if (Array.IndexOf(new[] {"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"}, version) < 0)
            throw new InvalidDataException("Unsupported catalog version.");
        if (verifiedPayload == null || verifiedPayload.Length == 0 || verifiedPayload.Length > MaximumCatalogBytes)
            throw new InvalidDataException("Verified payload size is invalid.");
        if (recordFactory == null) throw new ArgumentNullException("recordFactory");

        using (var ns = new HandleRelativeNamespace(directory, directory))
        using (SafeFileHandle gate = ns.AcquireExclusiveLock(targetLeaf + ".universal.lock"))
        {
            if (ReadOptional(ns, targetLeaf + ".universal.journal", 1024) != null)
                throw new IOException("An unresolved transaction journal already exists.");

            string originalIdentity;
            byte[] original = ns.ReadFile(targetLeaf, MaximumCatalogBytes, out originalIdentity);
            string originalHash = Hash(original);
            string nextHash = Hash(verifiedPayload);
            if (String.Equals(originalHash, nextHash, StringComparison.OrdinalIgnoreCase)) return;

            string backupLeaf = targetLeaf + ".universal-" + version + ".previous";
            string checksumLeaf = backupLeaf + ".sha256";
            byte[] backup = ReadOptional(ns, backupLeaf, MaximumCatalogBytes);
            byte[] checksum = ReadOptional(ns, checksumLeaf, 128);
            if (backup == null && checksum != null)
                throw new IOException("Backup digest exists without its backup; manual review required.");
            if (backup != null && checksum == null)
            {
                // A crash after the backup flush but before its digest is recoverable
                // only while the live catalog still matches the bytes in that backup.
                if (!String.Equals(Hash(backup), originalHash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Incomplete backup does not match the untouched catalog.");
                ns.CreateNewFile(checksumLeaf, Encoding.ASCII.GetBytes(originalHash));
                Fault(fault, "after-backup-checksum");
            }
            else if (backup != null)
            {
                string expected = Encoding.ASCII.GetString(checksum).Trim();
                if (!String.Equals(expected, Hash(backup), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Existing backup integrity failure.");
            }
            else
            {
                ns.CreateNewFile(backupLeaf, original);
                Fault(fault, "after-backup");
                ns.CreateNewFile(checksumLeaf, Encoding.ASCII.GetBytes(originalHash));
                Fault(fault, "after-backup-checksum");
            }

            string token = Guid.NewGuid().ToString("N");
            string journalLeaf = targetLeaf + ".universal.journal";
            string stageLeaf = targetLeaf + "." + token + ".stage";
            string rollbackLeaf = targetLeaf + "." + token + ".rollback";
            string commitLeaf = targetLeaf + "." + token + ".commit";

            byte[] journal = recordFactory("JOURNAL", version, token, originalHash, nextHash);
            if (journal == null || journal.Length == 0 || journal.Length > 1024)
                throw new InvalidDataException("Authenticated journal record is invalid.");
            string journalIdentity = ns.CreateNewFile(journalLeaf, journal);
            Fault(fault, "after-journal");

            ns.CreateNewFile(stageLeaf, verifiedPayload);
            Fault(fault, "after-stage-flush");
            string stageIdentity;
            byte[] staged = ns.ReadFile(stageLeaf, MaximumCatalogBytes, out stageIdentity);
            if (!String.Equals(Hash(staged), nextHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Staging hash verification failed.");

            string currentTargetIdentity;
            byte[] currentTarget = ns.ReadFile(targetLeaf, MaximumCatalogBytes, out currentTargetIdentity);
            if (!String.Equals(currentTargetIdentity, originalIdentity, StringComparison.Ordinal) ||
                !String.Equals(Hash(currentTarget), originalHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Original catalog changed before namespace mutation.");
            Fault(fault, "before-original-rename");

            ns.RenameNoReplaceVerified(targetLeaf, rollbackLeaf, originalIdentity, MaximumCatalogBytes,
                bytes => String.Equals(Hash(bytes), originalHash, StringComparison.OrdinalIgnoreCase));
            Fault(fault, "after-original-to-rollback");

            ns.RenameNoReplaceVerified(stageLeaf, targetLeaf, stageIdentity, MaximumCatalogBytes,
                bytes => String.Equals(Hash(bytes), nextHash, StringComparison.OrdinalIgnoreCase));
            Fault(fault, "after-stage-to-target");

            string installedIdentity;
            byte[] installed = ns.ReadFile(targetLeaf, MaximumCatalogBytes, out installedIdentity);
            string installedHash = Hash(installed);
            if (!String.Equals(installedHash, nextHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Installed catalog hash verification failed.");
            Fault(fault, "after-target-verification");

            string rollbackIdentity;
            byte[] rollbackBytes = ns.ReadFile(rollbackLeaf, MaximumCatalogBytes, out rollbackIdentity);
            if (!String.Equals(rollbackIdentity, originalIdentity, StringComparison.Ordinal) ||
                !String.Equals(Hash(rollbackBytes), originalHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Rollback file identity or content mismatch.");

            byte[] commit = recordFactory("COMMIT", version, token, originalHash, installedHash);
            if (commit == null || commit.Length == 0 || commit.Length > 1024)
                throw new InvalidDataException("Authenticated commit record is invalid.");
            ns.WithVerifiedFile(targetLeaf, MaximumCatalogBytes,
                (bytes, identity) => String.Equals(identity, installedIdentity, StringComparison.Ordinal) &&
                    String.Equals(Hash(bytes), nextHash, StringComparison.OrdinalIgnoreCase),
                () =>
                {
                    ns.CreateNewFile(commitLeaf, commit);
                    Fault(fault, "after-commit-record");

                    ns.DeleteVerifiedFile(rollbackLeaf, rollbackIdentity, MaximumCatalogBytes,
                        bytes => String.Equals(Hash(bytes), originalHash, StringComparison.OrdinalIgnoreCase));
                    Fault(fault, "after-rollback-cleanup");

                    ns.DeleteVerifiedFile(journalLeaf, journalIdentity, 1024,
                        bytes => System.Linq.Enumerable.SequenceEqual(bytes, journal));
                    Fault(fault, "after-journal-cleanup");
                });
        }
    }
}
