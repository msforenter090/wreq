using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Projects;
using Wreq.Core.Tests.Users;
using Wreq.Core.Tests.Workflows;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Projects;

public sealed class ProjectServiceTests
{
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IWorkflowRepository _workflows = Substitute.For<IWorkflowRepository>();
    private readonly User _ana = TestUsers.User();
    private readonly WorkflowVersion _first;
    private readonly WorkflowVersion _second;
    private readonly ProjectService _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ProjectServiceTests()
    {
        _first = new WorkflowVersion(11, "small", 1, TestUsers.Now, UserRef.To(_ana));
        _second = _first with { Id = 12, Version = 2 };
        var definitions = new WorkflowDefinitions(TestWorkflows.Reader);
        _service = new ProjectService(
            _projects,
            new NewProjectCheck(_workflows),
            new ProjectLoader(_projects, _workflows, definitions),
            definitions,
            new FakeTimeProvider(TestUsers.Now));
        _workflows.FindAsync("small", 1, Arg.Any<CancellationToken>()).Returns(new WorkflowFile(_first, TestWorkflows.Small));
        var changed = new WorkflowFile(_second, TestWorkflows.Small.Replace("requirement:", "story:"));
        _workflows.FindAsync("small", 2, Arg.Any<CancellationToken>()).Returns(changed);
        _workflows.FindAsync("small", null, Arg.Any<CancellationToken>()).Returns(changed);
        _projects.AddAsync(default!, default).ReturnsForAnyArgs(5);
    }

    // AC-18
    [Theory]
    [InlineData(null, 12, 2)]
    [InlineData(1, 11, 1)]
    public async Task A_project_gets_the_latest_version_or_the_one_that_was_asked_for(int? asked, int workflowId, int version)
    {
        var result = await _service.CreateAsync("SHOP", " Web shop ", "small", asked, _ana, Ct);

        Assert.Equal((5, "SHOP", "Web shop", version), (
            result.Value.Id, result.Value.Key, result.Value.Name, result.Value.Workflow.Version));
        await _projects.Received(1).AddAsync(
            new NewProject("SHOP", "Web shop", workflowId, TestUsers.Now, _ana.Id), Arg.Any<CancellationToken>());
    }

