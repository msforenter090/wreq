using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Wreq.Core;

namespace Wreq.Api.Mcp;

/// <summary>
/// Compares what an agent sends with what the tool has declared. The package only says "An error occurred" when something is missing or
/// of the wrong type, and nothing at all about a name that it does not know. Then a search would find too much without a word.
/// </summary>
internal static class ToolArguments
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Check(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) => (request, ct) =>
        request.MatchedPrimitive is McpServerTool tool && FindProblems(tool, request.Params?.Arguments) is { } error
            ? ValueTask.FromResult(ToolAnswer.Refuse(error))
            : next(request, ct);

    private static Error? FindProblems(McpServerTool tool, IDictionary<string, JsonElement>? arguments)
    {
        var schema = tool.ProtocolTool.InputSchema;
        var declared = schema.GetProperty("properties").EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
        var required = schema.TryGetProperty("required", out var names) ? names.EnumerateArray().Select(n => n.GetString()!) : [];
        var given = (arguments ?? new Dictionary<string, JsonElement>())
            .Where(argument => argument.Value.ValueKind != JsonValueKind.Null)
            .ToDictionary();
        var problems = new Problems();
        foreach (var name in required.Where(name => !given.ContainsKey(name)))
        {
            problems.Add(name, "Required.");
        }

        foreach (var (name, value) in given)
        {
            if (!declared.TryGetValue(name, out var property))
            {
                problems.Add(name, declared.Count == 0
                    ? "Unknown. This tool takes no arguments."
                    : $"Unknown. Possible: {string.Join(", ", declared.Keys)}.");
            }
            else if (Takes(property, "integer") ? !IsWholeNumber(value) : value.ValueKind != JsonValueKind.String)
            {
                problems.Add(name, Takes(property, "integer") ? "Has to be a whole number." : "Has to be a text.");
            }
        }

        return problems.Any ? problems.ToError("tool.invalidArguments", $"{tool.ProtocolTool.Name} was called in a wrong way.") : null;
    }

    /// <summary>The type is one name, or a list of them when null is possible.</summary>
    private static bool Takes(JsonElement property, string type) => property.GetProperty("type") is var declared
        && (declared.ValueKind == JsonValueKind.Array ? declared.EnumerateArray() : Enumerable.Repeat(declared, 1))
            .Any(name => name.ValueEquals(type));

    /// <summary>In quotation marks too, which the package accepts.</summary>
    private static bool IsWholeNumber(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.TryGetInt32(out _),
        JsonValueKind.String => int.TryParse(value.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
        _ => false,
    };
}
