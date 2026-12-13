using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

internal static class NativePrototypeTests
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, SetLastError=true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool CreateHardLink(string link, string existing, IntPtr reserved);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint="CreateSymbolicLinkW", CharSet=System.Runtime.InteropServices.CharSet.Unicode, SetLastError=true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)]
    static extern bool CreateSymbolicLink(string link, string existing, uint flags);
    static void Check(bool value) { if (!value) throw new Exception("Assertion failed."); }
    static void CheckPrivateAcl(string path, bool directory)
    {
        System.Security.AccessControl.FileSystemSecurity acl = directory
            ? (System.Security.AccessControl.FileSystemSecurity)Directory.GetAccessControl(path)
            : File.GetAccessControl(path);
        Check(acl.AreAccessRulesProtected);
        var rules = acl.GetAccessRules(true,true,typeof(System.Security.Principal.SecurityIdentifier));
        Check(rules.Count == 1);
        string currentSid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
        var rule = (System.Security.AccessControl.FileSystemAccessRule)rules[0];
        Check(rule.IdentityReference.Value == currentSid);
        Check(rule.AccessControlType == System.Security.AccessControl.AccessControlType.Allow);
        Check((rule.FileSystemRights & System.Security.AccessControl.FileSystemRights.FullControl) ==
            System.Security.AccessControl.FileSystemRights.FullControl);
    }
    static void Reject(Action action) {
        try { action(); } catch (InvalidDataException) { return; } catch (IOException) { return; }
        throw new Exception("Expected rejection.");
    }
    static int HoldTransactionLock(string target, string ready, string release)
    {
        using (var gate = new FileStream(target+".universal.lock",FileMode.OpenOrCreate,
            FileAccess.ReadWrite,FileShare.None))
        {
            File.WriteAllText(ready,"ready",Encoding.ASCII);
            DateTime deadline = DateTime.UtcNow.AddSeconds(30);
            while (!File.Exists(release))
            {
                if (DateTime.UtcNow > deadline) return 4;
                System.Threading.Thread.Sleep(50);
            }
        }
        return 0;
    }
    static int CrossUserPrepare(string directory)
    {
        Directory.CreateDirectory(directory);
        using (LocalTransactionKey key = LocalTransactionKeyStore.LoadOrCreate(null))
        {
            byte[] record = AuthenticatedTransactionRecord.Encode("JOURNAL",key.KeyId,"2.5.3",
                new string('b',32),new string('1',64),new string('2',64),key.Secret);
            File.WriteAllBytes(Path.Combine(directory,"record.bin"),record);
        }
        string source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OrcaSlicerPersianHelp","Security","transaction-key.dpapi");
        File.Copy(source,Path.Combine(directory,"protected-key.bin"),true);
        File.WriteAllText(Path.Combine(directory,"source-key-path.txt"),source,Encoding.UTF8);
        CheckPrivateAcl(Path.GetDirectoryName(source),true);
        CheckPrivateAcl(source,false);
        Console.WriteLine("DPAPI_CROSS_USER_PREPARE_PASS");
        return 0;
    }
    static int SameUserProbe(string directory)
    {
        byte[] record = File.ReadAllBytes(Path.Combine(directory,"record.bin"));
        string[] fields = AuthenticatedTransactionRecord.DecodeFields(record);
        Check(fields[1] == "JOURNAL" && fields[3] == "2.5.3");
        Check(LocalAuthenticatedRecordStore.Verify(null,record,"JOURNAL","2.5.3",
            new string('b',32),new string('1',64),new string('2',64)));
        Console.WriteLine("DPAPI_SAME_USER_RESTART_PERSISTENCE_PASS");
        return 0;
    }
    static int CrossUserProbe(string directory)
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OrcaSlicerPersianHelp","Security");
        Directory.CreateDirectory(root);
        string keyPath = Path.Combine(root,"transaction-key.dpapi");
        string sourcePath = File.ReadAllText(Path.Combine(directory,"source-key-path.txt"),Encoding.UTF8);
        bool sourceDenied = false;
        try { File.ReadAllBytes(sourcePath); }
        catch (UnauthorizedAccessException) { sourceDenied = true; }
        Check(sourceDenied);
        File.Copy(Path.Combine(directory,"protected-key.bin"),keyPath,true);
        byte[] before = File.ReadAllBytes(keyPath);
        bool rejected = false;
        try { using (LocalTransactionKey ignored = LocalTransactionKeyStore.LoadExisting(null)) { } }
        catch (CryptographicException) { rejected = true; }
        Check(rejected);
        byte[] record = File.ReadAllBytes(Path.Combine(directory,"record.bin"));
        Check(!LocalAuthenticatedRecordStore.Verify(null,record,"JOURNAL","2.5.3",
            new string('b',32),new string('1',64),new string('2',64)));
        Check(System.Linq.Enumerable.SequenceEqual(before,File.ReadAllBytes(keyPath)));
        Console.WriteLine("DPAPI_CROSS_USER_REJECTED_WITHOUT_KEY_REPLACEMENT");
        return 0;
    }
    static int Main(string[] args) {
        if (args.Length == 3 && args[0] == "--authenticated-crash-fixture")
        {
            string target = args[1], point = args[2];
            NativeCatalogTransaction.Execute(target,"2.5.3",Encoding.ASCII.GetBytes("translated"),false,
                checkpoint => { if (checkpoint == point) System.Diagnostics.Process.GetCurrentProcess().Kill(); });
            return 3;
        }
        if (args.Length == 4 && args[0] == "--hold-transaction-lock") return HoldTransactionLock(args[1],args[2],args[3]);
        if (args.Length == 2 && args[0] == "--cross-user-prepare") return CrossUserPrepare(args[1]);
        if (args.Length == 2 && args[0] == "--same-user-probe") return SameUserProbe(args[1]);
        if (args.Length == 2 && args[0] == "--cross-user-probe") return CrossUserProbe(args[1]);
        if (args.Length == 2 && args[0] == "--crash-fixture")
        {
            string point = args[1];
            if (Array.IndexOf(new[]{"after-backup","before-replace","after-replace","after-verification","after-commit-marker","before-final-cleanup","after-rollback-cleanup"},point)<0) return 2;
            string target = Path.Combine(Environment.CurrentDirectory,"OrcaSlicer.mo");
            NativeCatalogTransaction.Execute(target,"2.5.3",Encoding.ASCII.GetBytes("translated"),false, checkpoint => {
                if (checkpoint == point) System.Diagnostics.Process.GetCurrentProcess().Kill();
            });
            return 3;
        }
        foreach (string point in new[]{"after-backup","before-replace","after-replace","after-verification","after-commit-marker","before-final-cleanup","after-rollback-cleanup"})
        {
            string fixture = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try {
                string target = Path.Combine(fixture,"OrcaSlicer.mo");
                File.WriteAllText(target,"original",Encoding.ASCII);
                using (var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                    FileName = System.Reflection.Assembly.GetExecutingAssembly().Location,
                    Arguments = "--crash-fixture " + point, WorkingDirectory = fixture,
                    UseShellExecute = false, CreateNoWindow = true
                })) {
                    if (!child.WaitForExit(30000)) { child.Kill(); child.WaitForExit(); throw new IOException("Crash fixture timed out."); }
                    Check(child.ExitCode != 0 && child.ExitCode != 2 && child.ExitCode != 3);
                }
                Check(File.Exists(target+".universal.journal"));
                var expected = point == "after-backup" ? TransactionRecovery.State.RolledBackOrUnchanged :
                    point == "before-replace" ? TransactionRecovery.State.Prepared :
                    (point == "after-commit-marker" || point == "before-final-cleanup" || point == "after-rollback-cleanup") ? TransactionRecovery.State.Committed : TransactionRecovery.State.Replaced;
                Check(TransactionRecovery.Inspect(target,"2.5.3") == expected);
                Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",Encoding.ASCII.GetBytes("translated"),false));
                Check(File.Exists(target+".universal.journal"));
                Console.WriteLine("PROCESS_CRASH_FIXTURE_PASS " + point);
            } finally { Directory.Delete(fixture,true); }
        }
        {
            string fixture = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                string target = Path.Combine(fixture,"OrcaSlicer.mo");
                File.WriteAllText(target,"original",Encoding.ASCII);
                string ready = Path.Combine(fixture,"lock-ready");
                string release = Path.Combine(fixture,"lock-release");
                using (var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                    FileName = System.Reflection.Assembly.GetExecutingAssembly().Location,
                    Arguments = "--hold-transaction-lock \"" + target + "\" \"" + ready + "\" \"" + release + "\"",
                    WorkingDirectory = fixture, UseShellExecute = false, CreateNoWindow = true
                }))
                {
                    DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                    while (!File.Exists(ready) && !child.HasExited && DateTime.UtcNow < deadline)
                        System.Threading.Thread.Sleep(50);
                    Check(File.Exists(ready) && !child.HasExited);
                    Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",Encoding.ASCII.GetBytes("translated"),false));
                    Check(File.ReadAllText(target) == "original");
                    Check(!File.Exists(target+".universal.journal"));
                    File.WriteAllText(release,"release",Encoding.ASCII);
                    if (!child.WaitForExit(15000)) { child.Kill(); child.WaitForExit(); throw new IOException("Lock-holder fixture timed out."); }
                    Check(child.ExitCode == 0);
                }
                NativeCatalogTransaction.Execute(target,"2.5.3",Encoding.ASCII.GetBytes("translated"),false);
                Check(File.ReadAllText(target) == "translated");
                Console.WriteLine("CROSS_PROCESS_TRANSACTION_LOCK_EXCLUSION_PASS");
            }
            finally { Directory.Delete(fixture,true); }
        }
        foreach (string point in new[]{"after-backup","before-replace","after-replace","after-verification",
            "after-commit-marker","before-final-cleanup","after-rollback-cleanup"})
        {
            string fixture = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                string catalog = Path.Combine(fixture,"OrcaSlicer.mo");
                File.WriteAllText(catalog,"original",Encoding.ASCII);
                using (var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                    FileName = System.Reflection.Assembly.GetExecutingAssembly().Location,
                    Arguments = "--authenticated-crash-fixture \"" + catalog + "\" " + point,
                    WorkingDirectory = fixture, UseShellExecute = false, CreateNoWindow = true
                }))
                {
                    if (!child.WaitForExit(30000)) { child.Kill(); child.WaitForExit(); throw new IOException("Authenticated crash fixture timed out."); }
                    Check(child.ExitCode != 0 && child.ExitCode != 3);
                }
                bool committed = point == "after-commit-marker" || point == "before-final-cleanup" || point == "after-rollback-cleanup";
                TransactionRecovery.State recovered = TransactionRecovery.RecoverAuthenticatedPrototype(catalog,"2.5.3");
                Check(committed ? recovered == TransactionRecovery.State.Committed :
                    (recovered == TransactionRecovery.State.Prepared || recovered == TransactionRecovery.State.RolledBackOrUnchanged ||
                     recovered == TransactionRecovery.State.Replaced));
                Check(File.ReadAllText(catalog) == (committed ? "translated" : "original"));
                Check(!File.Exists(catalog+".universal.journal"));
                Check(Directory.GetFiles(fixture,"*.stage").Length == 0);
                Check(Directory.GetFiles(fixture,"*.rollback").Length == 0);
                Check(TransactionRecovery.RecoverAuthenticatedPrototype(catalog,"2.5.3") ==
                    (committed ? TransactionRecovery.State.NotStarted : TransactionRecovery.State.NotStarted));
                Console.WriteLine("AUTHENTICATED_PROCESS_CRASH_RECOVERY_PASS " + point);
            }
            finally { Directory.Delete(fixture,true); }
        }
        foreach (string recordKind in new[]{"journal","commit"})
        {
            string fixture = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                string target = Path.Combine(fixture,"OrcaSlicer.mo");
                File.WriteAllText(target,"original",Encoding.ASCII);
                string crashPoint = recordKind == "journal" ? "after-replace" : "after-commit-marker";
                using (var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                    FileName = System.Reflection.Assembly.GetExecutingAssembly().Location,
                    Arguments = "--crash-fixture " + crashPoint, WorkingDirectory = fixture,
                    UseShellExecute = false, CreateNoWindow = true
                }))
                {
                    if (!child.WaitForExit(30000)) { child.Kill(); child.WaitForExit(); throw new IOException("Tamper fixture timed out."); }
                    Check(child.ExitCode != 0 && child.ExitCode != 2 && child.ExitCode != 3);
                }
                string recordPath = target + (recordKind == "journal" ? ".universal.journal" : ".universal.commit");
                Check(File.Exists(recordPath));
                byte[] record = File.ReadAllBytes(recordPath);
                Check(record.Length > 32);
                record[record.Length-3] = (byte)(record[record.Length-3] == (byte)'0' ? '1' : '0');
                File.WriteAllBytes(recordPath,record);
                byte[] targetBefore = File.ReadAllBytes(target);
                Check(TransactionRecovery.Inspect(target,"2.5.3") == TransactionRecovery.State.Ambiguous);
                Check(System.Linq.Enumerable.SequenceEqual(targetBefore,File.ReadAllBytes(target)));
                Check(File.Exists(recordPath));
                Check(File.Exists(target+".universal.journal"));
                Check(Directory.GetFiles(fixture,"*.rollback").Length == (recordKind == "journal" || recordKind == "commit" ? 1 : 0));
                Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",Encoding.ASCII.GetBytes("translated"),false));
                Check(System.Linq.Enumerable.SequenceEqual(targetBefore,File.ReadAllBytes(target)));
                Check(File.Exists(recordPath) && File.Exists(target+".universal.journal"));
                Console.WriteLine("AUTHENTICATED_" + recordKind.ToUpperInvariant() + "_TAMPER_FAIL_CLOSED_PASS");
            }
            finally { Directory.Delete(fixture,true); }
        }
        if (args.Length != 1) throw new ArgumentException("Expected generated package directory.");
        string packageRoot = Path.GetFullPath(args[0]);
        byte[] manifest = File.ReadAllBytes(Path.Combine(packageRoot,"manifest-preview.json"));
        foreach (string version in new[]{"2.4.2","2.5.0","2.5.1","2.5.2","2.5.3"})
        {
            string fixture = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try {
                byte[] payload;
                using (var stream = File.OpenRead(Path.Combine(packageRoot,"payloads",version,"OrcaSlicer.mo")))
                    payload = PayloadIntegrityValidator.Verify(new MemoryStream(manifest),stream,version,true);
                string target = Path.Combine(fixture,"OrcaSlicer.mo");
                byte[] original = Encoding.ASCII.GetBytes("original fixture "+version);
                File.WriteAllBytes(target,original);
                NativeCatalogTransaction.Execute(target,version,payload,false);
                Check(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(target),payload));
                string commitPath = target + ".universal.commit";
                Check(File.Exists(commitPath));
                byte[] installedBytes = File.ReadAllBytes(target);
                string installedHash;
                using (var sha = SHA256.Create())
                    installedHash = BitConverter.ToString(sha.ComputeHash(installedBytes)).Replace("-","");
                byte[] commitRecord = File.ReadAllBytes(commitPath);
                string[] commitFields = AuthenticatedTransactionRecord.DecodeFields(commitRecord);
                Check(commitFields[1] == "COMMIT" && commitFields[3] == version &&
                    commitFields[6] == installedHash &&
                    LocalAuthenticatedRecordStore.Verify(null,commitRecord,"COMMIT",commitFields[3],
                        commitFields[4],commitFields[5],commitFields[6]));
                NativeCatalogTransaction.Execute(target,version,payload,false);
                Check(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(target+".universal-"+version+".previous"),original));
                NativeCatalogTransaction.Execute(target,version,null,true);
                Check(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(target),original));
                Check(!File.Exists(target+".universal.journal"));
                Console.WriteLine("NATIVE_EXACT_VERSION_LIFECYCLE_PASS "+version);
            } finally { Directory.Delete(fixture,true); }
        }
        string markerToken = new string('e',32);
        string markerHash = new string('A',64);
        byte[] markerBytes = CommitMarker.Encode("2.5.3",markerToken,markerHash);
        if(CommitMarker.Classify(markerBytes,"2.5.3",markerToken,markerHash)!=CommitMarker.State.Committed ||
           CommitMarker.Classify(markerBytes,"2.5.2",markerToken,markerHash)!=CommitMarker.State.Ambiguous ||
           CommitMarker.Classify(markerBytes,"2.5.3",new string('f',32),markerHash)!=CommitMarker.State.Ambiguous ||
           CommitMarker.Classify(markerBytes,"2.5.3",markerToken,new string('B',64))!=CommitMarker.State.Ambiguous ||
           CommitMarker.Classify(new byte[]{1,2,3},"2.5.3",markerToken,markerHash)!=CommitMarker.State.Ambiguous ||
           CommitMarker.Classify(null,"2.5.3",markerToken,markerHash)!=CommitMarker.State.Missing)
            throw new InvalidOperationException("Commit marker classification regression.");
        string markerPath=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".commit");
        try {
            CommitMarker.WriteDurable(markerPath,"2.5.3",markerToken,markerHash);
            if(CommitMarker.Classify(File.ReadAllBytes(markerPath),"2.5.3",markerToken,markerHash)!=CommitMarker.State.Committed)
                throw new IOException("Durable commit marker roundtrip failed.");
        } finally { if(File.Exists(markerPath)) File.Delete(markerPath); }
        Console.WriteLine("COMMIT_MARKER_CODEC_AND_DURABILITY_PASS");
        string signedOriginal = new string('1',64), signedTarget = new string('2',64);
        byte[] signedPayload = TransactionRecordSignature.CanonicalPayload("2.5.3",markerToken,signedOriginal,signedTarget);
        byte[] signature;
        string publicXml, otherPublicXml;
        using (var signer = new RSACryptoServiceProvider(2048))
        {
            signer.PersistKeyInCsp = false;
            publicXml = signer.ToXmlString(false);
            signature = signer.SignData(signedPayload,CryptoConfig.MapNameToOID("SHA256"));
        }
        using (var other = new RSACryptoServiceProvider(2048))
        {
            other.PersistKeyInCsp = false;
            otherPublicXml = other.ToXmlString(false);
        }
        Check(TransactionRecordSignature.Verify("2.5.3",markerToken,signedOriginal,signedTarget,signature,publicXml));
        Check(!TransactionRecordSignature.Verify("2.5.2",markerToken,signedOriginal,signedTarget,signature,publicXml));
        Check(!TransactionRecordSignature.Verify("2.5.3",new string('f',32),signedOriginal,signedTarget,signature,publicXml));
        Check(!TransactionRecordSignature.Verify("2.5.3",markerToken,signedOriginal,new string('3',64),signature,publicXml));
        Check(!TransactionRecordSignature.Verify("2.5.3",markerToken,signedOriginal,signedTarget,signature,otherPublicXml));
        Check(!TransactionRecordSignature.Verify("2.5.3",markerToken,signedOriginal,signedTarget,new byte[]{1,2,3},publicXml));
        Reject(() => TransactionRecordSignature.CanonicalPayload("2.5.3","../bad",signedOriginal,signedTarget));
        Console.WriteLine("TRANSACTION_RSA_SIGNATURE_TESTS_PASS");
        byte[] localSecret = new byte[32];
        for (int i=0;i<localSecret.Length;i++) localSecret[i]=(byte)(i+1);
        string localKeyId = new string('a',32);
        string localToken = new string('b',32);
        byte[] journalRecord = AuthenticatedTransactionRecord.Encode("JOURNAL",localKeyId,"2.5.3",localToken,signedOriginal,signedTarget,localSecret);
        Check(AuthenticatedTransactionRecord.Verify(journalRecord,"JOURNAL",localKeyId,"2.5.3",localToken,signedOriginal,signedTarget,localSecret));
        Check(!AuthenticatedTransactionRecord.Verify(journalRecord,"COMMIT",localKeyId,"2.5.3",localToken,signedOriginal,signedTarget,localSecret));
        Check(!AuthenticatedTransactionRecord.Verify(journalRecord,"JOURNAL",localKeyId,"2.5.2",localToken,signedOriginal,signedTarget,localSecret));
        Check(!AuthenticatedTransactionRecord.Verify(journalRecord,"JOURNAL",localKeyId,"2.5.3",new string('c',32),signedOriginal,signedTarget,localSecret));
        Check(!AuthenticatedTransactionRecord.Verify(journalRecord,"JOURNAL",new string('d',32),"2.5.3",localToken,signedOriginal,signedTarget,localSecret));
        Check(!AuthenticatedTransactionRecord.Verify(journalRecord,"JOURNAL",localKeyId,"2.5.3",localToken,signedOriginal,signedTarget,new byte[32]));
        byte[] tamperedRecord=(byte[])journalRecord.Clone();
        tamperedRecord[ tamperedRecord.Length-4 ] = (byte)'0';
        Check(!AuthenticatedTransactionRecord.Verify(tamperedRecord,"JOURNAL",localKeyId,"2.5.3",localToken,signedOriginal,signedTarget,localSecret));
        Reject(() => AuthenticatedTransactionRecord.Encode("UNKNOWN",localKeyId,"2.5.3",localToken,signedOriginal,signedTarget,localSecret));
        Console.WriteLine("LOCAL_HMAC_TRANSACTION_AUTHENTICATION_PASS");
        string keyFixture = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(keyFixture);
        try
        {
            string firstKeyId, secondKeyId;
            byte[] firstSecret, secondSecret;
            using (LocalTransactionKey first = LocalTransactionKeyStore.LoadOrCreate(keyFixture))
            {
                firstKeyId=first.KeyId;
                firstSecret=(byte[])first.Secret.Clone();
                CheckPrivateAcl(keyFixture,true);
                CheckPrivateAcl(Path.Combine(keyFixture,"transaction-key.dpapi"),false);
            }
            using (LocalTransactionKey second = LocalTransactionKeyStore.LoadOrCreate(keyFixture))
            {
                secondKeyId=second.KeyId;
                secondSecret=(byte[])second.Secret.Clone();
            }
            Check(firstKeyId == secondKeyId);
            Check(firstSecret.Length == 32 && secondSecret.Length == 32);
            Check(System.Linq.Enumerable.SequenceEqual(firstSecret,secondSecret));
            byte[] localRecord=LocalAuthenticatedRecordStore.Create(keyFixture,"JOURNAL","2.5.3",new string('e',32),new string('1',64),new string('2',64));
            Check(LocalAuthenticatedRecordStore.Verify(keyFixture,localRecord,"JOURNAL","2.5.3",new string('e',32),new string('1',64),new string('2',64)));
            Check(!LocalAuthenticatedRecordStore.Verify(keyFixture,localRecord,"COMMIT","2.5.3",new string('e',32),new string('1',64),new string('2',64)));
            string otherFixture=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(otherFixture);
            try
            {
                Check(!LocalAuthenticatedRecordStore.Verify(otherFixture,localRecord,"JOURNAL","2.5.3",new string('e',32),new string('1',64),new string('2',64)));
                Check(!File.Exists(Path.Combine(otherFixture,"transaction-key.dpapi")));
            }
            finally { Directory.Delete(otherFixture,true); }
            Array.Clear(firstSecret,0,firstSecret.Length);
            Array.Clear(secondSecret,0,secondSecret.Length);
            string keyFile=Path.Combine(keyFixture,"transaction-key.dpapi");
            byte[] damaged=File.ReadAllBytes(keyFile);
            damaged[damaged.Length/2] ^= 0x5a;
            File.WriteAllBytes(keyFile,damaged);
            Check(!LocalAuthenticatedRecordStore.Verify(keyFixture,localRecord,"JOURNAL","2.5.3",new string('e',32),new string('1',64),new string('2',64)));
            Check(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(keyFile),damaged));
            bool rejected=false;
            try { using (LocalTransactionKey ignored=LocalTransactionKeyStore.LoadOrCreate(keyFixture)) { } }
            catch (CryptographicException) { rejected=true; }
            Check(rejected);
            Console.WriteLine("DPAPI_LOCAL_KEY_STORE_PASS");
        }
        finally { Directory.Delete(keyFixture,true); }
        TransactionRecovery.SelfTest();
        byte[] helperFixture = Encoding.ASCII.GetBytes("helper fixture");
        string helperPin;
        using (var sha = SHA256.Create())
            helperPin = BitConverter.ToString(sha.ComputeHash(helperFixture)).Replace("-", "");
        HelperLaunchPolicy.VerifyBytes(helperFixture,helperPin);
        HelperLaunchPolicy.VerifyBytes(helperFixture,helperPin.ToLowerInvariant());
        Reject(() => HelperLaunchPolicy.VerifyBytes(Encoding.ASCII.GetBytes("modified fixture"),helperPin));
        Reject(() => HelperLaunchPolicy.VerifyBytes(helperFixture,new string('0',64)));
        Reject(() => HelperLaunchPolicy.VerifyBytes(helperFixture,""));
        Reject(() => HelperLaunchPolicy.VerifyBytes(helperFixture,"invalid"));
        Reject(() => HelperLaunchPolicy.VerifyBytes(null,helperPin));
        Reject(() => HelperLaunchPolicy.VerifyBytes(new byte[0],helperPin));
        Reject(() => HelperLaunchPolicy.VerifyBytes(new byte[32*1024*1024+1],helperPin));
        Reject(() => HelperLaunchPolicy.Screen());
        Check(Path.GetFileName(HelperLaunchPolicy.ExpectedPath()) == "PrivilegedHelper.exe");
        Console.WriteLine("HELPER_BINARY_TRUST_TESTS_PASS");
        Check(PrivilegedHelper.ValidOperation(new[] {"install","desktop-default"}));
        Check(PrivilegedHelper.ValidOperation(new[] {"restore","desktop-default"}));
        Check(!PrivilegedHelper.ValidOperation(null));
        Check(!PrivilegedHelper.ValidOperation(new[] {"install"}));
        Check(!PrivilegedHelper.ValidOperation(new[] {"install",@"C:\Users\Public"}));
        Check(!PrivilegedHelper.ValidOperation(new[] {"execute","desktop-default"}));
        Check(!PrivilegedHelper.ValidOperation(new[] {"restore","desktop-default","extra"}));
        Console.WriteLine("HELPER_COMMAND_CONTRACT_PASS");
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            string aclFixture = Path.Combine(dir,"acl-fixture");
            Directory.CreateDirectory(aclFixture);
            var everyone = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid,null);
            var acl = Directory.GetAccessControl(aclFixture);
            acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(everyone,
                System.Security.AccessControl.FileSystemRights.WriteData,
                System.Security.AccessControl.AccessControlType.Allow));
            Directory.SetAccessControl(aclFixture,acl);
            bool aclRejected = false;
            try { ProtectedAclValidator.ScreenExistingObject(aclFixture); }
            catch (UnauthorizedAccessException) { aclRejected = true; }
            Check(aclRejected);
            Console.WriteLine("UNTRUSTED_ACL_FIXTURE_REJECTED");
            string held = Path.Combine(dir,"held");
            string moved = Path.Combine(dir,"moved");
            Directory.CreateDirectory(held);
            using (var protection = new DirectoryProtection(held))
            {
                bool blocked = false;
                try { Directory.Move(held,moved); }
                catch (IOException) { blocked = true; }
                catch (UnauthorizedAccessException) { blocked = true; }
                if (!blocked || !Directory.Exists(held)) throw new Exception("Directory rename was not blocked while handle retained.");
                protection.Revalidate();
                Console.WriteLine("DIRECTORY_IDENTITY_REVALIDATION_PASS");
            }
            Directory.Move(held,moved);
            Directory.Delete(moved);
            Console.WriteLine("DIRECTORY_HANDLE_RENAME_TEST_PASS");
            string junctionTarget = Path.Combine(dir,"junction-target");
            string junction = Path.Combine(dir,"junction");
            Directory.CreateDirectory(Path.Combine(junctionTarget,"child"));
            var junctionCommand = new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory,"cmd.exe"),
                "/d /c mklink /J \"" + junction + "\" \"" + junctionTarget + "\"");
            junctionCommand.UseShellExecute = false;
            junctionCommand.CreateNoWindow = true;
            using (var process = System.Diagnostics.Process.Start(junctionCommand)) {
                process.WaitForExit();
                if (process.ExitCode != 0) throw new IOException("Junction fixture creation failed.");
            }
            try {
                Check((File.GetAttributes(junction) & FileAttributes.ReparsePoint) != 0);
                Reject(() => { using (var protection = new DirectoryProtection(junction)) {} });
                Reject(() => { using (var protection = new DirectoryProtection(Path.Combine(junction,"child"))) {} });
                using (var protection = new DirectoryProtection(Path.Combine(junctionTarget,"child"))) {}
                Console.WriteLine("PARENT_JUNCTION_REJECTION_PASS");
            } finally { Directory.Delete(junction,false); }
            Check(Directory.Exists(Path.Combine(junctionTarget,"child")));
            string target = Path.Combine(dir, "OrcaSlicer.mo");
            byte[] original = Encoding.ASCII.GetBytes("original");
            byte[] payload = Encoding.ASCII.GetBytes("translated");
            File.WriteAllBytes(target, original);
            using (var reader = new VerifiedReadHandle(target)) {
                Check(Encoding.ASCII.GetString(reader.ReadVerified(1024)) == "original");
                Reject(() => reader.ReadVerified(2));
                Reject(() => { using (var writer = new FileStream(target,FileMode.Open,FileAccess.Write,FileShare.ReadWrite)) {} });
            }
            string renamed = Path.Combine(dir,"renamed.mo");
            using (var reader = new VerifiedReadHandle(target)) {
                Reject(() => File.Move(target,renamed));
                Reject(() => File.Delete(target));
                Check(Encoding.ASCII.GetString(reader.ReadVerified(1024)) == "original");
            }
            File.Move(target,renamed);
            File.Move(renamed,target);
            Console.WriteLine("FILE_HANDLE_RENAME_DELETE_TEST_PASS");
            string symbolic = Path.Combine(dir,"symbolic.mo");
            if (CreateSymbolicLink(symbolic,target,0) || CreateSymbolicLink(symbolic,target,2)) {
                try {
                    Reject(() => { using (var reader = new VerifiedReadHandle(symbolic)) {} });
                    Check(Encoding.ASCII.GetString(File.ReadAllBytes(target)) == "original");
                    Console.WriteLine("FINAL_SYMLINK_REJECTION_PASS");
                } finally { File.Delete(symbolic); }
            } else {
                int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                if (error != 1314 && error != 87 && error != 5)
                    throw new System.ComponentModel.Win32Exception(error);
                Console.WriteLine("FINAL_SYMLINK_TEST_SKIPPED: " + error);
            }
            string alias = Path.Combine(dir,"alias.mo");
            if (!CreateHardLink(alias,target,IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            Reject(() => { using (var reader = new VerifiedReadHandle(target)) {} });
            File.Delete(alias);
            using (var reader = new VerifiedReadHandle(target))
                Check(Encoding.ASCII.GetString(reader.ReadVerified(1024)) == "original");
            Console.WriteLine("HANDLE_HARDLINK_TESTS_PASS");
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "");
            string json = "{\"schema\":1,\"policy\":{\"exactVersionOnly\":true,\"requireSha256\":true,\"allowUnknownVersion\":false},\"versions\":{\"2.5.3\":{\"status\":\"beta-test\",\"sizeBytes\":10,\"sha256\":\"" + hash + "\"}}}";
            Func<byte[],bool,byte[]> verify = (data,beta) => PayloadIntegrityValidator.Verify(new MemoryStream(Encoding.UTF8.GetBytes(json)),new MemoryStream(data),"2.5.3",beta);
            string readyJson = json.Replace("beta-test", "ready");
            byte[] manifestBytes = Encoding.UTF8.GetBytes(readyJson);
            string pin;
            using (var sha = SHA256.Create()) pin = BitConverter.ToString(sha.ComputeHash(manifestBytes)).Replace("-", "");
            Func<string,byte[],string,byte[]> trusted = (m,p,h) => TrustedManifestResolver.VerifyPinned(new MemoryStream(Encoding.UTF8.GetBytes(m)),new MemoryStream(p),"2.5.3",h);
            Check(Encoding.ASCII.GetString(trusted(readyJson,payload,pin)) == "translated");
            Reject(() => trusted(readyJson+" ",payload,pin));
            Reject(() => trusted(readyJson,payload,new string('0',64)));
            Reject(() => trusted(readyJson,payload,""));
            byte[] altered = Encoding.ASCII.GetBytes("corrupted!");
            string alteredHash;
            using (var sha = SHA256.Create()) alteredHash = BitConverter.ToString(sha.ComputeHash(altered)).Replace("-", "");
            Reject(() => trusted(readyJson.Replace(hash,alteredHash),altered,pin));
            string betaPin;
            using (var sha = SHA256.Create()) betaPin = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-","");
            Reject(() => trusted(json,payload,betaPin));
            Reject(() => trusted(readyJson,payload,pin.Substring(1)));
            bool missingVersionRejected = false;
            try { TrustedManifestResolver.VerifyPinned(new MemoryStream(manifestBytes),new MemoryStream(payload),"2.5.2",pin); }
            catch (System.Collections.Generic.KeyNotFoundException) { missingVersionRejected = true; }
            catch (InvalidDataException) { missingVersionRejected = true; }
            Check(missingVersionRejected);
            Console.WriteLine("TRUSTED_MANIFEST_TESTS_PASS");
            byte[] verified = verify(payload,true);
            Reject(() => verify(payload,false));
            Reject(() => verify(Encoding.ASCII.GetBytes("corrupted!"),true));
            // Use a harmless renamed copy of the Windows command interpreter
            // to exercise the actual process-name guard in the isolated fixture.
            string fake = Path.Combine(dir,"orca-slicer.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory,"cmd.exe"),fake);
            using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                FileName = fake, Arguments = "/d /k", UseShellExecute = false,
                RedirectStandardInput = true, CreateNoWindow = true
            }))
            {
                try {
                    Check(!process.HasExited);
                    Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",verified,false));
                    Check(File.ReadAllText(target) == "original");
                    Check(!File.Exists(target+".universal-2.5.3.previous"));
                }
                finally {
                    if (!process.HasExited) { process.Kill(); process.WaitForExit(); }
                }
            }
            File.Delete(fake);
            Console.WriteLine("ORCA_PROCESS_GUARD_PASS");
            NativeCatalogTransaction.Execute(target,"2.5.3",verified,false);
            Check(File.ReadAllText(target) == "translated");
            NativeCatalogTransaction.Execute(target,"2.5.3",verified,false);
            string backup = target + ".universal-2.5.3.previous";
            Check(File.ReadAllText(backup) == "original");
            NativeCatalogTransaction.Execute(target,"2.5.3",null,true);
            Check(File.ReadAllText(target) == "original");
            using (var gate = new FileStream(target+".universal.lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",verified,false));
            foreach (string point in new[] {"after-backup","before-replace","after-replace","after-verification"})
            {
                bool injected = false;
                Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",verified,false, checkpoint => {
                    if (checkpoint == point) { injected = true; throw new IOException("Injected fault: " + point); }
                }));
                Check(injected);
                Check(File.ReadAllText(target) == "original");
                Check(File.ReadAllText(backup) == "original");
                Check(Directory.GetFiles(dir,"*.stage").Length == 0);
                Check(Directory.GetFiles(dir,"*.rollback").Length == 0);
                Console.WriteLine("FAULT_ROLLBACK_PASS " + point);
            }
            foreach (string point in new[]{"before-final-cleanup","after-rollback-cleanup"})
            {
                string fixture = Path.Combine(dir,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(fixture);
                string catalog = Path.Combine(fixture,"OrcaSlicer.mo");
                File.WriteAllBytes(catalog,original);
                bool injected = false;
                Reject(() => NativeCatalogTransaction.Execute(catalog,"2.5.3",verified,false, checkpoint => {
                    if (checkpoint == point) { injected = true; throw new IOException("Simulated process termination: " + point); }
                }));
                Check(injected);
                var state = TransactionRecovery.Inspect(catalog,"2.5.3");
                if (point == "before-final-cleanup")
                {
                    Check(state == TransactionRecovery.State.Committed);
                    Check(File.Exists(catalog+".universal.journal"));
                    Check(Directory.GetFiles(fixture,"*.rollback").Length == 1);
                }
                else
                {
                    Check(state == TransactionRecovery.State.Committed);
                    Check(File.Exists(catalog+".universal.journal"));
                    Check(Directory.GetFiles(fixture,"*.rollback").Length == 0);
                }
                Console.WriteLine("FINAL_CLEANUP_RECOVERY_STATE_PASS " + point + " " + state);
            }
            bool changed = false;
            Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",verified,false, checkpoint => {
                if (checkpoint == "before-replace") {
                    File.WriteAllText(target,"external-change");
                    changed = true;
                }
            }));
            Check(changed);
            Check(File.ReadAllText(target) == "external-change");
            Check(File.ReadAllText(backup) == "original");
            Check(Directory.GetFiles(dir,"*.stage").Length == 1);
            Check(File.Exists(target+".universal.journal"));
            Check(Directory.GetFiles(dir,"*.rollback").Length == 0);
            using (var released = new FileStream(target+".universal.lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {}
            File.WriteAllBytes(target,original);
            // Explicit cleanup of isolated fixture only, not production recovery.
            foreach (string residue in Directory.GetFiles(dir,"*.stage")) File.Delete(residue);
            File.Delete(target+".universal.journal");
            Console.WriteLine("EXTERNAL_CATALOG_CHANGE_REJECTED");
            foreach (string victim in new[]{"target","stage"})
            {
                string fixture = Path.Combine(dir,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(fixture);
                string catalog = Path.Combine(fixture,"OrcaSlicer.mo");
                File.WriteAllBytes(catalog,original);
                bool swapped = false;
                Reject(() => NativeCatalogTransaction.Execute(catalog,"2.5.3",verified,false, checkpoint => {
                    if (checkpoint != "before-replace") return;
                    string selected = victim == "target" ? catalog : Directory.GetFiles(fixture,"*.stage")[0];
                    byte[] bytes = File.ReadAllBytes(selected);
                    File.Move(selected,selected+".displaced");
                    File.WriteAllBytes(selected,bytes);
                    swapped = true;
                }));
                Check(swapped);
                Check(File.ReadAllText(catalog) == "original");
                Check(File.ReadAllText(catalog+".universal-2.5.3.previous") == "original");
                if (victim == "target") Check(File.Exists(catalog+".universal.journal"));
                Console.WriteLine("SAME_CONTENT_IDENTITY_SWAP_REJECTED " + victim);
            }
            foreach (string damage in new[]{"rollback-content","rollback-identity","rollback-missing","target-content"})
            {
                string fixture = Path.Combine(dir,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(fixture);
                string catalog = Path.Combine(fixture,"OrcaSlicer.mo");
                File.WriteAllBytes(catalog,original);
                bool injected = false;
                Reject(() => NativeCatalogTransaction.Execute(catalog,"2.5.3",verified,false, checkpoint => {
                    if (checkpoint != "after-replace") return;
                    string rb = Directory.GetFiles(fixture,"*.rollback")[0];
                    if (damage == "rollback-content") File.WriteAllText(rb,"damaged");
                    else if (damage == "rollback-identity") {
                        File.Move(rb,rb+".displaced");
                        File.WriteAllBytes(rb,original);
                    }
                    else if (damage == "rollback-missing") File.Delete(rb);
                    else File.WriteAllText(catalog,"external-change");
                    injected = true;
                    throw new IOException("Injected recovery fault.");
                }));
                Check(injected);
                Check(File.Exists(catalog+".universal.journal"));
                Check(File.ReadAllText(catalog+".universal-2.5.3.previous") == "original");
                Check(Directory.GetFiles(fixture,"*.rollback").Length == (damage == "rollback-missing" ? 0 : 1));
                if (damage == "target-content") Check(File.ReadAllText(catalog) == "external-change");
                else Check(Convert.ToBase64String(File.ReadAllBytes(catalog)) == Convert.ToBase64String(verified));
                Reject(() => NativeCatalogTransaction.Execute(catalog,"2.5.3",verified,false));
                Console.WriteLine("ROLLBACK_TAMPER_REJECTED " + damage);
            }
            File.WriteAllText(backup,"damaged");
            Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",verified,false));
            Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",null,true));
            Check(File.ReadAllText(target) == "original");
            Console.WriteLine("Native prototype fixture tests passed.");
            return 0;
        } finally { Directory.Delete(dir,true); }
    }
}
