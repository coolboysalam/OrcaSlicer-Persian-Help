using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal static class PayloadIntegrityValidator
{
    private const int MaxPayload = 32 * 1024 * 1024;
    private static readonly string[] Versions = { "2.4.2", "2.5.0", "2.5.1", "2.5.2", "2.5.3" };

    // Caller must independently establish trusted manifest provenance and
    // protected paths. This method checks integrity, not authenticity.
    // Returns the exact verified bytes, avoiding a second read of the payload.
    internal static byte[] Verify(Stream manifest, Stream payload, string detectedVersion, bool allowBeta)
    {
        if (Array.IndexOf(Versions, detectedVersion) < 0)
            throw new InvalidDataException("Unsupported exact version.");
        var json = new JavaScriptSerializer { MaxJsonLength = 262144, RecursionLimit = 16 };
        var root = json.DeserializeObject(new System.Text.UTF8Encoding(false, true).GetString(ReadBounded(manifest, 262144))) as Dictionary<string, object>;
        if (root == null || !Object.Equals(root["schema"], 1))
            throw new InvalidDataException("Unsupported manifest schema.");
        var policy = (Dictionary<string, object>)root["policy"];
        if (!Object.Equals(policy["exactVersionOnly"], true) ||
            !Object.Equals(policy["requireSha256"], true) ||
            !Object.Equals(policy["allowUnknownVersion"], false))
            throw new InvalidDataException("Unsafe manifest policy.");
        var versions = (Dictionary<string, object>)root["versions"];
        var entry = (Dictionary<string, object>)versions[detectedVersion];
        string status = entry["status"] as string;
        if (status != "ready" && !(allowBeta && status == "beta-test"))
            throw new InvalidDataException("Package not approved.");
        string expected = entry["sha256"] as string;
        if (expected == null || !Regex.IsMatch(expected, @"\A[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("Invalid SHA256.");
        if (!(entry["sizeBytes"] is int))
            throw new InvalidDataException("Invalid payload size type.");
        int size = (int)entry["sizeBytes"];
        if (size <= 0 || size > MaxPayload)
            throw new InvalidDataException("Invalid payload size.");
        byte[] bytes = ReadBounded(payload, size);
        if (bytes.Length != size) throw new InvalidDataException("Payload size mismatch.");
        using (SHA256 sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            if (!String.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Payload hash mismatch.");
        }
        return bytes;
    }

    private static byte[] ReadBounded(Stream stream, int limit)
    {
        using (var buffer = new MemoryStream())
        {
            byte[] chunk = new byte[8192];
            int count;
            while ((count = stream.Read(chunk, 0, chunk.Length)) != 0)
            {
                if (buffer.Length + count > limit)
                    throw new InvalidDataException("Input exceeds size limit.");
                buffer.Write(chunk, 0, count);
            }
            return buffer.ToArray();
        }
    }
}
