using System.Security.Claims;
using Wreq.Api.Security;
using Wreq.Core.Users;

namespace Wreq.Api.Endpoints;

public sealed record SignInRequest(string? Email, string? Password);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

/// <param name="Name">What the token is for, e.g. the name of the agent or the computer.</param>
/// <param name="Days">How long it can be used, 1 to 365; leave out for 90.</param>
public sealed record CreateTokenRequest(string? Name, int? Days);

/// <param name="Token">The token itself. This is the only time it is shown.</param>
public sealed record NewTokenResponse(Guid Id, string Name, DateTime CreatedAtUtc, DateTime ExpiresAtUtc, string Token);

internal static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/sign-in", async (SignInRequest request, IAccountService service, CancellationToken ct) =>
        {
            var result = await service.SignInAsync(request.Email, request.Password, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Error!.ToProblem();
        })
        .AllowAnonymous()
        .WithTags("Account")
        .WithDescription("Gives a token to send with every other request, as the header 'Authorization: Bearer <token>'. It ends 14 days after its " +
                         "last use. 401 for a wrong email address or password; 429 after 5 wrong passwords, for a minute.")
        .Produces<SignIn>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        app.MapPost("/sign-out", async (ClaimsPrincipal user, IAccountService service, CancellationToken ct) =>
        {
            await service.SignOutAsync(user.ToSignedInUser(), ct);
            return TypedResults.NoContent();
        })
        .WithTags("Account")
        .WithDescription("Ends the sign-in this request came with. Others of the same user go on.");

        var group = app.MapGroup("/account").WithTags("Account").WithMetadata(new NotForAgentsAttribute());

        group.MapGet("/", async (ICurrentUser user, IAccountService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetAsync(user.User.Id, ct)));

        group.MapPut("/password", async (ChangePasswordRequest request, ICurrentUser user, IAccountService service, CancellationToken ct) =>
        {
            var result = await service.ChangePasswordAsync(user.User.Id, request.CurrentPassword, request.NewPassword, ct);
            return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
        })
        .WithDescription("Ends all sign-ins of the user, also this one: sign in again with the new password. Tokens for AI agents stay.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/tokens", async (ICurrentUser user, IAccountService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAgentTokensAsync(user.User.Id, ct)))
        .WithDescription("Your tokens for AI agents, oldest first, also those that have ended.");

        group.MapPost("/tokens", async (CreateTokenRequest request, ICurrentUser user, IAccountService service, CancellationToken ct) =>
        {
            var result = await service.CreateAgentTokenAsync(user.User.Id, request.Name, request.Days, ct);
            if (!result.IsSuccess)
            {
                return result.Error!.ToProblem();
            }

            var (token, secret) = result.Value!;
            return TypedResults.Created("/account/tokens", new NewTokenResponse(token.Id, token.Name, token.CreatedAtUtc, token.ExpiresAtUtc, secret));
        })
        .WithDescription("Makes a token for an AI agent. It can only read, and is shown only in this answer.")
        .Produces<NewTokenResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem();

        group.MapDelete("/tokens/{id:guid}", async (Guid id, ICurrentUser user, IAccountService service, CancellationToken ct) =>
        {
            var result = await service.WithdrawAgentTokenAsync(user.User.Id, id, ct);
            return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
