using System;

internal static class HelperProtocolResponseContractTests
{
    private static int _passed;
    private static int _failed;
    private static readonly Guid RequestId = new Guid("123e4567-e89b-12d3-a456-426614174000");

    private static string ValidResponse()
    {
        return "{\"protocolVersion\":1," +
            "\"requestId\":\"123e4567-e89b-12d3-a456-426614174000\"," +
            "\"operation\":\"install\"," +
            "\"status\":\"accepted\"," +
            "\"diagnosticCode\":\"none\"}";
    }

    private static void Accept(string name, string json)
    {
        try
        {
            HelperProtocolResponse response = HelperProtocolResponseContract.Parse(json, RequestId, "install");
            if (response.RequestId != RequestId || response.Operation != "install")
                throw new Exception("Parsed response identity mismatch.");
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
    }

    private static void Reject(string name, string json, Guid? expectedId = null, string expectedOperation = "install")
    {
        try
        {
            HelperProtocolResponseContract.Parse(json, expectedId ?? RequestId, expectedOperation);
            _failed++;
            Console.WriteLine("FAIL " + name + ": response was accepted");
        }
        catch (FormatException) { _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": unexpected " + ex.GetType().Name); }
    }

    private static int Main()
    {
        string valid = ValidResponse();
        Accept("valid accepted response", valid);
        Accept("valid completed response", valid.Replace("\"accepted\"", "\"completed\""));

        Reject("malformed JSON", "{");
        Reject("missing field", valid.Replace(",\"diagnosticCode\":\"none\"", ""));
        Reject("unexpected field", valid.Substring(0, valid.Length - 1) + ",\"message\":\"do not trust me\"}");
        Reject("duplicate field", valid.Replace("\"status\":\"accepted\"", "\"status\":\"accepted\",\"st\\u0061tus\":\"failed\""));
        Reject("unsupported protocol version", valid.Replace("\"protocolVersion\":1", "\"protocolVersion\":2"));
        Reject("wrong request ID", valid, new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
        Reject("wrong operation echo", valid.Replace("\"install\"", "\"restore\""));
        Reject("unknown status", valid.Replace("\"accepted\"", "\"success\""));
        Reject("unknown diagnostic code", valid.Replace("\"none\"", "\"run-arbitrary-command\""));
        Reject("free-form diagnostic text", valid.Replace("\"none\"", "\"Exception: path C:\\\\secret\""));
        Reject("oversized response", new string(' ', HelperProtocolContract.MaximumMessageCharacters + 1));

        Console.WriteLine("HELPER_PROTOCOL_RESPONSE: " + _passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }
}
