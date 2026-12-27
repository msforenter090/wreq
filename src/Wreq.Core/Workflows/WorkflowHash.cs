using System.Security.Cryptography;
using System.Text;

namespace Wreq.Core.Workflows;

public static class WorkflowHash
{
    /// <summary>SHA-256 of the file text, hex encoded. Line endings are normalised so CRLF and LF files hash the same.</summary>
    public static string Compute(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        var normalised = yaml.Replace("\r\n", "\n", StringComparison.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalised)));
    }
}
