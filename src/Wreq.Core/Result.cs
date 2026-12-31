using System.Diagnostics.CodeAnalysis;

namespace Wreq.Core;

/// <summary>What kind of failure it is. Whoever answers a request turns it into a status.</summary>
public enum ErrorKind
{
    Invalid,
    NotSignedIn,
    NotAllowed,
    NotFound,
    Conflict,
    TooManyAttempts,
}

/// <summary>An expected failure. Clients rely on the code; the message is for people.</summary>
/// <param name="Problems">What is wrong at which place, for example at <c>password</c>.</param>
public sealed record Error(
    ErrorKind Kind,
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? Problems = null);

/// <summary>Success, or an expected failure. Exceptions are only for bugs.</summary>
public class Result
{
    protected Result(Error? error) => Error = error;

    public Error? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static Result Success { get; } = new(null);

    public static implicit operator Result(Error error) => new(error);
}

/// <inheritdoc cref="Result"/>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    private Result(T value)
        : base(null) => _value = value;

    private Result(Error error)
        : base(error)
    {
    }

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException($"There is no value: {Error.Code}");

    public static implicit operator Result<T>(T value) => new(value);

    public static implicit operator Result<T>(Error error) => new(error);
}
