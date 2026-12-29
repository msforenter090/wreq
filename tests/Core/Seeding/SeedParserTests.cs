using Wreq.Core.Common;
using Wreq.Core.Seeding;

namespace Wreq.Core.Tests.Seeding;

public class SeedParserTests
{
    private const string Minimal = """
        project:
          key: WREQ
          name: wreq
          workflow: { name: default, version: 1 }
        items:
          - id: REQ-1
            type: requirement
            path: ~/functional
            title: First
            estimate: 5
          - id: AC-1
            type: AC
            title: Second
        links:
          - { type: verifies, from: AC-1, to: REQ-1 }
        """;

    private static IReadOnlyList<ValidationError> Errors(string yaml)
    {
        var result = SeedParser.Parse(yaml);
        Assert.False(result.IsSuccess);
        Assert.Equal("seed.invalid", result.Error!.Code);
        return result.Error.Details!;
    }

    [Fact]
    public void Parses_project_workflow_items_and_links()
    {
        var seed = SeedParser.Parse(Minimal).Value!;

        Assert.Equal(new SeedProject("WREQ", "wreq"), seed.Project);
        Assert.Equal(new SeedWorkflow("default", 1), seed.Workflow);
        Assert.Equal(["REQ-1", "AC-1"], seed.Items.Select(i => i.Id));
        Assert.Equal(("requirement", "~/functional"), (seed.Items[0].Type, seed.Items[0].Path));
        Assert.Null(seed.Items[1].Path);
        Assert.Equal(new Dictionary<string, object?> { ["title"] = "First", ["estimate"] = "5" }, seed.Items[0].Fields);
        Assert.Equal([new SeedLink("verifies", "AC-1", "REQ-1")], seed.Links);
    }

    // AC-75
    [Fact]
    public void A_field_can_take_its_text_from_a_file()
    {
        var yaml = Minimal.Replace("title: Second", "title: Second\n    given: { file: docs/given.md }", StringComparison.Ordinal);
        var asked = new List<string>();

        var seed = SeedParser.Parse(yaml, name =>
        {
            asked.Add(name);
            return "# Given\r\n\r\n- a project\r\n";
        }).Value!;

        Assert.Equal(["docs/given.md"], asked);
        Assert.Equal("# Given\n\n- a project", seed.Items[1].Fields["given"]);
    }

    // AC-76
    [Theory]
    [InlineData("{ file: ../secrets.md }")]
    [InlineData("{ file: docs/../../secrets.md }")]
    [InlineData("{ file: /etc/hostname }")]
    [InlineData("{ file: 'C:/secrets.md' }")]
    [InlineData("{ file: '..\\secrets.md' }")]
    [InlineData("{ file: '' }")]
    public void A_file_outside_the_folder_of_the_seed_is_not_read(string value)
    {
        var yaml = Minimal.Replace("title: Second", $"title: Second\n    given: {value}", StringComparison.Ordinal);

        var result = SeedParser.Parse(yaml, name => throw new InvalidOperationException($"'{name}' was read."));

        Assert.Equal("items[1].given.file", Assert.Single(result.Error!.Details!).Path);
    }

    [Theory]
    [InlineData("{ file: missing.md }", "items[1].given.file", "'missing.md' does not exist in the folder of the seed file.")]
    [InlineData("{ url: x }", "items[1].given", "Must be a text, or { file: <name> } to take the text from a file.")]
    [InlineData("{ file: a.md, encoding: x }", "items[1].given", "Must be a text, or { file: <name> } to take the text from a file.")]
    [InlineData("{ file: [a.md] }", "items[1].given", "Must be a text, or { file: <name> } to take the text from a file.")]
    public void Rejects_a_missing_file_and_other_mappings(string value, string path, string message) =>
        Assert.Equal(
            [new ValidationError(path, message)],
            Errors(Minimal.Replace("title: Second", $"title: Second\n    given: {value}", StringComparison.Ordinal)));

    private static string ExampleFolder(string folder) => Path.Combine(AppContext.BaseDirectory, "examples", folder);

    private static SeedDefinition Example(string folder) =>
        SeedParser.Parse(File.ReadAllText(Path.Combine(ExampleFolder(folder), "seed.yaml")), name => File.ReadAllText(Path.Combine(ExampleFolder(folder), name))).Value!;

    [Theory]
    [InlineData("wreq", "WREQ", "wreq")]
    [InlineData("wreq-ui", "WREQUI", "wreq-ui")]
    public void The_example_seed_files_parse(string folder, string project, string workflow)
    {
        var seed = Example(folder);

        Assert.Equal(project, seed.Project.Key);
        Assert.Equal(new SeedWorkflow(workflow, null), seed.Workflow);
        Assert.NotEmpty(seed.Items);
        Assert.NotEmpty(seed.Links);
    }

