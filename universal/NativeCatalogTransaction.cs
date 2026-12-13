using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static class NativeCatalogTransaction
{
    // Prototype for isolated test fixtures only. Do not invoke elevated until
    // handle-based path, ACL, hard-link and trusted manifest checks are complete.
    private const int Limit = 32 * 1024 * 1024;
    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }
    private static byte[] Read(string path)
    {
        using (var f = new VerifiedReadHandle(path))
            return f.ReadVerified(Limit);
    }
    private static bool MatchesOriginal(string path, string identity, byte[] original)
    {
        using (var file = new VerifiedReadHandle(path))
            return file.Identity == identity && Hash(file.ReadVerified(Limit)) == Hash(original);
    }
    private static void WriteDurable(string path, byte[] bytes)\n    {\n        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";\n        using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough))\n        { stream.Write(bytes,0,bytes.Length); stream.Flush(true); }\n        try { if (File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path); }\n        finally { if (File.Exists(temp)) File.Delete(temp); }\n    }\n    private static void WriteNew(string path, byte[] bytes)
    {
        using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            f.Write(bytes, 0, bytes.Length);
            f.Flush(true);
        }
    }
    private static void RequireOrcaClosed()
    {
        foreach (string name in new[] {"orca-slicer","OrcaSlicer"})
        {
            var processes = System.Diagnostics.Process.GetProcessesByName(name);
            try
            {
                if (processes.Length != 0) throw new IOException("Close OrcaSlicer before continuing.");
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
    }

    internal static void Execute(string target, string version, byte[] verifiedPayload, bool restore, Action<string> fault = null)
    {
        if (Array.IndexOf(new[] {"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"}, version) < 0)
            throw new InvalidDataException("Unsupported version.");
        RequireOrcaClosed();
        using (var directories = new DirectoryProtection(Path.GetDirectoryName(Path.GetFullPath(target))))
        {
        string backup = target + ".universal-" + version + ".previous";
        string checksum = backup + ".sha256";
        using (var gate = new FileStream(target + ".universal.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            HardLinkValidator.RequireSingleLink(gate.SafeFileHandle);
            directories.Revalidate();
            string journal = target + ".universal.journal";
            if (File.Exists(journal)) throw new IOException("Unresolved transaction journal.");
            byte[] original;
            string originalIdentity;
            using (var file = new VerifiedReadHandle(target))
            {
                original = file.ReadVerified(Limit);
                originalIdentity = file.Identity;
            }
            bool hasBackup = File.Exists(backup), hasChecksum = File.Exists(checksum);
            if (hasBackup != hasChecksum) throw new IOException("Incomplete backup pair.");
            byte[] previous = null;
            if (hasBackup)
            {
                previous = Read(backup);
                string expected;
                using (var h = new VerifiedReadHandle(checksum))
                    expected = Encoding.ASCII.GetString(h.ReadVerified(128)).Trim();
                if (!String.Equals(expected, Hash(previous), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Backup integrity failure.");
            }
            if (restore && previous == null) throw new IOException("Backup missing.");
            byte[] next = restore ? previous : verifiedPayload;
            if (next == null || next.Length == 0 || next.Length > Limit)
                throw new InvalidDataException("Invalid payload.");
            if (Hash(original) == Hash(next)) return;
            string token = Guid.NewGuid().ToString("N");
            string stage = target + "." + token + ".stage";
            string rollback = target + "." + token + ".rollback";
            directories.Revalidate();
            WriteNew(journal, LocalAuthenticatedRecordStore.Create(null, "JOURNAL", version, token, Hash(original), Hash(next)));
            try
            {
                if (!hasBackup)
                {
                    WriteNew(backup, original);
                    WriteNew(checksum, Encoding.ASCII.GetBytes(Hash(original)));
                }
                if (fault != null) fault("after-backup");
                WriteNew(stage, next);
                string stageIdentity;
                using (var file = new VerifiedReadHandle(stage))
                {
                    if (Hash(file.ReadVerified(Limit)) != Hash(next)) throw new IOException("Staging verification failed.");
                    stageIdentity = file.Identity;
                }
                if (fault != null) fault("before-replace");
                RequireOrcaClosed();
                using (var file = new VerifiedReadHandle(target))
                    if (file.Identity != originalIdentity || Hash(file.ReadVerified(Limit)) != Hash(original))
                        throw new IOException("Catalog identity or content changed during transaction.");
                using (var file = new VerifiedReadHandle(stage))
                    if (file.Identity != stageIdentity || Hash(file.ReadVerified(Limit)) != Hash(next))
                        throw new IOException("Staging identity or content changed during transaction.");
                directories.Revalidate();
                File.Replace(stage, target, rollback);
                directories.Revalidate();
                if (fault != null) fault("after-replace");
                if (Hash(Read(target)) != Hash(next)) throw new IOException("Replacement verification failed.");
                if (fault != null) fault("after-verification");
            }
            catch
            {
                // If namespace validation fails, preserve evidence and do not roll back by path.
                directories.Revalidate();
                if (File.Exists(rollback))
                {
                    if (!MatchesOriginal(rollback, originalIdentity, original))
                        throw new IOException("Rollback identity or content mismatch; preserving evidence.");
                    if (Hash(Read(target)) != Hash(next))
                        throw new IOException("Replacement content mismatch; preserving evidence.");
                    directories.Revalidate();
                    File.Replace(rollback, target, null);
                }
                directories.Revalidate();
                // Keep journal if the original cannot be verified.
                if (MatchesOriginal(target, originalIdentity, original) && !File.Exists(rollback))
                {
                    if (File.Exists(stage)) File.Delete(stage);
                    File.Delete(journal);
                }
                throw;
            }
            directories.Revalidate();
            if (File.Exists(stage)) throw new IOException("Unexpected staging residue; preserving journal.");
            if (!File.Exists(rollback) || !MatchesOriginal(rollback, originalIdentity, original))
                throw new IOException("Rollback missing or changed; preserving journal.");
            if (Hash(Read(target)) != Hash(next))
                throw new IOException("Final catalog verification failed; preserving journal.");
            // Commit is recorded only after the installed catalog has been re-read and verified.
            directories.Revalidate();
            WriteDurable(target + ".universal.commit", LocalAuthenticatedRecordStore.Create(null, "COMMIT", version, token, Hash(original), Hash(Read(target))));
            directories.Revalidate();
            if (fault != null) fault("after-commit-marker");
            if (fault != null) fault("before-final-cleanup");
            File.Delete(rollback);
            if (fault != null) fault("after-rollback-cleanup");
            File.Delete(journal);
        }
        }
    }
}
