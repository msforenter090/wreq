using System.Security.Claims;
using Wreq.Core.Users;

namespace Wreq.Api.Security;

/// <summary>Puts who is signed in into the user of the request, and reads it from there.</summary>
internal static class SignedInUsers
{
    private const string TokenId = "wreq.tokenId";
    private const string Kind = "wreq.tokenKind";

    public static ClaimsPrincipal ToPrincipal(this SignedInUser user, string scheme) => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.User.Id.ToString()),
            new Claim(ClaimTypes.Name, user.User.Name),
            new Claim(TokenId, user.TokenId.ToString()),
            new Claim(Kind, user.Kind.ToString()),
        ],
        scheme));

    /// <summary>Only for a request that needs a sign-in, so there always is one.</summary>
    public static SignedInUser ToSignedInUser(this ClaimsPrincipal principal) => new(
        new UserReference(Guid.Parse(Value(principal, ClaimTypes.NameIdentifier)), Value(principal, ClaimTypes.Name)),
        Guid.Parse(Value(principal, TokenId)),
        Enum.Parse<TokenKind>(Value(principal, Kind)));

    public static bool IsAgent(this ClaimsPrincipal principal) => principal.HasClaim(Kind, nameof(TokenKind.Agent));

    private static string Value(ClaimsPrincipal principal, string type) =>
        principal.FindFirstValue(type) ?? throw new InvalidOperationException($"The request has no signed-in user: '{type}' is missing.");
}

/// <summary>The signed-in user of the request.</summary>
internal sealed class RequestUser(IHttpContextAccessor http) : ICurrentUser
{
    public UserReference User =>
        (http.HttpContext ?? throw new InvalidOperationException("There is no request, so there is no signed-in user.")).User.ToSignedInUser().User;
}
