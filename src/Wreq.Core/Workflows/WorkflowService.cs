using System.Collections.Concurrent;
using System.Globalization;
using Wreq.Core.Files;
using Wreq.Core.Users;

namespace Wreq.Core.Workflows;

/// <param name="IsNew">False when the file is the same as the latest version, so nothing was stored.</param>
public sealed record WorkflowUpload(WorkflowVersion Workflow, bool IsNew);

public sealed record DefinedWorkflow(WorkflowVersion Workflow, WorkflowDefinition Definition);

public interface IWorkflowService
{
    Task<Result<WorkflowUpload>> UploadAsync(ReadOnlyMemory<byte> file, User author, CancellationToken ct);

    /// <summary>Checks a file like an upload, but stores nothing.</summary>
    Result<WorkflowDefinition> Check(ReadOnlyMemory<byte> file);

    Task<IReadOnlyList<WorkflowVersion>> ListAsync(CancellationToken ct);

    Task<Result<DefinedWorkflow>> GetAsync(string name, string version, CancellationToken ct);
}

public sealed class WorkflowService(IWorkflowRepository workflows, WorkflowDefinitions definitions, TimeProvider time)
    : IWorkflowService
{
    public const int MaxFileKilobytes = 256;

    public async Task<Result<WorkflowUpload>> UploadAsync(ReadOnlyMemory<byte> file, User author, CancellationToken ct)
    {
        var read = Read(file);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var (text, definition) = read.Value;
        var latest = await workflows.FindAsync(definition.Name, null, ct);
        if (latest?.File == text)
        {
            return new WorkflowUpload(latest.Workflow, IsNew: false);
        }

        var added = new NewWorkflow(definition.Name, (latest?.Workflow.Version ?? 0) + 1, text, time.UtcNow(), author.Id);
        if (await workflows.AddAsync(added, ct) is not { } id)
        {
            return new Error(
                ErrorKind.Conflict,
                "workflow.concurrentUpload",
                $"Another version of the workflow '{definition.Name}' was uploaded at the same moment. Look at it, then upload again.");
        }

        return new WorkflowUpload(
            new WorkflowVersion(id, added.Name, added.Version, added.CreatedAtUtc, UserRef.To(author)), IsNew: true);
    }

    public Result<WorkflowDefinition> Check(ReadOnlyMemory<byte> file)
    {
        var read = Read(file);
        return read.IsSuccess ? read.Value.Definition : read.Error;
    }

    public Task<IReadOnlyList<WorkflowVersion>> ListAsync(CancellationToken ct) => workflows.ListAsync(ct);

    public async Task<Result<DefinedWorkflow>> GetAsync(string name, string version, CancellationToken ct) =>
        int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && await workflows.FindAsync(name, number, ct) is { } found
            ? new DefinedWorkflow(found.Workflow, definitions.Of(found))
            : new Error(ErrorKind.NotFound, "workflow.notFound", $"There is no workflow '{name}' with a version {version}.");

    private Result<(string Text, WorkflowDefinition Definition)> Read(ReadOnlyMemory<byte> file)
    {
        var problems = new Problems();
        if (file.Length > MaxFileKilobytes * 1024)
        {
            problems.Add("yaml", $"The file is too large. It can have at most {MaxFileKilobytes} KB.");
            return WorkflowReader.NotValid(problems);
        }

        if (TextFile.Decode(file.Span) is not { } text)
        {
            problems.Add("yaml", "The file is no text in UTF-8.");
            return WorkflowReader.NotValid(problems);
        }

        var definition = definitions.Read(text);
        return definition.IsSuccess ? (text, definition.Value) : definition.Error;
    }
}

/// <summary>
/// The definitions of the stored workflows. Almost every request needs one, and a stored version never changes, so each is read
/// only once.
/// </summary>
public sealed class WorkflowDefinitions(WorkflowReader reader)
{
    // By the text and not by the id: after the database was replaced, the same id can be another workflow.
    private readonly ConcurrentDictionary<string, WorkflowDefinition> _stored = [];

    public Result<WorkflowDefinition> Read(string file) => reader.Read(file);

    public WorkflowDefinition Of(WorkflowFile stored) => _stored.GetOrAdd(
        stored.File,
        file => reader.Read(file) is { IsSuccess: true } read
            ? read.Value
            : throw new InvalidOperationException(
                $"The stored workflow '{stored.Workflow.Name}' version {stored.Workflow.Version} cannot be read any more."));
}
