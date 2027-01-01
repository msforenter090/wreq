using System.Globalization;
using Wreq.Core.Files;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Core.Seeding;

public interface ISeedService
{
    Task<Result<WorkflowUpload>> SeedWorkflowAsync(ReadOnlyMemory<byte> file, CancellationToken ct);

    /// <summary>Creates a project with everything in it, or fills an empty one.</summary>
    Task<Result<SeedSummary>> SeedDataAsync(ReadOnlyMemory<byte> file, ISeedFolder folder, CancellationToken ct);
}

/// <param name="IsNew">False when the project was there already, and empty.</param>
public sealed record SeedSummary(string ProjectKey, bool IsNew, int Items, int Links);

/// <summary>Brings files into the database, with the same rules as the API.</summary>
public sealed class SeedService(
    SeedReader reader,
    IWorkflowService workflowUploads,
    WorkflowDefinitions definitions,
    NewProjectCheck projectCheck,
    IProjectRepository projects,
    IItemRepository items,
    ISeedRepository seeds,
    SeedAuthor author,
    TimeProvider time) : ISeedService
{
    public async Task<Result<WorkflowUpload>> SeedWorkflowAsync(ReadOnlyMemory<byte> file, CancellationToken ct)
    {
        var check = workflowUploads.Check(file);
        return check.IsSuccess
            ? await workflowUploads.UploadAsync(file, await author.GetAsync(ct), ct)
            : check.Error;
    }

    public async Task<Result<SeedSummary>> SeedDataAsync(ReadOnlyMemory<byte> file, ISeedFolder folder, CancellationToken ct)
    {
        var problems = new Problems();
        if (TextFile.Decode(file.Span) is not { } text)
        {
            problems.Add("yaml", "The file is no text in UTF-8.");
            return NotValid(problems);
        }

        if (reader.Read(text, problems) is not { } seed)
        {
            return NotValid(problems);
        }

        var ofProject = new Problems();
        var stored = await projectCheck.ReadAsync(
            seed.ProjectKey, seed.ProjectName, seed.WorkflowName, seed.WorkflowVersion, ofProject, ct);
        problems.AddUnder("project", ofProject);
        if (stored is null)
        {
            // Nothing else can be checked without the workflow.
            return NotValid(problems);
        }

        var existing = await projects.FindAsync(seed.ProjectKey!, ct);
        if (existing is not null && await CheckExistingAsync(existing, stored.Workflow, ct) is { } error)
        {
            return error;
        }

        var workflow = definitions.Of(stored);
        var seededItems = await ReadItemsAsync(seed.Items, workflow, folder, problems, ct);
        var seededLinks = ReadLinks(seed, workflow, problems);
        if (problems.Any)
        {
            return NotValid(problems);
        }

        var project = new NewProject(
            seed.ProjectKey!, seed.ProjectName!.Trim(), stored.Workflow.Id, time.UtcNow(), (await author.GetAsync(ct)).Id);
        return await seeds.AddAsync(new SeededProject(project, existing?.Id, seededItems, seededLinks), ct)
            ? new SeedSummary(project.Key, existing is null, seededItems.Count, seededLinks.Count)
            : new Error(
                ErrorKind.Conflict,
                "seed.projectExists",
                $"The project '{project.Key}' was changed at the same moment. Nothing was stored. Look at it, then try again.");
    }

    private static Error NotValid(Problems problems) =>
        problems.ToError("seed.invalid", "The seed file is not valid. Nothing was stored.");

    private async Task<Error?> CheckExistingAsync(Project project, WorkflowVersion wanted, CancellationToken ct)
    {
        if (await items.HasAnyAsync(project.Id, ct))
        {
            return new Error(
                ErrorKind.Conflict,
                "seed.projectNotEmpty",
                $"The project '{project.Key}' already has items, or had some. Only a project that never had any can be filled. "
                + "Nothing was stored.");
        }

        return project.Workflow.Id == wanted.Id
            ? null
            : new Error(
                ErrorKind.Conflict,
                "seed.projectExists",
                $"The project '{project.Key}' exists with the workflow '{project.Workflow.Name}' version {project.Workflow.Version}, "
                + $"but the file is for '{wanted.Name}' version {wanted.Version}. Nothing was stored.");
    }

    private static async Task<List<SeededItem>> ReadItemsAsync(
        IReadOnlyList<SeedFileItem> given, WorkflowDefinition workflow, ISeedFolder folder, Problems problems, CancellationToken ct)
    {
        var read = new List<SeededItem>();
        foreach (var item in given)
        {
            var ofItem = new Problems();
            var path = item.Path is null ? ItemPath.Root : ItemPath.Read(item.Path, "path", ofItem);
            if (workflow.FindItemType(item.Type) is { } type)
            {
                if (item.Id.Prefix != type.Prefix)
                {
                    ofItem.Add("id", $"The ids of the item type '{type.Name}' start with {type.Prefix}, such as {type.NumberOf(item.Id.Number)}.");
                }

                var status = item.Status ?? type.InitialStatus;
                if (!type.Statuses.Contains(status))
                {
                    ofItem.Add("status", $"The item type '{type.Name}' has no status '{status}'. It has: {string.Join(", ", type.Statuses)}.");
                }

                var fields = await ReadFieldsAsync(item.Fields, type, folder, ofItem, ct);
                read.Add(new SeededItem(
                    Guid.NewGuid(), type.Name, item.Id.Number, path ?? "", type.InitialStatus, status, fields));
            }
            else
            {
                ofItem.Add("type", workflow.DescribeMissingType(item.Type));
            }

            problems.AddUnder(PlaceOf(item.Id), ofItem);
        }

        return read;
    }

    private static async Task<IReadOnlyDictionary<string, FieldValue>> ReadFieldsAsync(
        IReadOnlyList<KeyValuePair<string, DataNode>> given,
        ItemType type,
        ISeedFolder folder,
        Problems problems,
        CancellationToken ct)
    {
        var values = new Dictionary<string, object?>();
        var unread = new HashSet<string>();
        foreach (var (name, node) in given)
        {
            var field = type.Fields.FirstOrDefault(f => f.Name == name);
            if (field is not null && node is DataMap map)
            {
                var (text, problem) = await ReadFromFileAsync(map, folder, ct);
                if (problem is not null)
                {
                    problems.Add($"fields.{name}", problem);
                    unread.Add(name);
                    continue;
                }

                values[name] = text;
                continue;
            }

            values[name] = node switch
            {
                DataText { IsNothing: true } => null,
                DataText number when field?.Type == FieldType.Integer
                    && long.TryParse(number.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole) => whole,
                DataText text => text.Value,
                _ => node,
            };
        }

        return FieldCheck.Read(values, type, problems, unread);
    }

    private static async Task<(string? Text, string? Problem)> ReadFromFileAsync(DataMap map, ISeedFolder folder, CancellationToken ct)
    {
        if (map.Entries is not [{ Key: "file", Value: DataText { IsNothing: false } name }])
        {
            return (null, "Has to be a single value, or the name of a file: { file: docs/architecture.md }.");
        }

        var (text, problem) = await folder.ReadTextAsync(name.Value, ct);
        return (text is null ? null : FieldFile.Read(text), problem);
    }

    private static List<SeededLink> ReadLinks(SeedFile seed, WorkflowDefinition workflow, Problems problems)
    {
        var positions = seed.Items.Select((item, position) => (item, position)).ToDictionary(i => i.item.Id.ToString(), i => i.position);
        var read = new List<SeededLink>();
        var places = new Dictionary<SeedFileLink, string>();
        for (var i = 0; i < seed.Links.Count; i++)
        {
            var link = seed.Links[i];
            var place = $"links[{i}]";
            var ofLink = new Problems();
            var type = workflow.FindLinkType(link.Type);
            if (type is null)
            {
                ofLink.Add("type", workflow.DescribeMissingLinkType(link.Type));
            }

            LinkCheck.CheckEnds(type, Find(link.From, "from", ofLink), Find(link.To, "to", ofLink), ofLink);
            if (!ofLink.Any)
            {
                if (places.TryAdd(link, place))
                {
                    read.Add(new SeededLink(Guid.NewGuid(), type!.Name, positions[link.From], positions[link.To]));
                }
                else
                {
                    problems.Add(place, $"The same link is at {places[link]}.");
                }
            }

            problems.AddUnder(place, ofLink);
        }

        // A link that is there, but wrong, is reported at its own place.
        var linked = seed.Links.Select(link => (link.Type, link.From)).ToHashSet();
        foreach (var item in seed.Items)
        {
            foreach (var required in LinkCheck.RequiredFor(workflow.FindItemType(item.Type), workflow))
            {
                if (!linked.Contains((required.Name, item.Id.ToString())))
                {
                    problems.Add($"{PlaceOf(item.Id)}.links.{required.Name}", LinkCheck.DescribeMissing(required));
                }
            }
        }

        return read;

        LinkedItem? Find(string id, string place, Problems ofLink)
        {
            if (positions.TryGetValue(id, out var position))
            {
                // An unknown type is reported at the item.
                return workflow.FindItemType(seed.Items[position].Type) is { } type ? new LinkedItem(id, type.Name) : null;
            }

            ofLink.Add(place, $"There is no item '{id}' in this file.");
            return null;
        }
    }

    private static string PlaceOf(SeedId id) => $"items.{id}";
}
