using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

internal static class ProtectedAclValidator
{
    // Conservative screening only, not effective-access evaluation.
    // Reject unfamiliar write grants even if a deny ACE might override them.
    private static bool Trusted(SecurityIdentifier sid)
    {
        return sid != null && (
            sid.IsWellKnown(WellKnownSidType.LocalSystemSid) ||
            sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
            sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");
    }

    internal static void ScreenExistingObject(string path)
    {
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Reparse point rejected.");
        FileSystemSecurity security;
        if ((attributes & FileAttributes.Directory) != 0)
            security = Directory.GetAccessControl(path, AccessControlSections.Owner | AccessControlSections.Access);
        else
            security = File.GetAccessControl(path, AccessControlSections.Owner | AccessControlSections.Access);
        if (!Trusted((SecurityIdentifier)security.GetOwner(typeof(SecurityIdentifier))))
            throw new UnauthorizedAccessException("Untrusted object owner.");
        var descriptor = new RawSecurityDescriptor(security.GetSecurityDescriptorBinaryForm(), 0);
        if (descriptor.DiscretionaryAcl == null)
            throw new UnauthorizedAccessException("Null DACL rejected.");
        foreach (GenericAce ace in descriptor.DiscretionaryAcl)
        {
            var common = ace as CommonAce;
            if (common == null || common.IsCallback)
                throw new UnauthorizedAccessException("Unsupported ACL entry.");
            if (common.AceQualifier == AceQualifier.AccessDenied) continue;
            if (common.AceQualifier != AceQualifier.AccessAllowed)
                throw new UnauthorizedAccessException("Unsupported ACL qualifier.");
            // Write data, append, EA, attributes, delete child, delete,
            // WRITE_DAC, WRITE_OWNER, generic write/all, maximum allowed.
            const uint mutationMask = 0x520D0156u;
            if ((unchecked((uint)common.AccessMask) & mutationMask) != 0 &&
                !Trusted(common.SecurityIdentifier))
                throw new UnauthorizedAccessException("Untrusted mutation grant.");
        }
    }
}
