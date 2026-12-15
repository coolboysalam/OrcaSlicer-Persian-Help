using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Diagnostic transport only. No elevated launch or catalog operations.
internal sealed class DiagnosticNamedPipeServer : IDisposable
{
    private readonly NamedPipeServerStream pipe;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly int timeout;
    private bool used;
    private readonly SecurityIdentifier expectedSid;
    private readonly uint expectedSession;

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int informationClass,
        out uint information, int informationLength, out int returnLength);

    private static uint TokenSession(WindowsIdentity identity)
    {
        uint session;
        int length;
        if (!GetTokenInformation(identity.Token, 12, out session, sizeof(uint), out length) || length != sizeof(uint))
            throw new UnauthorizedAccessException("Cannot verify token session.");
        return session;
    }

    private void VerifyClientIdentity()
    {
        bool verified = false;
        pipe.RunAsClient(delegate {
            using (var identity = WindowsIdentity.GetCurrent(true))
            {
                if (identity != null && identity.User != null && expectedSid.Equals(identity.User) &&
                    TokenSession(identity) == expectedSession &&
                    !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    verified = true;
            }
        });
        if (!verified) throw new UnauthorizedAccessException("Diagnostic client identity mismatch.");
    }
    internal string Name { get; private set; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        internal int Length;
        internal IntPtr Descriptor;
        internal int Inherit;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafePipeHandle CreateNamedPipe(
        string name, uint openMode, uint pipeMode, uint maxInstances,
        uint outSize, uint inSize, uint defaultTimeout, ref SecurityAttributes attributes);

    internal DiagnosticNamedPipeServer(int timeoutMilliseconds)
    {
        if (timeoutMilliseconds < 1 || timeoutMilliseconds > 30000)
            throw new ArgumentOutOfRangeException("timeoutMilliseconds");
        timeout = timeoutMilliseconds;
        Name = "OrcaPersianHelp.Diagnostic." + Guid.NewGuid().ToString("N");
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        using (var identity = WindowsIdentity.GetCurrent())
        {
            if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException("Diagnostic server must run unelevated.");
            expectedSid = identity.User;
            if (expectedSid == null) throw new UnauthorizedAccessException("Missing server SID.");
            expectedSession = TokenSession(identity);
            security.AddAccessRule(new PipeAccessRule(identity.User,
                PipeAccessRights.ReadWrite, AccessControlType.Allow));
        }
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        byte[] descriptor = security.GetSecurityDescriptorBinaryForm();
        IntPtr ptr = Marshal.AllocHGlobal(descriptor.Length);
        try
        {
            Marshal.Copy(descriptor, 0, ptr, descriptor.Length);
            var attributes = new SecurityAttributes {
                Length = Marshal.SizeOf(typeof(SecurityAttributes)), Descriptor = ptr, Inherit = 0
            };
            // DUPLEX | FIRST_PIPE_INSTANCE | OVERLAPPED; MESSAGE | READMODE_MESSAGE | REJECT_REMOTE.
            var handle = CreateNamedPipe(@"\\.\pipe\" + Name, 0x40080003, 0x0000000e,
                1, 16388, 16388, 0, ref attributes);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(error);
            }
            try { pipe = new NamedPipeServerStream(PipeDirection.InOut, true, false, handle); }
            catch { handle.Dispose(); throw; }
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    private void Await(IAsyncResult result)
    {
        int remaining = Math.Max(0, timeout - (int)clock.ElapsedMilliseconds);
        if (!result.AsyncWaitHandle.WaitOne(remaining))
        {
            pipe.Dispose();
            throw new TimeoutException("Diagnostic pipe deadline.");
        }
    }

    // One Windows message per request, including the four-byte length prefix.
    // A second message is never consumed or dispatched.
    internal void ServeOnce()
    {
        if (used) throw new InvalidOperationException("Single-use server.");
        used = true;
        try
        {
            var connect = pipe.BeginWaitForConnection(null, null);
            Await(connect);
            pipe.EndWaitForConnection(connect);
            pipe.ReadMode = PipeTransmissionMode.Message;
            byte[] frame = new byte[16389];
            int count = 0;
            do
            {
                var read = pipe.BeginRead(frame, count, frame.Length - count, null, null);
                Await(read);
                int n = pipe.EndRead(read);
                if (n == 0) throw new EndOfStreamException();
                count += n;
                if (count > 16388) throw new FormatException("Oversized frame.");
            } while (!pipe.IsMessageComplete);
            VerifyClientIdentity();
            if (count < 5) throw new FormatException("Missing frame.");
            uint size = (uint)frame[0] | ((uint)frame[1] << 8) |
                ((uint)frame[2] << 16) | ((uint)frame[3] << 24);
            if (size != (uint)(count - 4)) throw new FormatException("Invalid frame length.");
            var utf8 = new UTF8Encoding(false, true);
            var request = HelperProtocolContract.ParseRequest(utf8.GetString(frame, 4, (int)size));
            if (request.RequestId == Guid.Empty) throw new FormatException("Empty request ID.");
            // No authority is granted here, regardless of request or caller.
            string json = "{\"protocolVersion\":1,\"requestId\":\"" + request.RequestId.ToString("D") +
                "\",\"operation\":\"" + request.Operation +
                "\",\"status\":\"not-ready\",\"diagnosticCode\":\"transaction-not-ready\"}";
            byte[] body = utf8.GetBytes(json);
            byte[] response = new byte[body.Length + 4];
            Buffer.BlockCopy(BitConverter.GetBytes(body.Length), 0, response, 0, 4);
            Buffer.BlockCopy(body, 0, response, 4, body.Length);
            var write = pipe.BeginWrite(response, 0, response.Length, null, null);
            Await(write);
            pipe.EndWrite(write);
        }
        catch { pipe.Dispose(); throw; }
    }

    public void Dispose() { pipe.Dispose(); }
}
