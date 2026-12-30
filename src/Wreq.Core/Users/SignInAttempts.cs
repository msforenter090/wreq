namespace Wreq.Core.Users;

/// <summary>
/// Slows down guessing passwords: after <see cref="Allowed"/> wrong ones in a row for an email address, the next try has to
/// wait. Addresses without a user count too, or the wait would tell which ones have one. Kept in memory, for the whole server.
/// </summary>
public sealed class SignInAttempts(TimeProvider clock)
{
    public const int Allowed = 5;

    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(1);

    private const int CleanUpAt = 1000;

    private readonly Dictionary<string, (int Count, DateTimeOffset Last)> _attempts = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    /// <summary>Counts the attempt before its password is checked, so many at the same time do not get past the limit.</summary>
    /// <returns>False when the address has to wait; this attempt then does not count.</returns>
    public bool TryStart(string email)
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            if (_attempts.Count >= CleanUpAt)
            {
                foreach (var old in _attempts.Where(a => now - a.Value.Last >= Wait).Select(a => a.Key).ToList())
                {
                    _attempts.Remove(old);
                }
            }

            var count = _attempts.TryGetValue(email, out var earlier) && now - earlier.Last < Wait ? earlier.Count : 0;
            if (count >= Allowed)
            {
                return false;
            }

            _attempts[email] = (count + 1, now);
            return true;
        }
    }

    /// <summary>The password was right: earlier wrong ones no longer count.</summary>
    public void Succeeded(string email)
    {
        lock (_lock)
        {
            _attempts.Remove(email);
        }
    }
}
