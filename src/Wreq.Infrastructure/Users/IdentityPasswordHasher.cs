using Microsoft.AspNetCore.Identity;
using Wreq.Core.Users;

namespace Wreq.Infrastructure.Users;

/// <summary>The password hasher of ASP.NET Core.</summary>
public sealed class IdentityPasswordHasher : IPasswordHasher
{
    // The hasher does not look at the user, it only has the parameter.
    private static readonly object _noUser = new();

    private readonly PasswordHasher<object> _hasher = new();
    private readonly string _nobodysHash;

    public IdentityPasswordHasher() => _nobodysHash = Hash(Guid.NewGuid().ToString());

    public string Hash(string password) => _hasher.HashPassword(_noUser, password);

    public bool Verify(string? hash, string password)
    {
        var fits = _hasher.VerifyHashedPassword(_noUser, hash ?? _nobodysHash, password) != PasswordVerificationResult.Failed;
        return fits && hash is not null;
    }
}
