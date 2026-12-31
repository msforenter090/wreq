using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Wreq.Api.Http;
using Wreq.Core.Users;

namespace Wreq.Api.Auth;

/// <summary>Finds out who sends a request, from the header <c>Authorization: Bearer (token)</c>.</summary>
public sealed class TokenAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ISignInService signIns) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Token";

    private const string Prefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var caller = await signIns.AuthenticateAsync(header[Prefix.Length..].Trim(), Context.RequestAborted);
        return caller is null
            ? AuthenticateResult.Fail("The token is not valid.")
            : AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new CallerIdentity(caller)), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        return ErrorAnswers
            .Answer(StatusCodes.Status401Unauthorized, "auth.required", "This needs a valid token. Sign in first.")
            .ExecuteAsync(Context);
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        ErrorAnswers
            .Answer(StatusCodes.Status403Forbidden, "auth.readOnly", "The token of an agent can only read, and not the account.")
            .ExecuteAsync(Context);
}

public sealed class CallerIdentity(Caller caller) : ClaimsIdentity(TokenAuthentication.SchemeName)
{
    public Caller Caller { get; } = caller;
}

public static class AuthenticationExtensions
{
    public static void AddWreqAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication(TokenAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TokenAuthentication>(TokenAuthentication.SchemeName, null);

        // The fallback holds for everything that says nothing about it, also for addresses that do not exist. So an endpoint that
        // nobody thought about is closed, not open.
        services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new AgentAccessRule())
            .Build());
    }

    /// <summary>Who sends this request. Only for endpoints that need a token.</summary>
    public static Caller Caller(this HttpContext http) => ((CallerIdentity)http.User.Identity!).Caller;
}
