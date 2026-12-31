using Microsoft.AspNetCore.Authorization;

namespace Wreq.Api.Auth;

/// <summary>Says for one endpoint whether an agent may use it, when the general rule does not fit.</summary>
public sealed record AgentAccess(bool IsAllowed);

public static class AgentAccessExtensions
{
    /// <summary>For addresses that are read, but are nothing for agents.</summary>
    public static TBuilder RefuseAgents<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(new AgentAccess(false));

    /// <summary>For addresses that are no GET, but change nothing.</summary>
    public static TBuilder AllowAgents<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(new AgentAccess(true));
}

/// <summary>The token of an agent can only read. What is no plain read is refused, unless its endpoint says otherwise.</summary>
public sealed class AgentAccessRule : AuthorizationHandler<AgentAccessRule>, IAuthorizationRequirement
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AgentAccessRule requirement)
    {
        if (context.User.Identity is CallerIdentity { Caller: var caller }
            && (!caller.IsAgent || (context.Resource is HttpContext http && IsAllowed(http))))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }

    private static bool IsAllowed(HttpContext http) =>
        http.GetEndpoint()?.Metadata.GetMetadata<AgentAccess>()?.IsAllowed ?? HttpMethods.IsGet(http.Request.Method);
}
