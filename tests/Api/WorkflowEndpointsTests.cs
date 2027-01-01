using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using NSubstitute;
using Wreq.Core;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

public sealed class WorkflowEndpointsTests : IClassFixture<ApiHost>
{
    private const int Limit = 256 * 1024;

    private static readonly WorkflowDefinition _definition = new(
        "small",
        [new Role("author", ["create", "review-links"]), new Role("reviewer", [])],
        new Flow([new("draft", "approved", ["author", "reviewer"]), new("approved", "obsolete", ["author"])]),
        [
            new ItemType(
                "testPlan",
                ItemKind.Document,
                "TP",
                [
                    new Field("title", FieldType.String, true, [], null, null),
                    new Field("result", FieldType.Enum, false, ["passed", "failed"], null, null),
                    new Field("runs", FieldType.Integer, false, [], 0, null),
                ]),
        ],
        [new LinkType("follows", "testPlan", "testPlan", SuspectOnChange: true, IsRequired: false)]);

    private readonly ApiHost _api;
    private readonly WorkflowVersion _stored;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WorkflowEndpointsTests(ApiHost api)
    {
        _api = api;
        _api.Workflows.ClearReceivedCalls();
        _stored = new WorkflowVersion(77, "small", 2, new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc), UserRef.To(api.Ana.User));
    }

    // AC-6
    [Fact]
    public async Task A_new_version_is_created()
    {
        _api.Workflows.UploadAsync(default, default!, default).ReturnsForAnyArgs(new WorkflowUpload(_stored, IsNew: true));

        var answer = await SendAsync("/v1/workflows", "name: small");

        var json = await answer.ReadAsync(HttpStatusCode.Created);
        Assert.Equal("/v1/workflows/small/2", answer.Headers.Location?.ToString());
        Assert.Equal(["name", "version", "createdAtUtc", "createdBy"], json.Names());
        Assert.Equal(2, json.GetProperty("version").GetInt32());
        Assert.Equal(["id", "name"], json.GetProperty("createdBy").Names());
        await _api.Workflows.Received(1).UploadAsync(
            Arg.Is<ReadOnlyMemory<byte>>(file => Encoding.UTF8.GetString(file.ToArray()) == "name: small"),
            _api.Ana.User,
            Arg.Any<CancellationToken>());
    }

    // AC-9
    [Fact]
    public async Task A_file_that_is_stored_already_is_no_new_version()
    {
        _api.Workflows.UploadAsync(default, default!, default).ReturnsForAnyArgs(new WorkflowUpload(_stored, IsNew: false));

        var json = await (await SendAsync("/v1/workflows", "name: small")).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(2, json.GetProperty("version").GetInt32());
    }

    // AC-7
    [Fact]
    public async Task Problems_of_a_file_are_listed_by_path()
    {
        var problems = new Problems();
        problems.Add("itemTypes.requirement.prefix", "Required.");
        _api.Workflows.UploadAsync(default, default!, default).ReturnsForAnyArgs(WorkflowReader.NotValid(problems));

        var problem = await (await SendAsync("/v1/workflows", "x")).ReadProblemAsync(HttpStatusCode.BadRequest, "workflow.invalid");

        Assert.Equal("Required.", problem.GetProperty("errors").GetProperty("itemTypes.requirement.prefix")[0].GetString());
    }

    // AC-17
    [Theory]
    [InlineData("/v1/workflows", false)]
    [InlineData("/v1/workflows", true)]
    [InlineData("/v1/workflows/validate", false)]
    [InlineData("/v1/workflows/validate", true)]
    public async Task A_file_larger_than_256_KB_does_not_get_to_the_service(string address, bool isChunked)
    {
        await (await SendAsync(address, new string('#', Limit + 1), isChunked: isChunked))
            .ReadProblemAsync(HttpStatusCode.RequestEntityTooLarge, "request.tooLarge");
        Assert.Empty(_api.Workflows.ReceivedCalls());

        await SendAsync(address, new string('#', Limit), isChunked: isChunked);
        Assert.Single(_api.Workflows.ReceivedCalls(), call => ((ReadOnlyMemory<byte>)call.GetArguments()[0]!).Length == Limit);
    }

    [Theory]
    [InlineData("application/yaml", true)]
    [InlineData("text/yaml; charset=utf-8", true)]
    [InlineData("text/plain", true)]
    [InlineData("application/json", false)]
    [InlineData("application/x-www-form-urlencoded", false)]
    [InlineData(null, true)]
    public async Task A_file_is_sent_as_YAML_or_text_or_without_saying_what_it_is(string? contentType, bool isAccepted)
    {
        _api.Workflows.UploadAsync(default, default!, default).ReturnsForAnyArgs(new WorkflowUpload(_stored, IsNew: true));

        var answer = await SendAsync("/v1/workflows", "name: small", contentType);

        if (isAccepted)
        {
            Assert.Equal(HttpStatusCode.Created, answer.StatusCode);
        }
        else
        {
            await answer.ReadProblemAsync(HttpStatusCode.UnsupportedMediaType, "request.unsupportedContentType");
        }
    }

    // AC-10
    [Fact]
    public async Task An_agent_can_check_a_file()
    {
        _api.Workflows.Check(default).ReturnsForAnyArgs(_definition);

        var json = await (await SendAsync("/v1/workflows/validate", "x", token: "agent")).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(["name", "roles", "flow", "itemTypes", "linkTypes"], json.Names());
        await _api.Workflows.DidNotReceiveWithAnyArgs().UploadAsync(default, default!, default);
    }

    // AC-59
    [Fact]
    public async Task Every_version_is_listed()
    {
        _api.Workflows.ListAsync(Arg.Any<CancellationToken>()).Returns([_stored with { Version = 1 }, _stored]);

        var json = await (await _api.Client().GetAsync("/v1/workflows", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal([1, 2], json.GetProperty("items").EnumerateArray().Select(w => w.GetProperty("version").GetInt32()));
    }

    // AC-60, AC-130
    [Fact]
    public async Task A_version_is_answered_with_its_whole_definition()
    {
        _api.Workflows.GetAsync("small", "2", Arg.Any<CancellationToken>()).Returns(new DefinedWorkflow(_stored, _definition));

        var json = await (await _api.Client().GetAsync("/v1/workflows/small/2", Ct)).ReadAsync(HttpStatusCode.OK);

        Assert.Equal(["name", "version", "createdAtUtc", "createdBy", "roles", "flow", "itemTypes", "linkTypes"], json.Names());
        Assert.Equal(
            """[{"name":"author","can":["create","review-links"]},{"name":"reviewer","can":[]}]""",
            JsonSerializer.Serialize(json.GetProperty("roles")));
        Assert.Equal(
            """[{"from":"draft","to":"approved","roles":["author","reviewer"]},{"from":"approved","to":"obsolete","roles":["author"]}]""",
            JsonSerializer.Serialize(json.GetProperty("flow")));
        Assert.Equal(
            """
            [{"name":"testPlan","kind":"document","prefix":"TP","fields":[
            {"name":"title","type":"string","required":true,"values":[],"min":null,"max":null},
            {"name":"result","type":"enum","required":false,"values":["passed","failed"],"min":null,"max":null},
            {"name":"runs","type":"integer","required":false,"values":[],"min":0,"max":null}]}]
            """.ReplaceLineEndings(""),
            JsonSerializer.Serialize(json.GetProperty("itemTypes")));
        Assert.Equal(
            """[{"name":"follows","from":"testPlan","to":"testPlan","suspectOnChange":true,"required":false}]""",
            JsonSerializer.Serialize(json.GetProperty("linkTypes")));
    }

    private Task<HttpResponseMessage> SendAsync(
        string address, string file, string? contentType = "application/yaml", bool isChunked = false, string token = "ana")
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(file));
        content.Headers.ContentType = contentType is null ? null : MediaTypeHeaderValue.Parse(contentType);
        var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = content };
        if (isChunked)
        {
            // The client then does not say how large the file is.
            request.Headers.TransferEncodingChunked = true;
            content.Headers.ContentLength = null;
        }

        return _api.Client(token).SendAsync(request, Ct);
    }
}
