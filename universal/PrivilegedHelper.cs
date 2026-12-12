using System;
using System.Security.Principal;

internal static class PrivilegedHelper
{
    // Prototype only: no filesystem mutation until protected path and ACL
    // validation, trusted payload verification and lifecycle integration exist.
    internal static bool ValidOperation(string[] args)
    {
        return args != null && args.Length == 1 &&
            (args[0] == "install" || args[0] == "restore");
    }

    private static int Main(string[] args)
    {
        if (!ValidOperation(args)) return 2;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            if (!new WindowsPrincipal(identity).IsInRole(
                WindowsBuiltInRole.Administrator)) return 5;
        }
        // Fail closed. Never report success for an unimplemented operation.
        return 50;
    }
}
