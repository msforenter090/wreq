using Wreq.Core.Files;
using Wreq.Core.Workflows;

namespace Wreq.Core.Seeding;

/// <summary>
/// Decides which fields get a file of their own. In a folder that has the project already, everything stays where it was, so that
/// Git shows only what has really changed.
/// </summary>
public sealed class ExportFileNames
{
    public const string SeedFile = "seed.yaml";
    public const string WorkflowFile = "workflow.yaml";

    private readonly HashSet<SeedId> _knownItems = [];
    private readonly Dictionary<(SeedId Id, string Field), string> _earlier = [];

    // Without regard to case, because some systems have only one file for both names.
    private readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase) { SeedFile, WorkflowFile };
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase) { SeedFile, WorkflowFile };

    /// <param name="earlier">What is in the folder now. Null when it is empty.</param>
    public ExportFileNames(SeedFile? earlier)
    {
        foreach (var item in earlier?.Items ?? [])
        {
            _knownItems.Add(item.Id);
            foreach (var (field, value) in item.Fields)
            {
                if (value is DataMap { Entries: [{ Key: "file", Value: DataText { Value: var name } }] })
                {
                    _earlier[(item.Id, field)] = name;
                    _reserved.Add(name);
                }
            }
        }
    }

    /// <returns>Null for a field that stays in the seed file.</returns>
    public string? For(SeedId id, ItemType type, Field field)
    {
        if (_knownItems.Contains(id))
        {
            if (!_earlier.TryGetValue((id, field.Name), out var earlier))
            {
                return null;
            }

            // Two items can have had the same file. Now their texts can be different ones.
            if (IsPlain(earlier) && _used.Add(earlier))
            {
                return earlier;
            }
        }

        var name = $"{(type.Kind == ItemKind.Document ? "docs" : $"{type.Name}s")}/{id}.md";
        return field == MainTextOf(type) && !_reserved.Contains(name) && _used.Add(name) ? name : null;
    }

    /// <summary>What an item is mostly about: the only long text that it has to have.</summary>
    private static Field? MainTextOf(ItemType type) =>
        type.Fields.Where(field => field is { Type: FieldType.Markdown, IsRequired: true }).ToList() is [var only] ? only : null;

    /// <summary>With a . or .. in them, two names could mean the same file.</summary>
    private static bool IsPlain(string name) => !name.Split('/').Any(part => part is "" or "." or "..");
}
