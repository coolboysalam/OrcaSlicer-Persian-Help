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

            // JavaScriptSerializer serializes public dictionary entries reliably;
            // the internal DTO type above is intentionally not used for wire output.
            var response = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "requestId", request.RequestId.ToString("D") },
                { "status", "mock-accepted" },
                { "protocolVersion", HelperProtocolContract.CurrentVersion }
            };
            var serializer = new JavaScriptSerializer();
            WriteFrame(server, serializer.Serialize(response));
            server.Flush();
        }
    }

    internal static void SendAndReceive(string pipeName, string requestJson, out string responseJson)
    {
        using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None))
        {
            client.Connect(5000);
            WriteFrame(client, requestJson);
            responseJson = ReadFrame(client);
        }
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

            var serializer = new JavaScriptSerializer();
            var fields = serializer.DeserializeObject(response) as IDictionary<string, object>;
            if (fields == null)
                throw new Exception("Mock pipe response is not a JSON object. Raw response: " + response);

            string[] requiredResponseFields = { "requestId", "status", "protocolVersion" };
            foreach (string field in requiredResponseFields)
                if (!fields.ContainsKey(field))
                    throw new Exception("Mock pipe response missing field '" + field + "'. Raw response: " + response);

            if (fields.Count != requiredResponseFields.Length)
                throw new Exception("Mock pipe response contains unexpected fields. Raw response: " + response);

            string actualStatus = Convert.ToString(fields["status"], System.Globalization.CultureInfo.InvariantCulture);
            string actualRequestId = Convert.ToString(fields["requestId"], System.Globalization.CultureInfo.InvariantCulture);
            int actualProtocolVersion;
            if (!Int32.TryParse(Convert.ToString(fields["protocolVersion"], System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out actualProtocolVersion))
                throw new Exception("Mock pipe response protocolVersion is not an integer. Raw response: " + response);

            if (!String.Equals(actualStatus, "mock-accepted", StringComparison.Ordinal))
                throw new Exception("Unexpected mock pipe response status: " + actualStatus + ". Raw response: " + response);
            if (!String.Equals(actualRequestId, "123e4567-e89b-12d3-a456-426614174000", StringComparison.Ordinal))
                throw new Exception("Unexpected mock pipe response requestId: " + actualRequestId + ". Raw response: " + response);
            if (actualProtocolVersion != HelperProtocolContract.CurrentVersion)
                throw new Exception("Unexpected mock pipe response protocolVersion: " + actualProtocolVersion + ". Raw response: " + response);

            Console.WriteLine("PASS same-user named-pipe request/response");
            AssertRestrictedPipeDacl();
            Console.WriteLine("PASS client SID verification");
            Console.WriteLine("MOCK_NAMED_PIPE_TRANSPORT: 11 passed, 0 failed");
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
