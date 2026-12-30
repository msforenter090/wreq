namespace Wreq.Core.Users;

/// <summary>Turns passwords into hashes. Both methods are slow on purpose, and take about the same time.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string hash, string password);
}
