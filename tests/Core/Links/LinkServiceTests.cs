using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Tests.Users;
using Wreq.Core.Tests.Workflows;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Links;

public sealed class LinkServiceTests
{
    internal const string Workflow = """
        schemaVersion: 3
        name: test
        roles: { author: { can: [create, edit, link, review-links, remove] } }
        flow:
          draft: { in-review: [author], approved: [author], obsolete: [author] }
          in-review: { draft: [author] }
          approved: { draft: [author], obsolete: [author] }
        itemTypes:
          requirement:
            prefix: REQ
            fields: { title: { type: string, required: true } }
          acceptanceCriterion:
            prefix: AC
            fields: { title: { type: string, required: true } }
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true, required: true }
          derivesFrom: { from: requirement, to: requirement, suspectOnChange: true }
          mentions: { from: requirement, to: requirement }
        """;

    private static readonly DateTime _created = TestUsers.Now.AddDays(-7);
    private static readonly UserRef _ana = new(Guid.NewGuid(), "Ana");

    private readonly ILinkRepository _links = Substitute.For<ILinkRepository>();
    private readonly User _ben = TestUsers.User();
    private readonly LinkService _service;
    private readonly LinkEnd _criterion = End(20, "acceptanceCriterion", 8);
    private readonly LinkEnd _requirement = End(30, "requirement", 9, version: 3, "approved", revision: 6);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public LinkServiceTests()
    {
        _service = new LinkService(LoaderFor(Workflow), _links, new FakeTimeProvider(TestUsers.Now));
        _links.FindEndsAsync(5, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
            call => new[] { _criterion, _requirement }.Where(end => call.Arg<IReadOnlyCollection<Guid>>().Contains(end.PublicId)).ToList());
        _links.AddAsync(default!, default).ReturnsForAnyArgs(new LinkAddition(70, Exists: false));
        _links.ReviewAsync(default!, default).ReturnsForAnyArgs(true);
    }

    internal static ProjectLoader LoaderFor(string file)
    {
        var projects = Substitute.For<IProjectRepository>();
        var workflows = Substitute.For<IWorkflowRepository>();
        var workflow = new WorkflowVersion(11, "test", 1, _created, _ana);
        projects.FindAsync("SHOP", Arg.Any<CancellationToken>())
            .Returns(new Project(5, "SHOP", "Web shop", workflow, _created, _ana));
        workflows.FindAsync("test", 1, Arg.Any<CancellationToken>()).Returns(new WorkflowFile(workflow, file));
        return new ProjectLoader(projects, workflows, new WorkflowDefinitions(TestWorkflows.Reader));
    }

    // AC-32
    [Fact]
    public async Task A_link_starts_as_fitting_the_current_version_of_its_target()
    {
        var created = (await CreateAsync("verifies", _criterion, _requirement)).Value;

        Assert.Equal((70, 3, false), (created.Link.Id, created.Link.ReviewedVersion, created.IsSuspect));
        Assert.Equal(("AC-8", "REQ-9"), (created.FromNumber, created.ToNumber));
        Assert.Equal((TestUsers.Now, UserRef.To(_ben)), (created.Link.CreatedAtUtc, created.Link.CreatedBy));
        Assert.Null(created.Link.ReviewedAtUtc);
        Assert.Null(created.Link.ReviewedBy);
        await _links.Received(1).AddAsync(
            new NewLink(created.Link.PublicId, "verifies", 20, 30, 3, TestUsers.Now, _ben.Id), Arg.Any<CancellationToken>());
    }

