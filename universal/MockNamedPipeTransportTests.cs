using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class MockPipeResponse
{
    internal string RequestId { get; set; }
    internal string Status { get; set; }
    internal int ProtocolVersion { get; set; }
}

internal sealed class NonceReplayGuard
{
    private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
    private readonly object _gate = new object();

    internal bool TryAccept(string nonce)
    {
        if (String.IsNullOrEmpty(nonce)) return false;
        lock (_gate) return _seen.Add(nonce);
    }
}

// Test-only transport. This is deliberately not referenced by the GUI or privileged helper.
internal sealed class MockNamedPipeServer
{
    private readonly string _pipeName;
    private readonly string _expectedSid;
    private readonly NonceReplayGuard _replay = new NonceReplayGuard();

    internal MockNamedPipeServer(string pipeName)
    {
        _pipeName = pipeName;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            _expectedSid = identity.User.Value;
    }

    internal static PipeSecurity CreateRestrictedPipeSecurity(string userSidText)
    {
        if (String.IsNullOrEmpty(userSidText))
            throw new ArgumentException("A user SID is required.", "userSidText");

        PipeSecurity security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        SecurityIdentifier userSid = new SecurityIdentifier(userSidText);
        SecurityIdentifier systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        security.AddAccessRule(new PipeAccessRule(userSid, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(systemSid, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }

    internal void RunOnce()
    {
        PipeSecurity security = CreateRestrictedPipeSecurity(_expectedSid);
        using (var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096, security))
        {
            server.WaitForConnection();

            // Read only a bounded frame before impersonation. .NET Framework
            // requires pipe data to have been read before RunAsClient can obtain
            // the client token. No request is parsed or acted upon before SID check.
            string json = ReadFrame(server);

            string clientSid = null;
            server.RunAsClient(delegate
            {
                using (WindowsIdentity client = WindowsIdentity.GetCurrent())
                    clientSid = client.User == null ? null : client.User.Value;
            });

            if (!String.Equals(clientSid, _expectedSid, StringComparison.Ordinal))
                throw new UnauthorizedAccessException("Mock pipe rejected client SID. Expected=" + _expectedSid + "; observed=" + (clientSid ?? "<null>"));

            HelperProtocolRequest request = HelperProtocolContract.ParseRequest(json);
            if (!_replay.TryAccept(request.Nonce))
                throw new UnauthorizedAccessException("Mock pipe rejected a replayed nonce.");

            // Protocol-v1 mock response. The mock never performs the requested operation.
            var response = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "protocolVersion", HelperProtocolContract.CurrentVersion },
                { "requestId", request.RequestId.ToString("D") },
                { "operation", request.Operation },
                { "status", "not-ready" },
                { "diagnosticCode", "transaction-not-ready" }
            };
            var serializer = new JavaScriptSerializer();
            WriteFrame(server, serializer.Serialize(response));
            server.Flush();
        }
    }

    internal static void SendAndReceive(string pipeName, string requestJson, out string responseJson)
    {
        SendAndReceive(pipeName, requestJson, 5000, CancellationToken.None, out responseJson);
    }

