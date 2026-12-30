using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Core.Tests.Items;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Seeding;

/// <summary>SeedService with mocked services: what it asks them to do, in which order, and how often.</summary>
public class SeedServiceTests
{
    private static readonly Guid Requirement = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Criterion = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private static readonly DateTime Now = FixedClock.Default.UtcDateTime;

    private readonly IProjectService _projects = Substitute.For<IProjectService>();
    private readonly IItemService _items = Substitute.For<IItemService>();
    private readonly ILinkService _links = Substitute.For<ILinkService>();

    private static readonly SeedDefinition Seed = new(
        new SeedProject(TestProject.Key, "wreq"),
        new SeedWorkflow("items", 1),
        [
            new SeedItem("REQ-1", "requirement", "~/functional", new Dictionary<string, object?> { ["title"] = "First", ["estimate"] = "5" }),
            new SeedItem("AC-1", "AC", null, new Dictionary<string, object?> { ["title"] = "Second", ["kind"] = "7" }),
        ],
        [new SeedLink("verifies", "AC-1", "REQ-1")]);

    public SeedServiceTests()
    {
        _projects.GetAsync(TestProject.Key, Arg.Any<CancellationToken>())
            .Returns(Error.NotFound("project.notFound", "No such project."));
        _projects.CreateAsync(Arg.Any<CreateProject>(), Arg.Any<CancellationToken>())
            .Returns(c => Project(c.Arg<CreateProject>().WorkflowName, c.Arg<CreateProject>().WorkflowVersion ?? 1));
        _projects.GetWorkflowAsync(TestProject.Key, Arg.Any<CancellationToken>())
            .Returns(new WorkflowDetails(new WorkflowSummary("items", 1, "hash", Now), TestProject.Yaml, TestProject.Workflow));
        _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "requirement"), Arg.Any<CancellationToken>())
            .Returns(Item(Requirement, "requirement"));
        _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "AC"), Arg.Any<CancellationToken>())
            .Returns(Item(Criterion, "acceptanceCriterion"));
        _links.CreateAsync(TestProject.Key, Arg.Any<CreateLink>(), Arg.Any<CancellationToken>())
            .Returns(new Link(Guid.NewGuid(), "verifies", new(Criterion, "acceptanceCriterion", 1), new(Requirement, "requirement", 1), false, 1, Now, TestUser.Reference));
    }

    private SeedService CreateService() => new(_projects, _items, _links);

    private static ProjectSummary Project(string workflow, int version) => new(TestProject.Key, "wreq", workflow, version, Now);

    private static StoredItem Item(Guid id, string type) => new(
        id, TestProject.Key, type, ItemPath.Root, 1, 1, "draft", new Dictionary<string, FieldValue>(), Now, TestUser.Reference, Now, TestUser.Reference);

    private void ProjectExists(string workflow = "items", int version = 1, int items = 0)
    {
        _projects.GetAsync(TestProject.Key, Arg.Any<CancellationToken>()).Returns(Project(workflow, version));
        _items.ListAsync(TestProject.Key, ItemSearch.All, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<StoredItem>>.Success([.. Enumerable.Repeat(Item(Requirement, "requirement"), items)]));
        _links.ListAsync(TestProject.Key, null, null, null, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Link>>.Success([]));
    }

    [Fact]
    public async Task Creates_the_project_then_each_item_once_then_the_links_with_the_new_ids()
    {
        var result = await CreateService().SeedAsync(Seed);

        Assert.Equal(new SeedResult(TestProject.Key, "items", 1, true, 2, 1), result.Value);
        Received.InOrder(() =>
        {
            _projects.GetAsync(TestProject.Key, Arg.Any<CancellationToken>());
            _projects.CreateAsync(new CreateProject(TestProject.Key, "wreq", "items", 1), Arg.Any<CancellationToken>());
            _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "requirement" && i.Path == "~/functional"), Arg.Any<CancellationToken>());
            _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "AC" && i.Path == null), Arg.Any<CancellationToken>());
            _links.CreateAsync(TestProject.Key, new CreateLink("verifies", Criterion, Requirement), Arg.Any<CancellationToken>());
        });
        await _items.ReceivedWithAnyArgs(2).CreateAsync(default!, default!, default);
        await _links.ReceivedWithAnyArgs(1).CreateAsync(default!, default!, default);
        await _items.DidNotReceiveWithAnyArgs().ListAsync(default!, default!, default);
    }

    [Fact]
    public async Task Integer_fields_get_a_whole_number_and_other_fields_keep_their_text()
    {
        await CreateService().SeedAsync(Seed);

        await _items.Received(1).CreateAsync(TestProject.Key,
            Arg.Is<CreateItem>(i => i.Type == "requirement" && Equals(i.Fields["estimate"], 5L) && Equals(i.Fields["title"], "First")),
            Arg.Any<CancellationToken>());
        await _items.Received(1).CreateAsync(TestProject.Key,
            Arg.Is<CreateItem>(i => i.Type == "AC" && Equals(i.Fields["kind"], "7")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_a_version_the_project_is_pinned_to_the_latest()
    {
        await CreateService().SeedAsync(Seed with { Workflow = new SeedWorkflow("items", null) });

        await _projects.Received(1).CreateAsync(new CreateProject(TestProject.Key, "wreq", "items", null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_a_version_an_existing_project_on_any_version_of_the_workflow_is_filled()
    {
        ProjectExists(version: 4);

        var result = await CreateService().SeedAsync(Seed with { Workflow = new SeedWorkflow("items", null) });

        Assert.Equal((false, 4), (result.Value!.ProjectCreated, result.Value.WorkflowVersion));
    }

    [Fact]
    public async Task An_empty_existing_project_on_the_same_workflow_is_filled_without_creating_it()
    {
        ProjectExists();

        var result = await CreateService().SeedAsync(Seed);

        Assert.False(result.Value!.ProjectCreated);
        await _projects.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
        await _items.Received(1).ListAsync(TestProject.Key, ItemSearch.All, Arg.Any<CancellationToken>());
        await _links.Received(1).ListAsync(TestProject.Key, null, null, null, Arg.Any<CancellationToken>());
        await _items.ReceivedWithAnyArgs(2).CreateAsync(default!, default!, default);
    }

    [Fact]
    public async Task An_existing_project_with_items_is_left_alone()
    {
        ProjectExists(items: 1);

        var result = await CreateService().SeedAsync(Seed);

        Assert.Equal("seed.projectNotEmpty", result.Error!.Code);
        await _items.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);
        await _links.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);
    }

    [Theory]
    [InlineData("other", 1)]
    [InlineData("items", 2)]
    public async Task An_existing_project_on_another_workflow_is_left_alone(string workflow, int version)
    {
        ProjectExists(workflow, version);

        var result = await CreateService().SeedAsync(Seed);

        Assert.Equal("seed.projectExists", result.Error!.Code);
        await _items.DidNotReceiveWithAnyArgs().ListAsync(default!, default!, default);
        await _items.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);
    }

    [Fact]
    public async Task Stops_at_the_first_item_that_fails_and_says_which_one()
    {
        _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "requirement"), Arg.Any<CancellationToken>())
            .Returns(Error.Validation("item.invalid", "The item is not valid.", [new ValidationError("fields.title", "Required.")]));

        var result = await CreateService().SeedAsync(Seed);

        Assert.Equal("item.invalid", result.Error!.Code);
        Assert.Equal([new ValidationError("items.REQ-1.fields.title", "Required.")], result.Error.Details);
        await _items.ReceivedWithAnyArgs(1).CreateAsync(default!, default!, default);
        await _links.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);
    }

    [Fact]
    public async Task A_failing_link_says_which_one()
    {
        _links.CreateAsync(TestProject.Key, Arg.Any<CreateLink>(), Arg.Any<CancellationToken>())
            .Returns(Error.Conflict("link.exists", "Already linked."));

        var result = await CreateService().SeedAsync(Seed);

        Assert.Equal(("link.exists", "links[0]: Already linked."), (result.Error!.Code, result.Error.Message));
    }

    [Fact]
    public async Task Required_links_are_given_with_their_item_after_the_item_they_point_to()
    {
        _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "BT"), Arg.Any<CancellationToken>())
            .Returns(Item(Guid.NewGuid(), "behavioralTest"));
        var seed = Seed with
        {
            Items = [new SeedItem("BT-1", "BT", null, new Dictionary<string, object?> { ["title"] = "Test" }), .. Seed.Items],
            Links = [new SeedLink("tests", "BT-1", "AC-1"), .. Seed.Links],
        };

        var result = await CreateService().SeedAsync(seed);

        Assert.Equal((3, 2), (result.Value!.Items, result.Value.Links));
        Received.InOrder(() =>
        {
            _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "AC" && i.Links!.Count == 0), Arg.Any<CancellationToken>());
            _items.CreateAsync(TestProject.Key, Arg.Is<CreateItem>(i => i.Type == "BT" && i.Links!["tests"].Single() == Criterion), Arg.Any<CancellationToken>());
        });
        await _links.ReceivedWithAnyArgs(1).CreateAsync(default!, default!, default); // only the optional one
    }
}
