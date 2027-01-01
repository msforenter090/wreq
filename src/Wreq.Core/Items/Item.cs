using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

/// <summary>An item with its current version.</summary>
/// <param name="Id">The key in the database. It never leaves the server.</param>
/// <param name="Number">Counted for each type of a project. People see it with the prefix, see <see cref="TypedItem"/>.</param>
/// <param name="Revision">Goes up with every change, so that a change based on an older state can be refused.</param>
public sealed record Item(
    int Id,
    Guid PublicId,
    string Type,
    int Number,
    string Path,
    int Revision,
    ItemVersion Version,
    IReadOnlyDictionary<string, FieldValue> Fields,
    DateTime CreatedAtUtc,
    UserRef CreatedBy,
    DateTime UpdatedAtUtc,
    UserRef UpdatedBy)
{
    public string Title => TitleIn(Fields);

    public static string TitleIn(IReadOnlyDictionary<string, FieldValue> fields) => ((TextValue)fields[ItemType.TitleField]).Text;
}

/// <summary>
/// It is written until it is approved, and then stays as it is. Setting an approved item back to draft starts the next version, so
/// all versions before the current one were approved.
/// </summary>
public sealed record ItemVersion(int Version, string Status, DateTime CreatedAtUtc, UserRef CreatedBy);

public sealed record StatusChange(int Version, string From, string To, DateTime ChangedAtUtc, UserRef ChangedBy);

/// <summary>The value of a field, by the way it is stored. An empty field has no value.</summary>
public abstract record FieldValue;

/// <summary>The value of a string or an enum.</summary>
public sealed record TextValue(string Text) : FieldValue;

public sealed record IntegerValue(long Number) : FieldValue;

public sealed record MarkdownValue(string Text) : FieldValue;

/// <summary>An item together with what the workflow says about its type.</summary>
public sealed record TypedItem(Item Item, ItemType Type)
{
    public string Number => Type.NumberOf(Item.Number);

    /// <summary>The type of a stored item always exists, because a project never changes its workflow.</summary>
    public static TypedItem From(Item item, WorkflowDefinition workflow) => new(item, workflow.FindItemType(item.Type)!);
}

/// <summary>One version of an item with its fields.</summary>
public sealed record TypedVersion(ItemVersion Version, IReadOnlyDictionary<string, FieldValue> Fields, ItemType Type);
