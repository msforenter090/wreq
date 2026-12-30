using Wreq.Core.Users;

namespace Wreq.Core.Tests;

/// <summary>The user who makes the changes in the tests.</summary>
internal static class TestUser
{
    public static readonly UserReference Reference = new(Guid.Parse("00000000-0000-4000-8000-0000000000bb"), "Ana Author");

    public static readonly ICurrentUser Current = new FixedCurrentUser(Reference);
}
