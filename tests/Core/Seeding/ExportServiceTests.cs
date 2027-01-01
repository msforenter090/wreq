using NSubstitute;
using Wreq.Core.Files;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Core.Tests.Links;
using Wreq.Core.Tests.Users;
using Wreq.Core.Tests.Workflows;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Files;

namespace Wreq.Core.Tests.Seeding;

public sealed class ExportServiceTests
{
    private const string Workflow = """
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
            fields:
              title: { type: string, required: true }
              estimate: { type: integer }
              text: { type: markdown, required: true }
              rationale: { type: markdown }
          acceptanceCriterion:
            prefix: AC
            fields: { title: { type: string, required: true } }
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true, required: true }
        """;

    private const string Earlier = """
        # How to use this file.

        # More.
        project: { key: SHOP, name: Old name, workflow: { name: test } }
        items:
          # Not at the start.
          - { id: REQ-6, type: requirement, title: Old, text: { file: docs/cancel.md }, rationale: Old }
        """;

    private static readonly UserRef _ana = new(Guid.NewGuid(), "Ana");

    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IWorkflowRepository _workflows = Substitute.For<IWorkflowRepository>();
    private readonly ISeedRepository _seeds = Substitute.For<ISeedRepository>();
    private readonly ISeedWriter _writer = Substitute.For<ISeedWriter>();
    private readonly IExportFolder _folder = Substitute.For<IExportFolder>();
    private readonly List<(string Name, string Text)> _written = [];
    private readonly ExportService _service;
    private SeedFile? _seed;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ExportServiceTests()
    {
        var workflow = new WorkflowVersion(11, "test", 3, TestUsers.Now, _ana);
        _projects.FindAsync("SHOP", Arg.Any<CancellationToken>())
            .Returns(new Project(5, "SHOP", "Web shop", workflow, TestUsers.Now, _ana));
        _workflows.FindAsync("test", 3, Arg.Any<CancellationToken>()).Returns(new WorkflowFile(workflow, Workflow));
        _seeds.ReadAsync(5, Arg.Any<CancellationToken>()).Returns(new ProjectContent(
            [
                Item(30, "requirement", 6, "approved", "~/orders", ("title", new TextValue("Cancel")), ("estimate", new IntegerValue(-5)), ("text", new MarkdownValue("One\n\nTwo")), ("rationale", new MarkdownValue("Why\nnot"))),
                Item(20, "acceptanceCriterion", 9, "draft", "~", ("title", new TextValue("Cancelled"))),
                Item(31, "requirement", 7, "draft", "~", ("title", new TextValue("Other")), ("text", new MarkdownValue("Ends with an empty line\n"))),
            ],
            [
                new Link(
                    70,
                    Guid.NewGuid(),
                    "verifies",
                    LinkServiceTests.End(20, "acceptanceCriterion", 9),
                    LinkServiceTests.End(30, "requirement", 6, version: 2),
                    ReviewedVersion: 1,
                    TestUsers.Now,
                    _ana,
                    null,
                    null),
            ]));
        _writer.Write(Arg.Do<SeedFile>(file => _seed = file)).Returns("the seed file\n");
        _folder.WriteTextAsync(default!, default!, default).ReturnsForAnyArgs(call =>
        {
            _written.Add((call.ArgAt<string>(0), call.ArgAt<string>(1)));
            return (true, null);
        });
        _service = new ExportService(
            _projects, _workflows, new WorkflowDefinitions(TestWorkflows.Reader), _seeds, new SeedReader(new YamlReader()), _writer);
    }

    // AC-112
    [Fact]
    public async Task A_project_is_written_with_its_workflow_and_its_texts()
    {
        var summary = (await _service.ExportAsync("SHOP", _folder, Ct)).Value;

        Assert.Equal(new ExportSummary("SHOP", Items: 3, Links: 1, WrittenFiles: 3, SuspectLinks: 1), summary);
        Assert.Equal(["requirements/REQ-6.md", "workflow.yaml", "seed.yaml"], _written.Select(file => file.Name));
        Assert.Equal(("One\n\nTwo\n", Workflow), (_written[0].Text, _written[1].Text));
        Assert.StartsWith("# The project SHOP", _written[2].Text);
        Assert.EndsWith("\nthe seed file\n", _written[2].Text);
        Assert.Equal(("SHOP", "Web shop", "test", null), (_seed!.ProjectKey, _seed.ProjectName, _seed.WorkflowName, _seed.WorkflowVersion));
        Assert.Equal(
            [
                "REQ-6 requirement approved ~/orders title=Cancel estimate=-5 text={requirements/REQ-6.md} rationale=Why\nnot",
                "AC-9 acceptanceCriterion   title=Cancelled",
                "REQ-7 requirement   title=Other text=Ends with an empty line\n",
            ],
            _seed.Items.Select(Describe));
        Assert.Equal([new SeedFileLink("verifies", "AC-9", "REQ-6")], _seed.Links);
        await _seeds.Received(1).ReadAsync(5, Arg.Any<CancellationToken>());
        _writer.ReceivedWithAnyArgs(1).Write(default!);
    }

