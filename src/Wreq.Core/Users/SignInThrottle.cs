namespace Wreq.Core.Users;

/// <summary>
/// Slows down guessing passwords: after some wrong ones in a row, an email address has to wait. It makes no difference whether
/// there is a user with this address. The counts are only in memory, so a restart forgets them.
/// </summary>
public sealed class SignInThrottle(TimeProvider time)
{
    public const int MaxWrongPasswords = 5;

    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, (int Count, DateTime LastUtc)> _attempts = [];

    /// <summary>
    /// Starts an attempt. It counts as wrong from the beginning, until <see cref="Succeeded"/>. Otherwise many attempts at the
    /// same moment would all be let through before the first one is counted.
    /// </summary>
    /// <returns>False when the address has to wait.</returns>
    public bool TryBegin(string emailKey)
    {
        var now = time.UtcNow();
        lock (_lock)
        {
            foreach (var (key, attempt) in _attempts)
            {
                if (now - attempt.LastUtc >= Wait)
                {
                    _attempts.Remove(key);
                }
            }

            var count = _attempts.GetValueOrDefault(emailKey).Count;
            if (count >= MaxWrongPasswords)
            {
                return false;
            }

            _attempts[emailKey] = (count + 1, now);
            return true;
        }
    }

    public void Succeeded(string emailKey)
    {
        lock (_lock)
        {
            _attempts.Remove(emailKey);
        }
    }
}
