namespace Wreq.Core.Users;

/// <summary>Who makes the changes: the signed-in user of the request, or <see cref="SeedUser"/> in the seed commands.</summary>
public interface ICurrentUser
{
    UserReference User { get; }
}

/// <summary>The same user for everything.</summary>
public sealed class FixedCurrentUser(UserReference user) : ICurrentUser
{
    public UserReference User { get; } = user;
}
