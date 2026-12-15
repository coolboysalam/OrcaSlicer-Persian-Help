using System;
using System.IO;
using System.Security.Cryptography;

internal static class TransactionRecovery
{
    internal enum State { NotStarted, Prepared, Replaced, Committed, RolledBackOrUnchanged, Ambiguous }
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
    // Read-only inspection for isolated fixtures. Never authorizes writes.
    private static string InspectHash(string path, bool optional)
    {
        try
        {
            using (var file = new VerifiedReadHandle(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file.ReadVerified(32 * 1024 * 1024))).Replace("-", "");
        }
        catch (FileNotFoundException) { if (optional) return null; throw; }
    }
    internal static State Inspect(string target, string version)
    {
        try
        {
            using (var directories = new DirectoryProtection(Path.GetDirectoryName(Path.GetFullPath(target))))
            {
                string targetHash = InspectHash(target,false);
                string markerPath = target + ".universal.commit";
                string journalPath = target + ".universal.journal";
                string[] fields;
                try
                {
                    byte[] journalBytes;
                    using (var journal = new VerifiedReadHandle(journalPath))
                        journalBytes = journal.ReadVerified(512);
                    string[] authenticated = AuthenticatedTransactionRecord.DecodeFields(journalBytes);
                    if (authenticated[1] != "JOURNAL" ||
                        !LocalAuthenticatedRecordStore.Verify(null,journalBytes,"JOURNAL",authenticated[3],
                            authenticated[4],authenticated[5],authenticated[6]))
                        return State.Ambiguous;
                    fields = new[]{"OPH1",authenticated[3],authenticated[4],authenticated[5],authenticated[6],""};
                }
                catch (FileNotFoundException)
                {
                    try
                    {
                        byte[] completedMarker;
                        using (var marker = new VerifiedReadHandle(markerPath))
                            completedMarker = marker.ReadVerified(512);
                        string[] markerFields = AuthenticatedTransactionRecord.DecodeFields(completedMarker);
                        return markerFields[1] == "COMMIT" && markerFields[3] == version &&
                            LocalAuthenticatedRecordStore.Verify(null,completedMarker,"COMMIT",markerFields[3],
                                markerFields[4],markerFields[5],markerFields[6]) &&
                            Equal(markerFields[6],targetHash)
                            ? State.Committed : State.Ambiguous;
                    }
                    catch (FileNotFoundException) { return State.NotStarted; }
                }
                if (fields[1] != version) return State.Ambiguous;
                string prefix = target + "." + fields[2];
                if (File.Exists(markerPath))
                {
                    byte[] markerBytes;
                    using (var marker = new VerifiedReadHandle(markerPath))
                        markerBytes = marker.ReadVerified(512);
                    string[] markerFields = AuthenticatedTransactionRecord.DecodeFields(markerBytes);
                    bool markerAuthenticated = markerFields[1] == "COMMIT" &&
                        LocalAuthenticatedRecordStore.Verify(null,markerBytes,"COMMIT",markerFields[3],
                            markerFields[4],markerFields[5],markerFields[6]);
                    if (!markerAuthenticated || markerFields[3] != fields[1] ||
                        !Equal(markerFields[5],fields[3])) return State.Ambiguous;
                    if (markerFields[4] == fields[2])
                        return Equal(markerFields[6],targetHash) ? State.Committed : State.Ambiguous;
                    // A valid marker from the immediately preceding transaction is allowed
                    // only when its committed target hash equals this transaction's original hash.
                    if (!Equal(markerFields[6],fields[3])) return State.Ambiguous;
                }
                return Classify(fields[3], fields[4], targetHash,
                    InspectHash(prefix + ".stage",true), InspectHash(prefix + ".rollback",true));
            }
        }
        catch (Exception) { return State.Ambiguous; }
    }
    // Conservative authenticated prototype recovery. This is intentionally not
    // wired to the privileged helper: path-based cleanup still needs a native
    // handle-relative implementation before production/elevated use.
    internal static State RecoverAuthenticatedPrototype(string target, string version)
    {
        string fullTarget = Path.GetFullPath(target);
        string directory = Path.GetDirectoryName(fullTarget);
        using (var directories = new DirectoryProtection(directory))
        using (var gate = new FileStream(fullTarget+".universal.lock",FileMode.OpenOrCreate,
            FileAccess.ReadWrite,FileShare.None))
        {
            HardLinkValidator.RequireSingleLink(gate.SafeFileHandle);
            directories.Revalidate();
            State state = Inspect(fullTarget,version);
            if (state == State.Ambiguous || state == State.NotStarted)
            {
                if (state == State.NotStarted) return state;
                throw new InvalidDataException("Ambiguous transaction; manual review required.");
            }

            string journalPath = fullTarget+".universal.journal";
            if (!File.Exists(journalPath))
            {
                if (state == State.Committed) return state;
                throw new InvalidDataException("Authenticated journal is missing.");
            }
            byte[] journalBytes;
            using (var journal = new VerifiedReadHandle(journalPath))
                journalBytes = journal.ReadVerified(512);
            string[] fields = AuthenticatedTransactionRecord.DecodeFields(journalBytes);
            if (fields[1] != "JOURNAL" || fields[3] != version ||
                !LocalAuthenticatedRecordStore.Verify(null,journalBytes,"JOURNAL",fields[3],
                    fields[4],fields[5],fields[6]))
                throw new InvalidDataException("Journal authentication failed.");

            string prefix = fullTarget+"."+fields[4];
            string stage = prefix+".stage";
            string rollback = prefix+".rollback";
            string originalHash = fields[5], nextHash = fields[6];
            string targetHash = InspectHash(fullTarget,false);
            string stageHash = InspectHash(stage,true);
            string rollbackHash = InspectHash(rollback,true);
            State exact = Classify(originalHash,nextHash,targetHash,stageHash,rollbackHash);
            if (state == State.Committed)
            {
                // Commit marker already authenticates the installed target.
                if (!Equal(targetHash,nextHash))
                    throw new InvalidDataException("Committed target does not match journal.");
                if (stageHash != null)
                {
                    if (!Equal(stageHash,nextHash)) throw new InvalidDataException("Unexpected stage content.");
                    directories.Revalidate();
                    File.Delete(stage);
                }
                if (rollbackHash != null)
                {
                    if (!Equal(rollbackHash,originalHash)) throw new InvalidDataException("Unexpected rollback content.");
                    directories.Revalidate();
                    File.Delete(rollback);
                }
            }
            else if (exact == State.Replaced)
            {
                if (!Equal(rollbackHash,originalHash) || stageHash != null)
                    throw new InvalidDataException("Rollback evidence does not match authenticated journal.");
                directories.Revalidate();
                File.Replace(rollback,fullTarget,null);
                directories.Revalidate();
                if (!Equal(InspectHash(fullTarget,false),originalHash))
                    throw new IOException("Rollback verification failed; journal preserved.");
            }
            else if (exact == State.Prepared || exact == State.RolledBackOrUnchanged)
            {
                if (exact == State.Prepared)
                {
                    if (!Equal(stageHash,nextHash) || rollbackHash != null)
                        throw new InvalidDataException("Prepared transaction sidecars are inconsistent.");
                    directories.Revalidate();
                    File.Delete(stage);
                }
                if (!Equal(InspectHash(fullTarget,false),originalHash))
                    throw new IOException("Original catalog verification failed; journal preserved.");
            }
            else
                throw new InvalidDataException("Transaction state is not safely recoverable.");

            directories.Revalidate();
            if (File.Exists(journalPath)) File.Delete(journalPath);
            directories.Revalidate();
            if (File.Exists(journalPath))
                throw new IOException("Journal cleanup did not complete.");
            return state;
        }
    }

