using System;
using System.IO;
using System.Security.Cryptography;

internal static class TransactionRecovery
{
    internal enum State { NotStarted, Prepared, Replaced, RolledBackOrUnchanged, Ambiguous }
    private static bool ValidHash(string hash)
    {
        return hash != null && System.Text.RegularExpressions.Regex.IsMatch(hash, @"\A[0-9a-fA-F]{64}\z");
    }
    private static bool Equal(string a, string b)
    {
        return a != null && b != null && String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    }
    // Inputs must originate from an authenticated transaction record and
    // verified file handles. Null sidecar hashes mean confirmed absence.
    // Classification never authorizes deletion or replacement.
    internal static State Classify(string original, string next, string target, string stage, string rollback)
    {
        if (!ValidHash(original) || !ValidHash(next) || !ValidHash(target) ||
            (stage != null && !ValidHash(stage)) || (rollback != null && !ValidHash(rollback)))
            return State.Ambiguous;
        if (Equal(original,next)) return State.Ambiguous;
        if (Equal(target,original) && stage == null && rollback == null)
            return State.RolledBackOrUnchanged;
        if (Equal(target,original) && Equal(stage,next) && rollback == null)
            return State.Prepared;
        if (Equal(target,next) && stage == null && Equal(rollback,original))
            return State.Replaced;
        return State.Ambiguous;
    }

    // Journal format contains no caller-supplied paths. Integrity and ACL
    // authorization must be established separately before recovery writes.
    internal static byte[] EncodeJournal(string version, string token, string original, string next)
    {
        if (Array.IndexOf(new[] {"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"}, version) < 0 ||
            token == null || !System.Text.RegularExpressions.Regex.IsMatch(token, @"\A[0-9a-f]{32}\z") ||
            !ValidHash(original) || !ValidHash(next) || Equal(original,next))
            throw new InvalidDataException("Invalid journal fields.");
        return System.Text.Encoding.ASCII.GetBytes("OPH1\n" + version + "\n" + token + "\n" + original.ToUpperInvariant() + "\n" + next.ToUpperInvariant() + "\n");
    }
    internal static string[] DecodeJournal(byte[] bytes)
    {
        if (bytes == null || bytes.Length > 256 || bytes.Length == 0)
            throw new InvalidDataException("Invalid journal size.");
        foreach (byte b in bytes) if (b > 127) throw new InvalidDataException("Invalid journal encoding.");
        string[] fields = System.Text.Encoding.ASCII.GetString(bytes).Split('\n');
        if (fields.Length != 6 || fields[0] != "OPH1" || fields[5] != "")
            throw new InvalidDataException("Invalid journal format.");
        byte[] canonical = EncodeJournal(fields[1],fields[2],fields[3],fields[4]);
        if (!System.Linq.Enumerable.SequenceEqual(bytes,canonical))
            throw new InvalidDataException("Noncanonical journal.");
        return fields;
    }
    internal static void SelfTest()
    {
        string a = new string('a',64), b = new string('b',64), c = new string('c',64);
        if (Classify(a,b,a,b,null) != State.Prepared ||
            Classify(a,b,b,null,a) != State.Replaced ||
            Classify(a,b,a,null,null) != State.RolledBackOrUnchanged ||
            Classify(a,b,c,null,a) != State.Ambiguous ||
            Classify(a,b,null,b,a) != State.Ambiguous ||
            Classify(a,b,b,b,a) != State.Ambiguous ||
            Classify(a,a,a,null,null) != State.Ambiguous ||
            Classify(a,b,b,null,c) != State.Ambiguous)
            throw new InvalidOperationException("Recovery classification regression.");
        string token = new string('d',32);
        byte[] journal = EncodeJournal("2.5.3",token,a,b);
        string[] decoded = DecodeJournal(journal);
        if (decoded[1] != "2.5.3" || decoded[2] != token || !Equal(decoded[3],a) || !Equal(decoded[4],b))
            throw new InvalidOperationException("Journal roundtrip failed.");
        foreach (byte[] invalid in new[] {new byte[0], new byte[257], System.Text.Encoding.ASCII.GetBytes("OPH1\n2.5.3\n../bad\n"+a+"\n"+b+"\n"), new byte[]{255}})
        {
            bool rejected = false;
            try { DecodeJournal(invalid); } catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new InvalidOperationException("Invalid journal accepted.");
        }
        Console.WriteLine("RECOVERY_JOURNAL_FORMAT_PASS");
        Console.WriteLine("RECOVERY_CLASSIFICATION_PASS");
    }
}
