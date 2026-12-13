using System;

// Production adapter: transaction metadata keys are always stored under the
// current Windows user's LocalAppData DPAPI scope. The catalog directory is
// never used as a key-store root.
internal static class LocalAuthenticatedTransactionAdapter
{
    private static byte[] CreateRecord(string type, string version, string token,
        string originalHash, string nextHash)
    {
        return LocalAuthenticatedRecordStore.Create(null, type, version, token, originalHash, nextHash);
    }

    private static bool VerifyRecord(byte[] record, string type, string version, string token,
        string originalHash, string nextHash)
    {
        return LocalAuthenticatedRecordStore.Verify(null, record, type, version, token,
            originalHash, nextHash);
    }

    internal static void Execute(string catalogDirectory, string catalogLeaf, string version,
        byte[] verifiedPayload, Action<string> fault = null)
    {
        HandleRelativeCatalogTransaction.Execute(catalogDirectory, catalogLeaf, version,
            verifiedPayload, CreateRecord, fault);
    }

    internal static HandleRelativeCatalogRecovery.Result Recover(string catalogDirectory,
        string catalogLeaf, string version, Action<string> fault = null)
    {
        return HandleRelativeCatalogRecovery.Recover(catalogDirectory, catalogLeaf, version,
            VerifyRecord, fault);
    }

    internal static bool SelfTest()
    {
        string token = Guid.NewGuid().ToString("N");
        string original = new string('A', 64);
        string next = new string('B', 64);
        byte[] record = CreateRecord("JOURNAL", "2.5.3", token, original, next);
        if (!VerifyRecord(record, "JOURNAL", "2.5.3", token, original, next)) return false;
        if (VerifyRecord(record, "JOURNAL", "2.5.3", Guid.NewGuid().ToString("N"), original, next)) return false;
        byte[] altered = (byte[])record.Clone();
        altered[altered.Length - 3] = (byte)(altered[altered.Length - 3] == (byte)'0' ? '1' : '0');
        if (VerifyRecord(altered, "JOURNAL", "2.5.3", token, original, next)) return false;
        return true;
    }
}
