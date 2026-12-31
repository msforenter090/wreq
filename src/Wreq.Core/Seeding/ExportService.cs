using System.Globalization;
using Wreq.Core.Files;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Core.Seeding;

public interface IExportService
{
    /// <summary>Writes a project with its workflow in the form that <see cref="ISeedService"/> reads.</summary>
    /// <param name="folder">Empty, or with an earlier export of the same project.</param>
    Task<Result<ExportSummary>> ExportAsync(string projectKey, IExportFolder folder, CancellationToken ct);
}

/// <param name="WrittenFiles">Without those that were already as they should be.</param>
/// <param name="SuspectLinks">The files do not say that a link is suspect, so this gets lost.</param>
public sealed record ExportSummary(string ProjectKey, int Items, int Links, int WrittenFiles, int SuspectLinks);

public sealed class ExportService(
    IProjectRepository projects,
    IWorkflowRepository workflows,
    WorkflowDefinitions definitions,
    ISeedRepository seeds,
    SeedReader reader,
    ISeedWriter writer) : IExportService
{
    public async Task<Result<ExportSummary>> ExportAsync(string projectKey, IExportFolder folder, CancellationToken ct)
    {
        if (await projects.FindAsync(projectKey, ct) is not { } project)
        {
            return ProjectLoader.NotFound(projectKey);
        }

        var earlier = await ReadEarlierAsync(project.Key, folder, ct);
        if (!earlier.IsSuccess)
        {
            return earlier.Error;
        }

        if (await seeds.ReadAsync(project.Id, ct) is not { } content)
        {
            return ProjectLoader.NotFound(projectKey);
        }

        var workflow = (await workflows.FindAsync(project.Workflow.Name, project.Workflow.Version, ct))!;
        var definition = definitions.Of(workflow);
        var names = new ExportFileNames(earlier.Value.File);
        var files = new List<(string Name, string Text)>();
        var items = content.Items.Select(item => Describe(item, definition.FindItemType(item.Type)!, names, files)).ToList();
        var links = content.Links.Select(link => TypedLink.From(link, definition)).ToList();
        var seed = new SeedFile(
            project.Key,
            project.Name,
            project.Workflow.Name,

            // The number is counted anew in another database. There it is the latest one, because it is seeded just before.
            WorkflowVersion: null,
            items,
            [.. links.Select(link => new SeedFileLink(link.Type.Name, link.FromNumber, link.ToNumber))]);

        files.Add((ExportFileNames.WorkflowFile, workflow.File));
        files.Add((ExportFileNames.SeedFile, earlier.Value.Comment + writer.Write(seed)));
        var written = 0;
        foreach (var (name, text) in files)
        {
            var (isWritten, problem) = await folder.WriteTextAsync(name, text, ct);
            if (problem is not null)
            {
                return new Error(ErrorKind.Conflict, "export.notWritten", $"{problem} The export is not complete.");
            }

            written += isWritten ? 1 : 0;
        }

        return new ExportSummary(project.Key, items.Count, links.Count, written, links.Count(link => link.IsSuspect));
    }

    private static SeedFileItem Describe(
        Item item, ItemType type, ExportFileNames names, List<(string Name, string Text)> files)
    {
        var id = new SeedId(type.Prefix, item.Number);
        var fields = new List<KeyValuePair<string, DataNode>>();
        foreach (var field in type.Fields)
        {
            var text = item.Fields.GetValueOrDefault(field.Name) switch
            {
                TextValue value => value.Text,
                MarkdownValue value => value.Text,
                IntegerValue value => value.Number.ToString(CultureInfo.InvariantCulture),
                _ => null,
            };
            if (text is null)
            {
                continue;
            }

            if (FieldFile.CanHold(text) && names.For(id, type, field) is { } name)
            {
                files.Add((name, FieldFile.Write(text)));
                fields.Add(new(field.Name, new DataMap(0, [new("file", TextOf(name))])));
            }
            else
            {
                fields.Add(new(field.Name, TextOf(text)));
            }
        }

        // What is left out means the same as in a file that somebody writes.
        return new SeedFileItem(
            id,
            type.Name,
            item.Path == ItemPath.Root ? null : item.Path,
            item.Version.Status == type.InitialStatus ? null : item.Version.Status,
            fields);
    }

    private static DataText TextOf(string value) => new(0, value, IsNothing: false);

    /// <summary>Looks at what is in the folder, so that nothing gets lost that is not of this project.</summary>
    private async Task<Result<EarlierExport>> ReadEarlierAsync(string projectKey, IExportFolder folder, CancellationToken ct)
    {
        if (!folder.Has(ExportFileNames.SeedFile))
        {
            var (hasFiles, notReadable) = folder.Look();
            return notReadable is not null ? NotUsable(notReadable)
                : hasFiles ? NotUsable($"There are files in the folder, but no {ExportFileNames.SeedFile} of this project.")
                : new EarlierExport(
                    null,
                    $"""
                    # The project {projectKey}, as wreq has written it with export-project.
                    # To load it into a new database: seed-workflow with {ExportFileNames.WorkflowFile}, then seed-data with this file.

                    """);
        }

        var (text, problem) = await folder.ReadTextAsync(ExportFileNames.SeedFile, ct);
        var problems = new Problems();
        return text is null ? NotUsable(problem!)
            : reader.Read(text, problems) is not { } file ? NotUsable($"The {ExportFileNames.SeedFile} in the folder is no valid seed file.")
            : file.ProjectKey != projectKey ? NotUsable($"The folder has the project '{file.ProjectKey}'.")
            : new EarlierExport(file, CommentIn(text));
    }

    /// <summary>What the file says about itself at its start. It is the only comment that can be kept.</summary>
    private static string CommentIn(string text) =>
        string.Concat(text.Split('\n').TakeWhile(line => line.Trim() is "" or ['#', ..]).Select(line => $"{line}\n"));

    private static Error NotUsable(string reason) => new(
        ErrorKind.Conflict,
        "export.folderNotUsable",
        $"{reason} Nothing was written. Choose an empty folder, or one with an earlier export of the project.");

    private sealed record EarlierExport(SeedFile? File, string Comment);
}