    // AC-33
    [Fact]
    public async Task A_link_in_the_wrong_direction_has_an_error_at_each_end()
    {
        var error = (await CreateAsync("verifies", _requirement, _criterion)).Error!;

        Assert.Equal((ErrorKind.Invalid, "link.invalid"), (error.Kind, error.Code));
        Assert.Equal("Has to be of the type 'acceptanceCriterion', but REQ-9 is of the type 'requirement'.", Assert.Single(error.Problems!["from"]));
        Assert.Equal("Has to be of the type 'requirement', but AC-8 is of the type 'acceptanceCriterion'.", Assert.Single(error.Problems["to"]));
        await _links.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // AC-68
    [Theory]
    [InlineData("derivesFrom")]
    [InlineData("verifies")]
    public async Task An_item_cannot_link_to_itself(string type)
    {
        // Between the two reads, the item was changed.
        _links.FindEndsAsync(5, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([_requirement], [_requirement with { Revision = 7 }]);

        var error = (await CreateAsync(type, _requirement, _requirement)).Error!;

        Assert.Equal(["to"], error.Problems!.Keys);
        Assert.Equal("An item cannot link to itself.", Assert.Single(error.Problems["to"]));
        await _links.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Theory]
    [InlineData(null, null, null, "from,to,type")]
    [InlineData("Verifies", "", " ", "from,to,type")]
    [InlineData("verifies", "x", "7f0c4e0e-6d0a-4b8e-9a53-0b9e2f0f5a11", "from,to")]
    public async Task Everything_that_is_wrong_is_reported_at_its_place(string? type, string? from, string? to, string places)
    {
        var error = (await _service.CreateAsync("SHOP", type, from, to, _ben, Ct)).Error!;

        Assert.Equal(places, string.Join(',', error.Problems!.Keys.Order()));
        Assert.All(error.Problems.Values, messages => Assert.Single(messages));
    }

    // AC-34
    [Fact]
    public async Task The_repository_decides_whether_a_link_is_stored()
    {
        _links.AddAsync(default!, default).ReturnsForAnyArgs(new LinkAddition(null, Exists: true), new LinkAddition(null, Exists: false));

        var error = (await CreateAsync("verifies", _criterion, _requirement)).Error!;
        Assert.Equal((ErrorKind.Conflict, "link.exists"), (error.Kind, error.Code));
        error = (await CreateAsync("verifies", _criterion, _requirement)).Error!;
        Assert.Equal((ErrorKind.Conflict, "link.itemGone"), (error.Kind, error.Code));
    }

    // AC-2: suspect is decided by the target, and only for link types that say so
    [Theory]
    [InlineData("verifies", 2, "approved", true)]
    [InlineData("verifies", 3, "approved", false)]
    [InlineData("mentions", 2, "approved", false)]
    [InlineData("verifies", 2, "draft", true)]
    public async Task A_link_is_suspect_when_its_target_has_a_newer_version(string type, int reviewed, string status, bool isSuspect)
    {
        var id = Stored(type, reviewed, status);

        Assert.Equal(isSuspect, (await _service.GetAsync("SHOP", id, Ct)).Value.IsSuspect);
    }

    // AC-3
    [Fact]
    public async Task A_review_says_that_the_link_fits_the_current_version()
    {
        var id = Stored("verifies", reviewed: 2);

        var reviewed = (await _service.ReviewAsync("SHOP", id, 3, _ben, Ct)).Value;

        Assert.False(reviewed.IsSuspect);
        Assert.Equal((3, TestUsers.Now, UserRef.To(_ben)), (reviewed.Link.ReviewedVersion, reviewed.Link.ReviewedAtUtc, reviewed.Link.ReviewedBy));
        Assert.Equal((_created, _ana), (reviewed.Link.CreatedAtUtc, reviewed.Link.CreatedBy));
        await _links.Received(1).ReviewAsync(new ReviewedLink(70, 30, 6, 3, TestUsers.Now, _ben.Id), Arg.Any<CancellationToken>());
    }

    // AC-56, AC-57
    [Theory]
    [InlineData(null, "approved", ErrorKind.Invalid, "link.invalid")]
    [InlineData(2, "approved", ErrorKind.Conflict, "link.staleReview")]
    [InlineData(4, "approved", ErrorKind.Conflict, "link.staleReview")]
    [InlineData(3, "draft", ErrorKind.Conflict, "link.targetNotReady")]
    [InlineData(3, "in-review", ErrorKind.Conflict, "link.targetNotReady")]
    public async Task A_review_that_comes_too_early_or_too_late_is_refused(int? version, string status, ErrorKind kind, string code)
    {
        var id = Stored("verifies", reviewed: 2, status);

        var error = (await _service.ReviewAsync("SHOP", id, version, _ben, Ct)).Error!;

        Assert.Equal((kind, code), (error.Kind, error.Code));
        await _links.DidNotReceiveWithAnyArgs().ReviewAsync(default!, default);
    }

    [Fact]
    public async Task A_review_is_refused_when_something_changes_at_the_same_moment()
    {
        _links.ReviewAsync(default!, default).ReturnsForAnyArgs(false);

        var error = (await _service.ReviewAsync("SHOP", Stored("verifies", reviewed: 2), 3, _ben, Ct)).Error!;

        Assert.Equal((ErrorKind.Conflict, "link.concurrentUpdate"), (error.Kind, error.Code));
    }

    // AC-36, AC-54
    [Theory]
    [InlineData("verifies", true, LinkRemoval.Removed, null)]
    [InlineData("mentions", false, LinkRemoval.Removed, null)]
    [InlineData("verifies", true, LinkRemoval.IsLastRequired, "link.required")]
    [InlineData("verifies", true, LinkRemoval.NotFound, "link.notFound")]
    public async Task Removing_a_link_says_whether_its_type_is_required(string type, bool isRequired, LinkRemoval removal, string? code)
    {
        var id = Stored(type, reviewed: 3);
        _links.RemoveAsync(default!, default).ReturnsForAnyArgs(removal);

        Assert.Equal(code, (await _service.RemoveAsync("SHOP", id, _ben, Ct)).Error?.Code);

        await _links.Received(1).RemoveAsync(new RemovedLink(70, isRequired, TestUsers.Now, _ben.Id), Arg.Any<CancellationToken>());
    }

    // AC-35, AC-58, AC-69
    [Theory]
    [InlineData("", null, false, "3,2,1")]
    [InlineData("suspect=true", null, false, "2,1")]
    [InlineData("suspect=false", null, false, "3")]
    [InlineData("type=verifies", "verifies", false, "3,2,1")]
    [InlineData("item=REQUIREMENT&suspect=true&type=verifies", "verifies", true, "2,1")]
    public async Task The_conditions_of_a_search_can_be_combined(string query, string? type, bool hasItem, string expected)
    {
        _links.ListAsync(default, default, default, default)
            .ReturnsForAnyArgs([.. new[] { 3, 2, 1 }.Select(reviewed => Link("verifies", reviewed, "approved"))]);

        var found = (await _service.SearchAsync("SHOP", Conditions(query), Ct)).Value;

        Assert.Equal(expected, string.Join(',', found.Select(link => link.Link.ReviewedVersion)));
        await _links.Received(1).ListAsync(5, type, hasItem ? 30 : null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("suspect=maybe", "suspect")]
    [InlineData("suspect=", "suspect")]
    [InlineData("type=verify", "type")]
    [InlineData("type=verifies&type=mentions", "type")]
    [InlineData("item=REQ-9", "item")]
    [InlineData("item=7f0c4e0e-6d0a-4b8e-9a53-0b9e2f0f5a11&from=x", "from,item")]
    public async Task A_search_that_is_not_valid_does_not_reach_the_database(string query, string places)
    {
        var error = (await _service.SearchAsync("SHOP", Conditions(query), Ct)).Error!;

        Assert.Equal((ErrorKind.Invalid, "links.invalidQuery"), (error.Kind, error.Code));
        Assert.Equal(places, string.Join(',', error.Problems!.Keys.Order()));
        await _links.DidNotReceiveWithAnyArgs().ListAsync(default, default, default, default);
    }

    [Theory]
    [InlineData("SHOP", "link.notFound")]
    [InlineData("NONE", "project.notFound")]
    public async Task What_does_not_exist_is_not_found(string project, string code)
    {
        foreach (var id in new[] { "x", Guid.NewGuid().ToString() })
        {
            Assert.Equal(code, (await _service.GetAsync(project, id, Ct)).Error?.Code);
            Assert.Equal(code, (await _service.RemoveAsync(project, id, _ben, Ct)).Error?.Code);
            Assert.Equal(code, (await _service.ReviewAsync(project, id, 1, _ben, Ct)).Error?.Code);
        }

        if (project == "NONE")
        {
            Assert.Equal(code, (await _service.SearchAsync(project, [], Ct)).Error?.Code);
            Assert.Equal(code, (await _service.CreateAsync(project, "verifies", "x", "y", _ben, Ct)).Error?.Code);
        }
    }

    internal static LinkEnd End(
        int id, string type, int number, int version = 1, string status = "draft", int revision = 1) =>
        new(id, Guid.NewGuid(), type, number, $"Title of {id}", version, status, revision);

    private Task<Result<TypedLink>> CreateAsync(string type, LinkEnd from, LinkEnd to) =>
        _service.CreateAsync("SHOP", type, from.PublicId.ToString(), to.PublicId.ToString(), _ben, Ct);

    private string Stored(string type, int reviewed, string targetStatus = "approved")
    {
        var link = Link(type, reviewed, targetStatus);
        _links.FindAsync(5, link.PublicId, Arg.Any<CancellationToken>()).Returns(link);
        return link.PublicId.ToString();
    }

    private Link Link(string type, int reviewed, string targetStatus) => new(
        70, Guid.NewGuid(), type, _criterion, _requirement with { Status = targetStatus }, reviewed, _created, _ana, null, null);

    private List<KeyValuePair<string, string>> Conditions(string query) =>
    [
        .. query.Replace("REQUIREMENT", _requirement.PublicId.ToString())
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => KeyValuePair.Create(pair.Split('=')[0], pair.Split('=')[1])),
    ];
}
