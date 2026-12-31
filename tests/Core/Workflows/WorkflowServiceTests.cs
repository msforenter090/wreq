using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Tests.Users;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Workflows;

public sealed class WorkflowServiceTests
{
    private readonly IWorkflowRepository _workflows = Substitute.For<IWorkflowRepository>();
    private readonly User _ana = TestUsers.User();
    private readonly WorkflowService _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WorkflowServiceTests()
    {
        _service = new WorkflowService(
            _workflows, new WorkflowDefinitions(TestWorkflows.Reader), new FakeTimeProvider(TestUsers.Now));
        _workflows.AddAsync(default!, default).ReturnsForAnyArgs(12);
    }

    // AC-6
    [Fact]
    public async Task A_new_workflow_is_stored_as_version_1()
    {
        var result = await _service.UploadAsync(TestWorkflows.File(TestWorkflows.Small), _ana, Ct);

        Assert.Equal(
            new WorkflowUpload(new WorkflowVersion(12, "small", 1, TestUsers.Now, UserRef.To(_ana)), IsNew: true), result.Value);
        await _workflows.Received(1).AddAsync(
            new NewWorkflow("small", 1, TestWorkflows.Small, TestUsers.Now, _ana.Id), Arg.Any<CancellationToken>());
    }

    // AC-8
    [Theory]
    [InlineData("\n# another comment")]
    [InlineData("\n")]
    public async Task A_changed_file_is_the_next_version(string change)
    {
        Stored(3, TestWorkflows.Small);

        var result = await _service.UploadAsync(TestWorkflows.File(TestWorkflows.Small + change), _ana, Ct);

        Assert.Equal((4, true), (result.Value.Workflow.Version, result.Value.IsNew));
        await _workflows.Received(1).AddAsync(
            Arg.Is<NewWorkflow>(w => w.Version == 4 && w.File == TestWorkflows.Small + change), Arg.Any<CancellationToken>());
    }

    // AC-9
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task The_same_file_is_not_stored_again(string lineEnd)
    {
        var stored = Stored(3, TestWorkflows.Small.ReplaceLineEndings("\n"));

        var result = await _service.UploadAsync(TestWorkflows.File(TestWorkflows.Small.ReplaceLineEndings(lineEnd)), _ana, Ct);

        Assert.Equal(new WorkflowUpload(stored.Workflow, IsNew: false), result.Value);
        await _workflows.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task One_of_two_uploads_at_the_same_moment_is_refused()
    {
        _workflows.AddAsync(default!, default).ReturnsForAnyArgs((int?)null);

        var result = await _service.UploadAsync(TestWorkflows.File(TestWorkflows.Small), _ana, Ct);

        Assert.Equal((ErrorKind.Conflict, "workflow.concurrentUpload"), (result.Error!.Kind, result.Error.Code));
    }

    // AC-7
    [Fact]
    public async Task A_file_with_problems_is_not_stored()
    {
        var result = await _service.UploadAsync(TestWorkflows.File("name: small"), _ana, Ct);

        Assert.Equal("workflow.invalid", result.Error?.Code);
        await _workflows.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task A_file_in_another_encoding_is_refused()
    {
        var result = await _service.UploadAsync(new byte[] { 0x6E, 0xF6 }, _ana, Ct);

        Assert.Equal(["yaml"], result.Error!.Problems!.Keys);
    }

    // AC-10
    [Fact]
    public void Checking_a_file_does_not_touch_the_stored_ones()
    {
        Assert.Equal("small", _service.Check(TestWorkflows.File(TestWorkflows.Small)).Value.Name);
        Assert.Equal("workflow.invalid", _service.Check(TestWorkflows.File("name: small")).Error?.Code);

        Assert.Empty(_workflows.ReceivedCalls());
    }

    // AC-60
    [Fact]
    public async Task A_version_is_read_with_its_own_definition()
    {
        Stored(1, TestWorkflows.Small);
        Stored(2, TestWorkflows.Small.Replace("[draft, approved]", "[draft, done]"));

        Assert.Equal(["draft", "approved"], await StatusesOfAsync("1"));
        Assert.Equal(["draft", "done"], await StatusesOfAsync("2"));

        async Task<IReadOnlyList<string>> StatusesOfAsync(string version) =>
            (await _service.GetAsync("small", version, Ct)).Value.Definition.ItemTypes[0].Statuses;
    }

    [Theory]
    [InlineData("small", "2")]
    [InlineData("small", "-1")]
    [InlineData("small", "latest")]
    [InlineData("small", "99999999999")]
    [InlineData("other", "1")]
    public async Task A_version_that_does_not_exist_is_not_found(string name, string version)
    {
        Stored(1, TestWorkflows.Small);

        Assert.Equal("workflow.notFound", (await _service.GetAsync(name, version, Ct)).Error?.Code);
    }

    private WorkflowFile Stored(int version, string file)
    {
        var stored = new WorkflowFile(new WorkflowVersion(version, "small", version, TestUsers.Now, UserRef.To(_ana)), file);
        _workflows.FindAsync("small", version, Arg.Any<CancellationToken>()).Returns(stored);
        _workflows.FindAsync("small", null, Arg.Any<CancellationToken>()).Returns(stored);
        return stored;
    }
}
