namespace Wreq.Core.Common;

public static class TimeProviderExtensions
{
    /// <summary>
    /// The current UTC time, cut to whole milliseconds: the precision timestamps are stored with.
    /// Use this for every stored timestamp so a value returned on create equals the value read back later.
    /// </summary>
    public static DateTime UtcNowMilliseconds(this TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var now = clock.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
    }
}
