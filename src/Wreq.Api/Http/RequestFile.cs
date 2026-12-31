namespace Wreq.Api.Http;

public static class RequestFile
{
    /// <summary>Reads a file that is the body of a request, and stops as soon as it is too large.</summary>
    /// <returns>Null when the file is too large.</returns>
    public static async Task<ReadOnlyMemory<byte>?> ReadFileAsync(this HttpRequest request, int maxKilobytes, CancellationToken ct)
    {
        var max = maxKilobytes * 1024;
        if (request.ContentLength > max)
        {
            return null;
        }

        // A client does not have to say how large the body is. One byte more than allowed is enough to know.
        var buffer = new byte[(int?)request.ContentLength ?? max + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        if (length > max)
        {
            return null;
        }

        return buffer.AsMemory(0, length);
    }
}
