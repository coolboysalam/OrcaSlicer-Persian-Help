using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

// Per-Windows-user HMAC key storage. DPAPI CurrentUser binds ciphertext to the
// current Windows profile; ACLs limit access to that same user.
// This does not protect against malware already running as the same user.
internal sealed class LocalTransactionKey : IDisposable
{
    internal readonly string KeyId;
    internal readonly byte[] Secret;
    internal LocalTransactionKey(string keyId, byte[] secret) { KeyId=keyId; Secret=secret; }
    public void Dispose() { if (Secret != null) Array.Clear(Secret,0,Secret.Length); }
}

internal static class LocalTransactionKeyStore
{
    private const string FileName = "transaction-key.dpapi";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("OrcaSlicerPersianHelp|LocalTransactionKey|v1");

    internal static LocalTransactionKey LoadOrCreate(string rootOverride)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            throw new PlatformNotSupportedException("Windows DPAPI is required.");
        string root = String.IsNullOrEmpty(rootOverride)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrcaSlicerPersianHelp","Security")
            : Path.GetFullPath(rootOverride);
        EnsurePrivateDirectory(root);
        string path = Path.Combine(root,FileName);
        if (File.Exists(path)) return Read(path);
        byte[] secret = new byte[32];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(secret);
        byte[] protectedBytes = null;
        try
        {
            protectedBytes = ProtectedData.Protect(secret,Entropy,DataProtectionScope.CurrentUser);
            try
            {
                using (var stream = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough))
                {
                    stream.Write(protectedBytes,0,protectedBytes.Length);
                    stream.Flush(true);
                }
                ApplyPrivateFileAcl(path);
            }
            catch (IOException)
            {
                if (!File.Exists(path)) throw;
                // Another process won the create race; never overwrite its key.
            }
            return Read(path);
        }
        finally
        {
            Array.Clear(secret,0,secret.Length);
            if (protectedBytes != null) Array.Clear(protectedBytes,0,protectedBytes.Length);
        }
    }

    internal static LocalTransactionKey LoadExisting(string rootOverride)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            throw new PlatformNotSupportedException("Windows DPAPI is required.");
        string root = String.IsNullOrEmpty(rootOverride)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrcaSlicerPersianHelp","Security")
            : Path.GetFullPath(rootOverride);
        string path = Path.Combine(root,FileName);
        if (!File.Exists(path)) throw new FileNotFoundException("Existing transaction key is missing.",path);
        return Read(path);
    }

    private static LocalTransactionKey Read(string path)
    {
        byte[] protectedBytes = File.ReadAllBytes(path);
        if (protectedBytes.Length < 32 || protectedBytes.Length > 4096)
            throw new CryptographicException("Protected transaction key has an invalid size.");
        byte[] secret = null;
        try
        {
            secret = ProtectedData.Unprotect(protectedBytes,Entropy,DataProtectionScope.CurrentUser);
            if (secret.Length != 32) throw new CryptographicException("Transaction key must be 256 bits.");
            using (var sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(secret);
                string keyId = BitConverter.ToString(digest,0,16).Replace("-","").ToLowerInvariant();
                Array.Clear(digest,0,digest.Length);
                return new LocalTransactionKey(keyId,secret);
            }
        }
        catch
        {
            if (secret != null) Array.Clear(secret,0,secret.Length);
            throw;
        }
        finally { Array.Clear(protectedBytes,0,protectedBytes.Length); }
    }

    private static void EnsurePrivateDirectory(string path)
    {
        Directory.CreateDirectory(path);
        DirectorySecurity security = new DirectorySecurity();
        security.SetAccessRuleProtection(true,false);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
        security.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(security);
    }

    private static void ApplyPrivateFileAcl(string path)
    {
        FileSecurity security = new FileSecurity();
        security.SetAccessRuleProtection(true,false);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
        security.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,
            AccessControlType.Allow));
        File.SetAccessControl(path,security);
    }
}
