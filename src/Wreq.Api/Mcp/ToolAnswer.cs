using ModelContextProtocol.Protocol;
using Wreq.Core;

namespace Wreq.Api.Mcp;

/// <summary>What a tool gives back: a text, or why there is none and what the agent can do about it.</summary>
internal static class ToolAnswer
{
    public static CallToolResult Of(string text) => new() { Content = [new TextContentBlock { Text = text }] };

    public static CallToolResult Refuse(Error error)
    {
        var problems = (error.Problems ?? new Dictionary<string, string[]>())
            .SelectMany(problem => problem.Value, (problem, message) => $"\n- {NameOf(problem.Key)}: {message}");
        var advice = AdviceFor(error.Code) is { } text ? $"\n{text}" : "";
        return new()
        {
            IsError = true,
            Content = [new TextContentBlock { Text = $"{error.Message}{string.Concat(problems)}{advice}" }],
        };
    }

    /// <summary>The services know the words of a search by the name that they have in an address.</summary>
    private static string NameOf(string place) => place == "q" ? "text" : place;

    private static string? AdviceFor(string code) => code switch
    {
        "project.notFound" => "list_projects gives the keys of all projects.",
        "item.notFound" => "search_items finds items by words, type, path or status, and gives their number and id.",
        "items.invalidQuery" => "describe_project says which types, statuses and paths the project has.",
        _ => null,
    };
}
