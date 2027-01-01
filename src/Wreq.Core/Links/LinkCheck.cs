using Wreq.Core.Workflows;

namespace Wreq.Core.Links;

/// <param name="Number">With the prefix of the type, such as <c>REQ-42</c>, so it is unique in the project.</param>
/// <param name="Type">The name of the item type.</param>
public sealed record LinkedItem(string Number, string Type);

/// <summary>The rules for links, in whatever way they are created.</summary>
public static class LinkCheck
{
    /// <summary>What is null is left out, because it was already reported as missing.</summary>
    public static void CheckEnds(LinkType? type, LinkedItem? from, LinkedItem? to, Problems problems)
    {
        if (from is not null && from.Number == to?.Number)
        {
            problems.Add("to", "An item cannot link to itself.");
            return;
        }

        CheckType("from", from, type?.From);
        CheckType("to", to, type?.To);

        void CheckType(string place, LinkedItem? item, string? expected)
        {
            if (item is not null && expected is not null && item.Type != expected)
            {
                problems.Add(place, DescribeWrongType(expected, item));
            }
        }
    }

    /// <summary>The link types of which every item of a type needs at least one.</summary>
    public static IEnumerable<LinkType> RequiredFor(ItemType? itemType, WorkflowDefinition workflow) =>
        workflow.LinkTypes.Where(type => type.IsRequired && type.From == itemType?.Name);

    public static string DescribeMissing(LinkType required) =>
        $"Required. The item type '{required.From}' needs at least one link to an item of the type '{required.To}'.";

    /// <summary>An item was still there when the link was checked, and is not any more now that it is stored.</summary>
    public static Error EndIsGone() => new(
        ErrorKind.Conflict,
        "link.itemGone",
        "Nothing was stored, because an item that was to be linked was removed at the same moment.");

    public static string DescribeWrongType(string expected, LinkedItem item) =>
        $"Has to be of the type '{expected}', but {item.Number} is of the type '{item.Type}'.";
}
