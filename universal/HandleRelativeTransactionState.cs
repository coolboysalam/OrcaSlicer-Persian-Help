using System;
using System.Text.RegularExpressions;

// Pure classifier only. It never authorizes filesystem mutations.
// All hashes and marker flags must be derived from authenticated records and
// verified relative file handles by the caller.
internal static class HandleRelativeTransactionState
{
    internal enum State
    {
        NoTransaction,
        JournaledNoStage,
        Prepared,
        OriginalMoved,
        TargetRemovedForRollback,
        ReplacedNotCommitted,
        CommittedCleanupPending,
        CommittedClean,
        Ambiguous
    }

    private static bool ValidHash(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[0-9A-Fa-f]{64}\z");
    }

    private static bool Same(string a, string b)
    {
        return a != null && b != null && String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    internal static State Classify(string originalHash, string nextHash, string targetHash,
        string stageHash, string rollbackHash, bool journalPresent,
        bool commitPresent, bool commitValid)
    {
        if (!ValidHash(originalHash) || !ValidHash(nextHash) || Same(originalHash, nextHash) ||
            (targetHash != null && !ValidHash(targetHash)) ||
            (stageHash != null && !ValidHash(stageHash)) ||
            (rollbackHash != null && !ValidHash(rollbackHash)) ||
            (commitValid && !commitPresent))
            return State.Ambiguous;

        if (commitPresent && !commitValid) return State.Ambiguous;

        if (!journalPresent)
        {
            if (commitPresent && commitValid && Same(targetHash, nextHash) &&
                stageHash == null && rollbackHash == null)
                return State.CommittedClean;
            if (!commitPresent && !commitValid && Same(targetHash, originalHash) &&
                stageHash == null && rollbackHash == null)
                return State.NoTransaction;
            return State.Ambiguous;
        }

        if (commitPresent && commitValid && Same(targetHash, nextHash) &&
            stageHash == null && (rollbackHash == null || Same(rollbackHash, originalHash)))
            return State.CommittedCleanupPending;

        if (!commitPresent && !commitValid &&
            Same(targetHash, originalHash) && stageHash == null && rollbackHash == null)
            return State.JournaledNoStage;

        if (!commitPresent && !commitValid &&
            Same(targetHash, originalHash) && Same(stageHash, nextHash) && rollbackHash == null)
            return State.Prepared;

        if (!commitPresent && !commitValid &&
            targetHash == null && Same(stageHash, nextHash) && Same(rollbackHash, originalHash))
            return State.OriginalMoved;

        if (!commitPresent && !commitValid &&
            targetHash == null && stageHash == null && Same(rollbackHash, originalHash))
            return State.TargetRemovedForRollback;

        if (!commitPresent && !commitValid &&
            Same(targetHash, nextHash) && stageHash == null && Same(rollbackHash, originalHash))
            return State.ReplacedNotCommitted;

        return State.Ambiguous;
    }
}
