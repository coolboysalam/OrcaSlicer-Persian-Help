using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Durable commit record prototype. Integrity checksum detects corruption;
// it is NOT an authenticity signature or authorization to mutate files.
internal static class CommitMarker
{
    internal enum State { Missing, Committed, Ambiguous }
    private static bool ValidHash(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[0-9A-F]{64}\z");
    }
    private static byte[] Canonical(string version, string token, string targetHash)
    {
        if (Array.IndexOf(new[]{"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"},version)<0 ||
            token == null || !Regex.IsMatch(token, @"\A[0-9a-f]{32}\z") || !ValidHash(targetHash))
            throw new InvalidDataException("Invalid commit marker fields.");
        string body = "OPC1\n" + version + "\n" + token + "\n" + targetHash + "\n";
        using (var sha = SHA256.Create())
            return Encoding.ASCII.GetBytes(body + BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(body))).Replace("-","") + "\n");
    }
    internal static byte[] Encode(string version, string token, string targetHash)
    {
        return Canonical(version,token,targetHash);
    }
    internal static string[] Decode(byte[] bytes)
    {
        if (bytes == null || bytes.Length > 256 || bytes.Length == 0)
            throw new InvalidDataException("Invalid commit marker size.");
        foreach(byte b in bytes) if (b>127) throw new InvalidDataException("Invalid marker encoding.");
        string[] fields = Encoding.ASCII.GetString(bytes).Split('\n');
        if(fields.Length!=6 || fields[0]!="OPC1") throw new InvalidDataException("Invalid marker format.");
        byte[] expected = Canonical(fields[1],fields[2],fields[3]);
        if(!System.Linq.Enumerable.SequenceEqual(bytes,expected))
            throw new InvalidDataException("Commit marker checksum mismatch.");
        return fields;
    }
    internal static void WriteDurable(string path, string version, string token, string targetHash)
    {
        byte[] bytes = Encode(version,token,targetHash);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using(var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            stream.Write(bytes,0,bytes.Length);
            stream.Flush(true);
        }
        try
        {
            if(File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    internal static State Classify(byte[] marker, string expectedVersion, string expectedToken, string actualTargetHash)
    {
        if(marker==null) return State.Missing;
        try
        {
            string[] fields=Decode(marker);
            if(fields[1]!=expectedVersion || fields[2]!=expectedToken ||
               !String.Equals(fields[3],actualTargetHash,StringComparison.OrdinalIgnoreCase))
                return State.Ambiguous;
            return State.Committed;
        }
        catch { return State.Ambiguous; }
    }
}