    internal static void SendAndReceive(string pipeName, string requestJson, int timeoutMilliseconds,
        CancellationToken cancellationToken, out string responseJson)
    {
        if (timeoutMilliseconds < 1 || timeoutMilliseconds > 120000)
            throw new ArgumentOutOfRangeException("timeoutMilliseconds");

        using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None))
        using (cancellationToken.Register(delegate { try { client.Dispose(); } catch { } }))
        {
            cancellationToken.ThrowIfCancellationRequested();
            client.Connect(Math.Min(timeoutMilliseconds, 5000));
            WriteFrame(client, requestJson);

            var readTask = System.Threading.Tasks.Task.Factory.StartNew(
                delegate { return ReadFrame(client); },
                CancellationToken.None,
                System.Threading.Tasks.TaskCreationOptions.LongRunning,
                System.Threading.Tasks.TaskScheduler.Default);

            bool completed;
            try
            {
                completed = readTask.Wait(timeoutMilliseconds);
            }
            catch (AggregateException ex)
            {
                if (cancellationToken.IsCancellationRequested)
                    throw new OperationCanceledException("Mock pipe response wait was cancelled.", ex, cancellationToken);
                throw ex.Flatten().InnerExceptions[0];
            }

            if (!completed)
            {
                try { client.Dispose(); } catch { }
                try { readTask.Wait(1000); } catch { }
                throw new TimeoutException("Timed out waiting for mock pipe response.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            responseJson = readTask.Result;
        }
    }

    internal static HelperProtocolResponse SendAndReceiveValidated(string pipeName, string requestJson,
        Guid expectedRequestId, string expectedOperation, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        string response;
        SendAndReceive(pipeName, requestJson, timeoutMilliseconds, cancellationToken, out response);
        return HelperProtocolResponseContract.Parse(response, expectedRequestId, expectedOperation);
    }

    internal static string ReadFrame(Stream stream)
    {
        byte[] header = ReadExact(stream, 4);
        int length = BitConverter.ToInt32(header, 0);
        if (length <= 0 || length > HelperProtocolContract.MaximumMessageCharacters)
            throw new InvalidDataException("Invalid pipe frame length.");
        byte[] payload = ReadExact(stream, length);
        return new UTF8Encoding(false, true).GetString(payload);
    }

    internal static void WriteFrame(Stream stream, string value)
    {
        byte[] payload = new UTF8Encoding(false, true).GetBytes(value);
        if (payload.Length == 0 || payload.Length > HelperProtocolContract.MaximumMessageCharacters)
            throw new InvalidDataException("Invalid pipe frame length.");
        byte[] header = BitConverter.GetBytes(payload.Length);
        stream.Write(header, 0, header.Length);
        stream.Write(payload, 0, payload.Length);
        stream.Flush();
    }

    private static byte[] ReadExact(Stream stream, int count)
    {
        byte[] buffer = new byte[count];
        int offset = 0;
        while (offset < count)
        {
            int read = stream.Read(buffer, offset, count - offset);
            if (read <= 0) throw new EndOfStreamException("Pipe closed during frame.");
            offset += read;
        }
        return buffer;
    }
}



internal static class MockNamedPipeTransportTests
{


    private static void AssertFrameRejected(string name, byte[] bytes)
    {
        try
        {
            using (var stream = new MemoryStream(bytes))
                MockNamedPipeServer.ReadFrame(stream);
            throw new Exception("Frame was unexpectedly accepted: " + name);
        }
        catch (InvalidDataException) { Console.WriteLine("PASS reject " + name); }
        catch (EndOfStreamException) { Console.WriteLine("PASS reject " + name); }
        catch (DecoderFallbackException) { Console.WriteLine("PASS reject " + name); }
    }

    private static byte[] FrameBytes(int length, byte[] payload)
    {
        byte[] header = BitConverter.GetBytes(length);
        byte[] result = new byte[header.Length + (payload == null ? 0 : payload.Length)];
        Buffer.BlockCopy(header, 0, result, 0, header.Length);
        if (payload != null) Buffer.BlockCopy(payload, 0, result, header.Length, payload.Length);
        return result;
    }

