using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

// Diagnostic only: a response cannot authorize installation or recovery.
internal static class DiagnosticNamedPipeClient
{
    internal static HelperProtocolResponse Exchange(string pipeName, string json, int timeoutMilliseconds)
    {
        if (pipeName == null || !Regex.IsMatch(pipeName, @"\AOrcaPersianHelp\.Diagnostic\.[0-9a-f]{32}\z"))
            throw new ArgumentException("Invalid diagnostic pipe name.");
        if (timeoutMilliseconds < 1 || timeoutMilliseconds > 30000)
            throw new ArgumentOutOfRangeException("timeoutMilliseconds");
        using (var identity = WindowsIdentity.GetCurrent())
            if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException("Diagnostic client must run unelevated.");
        var request = HelperProtocolContract.ParseRequest(json);
        if (request.RequestId == Guid.Empty) throw new FormatException("Empty request ID.");
        var utf8 = new UTF8Encoding(false, true);
        byte[] body = utf8.GetBytes(json);
        if (body.Length > 16384) throw new FormatException("Oversized request.");
        byte[] frame = new byte[body.Length + 4];
        Buffer.BlockCopy(BitConverter.GetBytes(body.Length), 0, frame, 0, 4);
        Buffer.BlockCopy(body, 0, frame, 4, body.Length);
        var clock = Stopwatch.StartNew();
        using (var pipe = new NamedPipeClientStream(".", pipeName, PipeAccessRights.ReadWrite,
            PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None))
        {
            pipe.Connect(Remaining(clock, timeoutMilliseconds));
            pipe.ReadMode = PipeTransmissionMode.Message;
            var write = pipe.BeginWrite(frame, 0, frame.Length, null, null);
            Await(pipe, write, clock, timeoutMilliseconds);
            pipe.EndWrite(write);
            byte[] response = new byte[16389];
            int count = 0;
            do
            {
                var read = pipe.BeginRead(response, count, response.Length - count, null, null);
                Await(pipe, read, clock, timeoutMilliseconds);
                int n = pipe.EndRead(read);
                if (n == 0) throw new EndOfStreamException("Response closed.");
                count += n;
                if (count > 16388) throw new FormatException("Oversized response.");
            } while (!pipe.IsMessageComplete);
            if (count < 5 || BitConverter.ToUInt32(response, 0) != (uint)(count - 4))
                throw new FormatException("Invalid response frame.");
            var parsed = HelperProtocolResponseContract.Parse(
                utf8.GetString(response, 4, count - 4), request.RequestId, request.Operation);
            if (parsed.Status != "not-ready" || parsed.DiagnosticCode != "transaction-not-ready")
                throw new InvalidDataException("Unexpected diagnostic status.");
            return parsed;
        }
    }

    private static int Remaining(Stopwatch clock, int timeout)
    {
        long left = timeout - clock.ElapsedMilliseconds;
        if (left <= 0) throw new TimeoutException("Diagnostic client deadline.");
        return (int)left;
    }

    private static void Await(NamedPipeClientStream pipe, IAsyncResult pending, Stopwatch clock, int timeout)
    {
        if (!pending.AsyncWaitHandle.WaitOne(Remaining(clock, timeout)))
        {
            pipe.Dispose();
            throw new TimeoutException("Diagnostic client deadline.");
        }
    }
}
