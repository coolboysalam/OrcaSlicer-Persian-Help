using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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

    // JavaScriptSerializer materializes JSON objects into dictionaries and can
    // collapse duplicate property names. Scan the flat wire object first so
    // duplicate keys (including escaped aliases) are rejected before parsing.
    private static void ValidateFlatObjectAndUniqueKeys(string json)
    {
        int index = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        SkipWhitespace(json, ref index);
        RequireCharacter(json, ref index, '{');
        while (true)
        {
            SkipWhitespace(json, ref index);
            if (index < json.Length && json[index] == '}')
            {
                index++;
                break;
            }

            string key = ReadJsonString(json, ref index);
            if (!seen.Add(key))
                throw new FormatException("Duplicate request field: " + key);

            SkipWhitespace(json, ref index);
            RequireCharacter(json, ref index, ':');
            SkipWhitespace(json, ref index);

            if (index >= json.Length)
                throw new FormatException("Missing request value.");

            if (json[index] == '"')
            {
                ReadJsonString(json, ref index);
            }
            else
            {
                int start = index;
                while (index < json.Length && json[index] != ',' && json[index] != '}')
                {
                    if (json[index] == '{' || json[index] == '[' || json[index] == ']')
                        throw new FormatException("Nested protocol values are not permitted.");
                    index++;
                }
                if (String.IsNullOrWhiteSpace(json.Substring(start, index - start)))
                    throw new FormatException("Empty protocol value.");
            }

            SkipWhitespace(json, ref index);
            if (index < json.Length && json[index] == ',')
            {
                index++;
                continue;
            }
            if (index < json.Length && json[index] == '}')
            {
                index++;
                break;
            }
            throw new FormatException("Invalid protocol object separator.");
        }

        SkipWhitespace(json, ref index);
        if (index != json.Length)
            throw new FormatException("Trailing data after protocol object.");
    }

    private static string ReadJsonString(string json, ref int index)
    {
        RequireCharacter(json, ref index, '"');
        var value = new StringBuilder();
        while (index < json.Length)
        {
            char current = json[index++];
            if (current == '"') return value.ToString();
            if (current < 0x20) throw new FormatException("Control character in JSON string.");
            if (current != '\\\\')
            {
                value.Append(current);
                continue;
            }
            if (index >= json.Length) throw new FormatException("Incomplete JSON escape.");
            char escaped = json[index++];
            switch (escaped)
            {
                case '"': value.Append('"'); break;
                case '\\\\': value.Append('\\\\'); break;
                case '/': value.Append('/'); break;
                case 'b': value.Append('\\b'); break;
                case 'f': value.Append('\\f'); break;
                case 'n': value.Append('\\n'); break;
                case 'r': value.Append('\\r'); break;
                case 't': value.Append('\\t'); break;
                case 'u':
                    if (index + 4 > json.Length) throw new FormatException("Incomplete Unicode escape.");
                    int code;
                    if (!Int32.TryParse(json.Substring(index, 4), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out code))
                        throw new FormatException("Invalid Unicode escape.");
                    value.Append((char)code);
                    index += 4;
                    break;
                default: throw new FormatException("Invalid JSON escape.");
            }
        }
        throw new FormatException("Unterminated JSON string.");
    }

    private static void SkipWhitespace(string json, ref int index)
    {
        while (index < json.Length && Char.IsWhiteSpace(json[index])) index++;
    }

    private static void RequireCharacter(string json, ref int index, char expected)
    {
        if (index >= json.Length || json[index] != expected)
            throw new FormatException("Invalid protocol object structure.");
        index++;
    }

    internal static HelperProtocolRequest ParseRequest(string json)
    {
        if (String.IsNullOrEmpty(json) || json.Length > MaximumMessageCharacters)
            throw new FormatException("Empty or oversized protocol message.");

        ValidateFlatObjectAndUniqueKeys(json);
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
