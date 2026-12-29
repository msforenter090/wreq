using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Workflows;

/// <summary>WorkflowService with a mocked data provider: checks what it asks the repository to do, and how often.</summary>
public class WorkflowServiceTests
{
    internal const string Yaml = """
        schemaVersion: 1
        name: default
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
        statuses: [draft, approved]
        initialStatus: draft
        """;

    private readonly IWorkflowRepository _repository = Substitute.For<IWorkflowRepository>();
    private readonly FixedClock _clock = new();

    private WorkflowService CreateService() => new(_repository, _clock);

    private static StoredWorkflow Stored(int version, string yaml = Yaml) =>
        new("default", version, yaml, WorkflowHash.Compute(yaml), FixedClock.Default.UtcDateTime.AddDays(-1));

    [Fact]
    public async Task First_upload_looks_up_latest_once_and_adds_version_1_once()
    {
        _repository.GetLatestAsync("default", Arg.Any<CancellationToken>()).Returns((StoredWorkflow?)null);
        _repository.TryAddAsync(Arg.Any<StoredWorkflow>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await CreateService().UploadAsync(Yaml);

        Assert.True(result.Value!.Created);
        Assert.Equal(1, result.Value.Workflow.Version);
        await _repository.Received(1).GetLatestAsync("default", Arg.Any<CancellationToken>());
        await _repository.Received(1).TryAddAsync(
            Arg.Is<StoredWorkflow>(w =>
                w.Name == "default" && w.Version == 1 && w.Yaml == Yaml &&
                w.Hash == WorkflowHash.Compute(Yaml) && w.CreatedAtUtc == _clock.Now.UtcDateTime),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Created_at_is_cut_to_the_stored_millisecond_precision()
    {
        var clock = new FixedClock(FixedClock.Default.AddTicks(1234));
        _repository.TryAddAsync(Arg.Any<StoredWorkflow>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await new WorkflowService(_repository, clock).UploadAsync(Yaml);

        Assert.Equal(FixedClock.Default.UtcDateTime, result.Value!.Workflow.CreatedAtUtc);
    }

    [Fact]
    public async Task Changed_file_is_added_as_next_version()
    {
        _repository.GetLatestAsync("default", Arg.Any<CancellationToken>()).Returns(Stored(3, Yaml + "\n# old\n"));
        _repository.TryAddAsync(Arg.Any<StoredWorkflow>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await CreateService().UploadAsync(Yaml);

        Assert.Equal(4, result.Value!.Workflow.Version);
        await _repository.Received(1).TryAddAsync(Arg.Is<StoredWorkflow>(w => w.Version == 4), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unchanged_file_adds_nothing_and_returns_the_latest_version()
    {
        _repository.GetLatestAsync("default", Arg.Any<CancellationToken>()).Returns(Stored(3));

        var result = await CreateService().UploadAsync(Yaml);

        Assert.False(result.Value!.Created);
        Assert.Equal(3, result.Value.Workflow.Version);
        await _repository.DidNotReceive().TryAddAsync(Arg.Any<StoredWorkflow>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Invalid_file_never_reaches_the_repository()
    {
        var result = await CreateService().UploadAsync("schemaVersion: 1\nname: broken\n");

        Assert.Equal(ErrorKind.Validation, result.Error!.Kind);
        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task Lost_race_for_the_version_number_is_a_conflict_without_retry()
    {
        _repository.GetLatestAsync("default", Arg.Any<CancellationToken>()).Returns((StoredWorkflow?)null);
        _repository.TryAddAsync(Arg.Any<StoredWorkflow>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateService().UploadAsync(Yaml);

        Assert.Equal(ErrorKind.Conflict, result.Error!.Kind);
        await _repository.Received(1).TryAddAsync(Arg.Any<StoredWorkflow>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancellation_token_is_passed_to_every_repository_call()
    {
        using var cts = new CancellationTokenSource();
        _repository.GetLatestAsync("default", cts.Token).Returns((StoredWorkflow?)null);
        _repository.TryAddAsync(Arg.Any<StoredWorkflow>(), cts.Token).Returns(true);

        await CreateService().UploadAsync(Yaml, cts.Token);

        await _repository.Received(1).GetLatestAsync("default", cts.Token);
        await _repository.Received(1).TryAddAsync(Arg.Any<StoredWorkflow>(), cts.Token);
    }

    [Fact]
    public void Validate_valid_file_returns_the_definition_without_touching_the_repository()
    {
        var result = CreateService().Validate(Yaml);

        Assert.True(result.IsSuccess);
        Assert.Equal("default", result.Value!.Name);
        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public void Validate_invalid_file_returns_errors_without_touching_the_repository()
    {
        var result = CreateService().Validate("schemaVersion: 3\nname: broken\n");

        Assert.Equal(ErrorKind.Validation, result.Error!.Kind);
        Assert.Contains(result.Error.Details!, d => d.Path == "schemaVersion");
        Assert.Empty(_repository.ReceivedCalls());
    }

    // AC-59
    [Fact]
    public async Task List_asks_the_repository_once_and_maps_every_version()
    {
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns([Stored(1), Stored(2)]);

        var result = await CreateService().ListAsync();

        Assert.Equal([1, 2], result.Select(w => w.Version));
        await _repository.Received(1).ListAsync(Arg.Any<CancellationToken>());
    }

    // AC-60
    [Fact]
    public async Task Get_returns_the_parsed_definition_with_version_1_statuses_on_each_item_type()
    {
        _repository.GetAsync("default", 2, Arg.Any<CancellationToken>()).Returns(Stored(2));

        var result = await CreateService().GetAsync("default", 2);

        Assert.Equal(["draft", "approved"], result.Value!.Definition.ItemTypes.Single().Statuses);
        await _repository.Received(1).GetAsync("default", 2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_missing_version_is_not_found()
    {
        _repository.GetAsync("default", 7, Arg.Any<CancellationToken>()).Returns((StoredWorkflow?)null);

        var result = await CreateService().GetAsync("default", 7);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
    }
}