    // AC-62
    [Theory]
    [InlineData("WREQ", true)]
    [InlineData("A1", true)]
    [InlineData("ABCDEFGHIJ", true)]
    [InlineData("ABCDEFGHIJK", false)]
    [InlineData("W", false)]
    [InlineData("1ABC", false)]
    [InlineData("wreq", false)]
    [InlineData("WREQ\n", false)]
    [InlineData("ÄB", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task A_key_is_2_to_10_uppercase_letters_or_digits(string? key, bool isAccepted)
    {
        var result = await _service.CreateAsync(key, "Web shop", "small", null, _ana, Ct);

        Assert.Equal(isAccepted ? [] : ["key"], result.Error?.Problems?.Keys ?? []);
        await _projects.ReceivedWithAnyArgs(isAccepted ? 1 : 0).AddAsync(default!, default);
    }

    [Fact]
    public async Task Everything_that_is_wrong_with_a_new_project_is_said_at_once()
    {
        var result = await _service.CreateAsync("shop", " ", null, null, _ana, Ct);

        Assert.Equal((ErrorKind.Invalid, "project.invalid"), (result.Error!.Kind, result.Error.Code));
        Assert.Equal(["key", "name", "workflow.name"], result.Error.Problems!.Keys.Order());
    }

    [Theory]
    [InlineData("other", null, "workflow.name")]
    [InlineData("other", 1, "workflow.name")]
    [InlineData("small", 3, "workflow.version")]
    [InlineData("small", 0, "workflow.version")]
    public async Task The_workflow_of_a_project_has_to_be_stored(string name, int? version, string place)
    {
        var result = await _service.CreateAsync("SHOP", "Web shop", name, version, _ana, Ct);

        Assert.Equal([place], result.Error!.Problems!.Keys);
        await _projects.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // AC-19
    [Fact]
    public async Task A_key_that_is_taken_is_a_conflict()
    {
        _projects.AddAsync(default!, default).ReturnsForAnyArgs((int?)null);

        var result = await _service.CreateAsync("SHOP", "Web shop", "small", null, _ana, Ct);

        Assert.Equal((ErrorKind.Conflict, "project.keyTaken"), (result.Error!.Kind, result.Error.Code));
        Assert.Equal(["There is already a project with the key 'SHOP'."], result.Error.Problems!["key"]);
    }

    // AC-61
    [Fact]
    public async Task The_workflow_of_a_project_is_the_version_it_is_pinned_to()
    {
        Stored(_first);

        var result = await _service.GetWorkflowAsync("SHOP", Ct);

        Assert.Equal(_first, result.Value.Workflow);
        Assert.Equal("requirement", result.Value.Definition.ItemTypes[0].Name);
        await _workflows.Received(1).FindAsync("small", 1, Arg.Any<CancellationToken>());
    }

    // AC-132
    [Fact]
    public async Task A_project_takes_over_a_version_with_other_roles_and_another_flow()
    {
        Stored(_first);
        HasVersion2("roles: { author: { can: [edit] }, tester: { can: [] } }\nflow: { draft: { approved: [tester] }, approved: { obsolete: [author] } }");
        _projects.ChangeWorkflowAsync(default, default, default, default).ReturnsForAnyArgs(true);

        var changed = (await _service.ChangeWorkflowAsync("SHOP", 2, Ct)).Value;

        Assert.Equal(("SHOP", _second), (changed.Key, changed.Workflow));
        await _projects.Received(1).ChangeWorkflowAsync(changed.Id, 11, 12, Arg.Any<CancellationToken>());
    }

    // AC-133
    [Theory]
    [InlineData("prefix: REQ", "prefix: R", "requirement")]
    [InlineData("kind: document", "kind: item", "designDocument")]
    [InlineData("text: { type: markdown }", "text: { type: markdown, required: true }", "designDocument")]
    [InlineData("size: { type: integer, max: 9 }", "size: { type: string }", "designDocument")]
    [InlineData("text: { type: markdown }", "words: { type: markdown }", "designDocument")]
    [InlineData("values: [a, b] }", "values: [a, b] }\n      more: { type: string }", "designDocument")]
    [InlineData("values: [a, b]", "values: [a, c]", "designDocument")]
    [InlineData("max: 9", "max: 8", "designDocument")]
    [InlineData("  requirement:", "  story:", "requirement, story")]
    [InlineData("suspectOnChange: true", "suspectOnChange: false", "follows")]
    [InlineData("  follows:", "  precedes:", "follows, precedes")]
    public async Task A_version_with_other_types_is_refused_and_they_are_named(string part, string replacement, string expected)
    {
        Stored(_first);
        var file = TestWorkflows.Small.ReplaceLineEndings("\n");
        Assert.Contains(part, file);
        _workflows.FindAsync("small", 2, Arg.Any<CancellationToken>()).Returns(new WorkflowFile(_second, file.Replace(part, replacement)));

        var error = (await _service.ChangeWorkflowAsync("SHOP", 2, Ct)).Error!;

        Assert.Equal((ErrorKind.Conflict, "project.otherTypes"), (error.Kind, error.Code));
        Assert.Contains($"than the project: {expected}. A project", error.Message);
        await _projects.DidNotReceiveWithAnyArgs().ChangeWorkflowAsync(default, default, default, default);
    }

    [Fact]
    public async Task The_version_it_has_already_is_no_change()
    {
        Stored(_first);

        Assert.Equal(_first, (await _service.ChangeWorkflowAsync("SHOP", 1, Ct)).Value.Workflow);
        await _projects.DidNotReceiveWithAnyArgs().ChangeWorkflowAsync(default, default, default, default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(3)]
    public async Task The_version_to_take_over_has_to_be_stored(int? version)
    {
        Stored(_first);

        var error = (await _service.ChangeWorkflowAsync("SHOP", version, Ct)).Error!;

        Assert.Equal("project.invalid", error.Code);
        Assert.Equal(["version"], error.Problems!.Keys);
    }

    [Fact]
    public async Task Another_workflow_at_the_same_moment_is_a_conflict()
    {
        Stored(_first);
        HasVersion2("roles: { author: { can: [] } }\nflow: { draft: { approved: [author] }, approved: { obsolete: [author] } }");

        Assert.Equal("project.concurrentUpdate", (await _service.ChangeWorkflowAsync("SHOP", 2, Ct)).Error?.Code);
    }

    // AC-20
    [Theory]
    [InlineData(null, "requirement", "designDocument")]
    [InlineData("item", "requirement")]
    [InlineData("document", "designDocument")]
    public async Task Item_types_are_listed_by_their_kind(string? kind, params string[] expected)
    {
        Stored(_first);

        var types = (await _service.ListItemTypesAsync("SHOP", kind, Ct)).Value;

        Assert.Equal(expected, types.Select(type => type.Name));
    }

    [Theory]
    [InlineData("documents")]
    [InlineData("Item")]
    [InlineData("")]
    public async Task Another_kind_of_item_types_is_refused(string kind)
    {
        Stored(_first);

        var result = await _service.ListItemTypesAsync("SHOP", kind, Ct);

        Assert.Equal((ErrorKind.Invalid, "itemTypes.invalidKind"), (result.Error!.Kind, result.Error.Code));
    }

    // AC-42
    [Fact]
    public async Task A_project_that_does_not_exist_is_not_found()
    {
        Assert.Equal("project.notFound", (await _service.GetAsync("NONE", Ct)).Error?.Code);
        Assert.Equal("project.notFound", (await _service.GetWorkflowAsync("NONE", Ct)).Error?.Code);
        Assert.Equal("project.notFound", (await _service.ListItemTypesAsync("NONE", null, Ct)).Error?.Code);
        Assert.Equal("project.notFound", (await _service.DeleteAsync("NONE", Ct)).Error?.Code);
        Assert.Equal("project.notFound", (await _service.ChangeWorkflowAsync("NONE", 1, Ct)).Error?.Code);
    }

    [Fact]
    public async Task A_project_is_deleted_by_its_key()
    {
        _projects.DeleteAsync("SHOP", Arg.Any<CancellationToken>()).Returns(true);

        Assert.True((await _service.DeleteAsync("SHOP", Ct)).IsSuccess);

        await _projects.Received(1).DeleteAsync("SHOP", Arg.Any<CancellationToken>());
    }

    /// <summary>The same types as in version 1, with this instead of its roles and its flow.</summary>
    private void HasVersion2(string rolesAndFlow)
    {
        var file = TestWorkflows.Small.ReplaceLineEndings("\n");
        var (start, end) = (file.IndexOf("roles:", StringComparison.Ordinal), file.IndexOf("itemTypes:", StringComparison.Ordinal));
        _workflows.FindAsync("small", 2, Arg.Any<CancellationToken>())
            .Returns(new WorkflowFile(_second, $"{file[..start]}{rolesAndFlow}\n{file[end..]}"));
    }

    private void Stored(WorkflowVersion workflow) => _projects.FindAsync("SHOP", Arg.Any<CancellationToken>())
        .Returns(new Project(5, "SHOP", "Web shop", workflow, TestUsers.Now, UserRef.To(_ana)));
}
