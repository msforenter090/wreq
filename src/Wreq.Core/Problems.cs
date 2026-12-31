namespace Wreq.Core;

/// <summary>Collects everything that is wrong, so that all of it can be reported at once.</summary>
public sealed class Problems
{
    private readonly Dictionary<string, List<string>> _byPlace = [];

    public bool Any => _byPlace.Count > 0;

    public void Add(string place, string message)
    {
        if (!_byPlace.TryGetValue(place, out var messages))
        {
            _byPlace[place] = messages = [];
        }

        messages.Add(message);
    }

    /// <summary>Takes over what was found in a part, such as <c>items.AC-5</c>. The places in it start there.</summary>
    public void AddUnder(string part, Problems found)
    {
        foreach (var (place, messages) in found._byPlace)
        {
            messages.ForEach(message => Add($"{part}.{place}", message));
        }
    }

    /// <summary>Checks a text that has to be there, on one line, and not too long.</summary>
    public void CheckLine(string place, string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            Add(place, "Required.");
        }
        else if (text.Length > maxLength)
        {
            Add(place, $"At most {maxLength} characters.");
        }
        else if (text.Any(char.IsControl))
        {
            Add(place, "Must be one line, without control characters.");
        }
    }

    public Error ToError(string code, string message) =>
        new(ErrorKind.Invalid, code, message, _byPlace.ToDictionary(p => p.Key, p => p.Value.ToArray()));
}