    // Fixture-only recovery: legacy-format tests only; never called by the privileged entry point.
    // Caller owns the isolated directory; journal authenticity is not established.
    private static void RecoverFixture(string target, string version)
    {
        using (var directories = new DirectoryProtection(Path.GetDirectoryName(Path.GetFullPath(target))))
        using (var gate = new FileStream(target+".universal.lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            HardLinkValidator.RequireSingleLink(gate.SafeFileHandle);
            string journalPath = target+".universal.journal";
            string[] fields;
            using (var journal = new VerifiedReadHandle(journalPath))
                fields = DecodeJournal(journal.ReadVerified(256));
            if (fields[1] != version) throw new InvalidDataException("Journal version mismatch.");
            string prefix = target+"."+fields[2];
            string stage = prefix+".stage", rollback = prefix+".rollback";
            State state = Classify(fields[3],fields[4],InspectHash(target,false),InspectHash(stage,true),InspectHash(rollback,true));
            if (state == State.Ambiguous) throw new InvalidDataException("Ambiguous recovery state.");
            if (state == State.Replaced)
                File.Replace(rollback,target,null);
            if (!Equal(InspectHash(target,false),fields[3]))
                throw new IOException("Recovery verification failed.");
            if (state == State.Prepared) File.Delete(stage);
            File.Delete(journalPath);
        }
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
            Classify(a,b,b,null,c) != State.Ambiguous ||
            Classify(a,b,b,null,null) != State.Ambiguous ||
            Classify(a,b,a,c,null) != State.Ambiguous ||
            Classify(a,b,a,null,a) != State.Ambiguous ||
            Classify(a,b,a,"invalid",null) != State.Ambiguous)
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
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string target = Path.Combine(root,"OrcaSlicer.mo");
            byte[] oldBytes = new byte[]{1,2,3}, newBytes = new byte[]{4,5,6};
            string oldHash, newHash;
            using (var sha = SHA256.Create())
            {
                oldHash = BitConverter.ToString(sha.ComputeHash(oldBytes)).Replace("-","");
                newHash = BitConverter.ToString(sha.ComputeHash(newBytes)).Replace("-","");
            }
            File.WriteAllBytes(target,oldBytes);
            if (StartupRecoveryDecision.Evaluate(target,"2.5.3") != StartupRecoveryDecision.Action.NoRecoveryNeeded) throw new IOException("No-transaction startup decision failed.");
            File.WriteAllBytes(target+".universal.journal",LocalAuthenticatedRecordStore.Create(null,"JOURNAL","2.5.3",token,oldHash,newHash));
            string stage = target+"."+token+".stage", rollback = target+"."+token+".rollback";
            if (Inspect(target,"2.5.3") != State.RolledBackOrUnchanged) throw new IOException("Unchanged inspection failed.");
            if (StartupRecoveryDecision.Evaluate(target,"2.5.3") != StartupRecoveryDecision.Action.OriginalIntactCleanupPending) throw new IOException("Unchanged startup decision failed.");
            File.WriteAllBytes(stage,newBytes);
            if (Inspect(target,"2.5.3") != State.Prepared) throw new IOException("Prepared inspection failed.");
            if (StartupRecoveryDecision.Evaluate(target,"2.5.3") != StartupRecoveryDecision.Action.RecoveryRequired) throw new IOException("Prepared startup decision failed.");
            File.Replace(stage,target,rollback);
            if (Inspect(target,"2.5.3") != State.Replaced) throw new IOException("Replaced inspection failed.");
            File.WriteAllBytes(target+".universal.commit",LocalAuthenticatedRecordStore.Create(null,"COMMIT","2.5.3",token,oldHash,newHash));
            if (Inspect(target,"2.5.3") != State.Committed) throw new IOException("Committed inspection failed.");
            if (StartupRecoveryDecision.Evaluate(target,"2.5.3") != StartupRecoveryDecision.Action.CommittedCleanupPending) throw new IOException("Committed cleanup decision failed.");
            File.WriteAllBytes(target+".universal.commit",LocalAuthenticatedRecordStore.Create(null,"COMMIT","2.5.3",token,oldHash,new string('F',64)));
            if (Inspect(target,"2.5.3") != State.Ambiguous) throw new IOException("Invalid commit marker accepted.");
            if (StartupRecoveryDecision.Evaluate(target,"2.5.3") != StartupRecoveryDecision.Action.ManualReviewRequired) throw new IOException("Ambiguous startup decision failed.");
            File.Delete(target+".universal.commit");
            if (Inspect(target,"2.5.3") != State.Replaced) throw new IOException("Pre-commit state not recognized.");
            if (Inspect(target,"2.5.2") != State.Ambiguous) throw new IOException("Version mismatch accepted.");
            File.WriteAllBytes(rollback,new byte[]{9});
            if (Inspect(target,"2.5.3") != State.Ambiguous) throw new IOException("Corrupt rollback accepted.");
            if (!File.Exists(rollback) || !File.Exists(target+".universal.journal")) throw new IOException("Inspection mutated files.");
            File.WriteAllBytes(target+".universal.journal",EncodeJournal("2.5.3",token,oldHash,newHash));
            bool blocked = false;
            try { RecoverFixture(target,"2.5.3"); } catch (InvalidDataException) { blocked = true; }
            if (!blocked || !Equal(InspectHash(target,false),newHash) || !File.Exists(rollback) || !File.Exists(target+".universal.journal"))
                throw new IOException("Ambiguous recovery changed evidence.");
            File.WriteAllBytes(rollback,oldBytes);
            RecoverFixture(target,"2.5.3");
            if (!Equal(InspectHash(target,false),oldHash) || File.Exists(rollback) || File.Exists(target+".universal.journal"))
                throw new IOException("Rollback recovery failed.");
            File.WriteAllBytes(target+".universal.journal",EncodeJournal("2.5.3",token,oldHash,newHash));
            File.WriteAllBytes(stage,newBytes);
            RecoverFixture(target,"2.5.3");
            if (!Equal(InspectHash(target,false),oldHash) || File.Exists(stage) || File.Exists(target+".universal.journal"))
                throw new IOException("Prepared recovery failed.");
            File.WriteAllBytes(target+".universal.journal",EncodeJournal("2.5.3",token,oldHash,newHash));
            RecoverFixture(target,"2.5.3");
            if (!Equal(InspectHash(target,false),oldHash) || File.Exists(target+".universal.journal"))
                throw new IOException("Unchanged recovery failed.");
            // Authenticated recovery prototype: prepared, replaced, committed and idempotent paths.
            string authRoot = Path.Combine(root,"authenticated");
            Directory.CreateDirectory(authRoot);
            string authTarget = Path.Combine(authRoot,"OrcaSlicer.mo");
            string authToken = Guid.NewGuid().ToString("N");
            byte[] authOld = System.Text.Encoding.ASCII.GetBytes("auth-original");
            byte[] authNew = System.Text.Encoding.ASCII.GetBytes("auth-translated");
            string authOldHash, authNewHash;
            using (var sha = SHA256.Create())
            {
                authOldHash = BitConverter.ToString(sha.ComputeHash(authOld)).Replace("-","");
                authNewHash = BitConverter.ToString(sha.ComputeHash(authNew)).Replace("-","");
            }
            string authJournal = authTarget+".universal.journal";
            string authStage = authTarget+"."+authToken+".stage";
            string authRollback = authTarget+"."+authToken+".rollback";
            File.WriteAllBytes(authTarget,authOld);
            File.WriteAllBytes(authJournal,LocalAuthenticatedRecordStore.Create(null,"JOURNAL","2.5.3",
                authToken,authOldHash,authNewHash));
            File.WriteAllBytes(authStage,authNew);
            if (RecoverAuthenticatedPrototype(authTarget,"2.5.3") != State.Prepared ||
                !Equal(InspectHash(authTarget,false),authOldHash) || File.Exists(authStage) || File.Exists(authJournal))
                throw new IOException("Authenticated prepared recovery failed.");
            if (RecoverAuthenticatedPrototype(authTarget,"2.5.3") != State.NotStarted)
                throw new IOException("Authenticated recovery idempotency failed.");

            File.WriteAllBytes(authJournal,LocalAuthenticatedRecordStore.Create(null,"JOURNAL","2.5.3",
                authToken,authOldHash,authNewHash));
            File.WriteAllBytes(authStage,authNew);
            File.Replace(authStage,authTarget,authRollback);
            if (RecoverAuthenticatedPrototype(authTarget,"2.5.3") != State.Replaced ||
                !Equal(InspectHash(authTarget,false),authOldHash) || File.Exists(authRollback) || File.Exists(authJournal))
                throw new IOException("Authenticated replaced-state rollback failed.");
            if (RecoverAuthenticatedPrototype(authTarget,"2.5.3") != State.NotStarted)
                throw new IOException("Authenticated rollback idempotency failed.");

            File.WriteAllBytes(authJournal,LocalAuthenticatedRecordStore.Create(null,"JOURNAL","2.5.3",
                authToken,authOldHash,authNewHash));
            File.WriteAllBytes(authStage,authNew);
            File.Replace(authStage,authTarget,authRollback);
            File.WriteAllBytes(authTarget+".universal.commit",LocalAuthenticatedRecordStore.Create(null,"COMMIT",
                "2.5.3",authToken,authOldHash,authNewHash));
            if (RecoverAuthenticatedPrototype(authTarget,"2.5.3") != State.Committed ||
                !Equal(InspectHash(authTarget,false),authNewHash) || File.Exists(authRollback) || File.Exists(authJournal))
                throw new IOException("Authenticated committed cleanup failed.");
            if (RecoverAuthenticatedPrototype(authTarget,"2.5.3") != State.Committed)
                throw new IOException("Authenticated committed idempotency failed.");
            // Authenticated recovery must preserve all evidence if either record is tampered.
            string tamperRoot = Path.Combine(authRoot,"tamper");
            Directory.CreateDirectory(tamperRoot);
            string tamperTarget = Path.Combine(tamperRoot,"OrcaSlicer.mo");
            string tamperToken = Guid.NewGuid().ToString("N");
            string tamperJournal = tamperTarget+".universal.journal";
            string tamperStage = tamperTarget+"."+tamperToken+".stage";
            File.WriteAllBytes(tamperTarget,authOld);
            File.WriteAllBytes(tamperJournal,LocalAuthenticatedRecordStore.Create(null,"JOURNAL","2.5.3",
                tamperToken,authOldHash,authNewHash));
            File.WriteAllBytes(tamperStage,authNew);
            byte[] damagedJournal = File.ReadAllBytes(tamperJournal);
            damagedJournal[damagedJournal.Length-3] = (byte)(damagedJournal[damagedJournal.Length-3] == (byte)'0' ? '1' : '0');
            File.WriteAllBytes(tamperJournal,damagedJournal);
            bool journalTamperBlocked = false;
            try { RecoverAuthenticatedPrototype(tamperTarget,"2.5.3"); }
            catch (InvalidDataException) { journalTamperBlocked = true; }
            if (!journalTamperBlocked || !File.Exists(tamperJournal) || !File.Exists(tamperStage) ||
                !Equal(InspectHash(tamperTarget,false),authOldHash))
                throw new IOException("Tampered journal recovery was not fail-closed.");

            string markerRoot = Path.Combine(authRoot,"marker-tamper");
            Directory.CreateDirectory(markerRoot);
            string markerTarget = Path.Combine(markerRoot,"OrcaSlicer.mo");
            string markerToken = Guid.NewGuid().ToString("N");
            string markerJournal = markerTarget+".universal.journal";
            string markerRollback = markerTarget+"."+markerToken+".rollback";
            File.WriteAllBytes(markerTarget,authNew);
            File.WriteAllBytes(markerRollback,authOld);
            File.WriteAllBytes(markerJournal,LocalAuthenticatedRecordStore.Create(null,"JOURNAL","2.5.3",
                markerToken,authOldHash,authNewHash));
            string markerPath = markerTarget+".universal.commit";
            byte[] marker = LocalAuthenticatedRecordStore.Create(null,"COMMIT","2.5.3",
                markerToken,authOldHash,authNewHash);
            marker[marker.Length-3] = (byte)(marker[marker.Length-3] == (byte)'0' ? '1' : '0');
            File.WriteAllBytes(markerPath,marker);
            bool markerTamperBlocked = false;
            try { RecoverAuthenticatedPrototype(markerTarget,"2.5.3"); }
            catch (InvalidDataException) { markerTamperBlocked = true; }
            if (!markerTamperBlocked || !File.Exists(markerPath) || !File.Exists(markerJournal) ||
                !File.Exists(markerRollback) || !Equal(InspectHash(markerTarget,false),authNewHash))
                throw new IOException("Tampered commit-marker recovery was not fail-closed.");
            Console.WriteLine("AUTHENTICATED_RECOVERY_TAMPER_FAIL_CLOSED_PASS");
            Console.WriteLine("AUTHENTICATED_RECOVERY_PREPARED_PASS");
            Console.WriteLine("AUTHENTICATED_RECOVERY_ROLLBACK_PASS");
            Console.WriteLine("AUTHENTICATED_RECOVERY_COMMIT_CLEANUP_PASS");
            Console.WriteLine("AUTHENTICATED_RECOVERY_IDEMPOTENCY_PASS");
            Console.WriteLine("RECOVERY_EXECUTION_FIXTURE_PASS");
        }
        finally { Directory.Delete(root,true); }
        Console.WriteLine("RECOVERY_DISK_INSPECTION_PASS");
        Console.WriteLine("STARTUP_RECOVERY_DECISION_PASS");
        Console.WriteLine("RECOVERY_JOURNAL_FORMAT_PASS");
        Console.WriteLine("RECOVERY_CLASSIFICATION_PASS");
    }
}
