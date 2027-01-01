namespace Wreq.Core.Workflows;

/// <summary>What the users with one role can do. Users have no roles yet, so nothing is refused because of it.</summary>
/// <param name="Can">Some of <see cref="Actions"/>. Everybody with a role can read.</param>
public sealed record Role(string Name, IReadOnlyList<string> Can)
{
    /// <summary>Changing a status is none of them, because the steps of the flow say who can do that.</summary>
    public static IReadOnlyList<string> Actions { get; } = ["create", "edit", "link", "review-links", "remove"];
}

/// <summary>A change of the status that is possible.</summary>
/// <param name="Roles">Each of them can do it alone.</param>
public sealed record FlowStep(string From, string To, IReadOnlyList<string> Roles);

/// <summary>How an item moves from <see cref="ItemStatus.Draft"/> to <see cref="ItemStatus.Obsolete"/>.</summary>
/// <param name="Steps">In the order of the file.</param>
public sealed record Flow(IReadOnlyList<FlowStep> Steps)
{
    public IReadOnlyList<string> NextOf(string status) => [.. Steps.Where(step => step.From == status).Select(step => step.To)];

    /// <summary>Whether some number of steps leads there.</summary>
    public bool Leads(string from, string to)
    {
        var reached = new List<string> { from };
        for (var i = 0; i < reached.Count; i++)
        {
            reached.AddRange(NextOf(reached[i]).Except(reached));
        }

        return reached.Contains(to);
    }
}
