using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Wreq.Core.Users;

/// <summary>The secret part of a token. The prefix makes one easy to recognise where it should not be, such as in a repository.</summary>
public static class TokenSecret
{
    public const string Prefix = "wreq_";

    public static string New() => Prefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>What is stored. A fast hash is enough: unlike a password, 32 random bytes cannot be guessed.</summary>
    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
