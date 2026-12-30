using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

internal static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>The user who is signed in.</summary>
    public static readonly UserReference Ana = new(Guid.Parse("00000000-0000-4000-8000-0000000000bb"), "Ana Author");

    public static WorkflowSummary Summary(int version = 1) => new("default", version, "abc123", Now);

    public static WorkflowDetails Details(int version = 1) => new(
        Summary(version),
        "schemaVersion: 2\n",
        new WorkflowDefinition(
            2,
            "default",
            [
                new ItemTypeDefinition("requirement", "REQ", ItemKind.Item, [new FieldDefinition("kind", FieldType.Enum, true, ["functional"])], ["draft"], "draft"),
            ],
            []));

    public static Uri Url(string path) => new(path, UriKind.Relative);
}
