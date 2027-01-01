using System.Net;
using NSubstitute;
using Wreq.Core;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

public sealed class ProjectEndpointsTests : IClassFixture<ApiHost>
{
    private readonly ApiHost _api;
    private readonly Project _shop;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ProjectEndpointsTests(ApiHost api)
    {
        _api = api;
        _api.Projects.ClearReceivedCalls();
        var ana = UserRef.To(api.Ana.User);
        var workflow = new WorkflowVersion(77, "small", 2, DateTime.UnixEpoch, ana);
        _shop = new Project(5, "SHOP", "Web shop", workflow, new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc), ana);
    }

    [Fact]
    public async Task A_project_is_created_for_the_user_of_the_request()
    {
        _api.Projects.CreateAsync(default, default, default, default, default!, default).ReturnsForAnyArgs(_shop);

        var answer = await _api.Client().PostAsJsonAsync(
            "/v1/projects", new { key = "SHOP", name = "Web shop", workflow = new { name = "small", version = 2 } }, Ct);

        var json = await answer.ReadAsync(HttpStatusCode.Created);
        Assert.Equal("/v1/projects/SHOP", answer.Headers.Location?.ToString());
        Assert.Equal(["key", "name", "workflow", "createdAtUtc", "createdBy"], json.Names());
        Assert.Equal(["name", "version"], json.GetProperty("workflow").Names());
        Assert.Equal(["id", "name"], json.GetProperty("createdBy").Names());
        await _api.Projects.Received(1).CreateAsync("SHOP", "Web shop", "small", 2, _api.Ana.User, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task What_is_missing_is_left_to_the_service()
    {
        _api.Projects.CreateAsync(default, default, default, default, default!, default)
            .ReturnsForAnyArgs(new Error(ErrorKind.Invalid, "project.invalid", "x", new Dictionary<string, string[]>()));

        var answer = await _api.Client().PostAsJsonAsync("/v1/projects", new { }, Ct);

        await answer.ReadProblemAsync(HttpStatusCode.BadRequest, "project.invalid");
        await _api.Projects.Received(1).CreateAsync(null, null, null, null, _api.Ana.User, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Projects_are_listed_and_read()
    {
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).Returns([_shop]);
        _api.Projects.GetAsync("SHOP", Arg.Any<CancellationToken>()).Returns(_shop);

        var list = await (await _api.Client("agent").GetAsync("/v1/projects", Ct)).ReadAsync(HttpStatusCode.OK);
        var one = await (await _api.Client("agent").GetAsync("/v1/projects/SHOP", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(one.ToString(), Assert.Single(list.GetProperty("items").EnumerateArray()).ToString());
        Assert.Equal("Web shop", one.GetProperty("name").GetString());
    }

    // AC-42
    // AC-103
    [Fact]
    public async Task An_address_does_not_exist_without_the_version()
    {
        _api.Projects.ListAsync(Arg.Any<CancellationToken>()).Returns([_shop]);

        var json = await (await _api.Client().GetAsync("/v1/projects", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal("SHOP", Assert.Single(json.GetProperty("items").EnumerateArray()).GetProperty("key").GetString());
        await (await _api.Client().GetAsync("/projects", Ct)).ReadProblemAsync(HttpStatusCode.NotFound, "address.notFound");
    }

    [Fact]
    public async Task A_project_that_does_not_exist_has_a_code()
    {
        _api.Projects.GetAsync("NONE", Arg.Any<CancellationToken>())
            .Returns(new Error(ErrorKind.NotFound, "project.notFound", "Project 'NONE' does not exist."));

        var problem = await (await _api.Client().GetAsync("/v1/projects/NONE", Ct))
            .ReadProblemAsync(HttpStatusCode.NotFound, "project.notFound");

        Assert.Equal("Not Found", problem.GetProperty("title").GetString());
        Assert.Equal("Project 'NONE' does not exist.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_project_is_deleted()
    {
        _api.Projects.DeleteAsync("SHOP", Arg.Any<CancellationToken>()).Returns(Result.Success);

        var answer = await _api.Client().DeleteAsync("/v1/projects/SHOP", Ct);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await _api.Projects.Received(1).DeleteAsync("SHOP", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_workflow_of_a_project_is_answered_like_any_workflow()
    {
        _api.Projects.GetWorkflowAsync("SHOP", Arg.Any<CancellationToken>())
            .Returns(new DefinedWorkflow(_shop.Workflow, new WorkflowDefinition("small", [], new Flow([]), [], [])));

        var json = await (await _api.Client("agent").GetAsync("/v1/projects/SHOP/workflow", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(["name", "version", "createdAtUtc", "createdBy", "roles", "flow", "itemTypes", "linkTypes"], json.Names());
    }

    // AC-132
    [Theory]
    [InlineData("""{ "version": 3 }""", 3)]
    [InlineData("{}", null)]
    public async Task A_project_takes_over_a_version(string body, int? version)
    {
        _api.Projects.ChangeWorkflowAsync(default!, default, default).ReturnsForAnyArgs(
            _shop with { Workflow = _shop.Workflow with { Version = 3 } });

        var answer = await _api.Client().PutAsync("/v1/projects/SHOP/workflow", new StringContent(body, null, "application/json"), Ct);

        Assert.Equal(3, (await answer.ReadAsync(HttpStatusCode.OK)).GetProperty("workflow").GetProperty("version").GetInt32());
        await _api.Projects.Received(1).ChangeWorkflowAsync("SHOP", version, Arg.Any<CancellationToken>());
    }

    // AC-20
    [Theory]
    [InlineData("", null)]
    [InlineData("?kind=document", "document")]
    [InlineData("?kind=", "")]
    public async Task Item_types_are_listed_for_a_kind(string query, string? kind)
    {
        IReadOnlyList<ItemType> types = [new("testPlan", ItemKind.Document, "TP", [])];
        _api.Projects.ListItemTypesAsync(default!, default, default).ReturnsForAnyArgs(Task.FromResult<Result<IReadOnlyList<ItemType>>>(types.ToList()));

        var json = await (await _api.Client().GetAsync($"/v1/projects/SHOP/item-types{query}", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal("testPlan", Assert.Single(json.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        await _api.Projects.Received(1).ListItemTypesAsync("SHOP", kind, Arg.Any<CancellationToken>());
    }
}
