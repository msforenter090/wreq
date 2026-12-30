using Wreq.Core.Users;

namespace Wreq.Core.Tests.Users;

// AC-101
public class SignInAttemptsTests
{
    private readonly FixedClock _clock = new();
    private readonly SignInAttempts _attempts;

    public SignInAttemptsTests() => _attempts = new SignInAttempts(_clock);

    private int StartedOf(int tries, string email = "ana@example.com") => Enumerable.Range(0, tries).Count(_ => _attempts.TryStart(email));

    [Fact]
    public void The_sixth_attempt_in_a_row_has_to_wait_a_minute_after_the_fifth()
    {
        Assert.Equal(5, StartedOf(6));

        _clock.Now += TimeSpan.FromSeconds(59);
        Assert.False(_attempts.TryStart("ana@example.com")); // and asking too early does not make it longer

        _clock.Now += TimeSpan.FromSeconds(1);
        Assert.Equal(5, StartedOf(6));
    }

    [Fact]
    public void Every_address_is_counted_for_itself()
    {
        StartedOf(6);

        Assert.True(_attempts.TryStart("ben@example.com"));
    }

    [Fact]
    public void A_right_password_starts_the_count_again()
    {
        StartedOf(4);

        _attempts.Succeeded("ana@example.com");

        Assert.Equal(5, StartedOf(6));
    }

    [Fact]
    public async Task Attempts_at_the_same_time_do_not_get_past_the_limit()
    {
        var started = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(() => _attempts.TryStart("ana@example.com"))));

        Assert.Equal(5, started.Count(s => s));
    }

    [Fact]
    public void Cleaning_up_old_addresses_keeps_those_that_still_have_to_wait()
    {
        for (var i = 0; i < 1500; i++)
        {
            _attempts.TryStart($"{i}@example.com");
        }

        _clock.Now += TimeSpan.FromSeconds(30);
        StartedOf(5);
        _clock.Now += TimeSpan.FromSeconds(30);
        _attempts.TryStart("another@example.com"); // the 1500 are old by now

        Assert.False(_attempts.TryStart("ana@example.com"));
    }
}
