using System;
using System.IO;
using System.Security.Principal;

internal static class PrivilegedHelper
{
    internal const int InvalidCommand = 2, AccessDenied = 5, NotReady = 50;
    internal static bool ValidOperation(string[] args)
    {
        return args != null && args.Length == 2 &&
            (args[0] == "install" || args[0] == "restore") &&
            args[1] == "desktop-default";
    }

    private static int Main(string[] args)
    {
        if (!ValidOperation(args)) return InvalidCommand;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            if (!new WindowsPrincipal(identity).IsInRole(
                WindowsBuiltInRole.Administrator)) return AccessDenied;
        }
        // Deliberately fail closed until the complete authorization and
        // replacement boundary is implemented and independently tested.
        return NotReady;
    }
}
