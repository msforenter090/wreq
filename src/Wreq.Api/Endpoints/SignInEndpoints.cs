using Microsoft.AspNetCore.Http.HttpResults;
using Wreq.Api.Auth;
using Wreq.Api.Http;
using Wreq.Core.Users;

namespace Wreq.Api.Endpoints;

public sealed record SignInRequest(string? Email, string? Password);

public sealed record SignInAnswer(string Token, DateTime ExpiresAtUtc, UserAnswer User);

public static class SignInEndpoints
{
    public static void MapSignIn(this IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("").WithTags("Sign-in");

        group.MapPost("/sign-in", SignInAsync)
            .AllowAnonymous()
            .WithSummary("Sign in, and get a token to send with every other request")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/sign-out", SignOutAsync)
            .WithSummary("End this sign-in")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<Results<Ok<SignInAnswer>, ProblemHttpResult>> SignInAsync(
        SignInRequest request, ISignInService signIns, CancellationToken ct)
    {
        var result = await signIns.SignInAsync(request.Email, request.Password, ct);
        return result.IsSuccess
            ? TypedResults.Ok(new SignInAnswer(
                result.Value.Secret, result.Value.ExpiresAtUtc, UserAnswer.From(result.Value.User)))
            : result.Error.ToAnswer();
    }

    private static async Task<NoContent> SignOutAsync(HttpContext http, ISignInService signIns, CancellationToken ct)
    {
        await signIns.SignOutAsync(http.Caller(), ct);
        return TypedResults.NoContent();
    }
}
