using Wreq.Core.Workflows;
using Wreq.Infrastructure.Files;

namespace Wreq.Integration.Tests.Workflows;

public sealed class ExampleWorkflowTests
{
    [Theory]
    [InlineData("wreq")]
    [InlineData("wreq-ui")]
    public async Task The_workflows_of_the_examples_are_valid(string folder)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "examples", folder, "workflow.yaml");

        var result = new WorkflowReader(new YamlReader()).Read(
            await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));

        Assert.True(result.IsSuccess, string.Join("\n", result.Error?.Problems?.Select(p => $"{p.Key}: {p.Value[0]}") ?? []));
    }
}
