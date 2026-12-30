using Wreq.Core.Common;

namespace Wreq.Api.Endpoints;

internal static class ErrorResults
{
    /// <summary>Maps a service error to an RFC 9457 problem response. The error code is in the <c>code</c> extension.</summary>
    public static IResult ToProblem(this Error error) =>
        error.Kind switch
        {
            ErrorKind.Validation => TypedResults.ValidationProblem(
                (error.Details ?? []).GroupBy(d => d.Path).ToDictionary(g => g.Key, g => g.Select(d => d.Message).ToArray()),
                title: error.Message,
                extensions: Code(error.Code)),
            ErrorKind.NotFound => Problem(StatusCodes.Status404NotFound, error.Code, error.Message),
            ErrorKind.Conflict => Problem(StatusCodes.Status409Conflict, error.Code, error.Message),
            ErrorKind.Unauthorized => Problem(StatusCodes.Status401Unauthorized, error.Code, error.Message),
            ErrorKind.TooManyRequests => Problem(StatusCodes.Status429TooManyRequests, error.Code, error.Message),
            _ => throw new ArgumentOutOfRangeException(nameof(error), error.Kind, "Unknown error kind."),
        };

    public static IResult Problem(int status, string code, string message) =>
        TypedResults.Problem(message, statusCode: status, extensions: Code(code));

    private static Dictionary<string, object?> Code(string code) => new() { ["code"] = code };
}
