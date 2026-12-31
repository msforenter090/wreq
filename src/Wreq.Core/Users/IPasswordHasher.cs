namespace Wreq.Core.Users;

public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>
    /// Checks a password. Without a hash the answer is false, after about the same time, so that nobody can measure whether
    /// there is a user.
    /// </summary>
    bool Verify(string? hash, string password);
}
