using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Detached RSA/SHA-256 signature verifier for transaction records.
// Production private keys must remain offline; this class contains no signing key.
internal static class TransactionRecordSignature
{
    internal static byte[] CanonicalPayload(string version, string token, string originalHash, string targetHash)
    {
        if (Array.IndexOf(new[]{"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"},version)<0 ||
            token == null || !Regex.IsMatch(token, @"\A[0-9a-f]{32}\z") ||
            !ValidHash(originalHash) || !ValidHash(targetHash) ||
            String.Equals(originalHash,targetHash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid signed transaction fields.");
        string body = "ORCA-PERSIAN-TRANSACTION-V1\n" + version + "\n" + token + "\n" +
            originalHash.ToUpperInvariant() + "\n" + targetHash.ToUpperInvariant() + "\n";
        return Encoding.ASCII.GetBytes(body);
    }

    private static bool ValidHash(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z");
    }

    internal static bool Verify(string version, string token, string originalHash, string targetHash,
        byte[] signature, string publicKeyXml)
    {
        if (signature == null || signature.Length != 256 || String.IsNullOrEmpty(publicKeyXml))
            return false;
        try
        {
            byte[] payload = CanonicalPayload(version,token,originalHash,targetHash);
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(publicKeyXml);
                if (rsa.KeySize != 2048) return false;
                return rsa.VerifyData(payload, CryptoConfig.MapNameToOID("SHA256"), signature);
            }
        }
        catch (CryptographicException) { return false; }
        catch (InvalidDataException) { return false; }
        catch (ArgumentException) { return false; }
    }
}
