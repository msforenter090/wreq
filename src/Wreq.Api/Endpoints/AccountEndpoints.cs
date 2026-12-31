using Microsoft.AspNetCore.Http.HttpResults;
using Wreq.Api.Auth;
using Wreq.Api.Http;
using Wreq.Core.Users;

namespace Wreq.Api.Endpoints;

public sealed record AccountAnswer(Guid Id, string Name, string Email);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public sealed record CreateTokenRequest(string? Name, int? Days);

public sealed record TokenAnswer(Guid Id, string Name, DateTime CreatedAtUtc, DateTime? LastUsedAtUtc, DateTime ExpiresAtUtc)
{
    public static TokenAnswer From(AccessToken token) =>
        new(token.PublicId, token.Name!, token.CreatedAtUtc, token.LastUsedAtUtc, token.ExpiresAtUtc);
}

/// <param name="Token">The token itself. It is never shown again.</param>
public sealed record NewTokenAnswer(Guid Id, string Name, DateTime CreatedAtUtc, DateTime ExpiresAtUtc, string Token);

public static class AccountEndpoints
{
    public static void MapAccount(this IEndpointRouteBuilder v1)
    {
        // An agent works for a user, but the account of the user is none of its business.
        var group = v1.MapGroup("/account")
            .WithTags("Account")
            .RefuseAgents()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("", Get)
            .WithSummary("Who is signed in");

        group.MapPut("/password", ChangePasswordAsync)
            .WithSummary("Change the password, and end all other sign-ins")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/tokens", ListTokensAsync)
            .WithSummary("The tokens for agents");

        group.MapPost("/tokens", CreateTokenAsync)
            .WithSummary("Create a token for an agent. It can only read, and is shown only in this answer")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapDelete("/tokens/{id}", WithdrawTokenAsync)
            .WithSummary("Withdraw a token of an agent")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static Ok<AccountAnswer> Get(HttpContext http)
    {
        var user = http.Caller().User;
        return TypedResults.Ok(new AccountAnswer(user.PublicId, user.Name, user.Email));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ChangePasswordAsync(
        ChangePasswordRequest request, HttpContext http, IAccountService account, CancellationToken ct)
    {
        var result = await account.ChangePasswordAsync(http.Caller(), request.CurrentPassword, request.NewPassword, ct);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToAnswer();
    }

    private static async Task<Ok<ListAnswer<TokenAnswer>>> ListTokensAsync(
        HttpContext http, IAccountService account, CancellationToken ct)
    {
        var tokens = await account.ListTokensAsync(http.Caller(), ct);
        return TypedResults.Ok(new ListAnswer<TokenAnswer>([.. tokens.Select(TokenAnswer.From)]));
    }

    private static async Task<Results<Created<NewTokenAnswer>, ProblemHttpResult>> CreateTokenAsync(
        CreateTokenRequest request, HttpContext http, IAccountService account, CancellationToken ct)
    {
        var result = await account.CreateTokenAsync(http.Caller(), request.Name, request.Days, ct);
        if (!result.IsSuccess)
        {
            return result.Error.ToAnswer();
        }

        var (secret, token) = result.Value;
        return TypedResults.Created(
            (string?)null,
            new NewTokenAnswer(token.PublicId, token.Name!, token.CreatedAtUtc, token.ExpiresAtUtc, secret));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> WithdrawTokenAsync(
        string id, HttpContext http, IAccountService account, CancellationToken ct)
    {
        var result = await account.WithdrawTokenAsync(http.Caller(), id, ct);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToAnswer();
    }
}
