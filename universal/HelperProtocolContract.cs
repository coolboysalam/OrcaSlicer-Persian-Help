using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class HelperProtocolRequest
{
    internal int ProtocolVersion { get; private set; }
    internal Guid RequestId { get; private set; }
    internal string Nonce { get; private set; }
    internal string Operation { get; private set; }
    internal string InstallationSelector { get; private set; }
    internal string ProductVersion { get; private set; }
    internal string ArtifactSha256 { get; private set; }

    internal HelperProtocolRequest(int protocolVersion, Guid requestId, string nonce,
        string operation, string selector, string productVersion, string artifactSha256)
    {
        ProtocolVersion = protocolVersion;
        RequestId = requestId;
        Nonce = nonce;
        Operation = operation;
        InstallationSelector = selector;
        ProductVersion = productVersion;
        ArtifactSha256 = artifactSha256;
    }
}

internal static class HelperProtocolContract
{
    internal const int CurrentVersion = 1;
    internal const int MaximumMessageCharacters = 16384;
    private static readonly string[] RequiredFields = {
        "protocolVersion", "requestId", "nonce", "operation",
        "installationSelector", "productVersion", "artifactSha256"
    };

    internal static HelperProtocolRequest ParseRequest(string json)
    {
        if (String.IsNullOrEmpty(json) || json.Length > MaximumMessageCharacters)
            throw new FormatException("Empty or oversized protocol message.");

        var serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = MaximumMessageCharacters;
        serializer.RecursionLimit = 4;

        object parsed;
        try { parsed = serializer.DeserializeObject(json); }
        catch (Exception ex) { throw new FormatException("Malformed protocol JSON.", ex); }

        var fields = parsed as IDictionary<string, object>;
        if (fields == null || fields.Count != RequiredFields.Length)
            throw new FormatException("Request must be a flat object with exactly the defined fields.");

        foreach (string field in RequiredFields)
            if (!fields.ContainsKey(field))
                throw new FormatException("Missing required field: " + field);

        int protocolVersion;
        if (!(fields["protocolVersion"] is int) ||
            !Int32.TryParse(Convert.ToString(fields["protocolVersion"], CultureInfo.InvariantCulture),
                NumberStyles.None, CultureInfo.InvariantCulture, out protocolVersion) ||
            protocolVersion != CurrentVersion)
            throw new FormatException("Unsupported protocol version.");

        Guid requestId;
        string requestIdText = RequireString(fields, "requestId", 36);
        if (!Guid.TryParseExact(requestIdText, "D", out requestId))
            throw new FormatException("Invalid request identifier.");

        string nonce = RequireString(fields, "nonce", 64);
        if (!Regex.IsMatch(nonce, @"\A[0-9a-fA-F]{64}\z"))
            throw new FormatException("Invalid nonce.");

        string operation = RequireString(fields, "operation", 16);
        if (operation != "install" && operation != "restore")
            throw new FormatException("Unsupported operation.");

        string selector = RequireString(fields, "installationSelector", 32);
        if (selector != "desktop-default")
            throw new FormatException("Unsupported installation selector.");

        string productVersion = RequireString(fields, "productVersion", 32);
        if (!Regex.IsMatch(productVersion, @"\A[0-9]+\.[0-9]+(?:\.[0-9]+)?\z"))
            throw new FormatException("Invalid product version.");

        string digest = RequireString(fields, "artifactSha256", 64);
        if (!Regex.IsMatch(digest, @"\A[0-9a-fA-F]{64}\z"))
            throw new FormatException("Invalid artifact digest.");

        return new HelperProtocolRequest(protocolVersion, requestId, nonce,
            operation, selector, productVersion, digest);
    }

    private static string RequireString(IDictionary<string, object> fields, string name, int maximumLength)
    {
        string value = fields[name] as string;
        if (String.IsNullOrEmpty(value) || value.Length > maximumLength)
            throw new FormatException("Invalid field: " + name);
        return value;
    }
}
