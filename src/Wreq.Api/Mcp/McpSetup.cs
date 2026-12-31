using ModelContextProtocol.Protocol;
using Wreq.Api.Auth;

namespace Wreq.Api.Mcp;

/// <summary>The MCP server, through which AI agents read. It is one more way to the services, beside the API.</summary>
public static class McpSetup
{
    private const string Introduction = """
        wreq keeps the requirements of software projects: requirements with their acceptance criteria, decisions and documents, and
        the links between them. Read here what a program has to do before you write or change its code.

        Find items with search_items, and read one in full with get_item: a requirement comes with its acceptance criteria.
        list_projects gives the key of a project, which every other tool needs. An item has a number for people, such as REQ-42, and
        an id. get_item takes both.

        Look at the status of an item. Only what was approved or accepted is agreed. Anything else, such as a draft, can still change.
        You can only read here. When an item is wrong or missing, tell the user, who can change it in wreq.
        """;

    public static void AddWreqMcp(this IServiceCollection services) => services
        .AddMcpServer(options =>
        {
            options.ServerInfo = new Implementation
            {
                Name = "wreq",

                // The protocol asks for one. Nobody has to look at it: an agent reads the list of tools each time.
                Version = typeof(McpSetup).Assembly.GetName().Version!.ToString(3),
            };
            options.ServerInstructions = Introduction;
        })

        // Without sessions, every request has its own token and nothing is kept in between.
        .WithHttpTransport(options => options.Stateless = true)
        .WithTools<WreqTools>()
        .WithRequestFilters(filters => filters.AddCallToolFilter(ToolArguments.Check));

    /// <summary>It is no part of a version of the API, because an agent finds out by itself what there is.</summary>
    public static void MapWreqMcp(this IEndpointRouteBuilder app) => app.MapMcp("/mcp").AllowAgents();
}
