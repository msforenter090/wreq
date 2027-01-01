namespace Wreq.Core.Workflows;

/// <summary>The four statuses, the same for every item in every project. How an item moves between them is in the workflow.</summary>
public static class ItemStatus
{
    /// <summary>Where every version starts.</summary>
    public const string Draft = "draft";

    public const string InReview = "in-review";

    public const string Approved = "approved";

    /// <summary>The end: an obsolete item can only be removed.</summary>
    public const string Obsolete = "obsolete";

    public static IReadOnlyList<string> All { get; } = [Draft, InReview, Approved, Obsolete];

    public static string DescribeMissing(string status) => $"There is no status '{status}'. Possible: {string.Join(", ", All)}.";
}