    [Theory]
    [InlineData("wreq")]
    [InlineData("wreq-ui")]
    public void Every_criterion_in_the_examples_has_the_path_of_its_requirement(string folder)
    {
        var seed = Example(folder);

        var paths = seed.Items.ToDictionary(i => i.Id, i => i.Path);
        var elsewhere = seed.Links.Where(l => l.Type == "verifies" && paths[l.From] != paths[l.To]).Select(l => l.From);

        Assert.Empty(elsewhere);
    }

    [Theory]
    [InlineData("wreq")]
    [InlineData("wreq-ui")]
    public void Every_requirement_in_the_examples_has_its_own_Markdown_file_and_no_file_is_left_over(string folder)
    {
        var used = new List<string>();
        var seed = SeedParser.Parse(File.ReadAllText(Path.Combine(ExampleFolder(folder), "seed.yaml")), name =>
        {
            used.Add(name);
            return "text";
        }).Value!;

        var requirements = seed.Items.Where(i => i.Type == "requirement").Select(i => $"requirements/{i.Id}.md");
        Assert.Equal(requirements.Order(StringComparer.Ordinal), used.Where(f => f.StartsWith("requirements/", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        var files = Directory.EnumerateFiles(ExampleFolder(folder), "*.md", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(ExampleFolder(folder), f).Replace('\\', '/'));
        Assert.Equal(files.Order(StringComparer.Ordinal), used.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("wreq")]
    [InlineData("wreq-ui")]
    public void Every_implemented_requirement_in_the_examples_has_an_acceptance_criterion(string folder)
    {
        var seed = Example(folder);

        var verified = seed.Links.Where(l => l.Type == "verifies").Select(l => l.To).ToHashSet();
        var missing = seed.Items
            .Where(i => i.Type == "requirement" && i.Path!.StartsWith("~/implemented/", StringComparison.Ordinal) && !verified.Contains(i.Id))
            .Select(i => i.Id);

        Assert.Empty(missing);
    }

    [Fact]
    public void The_workflow_version_can_be_left_out_for_the_latest()
    {
        var seed = SeedParser.Parse(Minimal.Replace("{ name: default, version: 1 }", "{ name: default }", StringComparison.Ordinal)).Value!;

        Assert.Equal(new SeedWorkflow("default", null), seed.Workflow);
    }

    [Theory]
    [InlineData("{ version: 1 }", "project.workflow.name", "Required.")]
    [InlineData("{ name: default, version: 0 }", "project.workflow.version", "Must be at least 1.")]
    public void Rejects_a_wrong_workflow_reference(string workflow, string path, string message)
    {
        var errors = Errors(Minimal.Replace("{ name: default, version: 1 }", workflow, StringComparison.Ordinal));

        Assert.Equal([new ValidationError(path, message)], errors);
    }

    [Fact]
    public void A_seed_file_cannot_name_a_workflow_file()
    {
        // Workflow files are uploaded with the seed-workflow command; a seed file only names a stored workflow.
        var errors = Errors(Minimal.Replace("{ name: default, version: 1 }", "{ file: workflow.yaml }", StringComparison.Ordinal));

        Assert.StartsWith("(line ", Assert.Single(errors).Path, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_a_missing_project()
    {
        var errors = Errors("items: []");

        Assert.Contains(new ValidationError("project", "Required."), errors);
    }

    [Fact]
    public void Rejects_items_without_id_or_type_and_duplicate_ids()
    {
        var errors = Errors(Minimal.Replace("links:", "  - id: REQ-1\n    type: AC\n  - title: no id\nlinks:", StringComparison.Ordinal));

        Assert.Contains(new ValidationError("items[2].id", "Another item already has id 'REQ-1'."), errors);
        Assert.Contains(new ValidationError("items[3].id", "Required."), errors);
        Assert.Contains(new ValidationError("items[3].type", "Required."), errors);
    }

    [Fact]
    public void Rejects_keys_the_system_sets()
    {
        var errors = Errors(Minimal.Replace("title: First", "title: First\n    status: approved", StringComparison.Ordinal));

        Assert.Equal(["items[0].status"], errors.Select(e => e.Path));
    }

    [Fact]
    public void Rejects_links_to_ids_not_in_the_file()
    {
        var errors = Errors(Minimal.Replace("to: REQ-1 }", "to: REQ-9 }", StringComparison.Ordinal));

        Assert.Equal([new ValidationError("links[0].to", "No item in the seed file has id 'REQ-9'.")], errors);
    }

    [Fact]
    public void Rejects_unknown_keys_outside_items()
    {
        var errors = Errors(Minimal.Replace("name: wreq", "name: wreq\n  owner: me", StringComparison.Ordinal));

        Assert.Single(errors);
        Assert.StartsWith("(line ", errors[0].Path, StringComparison.Ordinal);
    }
}
