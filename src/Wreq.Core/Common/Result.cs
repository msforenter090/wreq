namespace Wreq.Core.Common;

public enum ErrorKind
{
    Validation,
    NotFound,
    Conflict,
    Unauthorized,
    TooManyRequests,
}

public sealed record Error(ErrorKind Kind, string Code, string Message, IReadOnlyList<ValidationError>? Details = null)
{
    public static Error NotFound(string code, string message) => new(ErrorKind.NotFound, code, message);

    public static Error Conflict(string code, string message) => new(ErrorKind.Conflict, code, message);

    /// <summary>Signing in did not work.</summary>
    public static Error Unauthorized(string code, string message) => new(ErrorKind.Unauthorized, code, message);

    public static Error TooManyRequests(string code, string message) => new(ErrorKind.TooManyRequests, code, message);

    public static Error Validation(string code, string message, IReadOnlyList<ValidationError>? details = null) =>
        new(ErrorKind.Validation, code, message, details);
}

/// <summary>A problem found while validating input. <see cref="Path"/> points at the offending element, e.g. <c>itemTypes.requirement.prefix</c>.</summary>
public sealed record ValidationError(string Path, string Message);

/// <summary>Either a value or an error. Services return this instead of throwing for expected failures.</summary>
public readonly record struct Result<T>
{
    private Result(T? value, Error? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public Error? Error { get; }

    public bool IsSuccess => Error is null;

    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Failure(Error error) => new(default, error);

    public static implicit operator Result<T>(Error error) => Failure(error);

    public static implicit operator Result<T>(T value) => Success(value);
}
