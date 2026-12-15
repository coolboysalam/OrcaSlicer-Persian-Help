using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Security.Principal;

internal static class DiagnosticNamedPipeServerTests
{
    private static int passed;
    private static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
    }
    private static byte[] Frame(byte[] body)
    {
        byte[] frame = new byte[body.Length + 4];
        Buffer.BlockCopy(BitConverter.GetBytes(body.Length), 0, frame, 0, 4);
        Buffer.BlockCopy(body, 0, frame, 4, body.Length);
        return frame;
    }
    private static string Request(Guid id, string operation)
    {
        return "{\"protocolVersion\":1,\"requestId\":\"" + id.ToString("D") +
            "\",\"nonce\":\"" + new string('a',64) + "\",\"operation\":\"" + operation +
            "\",\"installationSelector\":\"desktop-default\",\"productVersion\":\"2.5.3\",\"artifactSha256\":\"" +
            new string('b',64) + "\"}";
    }
    private static void Exchange(string label, byte[] request, Guid id, string operation, bool valid)
    {
        using (var server = new DiagnosticNamedPipeServer(5000))
        {
            Exception failure = null;
            var worker = new Thread(delegate() {
                try { server.ServeOnce(); }
                catch (Exception ex) { failure = ex; }
            });
            worker.IsBackground = true;
            worker.Start();
            try
            {
                using (var client = new NamedPipeClientStream(".", server.Name,
                    PipeAccessRights.ReadWrite, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None))
                {
                    client.Connect(3000);
                    client.ReadMode = PipeTransmissionMode.Message;
                    client.Write(request, 0, request.Length);
                    if (valid)
                    {
                        byte[] response = new byte[16389];
                        int n = 0;
                        var deadline = System.Diagnostics.Stopwatch.StartNew();
                        do
                        {
                            var read = client.BeginRead(response, n, response.Length - n, null, null);
                            Check(read.AsyncWaitHandle.WaitOne(Math.Max(0, 5000 - (int)deadline.ElapsedMilliseconds)), "Response deadline: " + label);
                            int received = client.EndRead(read);
                            if (received == 0)
                            {
                                worker.Join(1000);
                                throw new IOException("Response closed: " + label + "; bytes=" + n + "; server=" + failure);
                            }
                            n += received;
                            Check(n <= 16388, "Oversized response");
                        } while (!client.IsMessageComplete);
                        Check(n >= 5 && BitConverter.ToInt32(response,0) == n-4,
                            "Response frame: " + label + "; bytes=" + n + "; declared=" +
                            (n >= 4 ? BitConverter.ToInt32(response,0) : -1) + "; server=" + failure);
                        var parsed = HelperProtocolResponseContract.Parse(
                            new UTF8Encoding(false,true).GetString(response,4,n-4), id, operation);
                        Check(parsed.Status == "not-ready" && parsed.DiagnosticCode == "transaction-not-ready", "Production gate");
                    }
                    Check(worker.Join(6000), "Server deadline");
                    if (!valid)
                    {
                        Check(failure is FormatException || failure is DecoderFallbackException, "Expected frame rejection: " + failure);
                    }
                    else Check(failure == null, "Unexpected server failure: " + failure);
                }
                bool refused = false;
                try { server.ServeOnce(); } catch (InvalidOperationException) { refused = true; }
                Check(refused, "Server must be single-use");
            }
            finally { server.Dispose(); worker.Join(6000); }
        }
        passed++;
        Console.WriteLine("PASS " + label);
    }
    private static int Main()
    {
        try
        {
            using (var identity = WindowsIdentity.GetCurrent())
                Check(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator), "Run unelevated");
            Guid id = Guid.NewGuid();
            foreach (string op in new[] {"install","restore"})
                Exchange(op, Frame(Encoding.UTF8.GetBytes(Request(id,op))), id, op, true);
            string json = Request(id,"install");
            Exchange("duplicate key", Frame(Encoding.UTF8.GetBytes(json.Replace("{","{\"protocolVersion\":1,"))),id,"install",false);
            Exchange("unknown operation",Frame(Encoding.UTF8.GetBytes(Request(id,"execute"))),id,"install",false);
            Exchange("invalid UTF8",Frame(new byte[]{0xff}),id,"install",false);
            Exchange("trailing bytes",Frame(Encoding.UTF8.GetBytes(json+"x")),id,"install",false);
            Exchange("length mismatch",new byte[]{2,0,0,0,65},id,"install",false);
            Exchange("oversized",Frame(new byte[16385]),id,"install",false);
            Exchange("empty GUID",Frame(Encoding.UTF8.GetBytes(Request(Guid.Empty,"install"))),id,"install",false);
            using (var server = new DiagnosticNamedPipeServer(300))
            {
                bool expired = false;
                try { server.ServeOnce(); } catch (TimeoutException) { expired = true; }
                Check(expired,"Connection timeout");
            }
            passed++;
            Console.WriteLine("PASS connection timeout");
            Console.WriteLine("DIAGNOSTIC_NAMED_PIPE_SERVER_TESTS_PASS: " + passed);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
