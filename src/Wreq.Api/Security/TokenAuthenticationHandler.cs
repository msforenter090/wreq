using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Wreq.Api.Endpoints;
using Wreq.Core.Users;

namespace Wreq.Api.Security;

/// <summary>Reads the token from <c>Authorization: Bearer</c> and finds out whose it is.</summary>
internal sealed class TokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IAccountService account)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Bearer";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header) ||
            !SchemeName.Equals(header.Scheme, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(header.Parameter))
        {
            return AuthenticateResult.NoResult();
        }

        return await account.AuthenticateAsync(header.Parameter, Context.RequestAborted) is { } user
            ? AuthenticateResult.Success(new AuthenticationTicket(user.ToPrincipal(SchemeName), SchemeName))
            : AuthenticateResult.Fail("The token is unknown or has ended.");
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = SchemeName;
        return ErrorResults.Problem(
            StatusCodes.Status401Unauthorized, "auth.required", "Sign in first. The token is missing, unknown or has ended.").ExecuteAsync(Context);
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        ErrorResults.Problem(
            StatusCodes.Status403Forbidden, "auth.readOnly", "A token for an AI agent can only read, and not the account of its user.").ExecuteAsync(Context);
}
