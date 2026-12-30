using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Wreq.Core.Users;

namespace Wreq.Api.Security;

/// <summary>The password hasher of ASP.NET Core Identity: PBKDF2 with HMAC-SHA512 and a random salt for each password.</summary>
internal sealed class IdentityPasswordHasher : IPasswordHasher
{
    // Identity's own default is 100,000. The number is stored in each hash, so it can be raised later without breaking old ones.
    private readonly PasswordHasher<object> _hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210_000 }));

    private static readonly object NoUser = new(); // the hasher asks for a user, but does not use it

    public string Hash(string password) => _hasher.HashPassword(NoUser, password);

    public bool Verify(string hash, string password) =>
        _hasher.VerifyHashedPassword(NoUser, hash, password) != PasswordVerificationResult.Failed;
}
