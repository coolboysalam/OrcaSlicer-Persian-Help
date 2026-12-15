using System;

internal static class HelperProtocolContractTests
{
    private static int _passed;
    private static int _failed;

    private static string ValidRequest()
    {
        return "{\"protocolVersion\":1," +
            "\"requestId\":\"123e4567-e89b-12d3-a456-426614174000\"," +
            "\"nonce\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"," +
            "\"operation\":\"install\"," +
            "\"installationSelector\":\"desktop-default\"," +
            "\"productVersion\":\"2.5.3\"," +
            "\"artifactSha256\":\"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\"}";
    }

    private static void Accept(string name, string json)
    {
        try { HelperProtocolContract.ParseRequest(json); _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
    }

    private static void Reject(string name, string json)
    {
        try { HelperProtocolContract.ParseRequest(json); _failed++; Console.WriteLine("FAIL " + name + ": request was accepted"); }
        catch (FormatException) { _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": unexpected " + ex.GetType().Name); }
    }

    private static int Main()
    {
        string valid = ValidRequest();
        Accept("valid fixed request", valid);
        Accept("valid restore request", valid.Replace("\"install\"", "\"restore\""));

        Reject("malformed JSON", "{");
        Reject("unknown field", valid.Substring(0, valid.Length - 1) + ",\"path\":\"C:\\\\Windows\"}");
        Reject("duplicate field", valid.Replace("\"operation\":\"install\"", "\"operation\":\"install\",\"oper\\u0061tion\":\"restore\""));
        Reject("unsupported protocol version", valid.Replace("\"protocolVersion\":1", "\"protocolVersion\":2"));
        Reject("arbitrary operation", valid.Replace("\"install\"", "\"execute\""));
        Reject("arbitrary installation path", valid.Replace("desktop-default", "C:\\\\Users\\\\Public"));
        Reject("invalid request identifier", valid.Replace("123e4567-e89b-12d3-a456-426614174000", "not-a-guid"));
        Reject("short nonce", valid.Replace("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "abcd"));
        Reject("invalid product version", valid.Replace("2.5.3", "..\\\\payload"));
        Reject("invalid artifact digest", valid.Replace("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "xyz"));
        Reject("oversized message", new string(' ', HelperProtocolContract.MaximumMessageCharacters + 1));

        Console.WriteLine("HELPER_PROTOCOL_CONTRACT: " + _passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }
}
