using System.Text.RegularExpressions;
using Wreq.Core.Files;

namespace Wreq.Core.Workflows;

/// <summary>Reads the roles and the flow of a workflow file.</summary>
internal static partial class FlowReader
{
    /// <returns>Null when the file has none. Then the flow is not blamed for naming a role that is missing.</returns>
    public static IReadOnlyList<Role>? ReadRoles(MapReader file, Problems problems)
    {
        var entries = file.Entries("roles", isRequired: true);
        if (entries is [])
        {
            problems.Add("roles", "At least one role is needed.");
        }

        return entries?.Select(entry => ReadRole(entry.Key, entry.Path, entry.Value, problems)).ToList();
    }

    public static Flow ReadFlow(MapReader file, IReadOnlyList<Role>? roles, Problems problems)
    {
        if (file.Entries("flow", isRequired: true) is not { } entries)
        {
            return new Flow([]);
        }

        var ofFlow = new Problems();
        var steps = new List<FlowStep>();
        foreach (var (from, _, node) in entries)
        {
            if (!ItemStatus.All.Contains(from))
            {
                ofFlow.Add(from, ItemStatus.DescribeMissing(from));
            }
            else if (from == ItemStatus.Obsolete)
            {
                ofFlow.Add(from, "This status is the end, so no step starts here.");
            }
            else if (MapReader.For(node, from, ofFlow) is { } next)
            {
                steps.AddRange(ReadSteps(from, next, roles, ofFlow));
            }
        }

        // With a mistyped status, a way is missing only because of that.
        var flow = new Flow(steps);
        if (!ofFlow.Any)
        {
            CheckWays(flow, ofFlow);
        }

        problems.AddUnder("flow", ofFlow);
        return WithWayBack(flow);
    }

    /// <summary>
    /// When the flow leaves out the review, an item can have that status anyway: from a seed file, or from before its project took
    /// over this flow. It must not get stuck there.
    /// </summary>
    private static Flow WithWayBack(Flow flow) => flow.NextOf(ItemStatus.InReview).Count > 0
        ? flow
        : new Flow(
        [
            .. flow.Steps,
            new FlowStep(
                ItemStatus.InReview,
                ItemStatus.Draft,
                [.. flow.Steps.Where(step => step.From == ItemStatus.Draft).SelectMany(step => step.Roles).Distinct()]),
        ]);

    private static Role ReadRole(string name, string path, DataNode node, Problems problems)
    {
        WorkflowReader.CheckName(name, RoleName(), path, "lowercase letters, digits and hyphens, starting with a letter", problems);
        if (MapReader.For(node, path, problems) is not { } role)
        {
            return new Role(name, []);
        }

        var can = role.Texts("can", isRequired: true) ?? [];
        CheckEach(
            can,
            role.PathOf("can"),
            Role.Actions,
            action => $"There is no action '{action}'. Possible: {string.Join(", ", Role.Actions)}.",
            problems);
        role.RefuseUnknownKeys();
        return new Role(name, can);
    }

    private static List<FlowStep> ReadSteps(string from, MapReader next, IReadOnlyList<Role>? roles, Problems problems)
    {
        var steps = new List<FlowStep>();
        foreach (var (to, _) in next.Others())
        {
            var who = next.Texts(to, isRequired: true);
            if (!ItemStatus.All.Contains(to))
            {
                problems.Add(next.PathOf(to), ItemStatus.DescribeMissing(to));
            }
            else if (to == from)
            {
                problems.Add(next.PathOf(to), "A step has to lead to another status.");
            }
            else if (from == ItemStatus.Approved && to == ItemStatus.InReview)
            {
                problems.Add(next.PathOf(to), "An approved item has to become a draft first. That starts a new version.");
            }

            if (who is [])
            {
                problems.Add(next.PathOf(to), "At least one role is needed. Otherwise nobody could ever do this.");
            }

            if (roles is not null)
            {
                var names = roles.Select(role => role.Name).ToList();
                CheckEach(
                    who ?? [], next.PathOf(to), names, role => $"There is no role '{role}'. Possible: {string.Join(", ", names)}.", problems);
            }

            steps.Add(new FlowStep(from, to, who ?? []));
        }

        return steps;
    }

    /// <summary>Every item has to be able to get approved, and none may get stuck on the way to the end.</summary>
    private static void CheckWays(Flow flow, Problems problems)
    {
        foreach (var status in ItemStatus.All.Where(status => status != ItemStatus.Obsolete))
        {
            var isUsed = flow.NextOf(status).Count > 0 || flow.Leads(ItemStatus.Draft, status);
            if (!flow.Leads(ItemStatus.Draft, status) && (isUsed || status == ItemStatus.Approved))
            {
                problems.Add(status, $"No steps lead here from {ItemStatus.Draft}.");
            }

            if (isUsed && !flow.Leads(status, ItemStatus.Obsolete))
            {
                problems.Add(status, $"No steps lead from here to {ItemStatus.Obsolete}.");
            }
        }
    }

    private static void CheckEach(
        IReadOnlyList<string> names, string path, IReadOnlyList<string> known, Func<string, string> describeMissing, Problems problems)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (!known.Contains(names[i]))
            {
                problems.Add($"{path}[{i}]", describeMissing(names[i]));
            }
            else if (names.Take(i).Contains(names[i]))
            {
                problems.Add($"{path}[{i}]", $"'{names[i]}' is there twice.");
            }
        }
    }

    // \z and not $, which would also allow a line break at the end
    [GeneratedRegex(@"\A[a-z][a-z0-9-]*\z")]
    private static partial Regex RoleName();
}
