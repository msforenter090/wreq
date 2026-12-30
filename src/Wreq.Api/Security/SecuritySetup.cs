using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Wreq.Core.Users;

namespace Wreq.Api.Security;

/// <summary>Says that an endpoint changes nothing although it is not a GET, so the token of an agent may use it.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class OnlyReadsAttribute : Attribute;

/// <summary>Says that an endpoint is about the user's own account, so the token of an agent may not even read there.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class NotForAgentsAttribute : Attribute;

internal static class SecuritySetup
{
    /// <summary>
    /// Every request needs a token, also one to an address that does not exist. An endpoint that does not has to say so with
    /// <c>AllowAnonymous()</c>, so a new one is never open by mistake.
    /// </summary>
    public static void AddWreqSecurity(this IServiceCollection services)
    {
        services.AddAuthentication(TokenAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TokenAuthenticationHandler>(TokenAuthenticationHandler.SchemeName, null);
        services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(c => !c.User.IsAgent() || (c.Resource is HttpContext http && IsForAgents(http)))
            .Build());
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, RequestUser>();
    }

    private static bool IsForAgents(HttpContext http)
    {
        var metadata = http.GetEndpoint()?.Metadata;
        var reads = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || metadata?.GetMetadata<OnlyReadsAttribute>() is not null;
        return reads && metadata?.GetMetadata<NotForAgentsAttribute>() is null;
    }
}