    // AC-113
    [Fact]
    public async Task In_a_folder_with_the_project_everything_stays_where_it_was()
    {
        _folder.Has("seed.yaml").Returns(true);
        _folder.ReadTextAsync("seed.yaml", Arg.Any<CancellationToken>()).Returns((Earlier, null));

        Assert.True((await _service.ExportAsync("SHOP", _folder, Ct)).IsSuccess);

        Assert.Equal(["docs/cancel.md", "workflow.yaml", "seed.yaml"], _written.Select(file => file.Name));
        Assert.Equal("# How to use this file.\n\n# More.\nthe seed file\n", _written[2].Text);
        Assert.EndsWith("text={docs/cancel.md} rationale=Why\nnot", Describe(_seed!.Items[0]));
        _folder.DidNotReceive().Look();
    }

    [Theory]
    [InlineData(null, null, true, "no seed.yaml of this project")]
    [InlineData(null, "Not allowed.", false, "Not allowed.")]
    [InlineData("project: [", null, true, "no valid seed file")]
    [InlineData("project: { key: OTHER, name: Other, workflow: { name: test } }", null, true, "has the project 'OTHER'")]
    public async Task A_folder_with_something_else_is_left_alone(string? seed, string? problem, bool hasFiles, string expected)
    {
        _folder.Has("seed.yaml").Returns(seed is not null);
        _folder.ReadTextAsync("seed.yaml", Arg.Any<CancellationToken>()).Returns((seed, null));
        _folder.Look().Returns((hasFiles, problem));

        var error = (await _service.ExportAsync("SHOP", _folder, Ct)).Error!;

        Assert.Equal("export.folderNotUsable", error.Code);
        Assert.Contains(expected, error.Message);
        Assert.Empty(_written);
    }

    // The seed file is the last one, so that a folder without it does not look complete.
    [Fact]
    public async Task What_cannot_be_written_ends_the_export()
    {
        _folder.WriteTextAsync("workflow.yaml", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((false, "The disk is full."));

        var error = (await _service.ExportAsync("SHOP", _folder, Ct)).Error!;

        Assert.Equal(("export.notWritten", "The disk is full. The export is not complete."), (error.Code, error.Message));
        Assert.Equal(["requirements/REQ-6.md"], _written.Select(file => file.Name));
    }

    [Fact]
    public async Task Only_what_was_written_is_counted()
    {
        _folder.WriteTextAsync(default!, default!, default).ReturnsForAnyArgs((false, null));

        Assert.Equal(0, (await _service.ExportAsync("SHOP", _folder, Ct)).Value.WrittenFiles);
    }

    [Fact]
    public async Task Without_the_project_nothing_is_written()
    {
        Assert.Equal("project.notFound", (await _service.ExportAsync("NONE", _folder, Ct)).Error!.Code);
        _seeds.ReadAsync(default, default).ReturnsForAnyArgs((ProjectContent?)null);
        Assert.Equal("project.notFound", (await _service.ExportAsync("SHOP", _folder, Ct)).Error!.Code);
        Assert.Empty(_written);
    }

    private static Item Item(int id, string type, int number, string status, string path, params (string Name, FieldValue Value)[] fields) => new(
        id,
        Guid.NewGuid(),
        type,
        number,
        path,
        1,
        new ItemVersion(2, status, TestUsers.Now, _ana),
        fields.ToDictionary(field => field.Name, field => field.Value),
        TestUsers.Now,
        _ana,
        TestUsers.Now,
        _ana);

    private static string Describe(SeedFileItem item) =>
        $"{item.Id} {item.Type} {item.Status} {item.Path} " + string.Join(' ', item.Fields.Select(field => $"{field.Key}=" + field.Value switch
        {
            DataText text => text.Value,
            DataMap map => $"{{{((DataText)map.Find("file")!).Value}}}",
            _ => "?",
        }));
}
