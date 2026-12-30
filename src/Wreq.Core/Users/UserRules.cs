using Wreq.Core.Common;

namespace Wreq.Core.Users;

/// <summary>What names, email addresses and passwords have to look like.</summary>
public static class UserRules
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 320;
    public const int MinPasswordLength = 12;

    // Far more than anyone types. A limit only so that nobody can keep the server busy with hashing huge texts.
    public const int MaxPasswordLength = 1000;

    /// <summary>The form an email address is stored and looked up in, so that upper and lower case make no difference.</summary>
    public static string Normalize(string? email) => (email ?? "").Trim().ToLowerInvariant();

    internal static void CheckName(string name, string path, int maxLength, List<ValidationError> errors)
    {
        if (name.Length == 0)
        {
            errors.Add(new(path, "Required."));
        }
        else if (name.Length > maxLength)
        {
            errors.Add(new(path, $"Must be at most {maxLength} characters."));
        }
    }

    // Only catches slips: whether an address exists can only be found out by writing to it.
    internal static void CheckEmail(string email, string path, List<ValidationError> errors)
    {
        CheckName(email, path, MaxEmailLength, errors);
        var parts = email.Split('@');
        if (email.Length > 0 && (parts is not [{ Length: > 0 }, { Length: > 0 }] || email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))))
        {
            errors.Add(new(path, "Must be an email address, like name@example.com."));
        }
    }

    internal static void CheckNewPassword(string? password, string path, List<ValidationError> errors)
    {
        if (string.IsNullOrEmpty(password))
        {
            errors.Add(new(path, "Required."));
        }
        else if (password.Length is < MinPasswordLength or > MaxPasswordLength)
        {
            errors.Add(new(path, $"Must have {MinPasswordLength} to {MaxPasswordLength} characters."));
        }
    }

    /// <summary>For a password that has to be the right one, not a good one.</summary>
    internal static void CheckGivenPassword(string? password, string path, List<ValidationError> errors)
    {
        if (string.IsNullOrEmpty(password))
        {
            errors.Add(new(path, "Required."));
        }
        else if (password.Length > MaxPasswordLength)
        {
            errors.Add(new(path, $"Must be at most {MaxPasswordLength} characters."));
        }
    }
}
