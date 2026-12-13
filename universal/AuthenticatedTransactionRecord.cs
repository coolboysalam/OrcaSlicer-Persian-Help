using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Authenticates per-user transaction metadata with HMAC-SHA256.
// The 256-bit key must be generated locally and protected by DPAPI + restrictive ACLs.
// This is not a publisher signature and must not be used to authenticate release payloads.
internal static class AuthenticatedTransactionRecord
{
    internal static byte[] Encode(string recordType, string keyId, string version,
        string token, string originalHash, string targetHash, byte[] secret)
    {
        Validate(recordType,keyId,version,token,originalHash,targetHash,secret);
        string body = "OPTA1\n" + recordType + "\n" + keyId + "\n" + version + "\n" +
            token + "\n" + originalHash.ToUpperInvariant() + "\n" + targetHash.ToUpperInvariant() + "\n";
        byte[] payload = Encoding.ASCII.GetBytes(body);
        byte[] mac;
        using (var hmac = new HMACSHA256(secret)) mac = hmac.ComputeHash(payload);
        return Encoding.ASCII.GetBytes(body + ToHex(mac) + "\n");
    }

    internal static string[] DecodeFields(byte[] record)
    {
        if (record == null || record.Length > 512 || record.Length == 0)
            throw new InvalidDataException("Invalid authenticated record size.");
        foreach (byte b in record) if (b > 127) throw new InvalidDataException("Invalid authenticated record encoding.");
        string[] fields = Encoding.ASCII.GetString(record).Split('\\n');
        if (fields.Length != 9 || fields[0] != "OPTA1" || fields[8] != "" ||
            (fields[1] != "JOURNAL" && fields[1] != "COMMIT") ||
            !Regex.IsMatch(fields[2], @"\\A[0-9a-f]{32}\\z") ||
            !Regex.IsMatch(fields[4], @"\\A[0-9a-f]{32}\\z") ||
            !Regex.IsMatch(fields[5], @"\\A[0-9A-F]{64}\\z") ||
            !Regex.IsMatch(fields[6], @"\\A[0-9A-F]{64}\\z") ||
            !Regex.IsMatch(fields[7], @"\\A[0-9A-F]{64}\\z"))
            throw new InvalidDataException("Malformed authenticated transaction record.");
        return fields;
    }

    internal static bool Verify(byte[] record, string expectedType, string expectedKeyId,
        string expectedVersion, string expectedToken, string expectedOriginalHash,
        string expectedTargetHash, byte[] secret)
    {
        if (record == null || record.Length > 512 || record.Length == 0) return false;
        try
        {
            Validate(expectedType,expectedKeyId,expectedVersion,expectedToken,
                expectedOriginalHash,expectedTargetHash,secret);
            foreach (byte b in record) if (b > 127) return false;
            string[] fields = Encoding.ASCII.GetString(record).Split('\n');
            if (fields.Length != 9 || fields[0] != "OPTA1" || fields[8] != "") return false;
            if (fields[1] != expectedType || fields[2] != expectedKeyId ||
                fields[3] != expectedVersion || fields[4] != expectedToken ||
                fields[5] != expectedOriginalHash.ToUpperInvariant() ||
                fields[6] != expectedTargetHash.ToUpperInvariant()) return false;
            if (!Regex.IsMatch(fields[7], @"\A[0-9A-F]{64}\z")) return false;
            string body = String.Join("\n", new[]{fields[0],fields[1],fields[2],fields[3],fields[4],fields[5],fields[6],""});
            byte[] payload = Encoding.ASCII.GetBytes(body);
            byte[] expected;
            using (var hmac = new HMACSHA256(secret)) expected = hmac.ComputeHash(payload);
            byte[] actual = FromHex(fields[7]);
            return ConstantTimeEquals(expected,actual);
        }
        catch (Exception) { return false; }
    }

    private static void Validate(string type, string keyId, string version, string token,
        string original, string target, byte[] secret)
    {
        if (type != "JOURNAL" && type != "COMMIT") throw new InvalidDataException("Invalid record type.");
        if (keyId == null || !Regex.IsMatch(keyId, @"\A[0-9a-f]{32}\z")) throw new InvalidDataException("Invalid key ID.");
        if (Array.IndexOf(new[]{"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"},version)<0)
            throw new InvalidDataException("Unsupported version.");
        if (token == null || !Regex.IsMatch(token, @"\A[0-9a-f]{32}\z")) throw new InvalidDataException("Invalid transaction token.");
        if (!ValidHash(original) || !ValidHash(target) ||
            String.Equals(original,target,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid transaction hashes.");
        if (secret == null || secret.Length != 32) throw new InvalidDataException("HMAC key must be 256 bits.");
    }

    private static bool ValidHash(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z");
    }
    private static string ToHex(byte[] bytes)
    {
        return BitConverter.ToString(bytes).Replace("-","");
    }
    private static byte[] FromHex(string value)
    {
        byte[] result = new byte[value.Length/2];
        for (int i=0;i<result.Length;i++) result[i]=Convert.ToByte(value.Substring(i*2,2),16);
        return result;
    }
    private static bool ConstantTimeEquals(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        int diff = 0;
        for (int i=0;i<a.Length;i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }
}
