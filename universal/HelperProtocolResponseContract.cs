using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

internal sealed class HelperProtocolResponse
{
    internal int ProtocolVersion { get; private set; }
    internal Guid RequestId { get; private set; }
    internal string Operation { get; private set; }
    internal string Status { get; private set; }
    internal string DiagnosticCode { get; private set; }

    internal HelperProtocolResponse(int version, Guid requestId, string operation, string status, string diagnosticCode)
    {
        ProtocolVersion = version;
        RequestId = requestId;
        Operation = operation;
        Status = status;
        DiagnosticCode = diagnosticCode;
    }
}

internal static class HelperProtocolResponseContract
{
    private static readonly string[] RequiredFields = {
        "protocolVersion", "requestId", "operation", "status", "diagnosticCode"
    };

    private static readonly HashSet<string> AllowedStatuses = new HashSet<string>(StringComparer.Ordinal) {
        "accepted", "rejected", "completed", "cancelled", "failed", "not-ready"
    };

    private static readonly HashSet<string> AllowedDiagnosticCodes = new HashSet<string>(StringComparer.Ordinal) {
        "none", "invalid-request", "unauthorized-client", "replay-detected",
        "unsupported-installation", "unsupported-version", "artifact-verification-failed",
        "transaction-not-ready", "cancelled-by-user", "operation-timeout", "internal-error"
    };

    internal static HelperProtocolResponse Parse(string json, Guid expectedRequestId, string expectedOperation)
    {
        if (String.IsNullOrEmpty(json) || json.Length > HelperProtocolContract.MaximumMessageCharacters)
            throw new FormatException("Empty or oversized response.");

        if (expectedRequestId == Guid.Empty)
            throw new ArgumentException("Expected request ID must not be empty.", "expectedRequestId");
        if (expectedOperation != "install" && expectedOperation != "restore")
            throw new ArgumentException("Expected operation is not supported.", "expectedOperation");

        HelperProtocolContract.ValidateFlatObjectAndUniqueKeys(json);

        var serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = HelperProtocolContract.MaximumMessageCharacters;
        serializer.RecursionLimit = 4;

        object parsed;
        try { parsed = serializer.DeserializeObject(json); }
        catch (Exception ex) { throw new FormatException("Malformed response JSON.", ex); }

        var fields = parsed as IDictionary<string, object>;
        if (fields == null || fields.Count != RequiredFields.Length)
            throw new FormatException("Response must contain exactly the defined fields.");

        foreach (string field in RequiredFields)
            if (!fields.ContainsKey(field))
                throw new FormatException("Missing response field: " + field);

        int version;
        if (!(fields["protocolVersion"] is int) ||
            !Int32.TryParse(Convert.ToString(fields["protocolVersion"], CultureInfo.InvariantCulture),
                NumberStyles.None, CultureInfo.InvariantCulture, out version) ||
            version != HelperProtocolContract.CurrentVersion)
            throw new FormatException("Unsupported response protocol version.");

        string requestIdText = RequireString(fields, "requestId", 36);
        Guid requestId;
        if (!Guid.TryParseExact(requestIdText, "D", out requestId) || requestId != expectedRequestId)
            throw new FormatException("Response request ID does not match the outstanding request.");

        string operation = RequireString(fields, "operation", 16);
        if (!String.Equals(operation, expectedOperation, StringComparison.Ordinal))
            throw new FormatException("Response operation does not match the outstanding request.");

        string status = RequireString(fields, "status", 16);
        if (!AllowedStatuses.Contains(status))
            throw new FormatException("Unknown response status.");

        string diagnosticCode = RequireString(fields, "diagnosticCode", 40);
        if (!AllowedDiagnosticCodes.Contains(diagnosticCode))
            throw new FormatException("Unknown response diagnostic code.");

        return new HelperProtocolResponse(version, requestId, operation, status, diagnosticCode);
    }

    private static string RequireString(IDictionary<string, object> fields, string name, int maximumLength)
    {
        string value = fields[name] as string;
        if (String.IsNullOrEmpty(value) || value.Length > maximumLength)
            throw new FormatException("Invalid response field: " + name);
        return value;
    }
}
