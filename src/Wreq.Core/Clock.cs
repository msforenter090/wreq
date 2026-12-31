namespace Wreq.Core;

public static class Clock
{
    /// <summary>The current time in UTC, in whole milliseconds, because that is how times are stored.</summary>
    public static DateTime UtcNow(this TimeProvider time) =>
        DateTimeOffset.FromUnixTimeMilliseconds(time.GetUtcNow().ToUnixTimeMilliseconds()).UtcDateTime;
}
