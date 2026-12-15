using System;
using System.IO;

// Read-only startup decision layer. It never deletes, replaces, or elevates.
internal static class StartupRecoveryDecision
{
    internal enum Action
    {
        NoRecoveryNeeded,
        InstallationCommitted,
        CommittedCleanupPending,
        OriginalIntactCleanupPending,
        RecoveryRequired,
        ManualReviewRequired
    }

    internal static Action Evaluate(string target, string version)
    {
        TransactionRecovery.State state = TransactionRecovery.Inspect(target, version);
        bool journalPresent = File.Exists(target + ".universal.journal");
        switch (state)
        {
            case TransactionRecovery.State.NotStarted:
                return Action.NoRecoveryNeeded;
            case TransactionRecovery.State.Committed:
                return journalPresent ? Action.CommittedCleanupPending : Action.InstallationCommitted;
            case TransactionRecovery.State.RolledBackOrUnchanged:
                return Action.OriginalIntactCleanupPending;
            case TransactionRecovery.State.Prepared:
            case TransactionRecovery.State.Replaced:
                return Action.RecoveryRequired;
            default:
                return Action.ManualReviewRequired;
        }
    }

    internal static bool MustBlockNewInstall(Action action)
    {
        return action == Action.CommittedCleanupPending ||
               action == Action.OriginalIntactCleanupPending ||
               action == Action.RecoveryRequired ||
               action == Action.ManualReviewRequired;
    }
}
