using System;
using System.IO;
using System.Security.Cryptography;

// Narrow adapter joining the per-user DPAPI key store to the HMAC record codec.
// It does not replace the legacy journal/commit-marker writers yet.
internal static class LocalAuthenticatedRecordStore
{
    internal static byte[] Create(string root, string recordType, string version, string token,
        string originalHash, string targetHash)
    {
        using (LocalTransactionKey key = LocalTransactionKeyStore.LoadOrCreate(root))
            return AuthenticatedTransactionRecord.Encode(recordType,key.KeyId,version,token,
                originalHash,targetHash,key.Secret);
    }

    internal static bool Verify(string root, byte[] record, string recordType, string version,
        string token, string originalHash, string targetHash)
    {
        try
        {
            using (LocalTransactionKey key = LocalTransactionKeyStore.LoadExisting(root))
                return AuthenticatedTransactionRecord.Verify(record,recordType,key.KeyId,version,
                    token,originalHash,targetHash,key.Secret);
        }
        catch (FileNotFoundException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (CryptographicException) { return false; }
    }
}
