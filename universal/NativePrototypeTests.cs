using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

internal static class NativePrototypeTests
{
    static void Check(bool value) { if (!value) throw new Exception("Assertion failed."); }
    static void Reject(Action action) {
        try { action(); } catch (InvalidDataException) { return; } catch (IOException) { return; }
        throw new Exception("Expected rejection.");
    }
    static int Main() {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            string target = Path.Combine(dir, "OrcaSlicer.mo");
            byte[] original = Encoding.ASCII.GetBytes("original");
            byte[] payload = Encoding.ASCII.GetBytes("translated");
            File.WriteAllBytes(target, original);
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "");
            string json = "{\"schema\":1,\"policy\":{\"exactVersionOnly\":true,\"requireSha256\":true,\"allowUnknownVersion\":false},\"versions\":{\"2.5.3\":{\"status\":\"beta-test\",\"sizeBytes\":10,\"sha256\":\"" + hash + "\"}}}";
            Func<byte[],bool,byte[]> verify = (data,beta) => PayloadIntegrityValidator.Verify(new MemoryStream(Encoding.UTF8.GetBytes(json)),new MemoryStream(data),"2.5.3",beta);
            byte[] verified = verify(payload,true);
            Reject(() => verify(payload,false));
            Reject(() => verify(Encoding.ASCII.GetBytes("corrupted!"),true));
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
            File.WriteAllText(backup,"damaged");
            Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",verified,false));
            Reject(() => NativeCatalogTransaction.Execute(target,"2.5.3",null,true));
            Check(File.ReadAllText(target) == "original");
            Console.WriteLine("Native prototype fixture tests passed.");
            return 0;
        } finally { Directory.Delete(dir,true); }
    }
}
