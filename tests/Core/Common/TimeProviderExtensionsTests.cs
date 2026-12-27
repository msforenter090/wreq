using Wreq.Core.Common;

namespace Wreq.Core.Tests.Common;

public class TimeProviderExtensionsTests
{
    [Fact]
    public void Utc_now_is_cut_to_whole_milliseconds()
    {
        var precise = new DateTimeOffset(2026, 12, 27, 10, 0, 0, 123, TimeSpan.Zero).AddTicks(4567);

        var now = new FixedClock(precise).UtcNowMilliseconds();

        Assert.Equal(new DateTime(2026, 12, 27, 10, 0, 0, 123, DateTimeKind.Utc), now);
        Assert.Equal(DateTimeKind.Utc, now.Kind);
    }
}
