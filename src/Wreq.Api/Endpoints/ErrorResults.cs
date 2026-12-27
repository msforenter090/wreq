using Wreq.Core.Common;

namespace Wreq.Api.Endpoints;

internal static class ErrorResults
{
    /// <summary>Maps a service error to an RFC 9457 problem response. The error code is in the <c>code</c> extension.</summary>
    public static IResult ToProblem(this Error error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        return error.Kind switch
        {
            ErrorKind.Validation => TypedResults.ValidationProblem(
                (error.Details ?? []).GroupBy(d => d.Path).ToDictionary(g => g.Key, g => g.Select(d => d.Message).ToArray()),
                title: error.Message,
                extensions: extensions),
            ErrorKind.NotFound => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status404NotFound, extensions: extensions),
            ErrorKind.Conflict => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status409Conflict, extensions: extensions),
            _ => throw new ArgumentOutOfRangeException(nameof(error), error.Kind, "Unknown error kind."),
        };
    }
}
