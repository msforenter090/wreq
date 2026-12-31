using System.Globalization;
using System.Text.RegularExpressions;
using Wreq.Core.Files;

namespace Wreq.Core.Seeding;

/// <summary>Reads the form of a seed file. Whether it fits its workflow is checked by <see cref="SeedService"/>.</summary>
public sealed partial class SeedReader(IYamlReader yaml)
{
    /// <returns>Null, with problems, when the form is not right.</returns>
    public SeedFile? Read(string text, Problems problems)
    {
        try
        {
            if (MapReader.For(yaml.Read(text), "", problems) is not { } file)
            {
                return null;
            }

            var seed = Read(file, problems);
            return problems.Any ? null : seed;
        }
        catch (DataFormatException e)
        {
            problems.Add("yaml", e.Message);
            return null;
        }
    }

    private static SeedFile Read(MapReader file, Problems problems)
    {
        var project = file.Map("project", isRequired: true);
        var key = project?.Text("key", isRequired: true);
        var name = project?.Text("name", isRequired: true);
        var workflow = project?.Map("workflow", isRequired: true);
        var workflowName = workflow?.Text("name", isRequired: true);
        var version = workflow?.Number("version");
        if (version is < 1 or > int.MaxValue)
        {
            problems.Add(workflow!.PathOf("version"), "Versions start at 1.");
            version = null;
        }

        workflow?.RefuseUnknownKeys();
        project?.RefuseUnknownKeys();

        var places = new Dictionary<SeedId, string>();
        var items = (file.List("items") ?? []).Select(entry => ReadItem(entry.Value, entry.Path, places, problems)).ToList();
        var links = (file.List("links") ?? []).Select(entry => ReadLink(entry.Value, entry.Path, problems)).ToList();
        file.RefuseUnknownKeys();
        return new SeedFile(key, name, workflowName, (int?)version, [.. items.OfType<SeedFileItem>()], [.. links.OfType<SeedFileLink>()]);
    }

    private static SeedFileItem? ReadItem(DataNode node, string path, Dictionary<SeedId, string> places, Problems problems)
    {
        if (MapReader.For(node, path, problems) is not { } item)
        {
            return null;
        }

        var id = item.Text("id", isRequired: true) is { } text ? ReadId(text, item.PathOf("id"), problems) : null;
        if (id is not null && !places.TryAdd(id, path))
        {
            problems.Add(item.PathOf("id"), $"The id {id} is there twice. The other one is at {places[id]}.");
        }

        var type = item.Text("type", isRequired: true);
        var (virtualPath, status) = (item.Text("path"), item.Text("status"));
        return id is null || type is null ? null : new SeedFileItem(id, type, virtualPath, status, item.Others());
    }

    private static SeedId? ReadId(string text, string place, Problems problems)
    {
        if (Id().Match(text) is { Success: true } id)
        {
            return new SeedId(id.Groups[1].Value, int.Parse(id.Groups[2].ValueSpan, CultureInfo.InvariantCulture));
        }

        problems.Add(place, $"'{text}' is no id. It has the prefix of the item type and a number from 1 to 999999999, such as REQ-6.");
        return null;
    }

    private static SeedFileLink? ReadLink(DataNode node, string path, Problems problems)
    {
        if (MapReader.For(node, path, problems) is not { } link)
        {
            return null;
        }

        var (type, from, to) = (link.Text("type", isRequired: true), link.Text("from", isRequired: true), link.Text("to", isRequired: true));
        link.RefuseUnknownKeys();
        return type is null || from is null || to is null ? null : new SeedFileLink(type, from, to);
    }

    // Without zeros in front, because the number would be shown without them. The next item needs a number too, so the largest
    // one is far from the largest that can be stored.
    [GeneratedRegex(@"\A([A-Z]{1,10})-([1-9][0-9]{0,8})\z")]
    private static partial Regex Id();
}
