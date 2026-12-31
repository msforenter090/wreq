using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Wreq.Core;

namespace Wreq.Api.Http;

/// <summary>Every failure is answered as problem details (RFC 9457) with a code that clients can rely on.</summary>
public static class ErrorAnswers
{
    /// <summary>Turns an expected failure of a service into an answer.</summary>
    public static ProblemHttpResult ToAnswer(this Error error)
    {
        var status = error.Kind switch
        {
            ErrorKind.Invalid => StatusCodes.Status400BadRequest,
            ErrorKind.NotSignedIn => StatusCodes.Status401Unauthorized,
            ErrorKind.NotAllowed => StatusCodes.Status403Forbidden,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            ErrorKind.TooManyAttempts => StatusCodes.Status429TooManyRequests,
            _ => throw new InvalidOperationException($"There is no status for {error.Kind}."),
        };
        return Answer(status, error.Code, error.Message, error.Problems);
    }

    public static ProblemHttpResult Answer(
        int status, string code, string message, IReadOnlyDictionary<string, string[]>? problems = null)
    {
        var details = new ProblemDetails { Status = status, Extensions = { ["code"] = code } };
        if (problems is null)
        {
            details.Title = ReasonPhrases.GetReasonPhrase(status);
            details.Detail = message;
        }
        else
        {
            details.Title = message;
            details.Extensions["errors"] = problems;
        }

        return TypedResults.Problem(details);
    }

    public static ProblemHttpResult TooLarge(int maxKilobytes) => Answer(
        StatusCodes.Status413PayloadTooLarge, "request.tooLarge", $"The file is larger than {maxKilobytes} KB.");

    public static void AddWreqErrors(this IServiceCollection services)
    {
        // The answer to a refused sign-in must be the same each time, so nothing in it may belong to one request only.
        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = context => context.ProblemDetails.Extensions.Remove("traceId"));
        services.AddExceptionHandler<ExceptionAnswers>();

        // Otherwise a request that cannot be read gets an empty answer in production, and an exception during development.
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

        // A field that does not exist, or that is there twice, is a mistake. Ignoring it would lose what was meant.
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
            options.SerializerOptions.AllowDuplicateProperties = false;
        });
    }

    public static void UseWreqErrors(this WebApplication app)
    {
        app.UseExceptionHandler();

        // For answers that have only a status, such as those for an address that does not exist.
        app.UseStatusCodePages(context =>
        {
            var http = context.HttpContext;
            var status = http.Response.StatusCode;
            return OfStatus(status, http.Request).ExecuteAsync(http);
        });
    }

    private static ProblemHttpResult OfStatus(int status, HttpRequest request, string? message = null) => status switch
    {
        StatusCodes.Status404NotFound => Answer(status, "address.notFound", $"There is no address '{request.Path}'."),
        StatusCodes.Status405MethodNotAllowed => Answer(
            status, "address.methodNotAllowed", $"The address '{request.Path}' does not support {request.Method}."),
        StatusCodes.Status413PayloadTooLarge => Answer(status, "request.tooLarge", "The request is too large."),
        StatusCodes.Status415UnsupportedMediaType => Answer(
            status, "request.unsupportedContentType", $"The content type '{request.ContentType}' is not supported here."),
        _ => Answer(status, "request.invalid", message ?? "The request cannot be read."),
    };

    private sealed class ExceptionAnswers(ILogger<ExceptionAnswers> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
        {
            if (exception is not BadHttpRequestException)
            {
                logger.LogError(exception, "{Method} {Path} failed", http.Request.Method, http.Request.Path);
            }

            var answer = exception switch
            {
                BadHttpRequestException { InnerException: JsonException json } => OfStatus(400, http.Request, Describe(json)),
                BadHttpRequestException bad => OfStatus(bad.StatusCode, http.Request),
                _ => Answer(
                    StatusCodes.Status500InternalServerError, "server.error", "Something went wrong in wreq. Its log says more."),
            };
            await answer.ExecuteAsync(http);
            return true;
        }

        private static string Describe(JsonException json)
        {
            // Only the place, not the message of the exception: that one names types of the code.
            var place = string.IsNullOrEmpty(json.Path) || json.Path == "$" ? "" : $" at '{json.Path.TrimStart('$', '.')}'";
            return $"The JSON of the request is not right{place}, line {json.LineNumber + 1}, position {json.BytePositionInLine + 1}.";
        }
    }
}
