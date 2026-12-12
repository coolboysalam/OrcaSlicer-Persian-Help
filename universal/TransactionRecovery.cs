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
        Console.WriteLine("RECOVERY_CLASSIFICATION_PASS");
    }
}
