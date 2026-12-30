using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Projects;
using Wreq.Core.Tests.Workflows;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Projects;

/// <summary>ProjectService with mocked data providers for projects and workflows.</summary>
public class ProjectServiceTests
{
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IWorkflowRepository _workflows = Substitute.For<IWorkflowRepository>();
    private readonly FixedClock _clock = new();

    public ProjectServiceTests()
    {
        _workflows.GetLatestAsync("default", Arg.Any<CancellationToken>()).Returns(Workflow(2));
        _workflows.GetAsync("default", 1, Arg.Any<CancellationToken>()).Returns(Workflow(1));
        _workflows.GetAsync("default", 2, Arg.Any<CancellationToken>()).Returns(Workflow(2));
        _projects.ExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        _projects.TryAddAsync(Arg.Any<StoredProject>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private ProjectService CreateService() => new(_projects, _workflows, _clock);

    private static StoredWorkflow Workflow(int version) =>
        new("default", version, WorkflowServiceTests.Yaml, WorkflowHash.Compute(WorkflowServiceTests.Yaml), FixedClock.Default.UtcDateTime);

    [Fact]
    public async Task Create_without_version_pins_the_latest_workflow()
    {
        var result = await CreateService().CreateAsync(new CreateProject("WREQ", "  wreq  ", "default", null));

        Assert.Equal(2, result.Value!.WorkflowVersion);
        await _workflows.Received(1).GetLatestAsync("default", Arg.Any<CancellationToken>());
        await _workflows.DidNotReceive().GetAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _projects.Received(1).ExistsAsync("WREQ", Arg.Any<CancellationToken>());
        await _projects.Received(1).TryAddAsync(
            new StoredProject("WREQ", "wreq", "default", 2, _clock.Now.UtcDateTime),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_with_version_looks_up_that_exact_version()
    {
        var result = await CreateService().CreateAsync(new CreateProject("OLD", "Old", "default", 1));

        Assert.Equal(1, result.Value!.WorkflowVersion);
        await _workflows.Received(1).GetAsync("default", 1, Arg.Any<CancellationToken>());
        await _workflows.DidNotReceive().GetLatestAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // AC-62
    [Theory]
    [InlineData("wreq", "lowercase key")]
    [InlineData("W", "too short")]
    [InlineData("1ABC", "starts with a digit")]
    [InlineData("ABCDEFGHIJK", "too long")]
    public async Task Invalid_request_never_reaches_a_repository(string key, string reason)
    {
        var result = await CreateService().CreateAsync(new CreateProject(key, "name", "default", null));

        Assert.True(result.Error?.Kind == ErrorKind.Validation, reason);
        Assert.Contains(result.Error!.Details!, d => d.Path == "key");
        Assert.Empty(_projects.ReceivedCalls());
        Assert.Empty(_workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Unknown_workflow_is_not_found_and_no_project_is_touched()
    {
        _workflows.GetLatestAsync("missing", Arg.Any<CancellationToken>()).Returns((StoredWorkflow?)null);

        var result = await CreateService().CreateAsync(new CreateProject("WREQ", "wreq", "missing", null));

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Empty(_projects.ReceivedCalls());
    }

    [Fact]
    public async Task Existing_key_is_a_conflict_and_nothing_is_added()
    {
        _projects.ExistsAsync("WREQ", Arg.Any<CancellationToken>()).Returns(true);

        var result = await CreateService().CreateAsync(new CreateProject("WREQ", "wreq", "default", null));

        Assert.Equal(ErrorKind.Conflict, result.Error!.Kind);
        await _projects.DidNotReceive().TryAddAsync(Arg.Any<StoredProject>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Key_taken_between_check_and_insert_is_a_conflict()
    {
        _projects.TryAddAsync(Arg.Any<StoredProject>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateService().CreateAsync(new CreateProject("WREQ", "wreq", "default", null));

        Assert.Equal(ErrorKind.Conflict, result.Error!.Kind);
        await _projects.Received(1).TryAddAsync(Arg.Any<StoredProject>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_workflow_reads_the_pinned_version_not_the_latest()
    {
        // AC-5, AC-61: a project keeps its workflow version after the workflow is edited.
        _projects.GetAsync("WREQ", Arg.Any<CancellationToken>())
            .Returns(new StoredProject("WREQ", "wreq", "default", 1, FixedClock.Default.UtcDateTime));

        var result = await CreateService().GetWorkflowAsync("WREQ");

        Assert.Equal(1, result.Value!.Summary.Version);
        await _projects.Received(1).GetAsync("WREQ", Arg.Any<CancellationToken>());
        await _workflows.Received(1).GetAsync("default", 1, Arg.Any<CancellationToken>());
        await _workflows.DidNotReceive().GetLatestAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_workflow_of_unknown_project_does_not_query_workflows()
    {
        _projects.GetAsync("NOPE", Arg.Any<CancellationToken>()).Returns((StoredProject?)null);

        var result = await CreateService().GetWorkflowAsync("NOPE");

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Empty(_workflows.ReceivedCalls());
    }

    [Fact]
    public async Task List_asks_the_repository_once()
    {
        _projects.ListAsync(Arg.Any<CancellationToken>())
            .Returns([new StoredProject("A1", "a", "default", 1, FixedClock.Default.UtcDateTime)]);

        var result = await CreateService().ListAsync();

        Assert.Equal("A1", Assert.Single(result).Key);
        await _projects.Received(1).ListAsync(Arg.Any<CancellationToken>());
    }

    private const string DocumentsYaml = """
        schemaVersion: 2
        name: docs
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
            statuses: [draft, approved]
            initialStatus: draft
          testPlan:
            kind: document
            prefix: TP
            fields:
              title: { type: string, required: true }
              text:  { type: markdown, required: true }
            statuses: [draft, final]
            initialStatus: draft
        """;

    private void PinToDocumentsWorkflow()
    {
        _projects.GetAsync("DOCS", Arg.Any<CancellationToken>())
            .Returns(new StoredProject("DOCS", "docs", "docs", 3, FixedClock.Default.UtcDateTime));
        _workflows.GetAsync("docs", 3, Arg.Any<CancellationToken>())
            .Returns(new StoredWorkflow("docs", 3, DocumentsYaml, WorkflowHash.Compute(DocumentsYaml), FixedClock.Default.UtcDateTime));
    }

    [Fact]
    public async Task Get_item_types_reads_the_project_and_its_pinned_workflow_once_each()
    {
        PinToDocumentsWorkflow();

        var result = await CreateService().GetItemTypesAsync("DOCS", null);

        Assert.Equal(["requirement", "testPlan"], result.Value!.Select(t => t.Name));
        await _projects.Received(1).GetAsync("DOCS", Arg.Any<CancellationToken>());
        await _workflows.Received(1).GetAsync("docs", 3, Arg.Any<CancellationToken>());
        await _workflows.DidNotReceive().GetLatestAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Single(_workflows.ReceivedCalls());
    }

    [Theory]
    [InlineData(ItemKind.Document, "testPlan")]
    [InlineData(ItemKind.Item, "requirement")]
    public async Task Get_item_types_filters_by_kind(ItemKind kind, string expected)
    {
        PinToDocumentsWorkflow();

        var result = await CreateService().GetItemTypesAsync("DOCS", kind);

        Assert.Equal(expected, Assert.Single(result.Value!).Name);
    }

    [Fact]
    public async Task Get_item_types_of_unknown_project_does_not_query_workflows()
    {
        _projects.GetAsync("NOPE", Arg.Any<CancellationToken>()).Returns((StoredProject?)null);

        var result = await CreateService().GetItemTypesAsync("NOPE", null);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Empty(_workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Delete_asks_the_repository_once_and_leaves_workflows_alone()
    {
        _projects.DeleteAsync("WREQ", Arg.Any<CancellationToken>()).Returns(true);

        var result = await CreateService().DeleteAsync("WREQ");

        Assert.True(result.IsSuccess);
        await _projects.Received(1).DeleteAsync("WREQ", Arg.Any<CancellationToken>());
        Assert.Single(_projects.ReceivedCalls());
        Assert.Empty(_workflows.ReceivedCalls());
    }

    [Fact]
    public async Task Delete_of_unknown_project_is_not_found()
    {
        var result = await CreateService().DeleteAsync("NOPE");

        Assert.Equal((ErrorKind.NotFound, "project.notFound"), (result.Error!.Kind, result.Error.Code));
    }
}
