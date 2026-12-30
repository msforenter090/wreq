using ModelContextProtocol.Protocol;
using Wreq.Api.Security;

namespace Wreq.Api.Mcp;

/// <summary>The MCP server for AI agents: part of the API, at <c>/mcp</c>, over the same services as the endpoints.</summary>
internal static class McpSetup
{
    public const string Route = "/mcp";

    /// <summary>Clients show this to the agent at the start, before it has seen any tool.</summary>
    private const string Instructions = """
        wreq holds the requirements of software projects: requirements with their acceptance criteria, tests, decisions and
        documents, and the links between them. Use it to find out what a program must do before you write or change its code.

        Start with search_items; list_projects gives the project keys. Then read an item in full with get_item: a requirement
        comes with its acceptance criteria. Items are named by their id, a UUID. Look at the status: only approved
        items are agreed, a draft can still change. This server only reads; ask the user to change items in wreq.
        """;

    public static void AddWreqMcp(this IServiceCollection services) =>
        services
            .AddMcpServer(o =>
            {
                o.ServerInfo = new Implementation { Name = "wreq", Version = "1.0.0" };
                o.ServerInstructions = Instructions;
            })
            .WithHttpTransport() // Stateless, the default: every call stands on its own, so restarting the API breaks no session.
            .WithTools<WreqTools>();

    // Every call is a POST. Tools that change something must not come under OnlyReads: it lets the token of an agent through.
    public static void MapWreqMcp(this IEndpointRouteBuilder app) =>
        app.MapMcp(Route).WithMetadata(new OnlyReadsAttribute()).ExcludeFromDescription();
}
