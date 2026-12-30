using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Items;

/// <summary>
/// One stored field value. Exactly one of the three is set, matching the column it is stored in:
/// <see cref="TextValue"/> for string and enum fields, <see cref="IntegerValue"/> for integer fields,
/// <see cref="MarkdownValue"/> for markdown fields.
/// </summary>
public sealed record FieldValue(string? TextValue = null, long? IntegerValue = null, string? MarkdownValue = null)
{
    public static FieldValue Text(string value) => new(TextValue: value);

    public static FieldValue Integer(long value) => new(IntegerValue: value);

    public static FieldValue Markdown(string value) => new(MarkdownValue: value);

    /// <summary>The value as the API shows it: a string or a number.</summary>
    public object Value => (object?)TextValue ?? (object?)MarkdownValue ?? IntegerValue!.Value;
}

/// <summary>
/// An item as the data provider stores it. <see cref="Id"/> is the public id, the only one that leaves the server.
/// <see cref="Version"/>, <see cref="Status"/> and <see cref="Fields"/> are those of the current version.
/// <see cref="Revision"/> starts at 1 and goes up by one on every change to the item, also when the version stays the same.
/// <see cref="LeftInitialStatus"/> says that the current version has had another status than its type's initial one, also
/// when it is back in it: its fields are then never overwritten.
/// </summary>
public sealed record StoredItem(
    Guid Id,
    string ProjectKey,
    string Type,
    ItemPath Path,
    int Version,
    int Revision,
    string Status,
    IReadOnlyDictionary<string, FieldValue> Fields,
    DateTime CreatedAtUtc,
    UserReference CreatedBy,
    DateTime UpdatedAtUtc,
    UserReference UpdatedBy,
    bool LeftInitialStatus = false);

/// <summary>One version of an item, without its field values.</summary>
public sealed record ItemVersionSummary(int Version, string Status, DateTime CreatedAtUtc, UserReference CreatedBy);

/// <summary>One version of an item with its field values.</summary>
public sealed record ItemVersionDetails(
    int Version,
    string Status,
    IReadOnlyDictionary<string, FieldValue> Fields,
    DateTime CreatedAtUtc,
    UserReference CreatedBy);

/// <param name="Type">The item type's name (<c>requirement</c>) or prefix (<c>REQ</c>).</param>
/// <param name="Path">Leave out to put the item at the project root, <c>~</c>.</param>
/// <param name="Fields">Field values as sent: strings, whole numbers (<see cref="long"/>), or anything else, which is rejected.</param>
/// <param name="Links">Links from the new item to existing items: the ids of the targets by link type, e.g. <c>verifies</c>.</param>
public sealed record CreateItem(
    string Type,
    string? Path,
    IReadOnlyDictionary<string, object?> Fields,
    IReadOnlyDictionary<string, IReadOnlyList<Guid>>? Links = null);

/// <param name="Revision">The revision the update is based on; it must still be the current one.</param>
/// <param name="Path">Leave out to keep the current path.</param>
/// <param name="Fields">All fields of the item; fields left out are cleared.</param>
public sealed record UpdateItem(int? Revision, string? Path, IReadOnlyDictionary<string, object?> Fields);

/// <summary>A field condition from the query: <c>REQ:field.kind=functional</c>, or <c>*:field.kind=functional</c> for every type.</summary>
public sealed record FieldFilter(string Prefix, string Field, string Value)
{
    public const string AnyType = "*";

    public string Key => $"{Prefix}:field.{Field}";
}

/// <summary>A search as the user wrote it. All conditions must hold.</summary>
/// <param name="Type">The item type's name or prefix.</param>
/// <param name="Path">Items at this path or below it.</param>
/// <param name="Text">Words that must all occur in the item's text or Markdown fields, in any order and in upper or lower case.</param>
/// <param name="Status">The status of the item's current version.</param>
/// <param name="Ids">Only these items; those that are not in the project are left out.</param>
public sealed record ItemSearch(
    string? Type,
    ItemKind? Kind,
    ItemPath? Path,
    IReadOnlyList<FieldFilter> Fields,
    string? Text = null,
    string? Status = null,
    IReadOnlyCollection<Guid>? Ids = null)
{
    public const int MaxTextLength = 200;

    public static readonly ItemSearch All = new(null, null, null, []);
}

/// <summary>A field condition for the data provider: the field equals the text, or the whole number when one is given.</summary>
public sealed record FieldCondition(string Field, string Text, long? Integer);

/// <summary>A search resolved against the workflow, for the data provider.</summary>
/// <param name="Types">Only items of these types (by name).</param>
/// <param name="Words">Each must occur in one of the item's text or Markdown fields, in upper or lower case.</param>
public sealed record ItemQuery(
    string ProjectKey,
    IReadOnlyList<string> Types,
    ItemPath? Under,
    IReadOnlyList<FieldCondition> Conditions,
    IReadOnlyList<string>? Words = null,
    string? Status = null,
    IReadOnlyCollection<Guid>? Ids = null);
