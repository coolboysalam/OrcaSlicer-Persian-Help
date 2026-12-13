using System;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

internal static class NativeRemotePipePolicyTests
{
    private const uint PIPE_ACCESS_DUPLEX = 0x00000003;
    private const uint PIPE_TYPE_BYTE = 0x00000000;
    private const uint PIPE_READMODE_BYTE = 0x00000000;
    private const uint PIPE_WAIT = 0x00000000;
    private const uint PIPE_REJECT_REMOTE_CLIENTS = 0x00000008;
    private const uint PIPE_UNLIMITED_INSTANCES = 255;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint OPEN_EXISTING = 3;
    private const int ERROR_PIPE_CONNECTED = 535;

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        public int bInheritHandle;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateNamedPipe(
        string lpName, uint dwOpenMode, uint dwPipeMode, uint nMaxInstances,
        uint nOutBufferSize, uint nInBufferSize, uint nDefaultTimeOut,
        ref SECURITY_ATTRIBUTES lpSecurityAttributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition,
        uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ConnectNamedPipe(SafeFileHandle hNamedPipe, IntPtr lpOverlapped);

    private static void ReadExact(Stream stream, byte[] bytes)
    {
        int offset = 0;
        while (offset < bytes.Length)
        {
            int read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read <= 0) throw new EndOfStreamException("Native pipe closed during handshake.");
            offset += read;
        }
    }

    private static void AssertEqual(byte[] actual, string expected, string label)
    {
        string text = Encoding.ASCII.GetString(actual);
        if (!String.Equals(text, expected, StringComparison.Ordinal))
            throw new Exception(label + " mismatch: " + text);
    }

    private static void Main()
    {
        string pipeName = @"\\.\pipe\OrcaPersianHelp.RemotePolicy." + Guid.NewGuid().ToString("N");
        byte[] descriptor = null;
        IntPtr descriptorPtr = IntPtr.Zero;

        try
        {
            PipeSecurity security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                security.AddAccessRule(new PipeAccessRule(identity.User, PipeAccessRights.ReadWrite, AccessControlType.Allow));
                security.AddAccessRule(new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                    PipeAccessRights.FullControl, AccessControlType.Allow));
            }

            descriptor = security.GetSecurityDescriptorBinaryForm();
            descriptorPtr = Marshal.AllocHGlobal(descriptor.Length);
            Marshal.Copy(descriptor, 0, descriptorPtr, descriptor.Length);
            SECURITY_ATTRIBUTES attributes = new SECURITY_ATTRIBUTES
            {
                nLength = Marshal.SizeOf(typeof(SECURITY_ATTRIBUTES)),
                lpSecurityDescriptor = descriptorPtr,
                bInheritHandle = 0
            };

            uint mode = PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS;
            using (SafeFileHandle serverHandle = CreateNamedPipe(
                pipeName, PIPE_ACCESS_DUPLEX, mode, 1, 4096, 4096, 0, ref attributes))
            {
                if (serverHandle == null || serverHandle.IsInvalid)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateNamedPipe failed.");

                Console.WriteLine("PASS native pipe created with PIPE_REJECT_REMOTE_CLIENTS");

                using (SafeFileHandle clientHandle = CreateFile(
                    pipeName, GENERIC_READ | GENERIC_WRITE, 0, IntPtr.Zero,
                    OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (clientHandle == null || clientHandle.IsInvalid)
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Local CreateFile client failed.");

                    bool connected = ConnectNamedPipe(serverHandle, IntPtr.Zero);
                    int connectError = Marshal.GetLastWin32Error();
                    if (!connected && connectError != ERROR_PIPE_CONNECTED)
                        throw new Win32Exception(connectError, "ConnectNamedPipe failed.");

                    using (var server = new FileStream(serverHandle, FileAccess.ReadWrite, 4096, false))
                    using (var client = new FileStream(clientHandle, FileAccess.ReadWrite, 4096, false))
                    {
                        byte[] ping = Encoding.ASCII.GetBytes("PING");
                        client.Write(ping, 0, ping.Length);
                        client.Flush();
                        byte[] receivedPing = new byte[4];
                        ReadExact(server, receivedPing);
                        AssertEqual(receivedPing, "PING", "client-to-server");

                        byte[] pong = Encoding.ASCII.GetBytes("PONG");
                        server.Write(pong, 0, pong.Length);
                        server.Flush();
                        byte[] receivedPong = new byte[4];
                        ReadExact(client, receivedPong);
                        AssertEqual(receivedPong, "PONG", "server-to-client");
                    }
                }
            }

            Console.WriteLine("PASS local duplex handshake with remote-client rejection flag");
            Console.WriteLine("NATIVE_REMOTE_PIPE_POLICY: 2 passed, 0 failed");
            Console.WriteLine("NATIVE_REMOTE_PIPE_POLICY_TESTS_PASS");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("NATIVE_REMOTE_PIPE_POLICY_TESTS_FAIL: " + ex);
            Environment.ExitCode = 1;
        }
        finally
        {
            if (descriptorPtr != IntPtr.Zero) Marshal.FreeHGlobal(descriptorPtr);
        }
    }
}
