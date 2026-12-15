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
        ValidatePrivateDirectory(root);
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
                ValidatePrivateFile(path);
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
        ValidatePrivateDirectory(root);
        string path = Path.Combine(root,FileName);
        if (!File.Exists(path)) throw new FileNotFoundException("Existing transaction key is missing.",path);
        return Read(path);
    }

    private static LocalTransactionKey Read(string path)
    {
        ValidatePrivateFile(path);
        byte[] protectedBytes;
        using (var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            string identity = HardLinkValidator.RequireSingleLink(stream.SafeFileHandle);
            if (stream.Length < 32 || stream.Length > 4096)
                throw new CryptographicException("Protected transaction key has an invalid size.");
            protectedBytes = new byte[(int)stream.Length];
            int offset = 0;
            while (offset < protectedBytes.Length)
            {
                int read = stream.Read(protectedBytes,offset,protectedBytes.Length-offset);
                if (read <= 0) throw new EndOfStreamException("Protected key changed during read.");
                offset += read;
            }
            if (!String.Equals(identity,HardLinkValidator.RequireSingleLink(stream.SafeFileHandle),StringComparison.Ordinal))
                throw new IOException("Protected key identity changed during read.");
        }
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
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Transaction key directory reparse point rejected.");
        DirectorySecurity security = new DirectorySecurity();
        security.SetAccessRuleProtection(true,false);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
        security.SetOwner(user);
        security.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(security);
        ValidatePrivateDirectory(path);
    }

    private static void ValidatePrivateDirectory(string path)
    {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Transaction key directory reparse point rejected.");
        DirectorySecurity security = Directory.GetAccessControl(path,AccessControlSections.Owner | AccessControlSections.Access);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
        if (!security.AreAccessRulesProtected ||
            !user.Equals((SecurityIdentifier)security.GetOwner(typeof(SecurityIdentifier))))
            throw new UnauthorizedAccessException("Transaction key directory owner or inheritance is invalid.");
        var rules = security.GetAccessRules(true,true,typeof(SecurityIdentifier));
        if (rules.Count != 1) throw new UnauthorizedAccessException("Unexpected transaction key directory ACL.");
        var rule = rules[0] as FileSystemAccessRule;
        if (rule == null || !user.Equals((SecurityIdentifier)rule.IdentityReference) ||
            rule.AccessControlType != AccessControlType.Allow ||
            (rule.FileSystemRights & FileSystemRights.FullControl) != FileSystemRights.FullControl)
            throw new UnauthorizedAccessException("Transaction key directory ACL is not private.");
    }

    private static void ApplyPrivateFileAcl(string path)
    {
        FileSecurity security = new FileSecurity();
        security.SetAccessRuleProtection(true,false);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
        security.SetOwner(user);
        security.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,
            AccessControlType.Allow));
        File.SetAccessControl(path,security);
        ValidatePrivateFile(path);
    }

    private static void ValidatePrivateFile(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Transaction key file is missing.",path);
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Transaction key must be a regular non-reparse file.");
        FileSecurity security = File.GetAccessControl(path,AccessControlSections.Owner | AccessControlSections.Access);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
        if (!security.AreAccessRulesProtected ||
            !user.Equals((SecurityIdentifier)security.GetOwner(typeof(SecurityIdentifier))))
            throw new UnauthorizedAccessException("Transaction key file owner or inheritance is invalid.");
        var rules = security.GetAccessRules(true,true,typeof(SecurityIdentifier));
        if (rules.Count != 1) throw new UnauthorizedAccessException("Unexpected transaction key file ACL.");
        var rule = rules[0] as FileSystemAccessRule;
        if (rule == null || !user.Equals((SecurityIdentifier)rule.IdentityReference) ||
            rule.AccessControlType != AccessControlType.Allow ||
            (rule.FileSystemRights & FileSystemRights.FullControl) != FileSystemRights.FullControl)
            throw new UnauthorizedAccessException("Transaction key file ACL is not private.");
    }
}
