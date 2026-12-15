using System;
using System.IO;
using System.Security.Cryptography;

internal static class HelperLaunchPolicy
{
    // No production binary pin has been approved. Never elevate from this prototype.
    private const string ApprovedHelperSha256 = "";
    internal static string ExpectedPath()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "OrcaPersianHelpUniversal", "PrivilegedHelper.exe");
    }
    internal static void VerifyBytes(byte[] bytes, string pin)
    {
        if (String.IsNullOrEmpty(pin) || !System.Text.RegularExpressions.Regex.IsMatch(pin, @"\A[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("Helper trust pin missing or invalid.");
        if (bytes == null || bytes.Length == 0 || bytes.Length > 32 * 1024 * 1024)
            throw new InvalidDataException("Invalid helper size.");
        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            if (!String.Equals(actual, pin, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Helper binary hash mismatch.");
        }
    }
    // Read-only screening; not a launch authorization or race-free execution boundary.
    internal static void Screen()
    {
        if (ApprovedHelperSha256.Length == 0)
            throw new InvalidDataException("Production helper is not approved.");
        string path = ExpectedPath();
        ProtectedPathValidator.ValidateExistingPath(path);
        ProtectedAclValidator.ScreenExistingObject(Path.GetDirectoryName(path));
        ProtectedAclValidator.ScreenExistingObject(path);
        using (var reader = new VerifiedReadHandle(path))
            VerifyBytes(reader.ReadVerified(32 * 1024 * 1024), ApprovedHelperSha256);
    }
}
