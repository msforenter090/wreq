using Wreq.Core.Users;

namespace Wreq.Api.Endpoints;

/// <summary>A list is always in an object, so that something can be added beside it later.</summary>
public sealed record ListAnswer<T>(IReadOnlyList<T> Items);

/// <summary>A user, as everybody sees them. The email address is not for others.</summary>
public sealed record UserAnswer(Guid Id, string Name)
{
    public static UserAnswer From(User user) => From(UserRef.To(user));

    public static UserAnswer From(UserRef user) => new(user.PublicId, user.Name);
}