    private static void AssertRestrictedPipeDacl()
    {
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            PipeSecurity security = MockNamedPipeServer.CreateRestrictedPipeSecurity(identity.User.Value);
            if (!security.AreAccessRulesProtected)
                throw new Exception("Pipe DACL inheritance is not disabled.");

            AuthorizationRuleCollection rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier));
            if (rules.Count != 2)
                throw new Exception("Pipe DACL must contain exactly two explicit principals.");

            bool userAllowed = false;
            bool systemAllowed = false;
            foreach (PipeAccessRule rule in rules)
            {
                SecurityIdentifier sid = (SecurityIdentifier)rule.IdentityReference;
                if (rule.AccessControlType != AccessControlType.Allow)
                    throw new Exception("Unexpected deny/allow ACE in mock pipe DACL.");

                if (sid == identity.User &&
                    (rule.PipeAccessRights & PipeAccessRights.ReadWrite) == PipeAccessRights.ReadWrite)
                    userAllowed = true;
                else if (sid.IsWellKnown(WellKnownSidType.LocalSystemSid) &&
                    (rule.PipeAccessRights & PipeAccessRights.FullControl) == PipeAccessRights.FullControl)
                    systemAllowed = true;
                else
                    throw new Exception("Unexpected principal or insufficient rights in mock pipe DACL: " + sid.Value);
            }

            if (!userAllowed || !systemAllowed)
                throw new Exception("Expected current-user ReadWrite and SYSTEM FullControl ACEs were not found.");
        }
        Console.WriteLine("PASS restricted pipe DACL principals and rights");
    }

    private static void RunFrameBoundaryTests()
    {
        AssertFrameRejected("zero length", FrameBytes(0, new byte[0]));
        AssertFrameRejected("negative length", FrameBytes(-1, new byte[0]));
        AssertFrameRejected("oversized length", FrameBytes(HelperProtocolContract.MaximumMessageCharacters + 1, new byte[0]));
        AssertFrameRejected("truncated header", new byte[] { 1, 0 });
        AssertFrameRejected("truncated payload", FrameBytes(4, new byte[] { 0x7B, 0x7D }));
        AssertFrameRejected("invalid UTF-8", FrameBytes(1, new byte[] { 0xFF }));

        byte[] valid = FrameBytes(3, new byte[] { 0x61, 0x62, 0x63 });
        using (var source = new MemoryStream(valid))
        using (var chunked = new ChunkedReadStream(source, 1))
        {
            string decoded = MockNamedPipeServer.ReadFrame(chunked);
            if (!String.Equals(decoded, "abc", StringComparison.Ordinal))
                throw new Exception("Partial-read frame reconstruction failed.");
        }
        Console.WriteLine("PASS reconstruct fragmented frame");
    }

    private sealed class ChunkedReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly int _maximumChunk;
        internal ChunkedReadStream(Stream inner, int maximumChunk) { _inner = inner; _maximumChunk = maximumChunk; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override int Read(byte[] buffer, int offset, int count) { return _inner.Read(buffer, offset, Math.Min(count, _maximumChunk)); }
        public override void Flush() { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    private static void StartSilentServer(string pipeName, int holdMilliseconds, out Thread thread, out Exception failure)
    {
        failure = null;
        Exception captured = null;
        thread = new Thread(delegate()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                using (var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096,
                    MockNamedPipeServer.CreateRestrictedPipeSecurity(identity.User.Value)))
                {
                    server.WaitForConnection();
                    MockNamedPipeServer.ReadFrame(server);
                    Thread.Sleep(holdMilliseconds);
                }
            }
            catch (Exception ex) { captured = ex; }
        });
        thread.IsBackground = true;
        thread.Start();
        failure = captured;
    }

    private static void RunTimeoutAndCancellationTests(string request)
    {
        string timeoutPipe = "OrcaPersianHelp.Timeout." + Guid.NewGuid().ToString("N");
        Exception ignored;
        Thread timeoutServer;
        StartSilentServer(timeoutPipe, 1200, out timeoutServer, out ignored);
        bool timedOut = false;
        string response;
        try
        {
            MockNamedPipeServer.SendAndReceive(timeoutPipe, request, 200, CancellationToken.None, out response);
        }
        catch (TimeoutException) { timedOut = true; }
        if (!timedOut) throw new Exception("Response timeout was not enforced.");
        if (!timeoutServer.Join(4000)) throw new Exception("Silent timeout server did not stop.");
        Console.WriteLine("PASS bounded response timeout");

        string cancelPipe = "OrcaPersianHelp.Cancel." + Guid.NewGuid().ToString("N");
        Thread cancelServer;
        StartSilentServer(cancelPipe, 1200, out cancelServer, out ignored);
        using (var cancellation = new CancellationTokenSource())
        {
            Thread cancelTrigger = new Thread(delegate()
            {
                Thread.Sleep(250);
                cancellation.Cancel();
            });
            cancelTrigger.IsBackground = true;
            cancelTrigger.Start();
            bool cancelled = false;
            try
            {
                MockNamedPipeServer.SendAndReceive(cancelPipe, request, 5000, cancellation.Token, out response);
            }
            catch (OperationCanceledException) { cancelled = true; }
            if (!cancelled) throw new Exception("Pipe response cancellation was not observed.");
            if (!cancelServer.Join(4000)) throw new Exception("Silent cancellation server did not stop.");
        }
        Console.WriteLine("PASS response wait cancellation");
    }

    private static void RunLiveMismatchedResponseTest(string request)
    {
        string pipeName = "OrcaPersianHelp.BadResponse." + Guid.NewGuid().ToString("N");
        string invalidResponse = "{\"protocolVersion\":1,\"requestId\":\"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\"," +
            "\"operation\":\"install\",\"status\":\"not-ready\",\"diagnosticCode\":\"transaction-not-ready\"}";
        Exception serverFailure = null;
        var thread = new Thread(delegate()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                using (var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096,
                    MockNamedPipeServer.CreateRestrictedPipeSecurity(identity.User.Value)))
                {
                    server.WaitForConnection();
                    MockNamedPipeServer.ReadFrame(server);
                    MockNamedPipeServer.WriteFrame(server, invalidResponse);
                }
            }
            catch (Exception ex) { serverFailure = ex; }
        });
        thread.IsBackground = true;
        thread.Start();

        bool rejected = false;
        try
        {
            MockNamedPipeServer.SendAndReceiveValidated(pipeName, request,
                new Guid("123e4567-e89b-12d3-a456-426614174000"), "install", 3000, CancellationToken.None);
        }
        catch (FormatException) { rejected = true; }
        if (!thread.Join(4000)) throw new Exception("Invalid-response server did not stop.");
        if (serverFailure != null) throw new Exception("Invalid-response server failed.", serverFailure);
        if (!rejected) throw new Exception("Mismatched live response was accepted.");
        Console.WriteLine("PASS reject mismatched response over live pipe");
    }

    private static int Main()
    {
        string pipeName = "OrcaPersianHelp.Mock." + Guid.NewGuid().ToString("N");
        string request = "{\"protocolVersion\":1," +
            "\"requestId\":\"123e4567-e89b-12d3-a456-426614174000\"," +
            "\"nonce\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"," +
            "\"operation\":\"install\"," +
            "\"installationSelector\":\"desktop-default\"," +
            "\"productVersion\":\"2.5.3\"," +
            "\"artifactSha256\":\"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\"}";

        try
        {
            RunFrameBoundaryTests();
            var replay = new NonceReplayGuard();
            if (!replay.TryAccept("one-time-nonce") || replay.TryAccept("one-time-nonce"))
                throw new Exception("Nonce replay guard failed.");
            Console.WriteLine("PASS nonce replay guard");
            RunTimeoutAndCancellationTests(request);
            RunLiveMismatchedResponseTest(request);

            var server = new MockNamedPipeServer(pipeName);
            Exception serverFailure = null;
            var thread = new Thread(delegate()
            {
                try { server.RunOnce(); }
                catch (Exception ex) { serverFailure = ex; }
            });
            thread.IsBackground = true;
            thread.Start();

            string response = null;
            Exception clientFailure = null;
            try
            {
                MockNamedPipeServer.SendAndReceive(pipeName, request, out response);
            }
            catch (Exception ex)
            {
                clientFailure = ex;
            }

            if (!thread.Join(5000))
                throw new TimeoutException("Mock pipe server did not stop.");
            if (serverFailure != null)
                throw new Exception("Mock server rejected or failed while processing the client request.", serverFailure);
            if (clientFailure != null)
                throw new Exception("Mock pipe client failed without a server-side diagnostic.", clientFailure);

            HelperProtocolResponse parsedResponse = HelperProtocolResponseContract.Parse(
                response, new Guid("123e4567-e89b-12d3-a456-426614174000"), "install");
            if (parsedResponse.Status != "not-ready" ||
                parsedResponse.DiagnosticCode != "transaction-not-ready")
                throw new Exception("Mock response did not fail closed as transaction-not-ready.");

            Console.WriteLine("PASS same-user named-pipe request/response");
            AssertRestrictedPipeDacl();
            Console.WriteLine("PASS client SID verification");
            Console.WriteLine("MOCK_NAMED_PIPE_TRANSPORT: 14 passed, 0 failed");
            Console.WriteLine("MOCK_NAMED_PIPE_TRANSPORT_TESTS_PASS");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MOCK_NAMED_PIPE_TRANSPORT_TESTS_FAIL: " + ex);
            return 1;
        }
    }
}
