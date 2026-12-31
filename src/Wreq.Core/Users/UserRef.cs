namespace Wreq.Core.Users;

/// <summary>Who did something, as everybody may see it. It has no email address, so none can get out by accident.</summary>
public sealed record UserRef(Guid PublicId, string Name)
{
    public static UserRef To(User user) => new(user.PublicId, user.Name);
}
