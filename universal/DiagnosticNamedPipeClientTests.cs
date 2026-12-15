using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Security.Principal;

internal static class DiagnosticNamedPipeClientTests
{
    private static int passed;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    private static string Request(Guid id, string op)
    {
        return "{\"protocolVersion\":1,\"requestId\":\"" + id.ToString("D") +
            "\",\"nonce\":\"" + new string('a',64) + "\",\"operation\":\"" + op +
            "\",\"installationSelector\":\"desktop-default\",\"productVersion\":\"2.5.3\",\"artifactSha256\":\"" +
            new string('b',64) + "\"}";
    }
    private static string Response(Guid id, string op, string status, string code)
    {
        return "{\"protocolVersion\":1,\"requestId\":\"" + id.ToString("D") +
            "\",\"operation\":\"" + op + "\",\"status\":\"" + status +
            "\",\"diagnosticCode\":\"" + code + "\"}";
    }
    private static byte[] Frame(byte[] body)
    {
        byte[] frame = new byte[body.Length+4];
        Buffer.BlockCopy(BitConverter.GetBytes(body.Length),0,frame,0,4);
        Buffer.BlockCopy(body,0,frame,4,body.Length);
        return frame;
    }
    private static byte[] Frame(string json) { return Frame(Encoding.UTF8.GetBytes(json)); }
    private static void Pass(string name) { passed++; Console.WriteLine("PASS " + name); }
    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Expected rejection: " + typeof(T).Name);
    }
    private static void RealExchange(string op)
    {
        using (var server = new DiagnosticNamedPipeServer(8000))
        {
            Exception failure = null;
            var thread = new Thread(delegate() {
                try { server.ServeOnce(); } catch (Exception ex) { failure = ex; }
            });
            thread.IsBackground = true;
            thread.Start();
            try
            {
                Guid id = Guid.NewGuid();
                var result = DiagnosticNamedPipeClient.Exchange(server.Name, Request(id,op), 6000);
                Check(result.RequestId == id && result.Operation == op &&
                    result.Status == "not-ready" && result.DiagnosticCode == "transaction-not-ready", "Unexpected response");
                Check(thread.Join(9000), "Server did not finish");
                Check(failure == null, "Server failure: " + failure);
            }
            finally { server.Dispose(); thread.Join(9000); }
        }
        Pass("real server " + op);
    }
    // A deliberately non-production peer injects invalid responses into the real client.
    private static void BadPeer<T>(string label, Guid id, byte[] response) where T : Exception
    {
        string name = "OrcaPersianHelp.Diagnostic." + Guid.NewGuid().ToString("N");
        using (var peer = new NamedPipeServerStream(name,PipeDirection.InOut,1,
            PipeTransmissionMode.Message,PipeOptions.Asynchronous,16388,16388))
        {
            Exception failure = null;
            var thread = new Thread(delegate() {
                try
                {
                    peer.WaitForConnection();
                    byte[] data = new byte[16389];
                    int count = 0;
                    do {
                        int n = peer.Read(data,count,data.Length-count);
                        if (n == 0) throw new EndOfStreamException();
                        count += n;
                        if (count > 16388) throw new IOException("Unexpected request size");
                    } while (!peer.IsMessageComplete);
                    peer.Write(response,0,response.Length);
                    peer.WaitForPipeDrain();
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.IsBackground = true;
            thread.Start();
            try
            {
                Reject<T>(delegate { DiagnosticNamedPipeClient.Exchange(name,Request(id,"install"),5000); });
            }
            finally { peer.Dispose(); Check(thread.Join(6000),"Peer did not finish"); }
            // The client may close while the peer drains the rejected frame.
            Check(failure == null || failure is IOException || failure is ObjectDisposedException,
                "Unexpected peer failure: " + failure);
        }
        Pass(label);
    }
    private static int Main()
    {
        try
        {
            using (var identity = WindowsIdentity.GetCurrent())
                Check(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator),"Run unelevated");
            RealExchange("install");
            RealExchange("restore");
            Guid id = Guid.NewGuid();
            string name = "OrcaPersianHelp.Diagnostic." + Guid.NewGuid().ToString("N");
            Reject<ArgumentException>(delegate { DiagnosticNamedPipeClient.Exchange("other",Request(id,"install"),100); });
            Pass("invalid pipe name");
            Reject<ArgumentOutOfRangeException>(delegate { DiagnosticNamedPipeClient.Exchange(name,Request(id,"install"),0); });
            Pass("invalid timeout");
            Reject<FormatException>(delegate { DiagnosticNamedPipeClient.Exchange(name,Request(Guid.Empty,"install"),100); });
            Pass("empty request ID");
            Reject<FormatException>(delegate { DiagnosticNamedPipeClient.Exchange(name,Request(id,"execute"),100); });
            Pass("invalid operation");
            Reject<TimeoutException>(delegate { DiagnosticNamedPipeClient.Exchange(name,Request(id,"install"),200); });
            Pass("missing peer timeout");
            BadPeer<FormatException>("wrong response ID",id,Frame(Response(Guid.NewGuid(),"install","not-ready","transaction-not-ready")));
            BadPeer<FormatException>("wrong operation",id,Frame(Response(id,"restore","not-ready","transaction-not-ready")));
            BadPeer<InvalidDataException>("false success",id,Frame(Response(id,"install","completed","none")));
            BadPeer<FormatException>("invalid length",id,new byte[]{9,0,0,0,65});
            BadPeer<DecoderFallbackException>("invalid UTF8",id,Frame(new byte[]{255}));
            BadPeer<FormatException>("oversized response",id,Frame(new byte[16385]));
            Console.WriteLine("DIAGNOSTIC_NAMED_PIPE_CLIENT_TESTS_PASS: " + passed);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
