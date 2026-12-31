namespace Wreq.Core.Users;

public static class PasswordRules
{
    public const int MinLength = 12;

    /// <summary>Hashing takes longer for a longer text, so there has to be an end somewhere.</summary>
    public const int MaxLength = 1000;

    /// <summary>Checks a new password. There are no rules about which characters it needs.</summary>
    public static void CheckNew(this Problems problems, string place, string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            problems.Add(place, "Required.");
        }
        else if (password.Length < MinLength)
        {
            problems.Add(place, $"At least {MinLength} characters.");
        }
        else if (password.Length > MaxLength)
        {
            problems.Add(place, $"At most {MaxLength} characters.");
        }
    }
}
